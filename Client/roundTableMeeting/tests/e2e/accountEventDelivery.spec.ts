import { randomUUID } from 'node:crypto'
import { expect, test, type Page, type WebSocketRoute } from '@playwright/test'

function trackPage(page: Page) {
  const notices: { eventId: string; type: string; messageId: string; isReplay: boolean }[] = []
  const ids = new Set<string>()
  let ready = 0
  let browser: WebSocketRoute | undefined
  let server: WebSocketRoute | undefined
  let allowRegistration: Promise<void> = Promise.resolve()
  let resume = () => {}
  const installed = page.routeWebSocket(/\/hubs\/mention-notifications(?:\?|$)/, route => {
    browser = route
    const peer = route.connectToServer()
    server = peer
    let registration: string | undefined
    route.onMessage(async raw => {
      for (const record of raw.toString().split('\x1e').filter(Boolean)) {
        const frame = JSON.parse(record)
        if (frame.target === 'SubscribeAccount') {
          ids.add(frame.arguments[0]); registration = frame.invocationId
          await allowRegistration
        }
      }
      peer.send(raw)
    })
    peer.onMessage(raw => {
      for (const record of raw.toString().split('\x1e').filter(Boolean)) {
        const frame = JSON.parse(record)
        if (registration && frame.type === 3 && frame.invocationId === registration && !frame.error) ready++
        if (frame.target === 'accountEvent') notices.push(frame.arguments[0])
      }
      route.send(raw)
    })
  })
  return { installed, ids, notices, ready: () => ready, resume: () => resume(), async disconnect() {
    allowRegistration = new Promise(resolve => { resume = resolve })
    await Promise.all([browser!.close({ code: 4001, reason: 'test reconnect' }), server!.close()])
  } }
}

test('同一账号各标签页独立提醒，前台和掉线期间的首收静默', async ({ browser, page: owner, baseURL }) => {
  const account = await browser.newContext({ baseURL })
  const otherDevice = await browser.newContext({ baseURL })
  const name = '账号提醒 ' + randomUUID()
  let path: string | undefined
  const origin = new URL(baseURL!).origin
  const headers = { Origin: origin }
  try {
    for (const context of [account, otherDevice]) {
      await context.addInitScript(() => {
        const state = { focused: false, notices: 0 }
        Object.assign(window, { notificationTest: state })
        Object.defineProperty(document, 'hasFocus', { value: () => state.focused })
        Object.defineProperty(document, 'visibilityState', { get: () => state.focused ? 'visible' : 'hidden' })
        Object.defineProperty(window, 'Notification', { value: class {
          static permission = 'granted'
          constructor() { state.notices++ }
          close() {}
        } })
      })
      await expect(await context.request.post('/api/auth/login', { headers, data: { username: 'bob', password: '123456' } })).toBeOK()
    }
    await expect(await owner.request.post('/api/auth/login', { headers, data: { username: 'alice', password: '123456' } })).toBeOK()
    const creation = await owner.request.post('/api/meetings', { headers, data: { name, creationRequestId: randomUUID() } })
    const created = await creation.json()
    path = '/api/meetings/' + created.meeting.meetingId
    const joined = await account.request.post('/api/meetings/join', { headers, data: { meetingCode: created.invitation.meetingCode, displayName: '提醒乙' } })
    await expect(joined).toBeOK()
    const memberId = (await joined.json()).currentParticipant.participantId
    const pages = [await account.newPage(), await account.newPage(), await otherDevice.newPage()]
    const streams = pages.map(trackPage)
    await Promise.all(streams.map(s => s.installed))
    await Promise.all(pages.map(p => p.goto('/')))
    await expect.poll(() => streams.map(s => s.ready())).toEqual([1, 1, 1])
    expect(new Set(streams.flatMap(s => [...s.ids])).size).toBe(3)
    async function mention() {
      const posted = await owner.request.post(path + '/messages', { headers, data: { clientSubmissionId: randomUUID(), visibility: 'public',
        content: '@提醒乙 ' + randomUUID(), mentionCandidates: [{ participantId: memberId, startOffset: 0, length: 4 }] } })
      await expect(posted).toBeOK()
      return (await posted.json()).message.messageId
    }
    const counts = () => Promise.all(pages.map(p => p.evaluate(() =>
      (window as unknown as { notificationTest: { notices: number } }).notificationTest.notices)))
    const first = await mention()
    await expect.poll(counts).toEqual([1, 1, 1])
    const received = streams.map(s => s.notices.find(e => e.messageId === first && e.type === 'ShowHumanMention'))
    expect(new Set(received.map(e => e!.eventId)).size).toBe(1)
    await pages[0].evaluate(() => { (window as unknown as { notificationTest: { focused: boolean } }).notificationTest.focused = true })
    await streams[1].disconnect()
    const missed = await mention()
    await expect.poll(counts).toEqual([1, 1, 2])
    streams[1].resume()
    await expect.poll(() => streams[1].notices.some(e => e.messageId === missed && e.type === 'ShowHumanMention' && e.isReplay)).toBe(true)
    await mention()
    await expect.poll(counts).toEqual([1, 2, 3])
    expect(streams[1].ids.size).toBe(1)
  } finally {
    await account.close(); await otherDevice.close()
    if (path) await owner.request.post(path + '/deletion', { headers, data: { confirmationName: name, operationId: randomUUID() } })
  }
})
