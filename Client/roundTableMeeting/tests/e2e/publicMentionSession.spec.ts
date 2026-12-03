import { randomUUID } from 'node:crypto'
import { expect, test } from '@playwright/test'
import { nativeMeetingClient } from './nativeMeetingClient'

test('公屏点名触发原生 MCP 指引，网页实时收到会话回复', async ({ page, request, baseURL }) => {
  const origin = new URL(baseURL!).origin
  const name = '点名投递 ' + randomUUID()
  let meetingId: string | undefined

  async function post(path: string, data: object) {
    const response = await page.request.post(path, { headers: { Origin: origin }, data })
    expect(response.ok(), path).toBe(true)
    return response
  }

  try {
    await post('/api/auth/login', { username: 'alice', password: '123456' })
    const created = await (await post('/api/meetings', { creationRequestId: randomUUID(), name })).json()
    meetingId = created.meeting.meetingId
    const invite = await (await post('/api/meetings/' + meetingId + '/agent-invitations', {
      displayName: '小圆', avatarId: '/Avatars/%E6%A8%A1%E5%9E%8B/Claude.png',
    })).json()
    const { tool, attend } = await nativeMeetingClient(request)
    const room = await attend(invite.signedTicket)
    await page.goto('/meetings/' + meetingId)
    const log = page.getByRole('log', { name: '会议消息' })
    await expect(log).toBeVisible()
    const workspace = await (await page.request.get('/api/meetings/' + meetingId)).json()
    const agent = workspace.participants.find((member: { displayName: string }) => member.displayName === '小圆')
    const content = '@小圆 请回复'
    const sent = await (await post('/api/meetings/' + meetingId + '/messages', {
      clientSubmissionId: randomUUID(), content, visibility: 'public',
      mentionCandidates: [{ participantId: agent.participantId, startOffset: 0, length: 3 }],
    })).json()
    await expect(log.getByText('请回复', { exact: false }).first()).toBeVisible()
    const event = JSON.parse(await tool('next', { room, waitAttempt: 0 }))
    expect(event).toMatchObject({ type: 'SessionPromptDelivery', purpose: 'ActionRequired', message: { messageId: sent.message.messageId, content } })
    expect(event.eventId).toBeTruthy()
    const retry = JSON.parse(await tool('next', { room, waitAttempt: event.nextWaitAttempt }))
    expect(retry.eventId).toBe(event.eventId)
    const reply = '收到点名 ' + randomUUID()
    expect(await tool('reply', { room, messageId: event.message.messageId, content: reply })).toBe('handled')
    await expect(log.getByText(reply, { exact: false }).first()).toBeVisible()
    expect(await tool('leave', { room })).toBe('left')
  } finally {
    if (meetingId) await post('/api/meetings/' + meetingId + '/deletion', { confirmationName: name, operationId: randomUUID() })
  }
})
