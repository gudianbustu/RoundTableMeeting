import { randomUUID } from 'node:crypto'
import { expect, test, type Page } from '@playwright/test'

type Event = { type: string; meetingId: string; availability?: string; payload?: { mode?: string; participantId?: string } }

function observe(page: Page) {
  const events: Event[] = []
  const subscriptions = new Set<string>()
  page.on('websocket', socket => {
    const hub = new URL(socket.url()).pathname
    socket.on('framereceived', frame => {
      for (const packet of frame.payload.toString().split('\x1e').filter(Boolean)) {
        const value = JSON.parse(packet)
        if (value.type === 3 && !value.error) subscriptions.add(hub)
        if (value.target === 'accountEvent' || value.target === 'meetingEvent') events.push(value.arguments[0])
      }
    })
  })
  return { subscriptions, events }
}

test('会议资料、改名、讨论模式、移除和删除同步到打开的网页', async ({ browser, page, baseURL }) => {
  const headers = { Origin: new URL(baseURL!).origin }
  const peerContext = await browser.newContext({ baseURL })
  const peer = await peerContext.newPage()
  const list = await peerContext.newPage()
  const name = '管理事件 ' + randomUUID()
  let current = name
  let path: string | undefined
  try {
    for (const [client, username] of [[page, 'alice'], [peer, 'bob']] as const) {
      await expect(await client.request.post('/api/auth/login', { headers, data: { username, password: '123456' } })).toBeOK()
    }
    const create = await page.request.post('/api/meetings', { headers, data: { name, creationRequestId: randomUUID() } })
    await expect(create).toBeOK()
    const { meeting, invitation } = await create.json()
    path = '/api/meetings/' + meeting.meetingId
    const join = await peer.request.post('/api/meetings/join', { headers, data: { meetingCode: invitation.meetingCode, displayName: '乙成员' } })
    await expect(join).toBeOK()
    const participant = (await join.json()).currentParticipant.participantId
    const ownerEvents = observe(page), peerEvents = observe(peer), listEvents = observe(list)
    await Promise.all([page.goto('/meetings/' + meeting.meetingId), peer.goto('/meetings/' + meeting.meetingId), list.goto('/')])
    for (const stream of [ownerEvents, peerEvents]) await expect.poll(() => stream.subscriptions.has('/hubs/meeting-chat')).toBe(true)
    await expect.poll(() => listEvents.subscriptions.has('/hubs/mention-notifications')).toBe(true)
    const updated = name + ' 更名'
    await expect(await page.request.put(path + '/information', { headers, data: { name: updated, description: '已确认资料' } })).toBeOK()
    current = updated
    await expect(peer).toHaveTitle(updated + ' - 圆桌会议')
    await expect.poll(() => listEvents.events.some(e => e.type === 'UpdateMeetingInfo' && e.meetingId === meeting.meetingId)).toBe(true)
    await expect(list.getByText(updated, { exact: true }).first()).toBeVisible()
    await expect(await peer.request.put(path + '/participants/me/display-name', { headers, data: { displayName: '乙成员新名' } })).toBeOK()
    await expect(page.getByText('乙成员新名', { exact: true }).first()).toBeVisible()
    for (const mode of ['free', 'directed']) {
      await expect(await page.request.put(path + '/discussion-mode', { headers, data: { mode } })).toBeOK()
      await expect.poll(() => peerEvents.events.some(e => e.type === 'UpdateDiscussionMode' && e.payload?.mode === mode)).toBe(true)
    }
    await expect(await page.request.post(path + '/participants/' + participant + '/remove', { headers, data: { operationId: randomUUID() } })).toBeOK()
    await expect.poll(() => peerEvents.events.some(e => e.type === 'CloseParticipation' && e.payload?.participantId === participant)).toBe(true)
    await expect(await page.request.post(path + '/deletion', { headers, data: { operationId: randomUUID(), confirmationName: current } })).toBeOK()
    path = undefined
    for (const stream of [ownerEvents, listEvents]) {
      await expect.poll(() => [...new Set(stream.events.filter(e => e.type === 'SetMeetingAvailability' && e.meetingId === meeting.meetingId).map(e => e.availability))]).toEqual(['deleting', 'deleted'])
    }
    await expect(page).not.toHaveURL(new RegExp(meeting.meetingId))
    await expect(list.getByText(updated, { exact: true })).toHaveCount(0)
  } finally {
    if (path) await page.request.post(path + '/deletion', { headers, data: { operationId: randomUUID(), confirmationName: current } })
    await peerContext.close()
  }
})
