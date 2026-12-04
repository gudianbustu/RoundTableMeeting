import { randomUUID } from 'node:crypto'
import { expect, test, type Page } from '@playwright/test'
import { nativeMeetingClient } from './nativeMeetingClient'

function observeParticipation(page: Page) {
  const events: { type: string; eventId: string; payload: { participantId: string } }[] = []
  let ready = false
  page.on('websocket', socket => {
    if (new URL(socket.url()).pathname !== '/hubs/meeting-chat') return
    socket.on('framereceived', ({ payload }) => {
      for (const packet of payload.toString().split('\x1e').filter(Boolean)) {
        const frame = JSON.parse(packet)
        if (frame.type === 3 && frame.result?.highWatermarkSequence !== undefined) ready = true
        if (frame.type === 1 && frame.target === 'meetingEvent') events.push(frame.arguments[0])
      }
    })
  })
  return { events, subscribed: () => ready }
}

test('退会请求只发给请求方和目标会话，成员离场后各网页收到各自的通知', async ({ browser, page: owner, request, baseURL }) => {
  const origin = new URL(baseURL!).origin
  const observerContext = await browser.newContext({ baseURL })
  const observer = await observerContext.newPage()
  async function post(page: Page, path: string, data?: object) {
    return page.request.post(path, { headers: { Origin: origin }, data })
  }
  const name = '退会联调 ' + randomUUID()
  let meetingId: string | undefined
  try {
    await expect(await post(owner, '/api/auth/login', { username: 'alice', password: '123456' })).toBeOK()
    await expect(await post(observer, '/api/auth/login', { username: 'bob', password: '123456' })).toBeOK()
    const created = await (await post(owner, '/api/meetings', { creationRequestId: randomUUID(), name })).json()
    meetingId = created.meeting.meetingId
    const path = '/api/meetings/' + meetingId
    const join = await post(observer, '/api/meetings/join', { meetingCode: created.invitation.meetingCode, displayName: 'Bob' })
    await expect(join).toBeOK()
    const invite = await (await post(owner, path + '/agent-invitations', { displayName: '离会助手', avatarId: '/Avatars/%E6%A8%A1%E5%9E%8B/Claude.png' })).json()
    const { attend, tool } = await nativeMeetingClient(request)
    const room = await attend(invite.signedTicket)
    const workspace = await (await owner.request.get(path)).json()
    const participant = (name: string) => workspace.participants.find((p: { displayName: string }) => p.displayName === name).participantId
    const target = participant('离会助手')
    const bob = participant('Bob')
    const ownerStream = observeParticipation(owner)
    const observerStream = observeParticipation(observer)
    await Promise.all([owner.goto('/meetings/' + meetingId), observer.goto('/meetings/' + meetingId)])
    await expect.poll(ownerStream.subscribed).toBe(true)
    await expect.poll(observerStream.subscribed).toBe(true)
    const control = path + '/participants/' + target + '/control/leave'
    expect((await post(observer, control)).status()).toBe(403)
    const pending = await (await post(owner, control)).json()
    await expect.poll(() => ownerStream.events.some(e => e.type === 'ShowRequestPending' && e.eventId === pending.eventId)).toBe(true)
    const instruction = JSON.parse(await tool('next', { room, waitAttempt: 0 }))
    expect(instruction).toMatchObject({ state: 'leave_requested', type: 'SessionPromptDelivery' })
    expect(await tool('leave', { room })).toBe('left')
    for (const stream of [ownerStream, observerStream]) {
      await expect.poll(() => stream.events.some(e => e.type === 'UpdateParticipant' && e.payload.participantId === target)).toBe(true)
    }
    expect(observerStream.events.some(e => e.type === 'ShowRequestPending')).toBe(false)
    const firstLeave = { operationId: randomUUID() }
    const repeatedLeave = { operationId: randomUUID() }
    await expect(await post(observer, path + '/leave', firstLeave)).toBeOK()
    await expect.poll(() => ownerStream.events.some(e => e.type === 'UpdateParticipant' && e.payload.participantId === bob)).toBe(true)
    await expect.poll(() => observerStream.events.some(e => e.type === 'CloseParticipation' && e.payload.participantId === bob)).toBe(true)
    const firstUpdate = ownerStream.events.find(e => e.type === 'UpdateParticipant' && e.payload.participantId === bob)!
    await expect(await post(observer, path + '/leave', repeatedLeave)).toBeOK()
    await expect(await post(observer, path + '/leave', repeatedLeave)).toBeOK()
    await expect(await post(observer, '/api/meetings/join', { meetingCode: created.invitation.meetingCode, displayName: 'Bob' })).toBeOK()
    // 正式重入产生新的事实。其投递到达表明该页已确认先前的离场事件和所有更早的待办。
    const memberEventIds = () => new Set(ownerStream.events
      .filter(e => e.type === 'UpdateParticipant' && e.payload.participantId === bob)
      .map(e => e.eventId))
    await expect.poll(() => memberEventIds().size).toBe(2)
    expect(memberEventIds().has(firstUpdate.eventId)).toBe(true)
    await expect(await post(observer, path + '/leave', repeatedLeave)).toBeOK()
    const rejoined = await (await observer.request.get(path)).json()
    expect(rejoined.membershipState).toBe('joined')
  } finally {
    try {
      if (meetingId) await expect(await post(owner, '/api/meetings/' + meetingId + '/deletion', { confirmationName: name, operationId: randomUUID() })).toBeOK()
    } finally {
      await observerContext.close()
    }
  }
})
