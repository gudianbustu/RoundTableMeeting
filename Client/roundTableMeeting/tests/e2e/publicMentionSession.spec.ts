import { randomUUID } from 'node:crypto'
import { expect, test, type WebSocketRoute } from '@playwright/test'
import { nativeMeetingClient } from './nativeMeetingClient'

type Delivery = { eventId: string; deliveryGeneration: string; type: string; payload: { participantId?: string; messageId?: string; content?: string } }

function relayMeetingConnection(browser: WebSocketRoute, interruptRegistration: boolean) {
  const server = browser.connectToServer()
  const deliveries: Delivery[] = []
  const acknowledged = new Set<string>()
  const pendingAcknowledgements = new Map<string, string>()
  let subscriptionId: string | undefined
  let subscribeInvocation: string | undefined
  let ready = false
  let subscriptionError: string | undefined
  const frames = (data: string | Buffer) => data.toString().split('\x1e').filter(Boolean).map(value => JSON.parse(value))
  browser.onMessage(data => {
    for (const frame of frames(data)) {
      if (frame.target === 'SubscribeMeeting') {
        subscriptionId = frame.arguments[1]
        subscribeInvocation = frame.invocationId
      }
      if (frame.target === 'AcknowledgeEvent' && frame.arguments[0] === subscriptionId) {
        const [, generation, eventId] = frame.arguments
        if (deliveries.some(event => event.eventId === eventId && event.deliveryGeneration === generation))
          pendingAcknowledgements.set(frame.invocationId, eventId)
      }
    }
    server.send(data)
  })
  const disconnect = () => Promise.all([browser.close({ code: 4001, reason: 'test network interruption' }), server.close()])
  server.onMessage(async data => {
    for (const frame of frames(data)) {
      if (frame.type === 3 && frame.invocationId === subscribeInvocation && frame.result?.highWatermarkSequence !== undefined) {
        if (interruptRegistration) {
          // 服务端已登记新代次，但本次订阅响应没有抵达网页。
          await disconnect()
          return
        }
        ready = true
      }
      if (frame.type === 3 && frame.invocationId === subscribeInvocation && frame.error) subscriptionError = frame.error
      if (frame.target === 'meetingEvent') deliveries.push(frame.arguments[0])
      if (frame.type === 3 && frame.result === true && pendingAcknowledgements.has(frame.invocationId))
        acknowledged.add(pendingAcknowledgements.get(frame.invocationId)!)
    }
    browser.send(data)
  })
  return {
    get subscriptionId() { return subscriptionId },
    get ready() { return ready },
    get subscriptionError() { return subscriptionError },
    deliveries, acknowledged,
    disconnect,
  }
}

test('同会入会后网页重连，点名由原生 MCP 领取并回复到恢复的网页', async ({ page, request, baseURL }) => {
  const origin = new URL(baseURL!).origin
  const name = '点名投递 ' + randomUUID()
  let meetingId: string | undefined
  const connections: ReturnType<typeof relayMeetingConnection>[] = []
  let interruptNextRegistration = false
  await page.routeWebSocket(/\/hubs\/meeting-chat(?:\?|$)/, route => {
    connections.push(relayMeetingConnection(route, interruptNextRegistration))
    interruptNextRegistration = false
  })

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
    await page.goto('/meetings/' + meetingId)
    const log = page.getByRole('log', { name: '会议消息' })
    await expect(log).toBeVisible()
    await expect.poll(() => connections.some(connection => connection.ready)).toBe(true)
    const { attend } = await nativeMeetingClient(request)
    const room = await attend(invite.signedTicket)
    const workspace = await (await page.request.get('/api/meetings/' + meetingId)).json()
    const agent = workspace.participants.find((member: { displayName: string }) => member.displayName === '小圆')
    const firstSocket = () => connections.find(connection => connection.deliveries.some(event =>
      event.type === 'UpdateParticipant' && event.payload.participantId === agent.participantId && connection.acknowledged.has(event.eventId)))
    await expect.poll(() => Boolean(firstSocket())).toBe(true)
    const first = firstSocket()!
    const firstGeneration = first.deliveries.find(event => event.payload.participantId === agent.participantId)!.deliveryGeneration
    expect(firstGeneration).toBeTruthy()
    const indexBeforeDisconnect = connections.length
    interruptNextRegistration = true
    await first.disconnect()
    const reconnected = () => connections.slice(indexBeforeDisconnect).find(connection => connection.ready && connection.subscriptionId === first.subscriptionId)
    await expect.poll(() => reconnected() ? 'ready' : connections.slice(indexBeforeDisconnect).map(c => c.subscriptionError ?? 'negotiating'), { timeout: 15_000 }).toBe('ready')
    const resumed = reconnected()!
    const { tool } = await nativeMeetingClient(request)
    const content = '@小圆 请回复'
    const sent = await (await post('/api/meetings/' + meetingId + '/messages', {
      clientSubmissionId: randomUUID(), content, visibility: 'public',
      mentionCandidates: [{ participantId: agent.participantId, startOffset: 0, length: 3 }],
    })).json()
    await expect(log.getByText('请回复', { exact: false }).first()).toBeVisible()
    const webMention = () => resumed.deliveries.find(delivery => delivery.type === 'AppendPublicMessage' && delivery.payload.messageId === sent.message.messageId)
    await expect.poll(() => Boolean(webMention() && resumed.acknowledged.has(webMention()!.eventId))).toBe(true)
    const generation = webMention()!.deliveryGeneration
    expect(generation).toBeTruthy()
    expect(generation).not.toBe(firstGeneration)
    const event = JSON.parse(await tool('next', { room, waitAttempt: 0 }))
    expect(event).toMatchObject({ type: 'SessionPromptDelivery', purpose: 'ActionRequired', message: { messageId: sent.message.messageId, content } })
    expect(event.eventId).toBeTruthy()
    const retry = JSON.parse(await tool('next', { room, waitAttempt: event.nextWaitAttempt }))
    expect(retry.eventId).toBe(event.eventId)
    const reply = '收到点名 ' + randomUUID()
    expect(await tool('reply', { room, messageId: event.message.messageId, content: reply })).toBe('handled')
    await expect(log.getByText(reply, { exact: false }).first()).toBeVisible()
    await expect.poll(() => resumed.deliveries.some(delivery => delivery.type === 'AppendPublicMessage'
      && delivery.payload.content === reply && delivery.deliveryGeneration === generation
      && resumed.acknowledged.has(delivery.eventId))).toBe(true)
    expect(await tool('leave', { room })).toBe('left')
  } finally {
    if (meetingId) await post('/api/meetings/' + meetingId + '/deletion', { confirmationName: name, operationId: randomUUID() })
  }
})
