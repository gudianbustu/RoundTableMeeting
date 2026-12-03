import { randomUUID } from 'node:crypto'
import { expect, test, type Page } from '@playwright/test'

async function post(page: Page, path: string, data: object) {
  const response = await page.request.post(path, {
    headers: { Origin: 'http://localhost:5173' },
    data,
  })
  await expect(response).toBeOK()
  return response
}

test('两个独立网页可以发送并实时收到同一条公屏消息', async ({ browser, page: alice, baseURL }) => {
  const bobContext = await browser.newContext({ baseURL })
  const bob = await bobContext.newPage()
  const deliveries: Array<{ eventId: string; meetingId: string; type: string; visibleSequence: number; payload: { content: string; sequence: number } }> = []
  let subscribed = false
  bob.on('websocket', socket => {
    if (new URL(socket.url()).pathname !== '/hubs/meeting-chat') return
    socket.on('framereceived', ({ payload }) => {
      for (const raw of payload.toString().split('\x1e').filter(Boolean)) {
        const frame = JSON.parse(raw)
        if (frame.type === 3 && frame.result?.highWatermarkSequence !== undefined) subscribed = true
        if (frame.type === 1 && frame.target === 'meetingEvent') deliveries.push(frame.arguments[0])
      }
    })
  })
  const name = '公屏联调 ' + randomUUID()
  let meetingId: string | undefined
  try {
    await post(alice, '/api/auth/login', { username: 'alice', password: '123456' })
    await post(bob, '/api/auth/login', { username: 'bob', password: '123456' })
    const created = await (await post(alice, '/api/meetings', { creationRequestId: randomUUID(), name })).json()
    meetingId = created.meeting.meetingId
    await post(bob, '/api/meetings/join', { meetingCode: created.invitation.meetingCode, displayName: 'Bob' })
    await Promise.all([alice.goto('/meetings/' + meetingId), bob.goto('/meetings/' + meetingId)])
    const log = bob.getByRole('log', { name: '会议消息' })
    await expect(log).toBeVisible()
    await expect.poll(() => subscribed).toBe(true)
    const message = '实时投递 ' + randomUUID()
    await alice.locator('.composer-mentions textarea').fill(message)
    await alice.getByRole('button', { name: '发送', exact: true }).click()
    await expect(log.getByText(message, { exact: true })).toBeVisible()
    const delivery = deliveries.find(event => event.payload.content === message)
    expect(delivery).toMatchObject({ type: 'AppendPublicMessage', meetingId, eventId: expect.any(String) })
    expect(delivery!.visibleSequence).toBe(delivery!.payload.sequence)
    await bob.reload()
    await expect(log.getByText(message, { exact: true })).toHaveCount(1)
  } finally {
    try {
      if (meetingId) await post(alice, '/api/meetings/' + meetingId + '/deletion', { confirmationName: name, operationId: randomUUID() })
    } finally {
      await bobContext.close()
    }
  }
})
