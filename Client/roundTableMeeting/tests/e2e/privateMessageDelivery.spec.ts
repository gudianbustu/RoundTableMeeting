import { randomUUID } from 'node:crypto'
import { expect, test, type Page } from '@playwright/test'

type Delivery = { eventId: string; type: string; payload: { messageId: string; content: string; visibility: string } }

function observe(page: Page) {
  const stream = { subscriptions: 0, deliveries: [] as Delivery[], frames: [] as string[] }
  page.on('websocket', socket => {
    if (new URL(socket.url()).pathname !== '/hubs/meeting-chat') return
    socket.on('framereceived', ({ payload }) => {
      for (const raw of payload.toString().split('\x1e').filter(Boolean)) {
        stream.frames.push(raw)
        const frame = JSON.parse(raw)
        if (frame.type === 3 && frame.result?.highWatermarkSequence !== undefined) stream.subscriptions++
        if (frame.type === 1 && frame.target === 'meetingEvent') stream.deliveries.push(frame.arguments[0])
      }
    })
  })
  return stream
}

test('私聊仅投递给双方，第三人仍能收到随后的公屏事件', async ({ browser, page: alice, baseURL }) => {
  const origin = new URL(baseURL!).origin
  const bobContext = await browser.newContext({ baseURL })
  const observerContext = await browser.newContext({ baseURL })
  const bob = await bobContext.newPage()
  const observer = await observerContext.newPage()
  const recipientStream = observe(bob)
  const observerStream = observe(observer)
  const name = '私聊投递 ' + randomUUID()
  let meetingId: string | undefined

  async function post(page: Page, path: string, data: object) {
    const response = await page.request.post(path, { headers: { Origin: origin }, data })
    await expect(response).toBeOK()
    return response
  }

  try {
    await post(alice, '/api/auth/login', { username: 'alice', password: '123456' })
    await post(bob, '/api/auth/login', { username: 'bob', password: '123456' })
    const observerAuth = { username: 'deliveryobserver', password: 'observer-e2e-password' }
    const registered = await observer.request.post('/api/auth/register', { headers: { Origin: origin }, data: observerAuth })
    if (registered.status() === 409) await post(observer, '/api/auth/login', observerAuth)
    else await expect(registered).toBeOK()
    const created = await (await post(alice, '/api/meetings', { creationRequestId: randomUUID(), name })).json()
    meetingId = created.meeting.meetingId
    const meetingCode = created.invitation.meetingCode
    await post(bob, '/api/meetings/join', { meetingCode, displayName: 'Bob' })
    await post(observer, '/api/meetings/join', { meetingCode, displayName: '旁观者' })
    const details = await (await bob.request.get('/api/meetings/' + meetingId)).json()
    const recipientParticipantId = details.currentParticipant.participantId
    await Promise.all([bob.goto('/meetings/' + meetingId), observer.goto('/meetings/' + meetingId)])
    await expect.poll(() => recipientStream.subscriptions > 0 && observerStream.subscriptions > 0).toBe(true)
    const secret = '仅 Bob 可读 ' + randomUUID()
    const receipt = await (await post(alice, '/api/meetings/' + meetingId + '/messages', {
      visibility: 'private', content: secret, clientSubmissionId: randomUUID(), recipientParticipantId,
    })).json()
    const messageId = receipt.message.messageId
    const privateDeliveries = () => recipientStream.deliveries.filter(event => event.payload.messageId === messageId)
    await expect.poll(() => privateDeliveries().length).toBeGreaterThan(0)
    expect(privateDeliveries()[0]).toMatchObject({ type: 'AppendPrivateMessage', payload: { visibility: 'private', content: secret } })
    await bob.getByRole('button', { name: /发来新私聊/ }).click()
    await expect(bob.getByRole('log', { name: '会议消息' }).getByText(secret, { exact: true })).toBeVisible()
    const marker = '公屏对照 ' + randomUUID()
    await post(alice, '/api/meetings/' + meetingId + '/messages', {
      visibility: 'public', content: marker, clientSubmissionId: randomUUID(),
    })
    await expect(observer.getByRole('log', { name: '会议消息' }).getByText(marker, { exact: true })).toBeVisible()
    expect(observerStream.deliveries).toContainEqual(expect.objectContaining({ type: 'AppendPublicMessage', payload: expect.objectContaining({ content: marker }) }))
    expect(observerStream.frames.some(raw => raw.includes(secret) || raw.includes(messageId))).toBe(false)
    expect(privateDeliveries().every(event => event.type === 'AppendPrivateMessage')).toBe(true)
    await expect(observer.getByText(secret, { exact: true })).toHaveCount(0)
  } finally {
    try {
      if (meetingId) await post(alice, '/api/meetings/' + meetingId + '/deletion', { confirmationName: name, operationId: randomUUID() })
    } finally {
      await Promise.all([bobContext.close(), observerContext.close()])
    }
  }
})
