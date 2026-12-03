import { randomUUID } from 'node:crypto'
import { expect, test, type APIRequestContext } from '@playwright/test'
import { nativeMeetingClient } from './nativeMeetingClient'

test('已订阅网页在其他成员加入后收到名单事件并显示新成员', async ({ page, request, baseURL }) => {
  const origin = new URL(baseURL!).origin
  const name = '入会推送 ' + randomUUID()
  let meetingId: string | undefined
  let subscribed = false
  const updates: { eventId: string; payload: { participantId: string } }[] = []
  page.on('websocket', socket => {
    if (new URL(socket.url()).pathname !== '/hubs/meeting-chat') return
    socket.on('framereceived', ({ payload }) => {
      for (const packet of payload.toString().split('\x1e').filter(Boolean)) {
        const frame = JSON.parse(packet)
        if (frame.type === 3 && frame.result?.highWatermarkSequence !== undefined) subscribed = true
        if (frame.target === 'meetingEvent' && frame.arguments[0]?.type === 'UpdateParticipant') updates.push(frame.arguments[0])
      }
    })
  })
  async function post(api: APIRequestContext, path: string, data: object) {
    const result = await api.post(path, { headers: { Origin: origin }, data })
    await expect(result).toBeOK()
    return result
  }
  try {
    await post(page.request, '/api/auth/login', { username: 'alice', password: '123456' })
    const created = await (await post(page.request, '/api/meetings', { creationRequestId: randomUUID(), name })).json()
    meetingId = created.meeting.meetingId
    const path = '/api/meetings/' + meetingId
    await page.goto('/meetings/' + meetingId)
    await expect.poll(() => subscribed).toBe(true)
    const panel = page.locator('.workspace-members-toggle')
    if (await panel.getAttribute('aria-expanded') !== 'true') await panel.click()

    await post(request, '/api/auth/login', { username: 'bob', password: '123456' })
    const join = { meetingCode: created.invitation.meetingCode, displayName: '入会网页成员' }
    const joined = await (await post(request, '/api/meetings/join', join)).json()
    const guestId = joined.currentParticipant.participantId
    await expect.poll(() => updates.some(item => item.payload.participantId === guestId)).toBe(true)
    // Bob 只完成 HTTP 准入，尚未建立实时连接，他在默认折叠的离线组。
    await page.getByRole('button', { name: /^离线 · / }).click()
    await expect(page.getByText(join.displayName, { exact: true }).first()).toBeVisible()

    const agentName = '入会测试助手'
    const invite = await (await post(page.request, path + '/agent-invitations', { displayName: agentName, avatarId: '/Avatars/%E6%A8%A1%E5%9E%8B/Claude.png' })).json()
    const { attend, tool } = await nativeMeetingClient(request)
    const room = await attend(invite.signedTicket)
    const snapshot = await (await page.request.get(path)).json()
    const agent = snapshot.participants.find((p: { displayName: string }) => p.displayName === agentName)
    await expect.poll(() => updates.some(item => item.payload.participantId === agent.participantId)).toBe(true)
    await expect(page.getByText(agentName, { exact: true }).first()).toBeVisible()
    expect(updates.find(item => item.payload.participantId === guestId)?.eventId).not.toBe(updates.find(item => item.payload.participantId === agent.participantId)?.eventId)
    expect(await tool('leave', { room })).toBe('left')
  } finally {
    if (meetingId) await post(page.request, '/api/meetings/' + meetingId + '/deletion', { confirmationName: name, operationId: randomUUID() })
  }
})
