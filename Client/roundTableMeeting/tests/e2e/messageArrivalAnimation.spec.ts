import { expect, test, type Page, type WebSocketRoute } from '@playwright/test'

const meetingId = '11111111-1111-1111-1111-111111111111'
const selfId = '22222222-2222-2222-2222-222222222222'
const otherId = '33333333-3333-4333-8333-333333333333'
const meetingName = '消息上屏动效测试会议'

type SubmitBody = { content?: string; clientSubmissionId?: string }

function makeDto(sequence: number, authorId: string, displayName: string, content: string) {
  return {
    messageId: `55555555-5555-4555-8555-${String(sequence).padStart(12, '0')}`,
    meetingId,
    sequence,
    author: { participantId: authorId, displayName, kind: 'human' },
    content,
    mentions: [],
    attachments: [],
    visibility: 'public',
    createdAt: new Date(2026, 0, 1, 9, sequence).toISOString(),
  }
}

/** 搭建带 SignalR WebSocket 推送能力的 Mock 工作区，支持模拟他人实时发消息。 */
async function setupRealtimeMocks(page: Page, initialItems: ReturnType<typeof makeDto>[]) {
  let sequence = initialItems.length + 1
  let activeSocket: WebSocketRoute | undefined

  await page.routeWebSocket(/\/hubs\/meeting-chat/, ws => {
    activeSocket = ws
    ws.onMessage(raw => {
      const text = typeof raw === 'string' ? raw : raw.toString('utf-8')
      for (const frame of text.split('\x1e').filter(Boolean)) {
        const msg = JSON.parse(frame) as { protocol?: string; type?: number; invocationId?: string; target?: string }
        if (msg.protocol === 'json') {
          ws.send('{}\x1e')
        } else if (msg.type === 1 && msg.target === 'SubscribeMeeting' && msg.invocationId) {
          ws.send(JSON.stringify({
            type: 3,
            invocationId: msg.invocationId,
            result: {
              onlineParticipantIds: [selfId, otherId],
              highWatermarkSequence: initialItems.at(-1)?.sequence ?? 0,
              agentActivities: [],
            },
          }) + '\x1e')
        }
      }
    })
  })

  await page.route(/^https?:\/\/[^/]+\/hubs\/meeting-chat\/negotiate/, route => route.fulfill({
    status: 200,
    contentType: 'application/json',
    body: JSON.stringify({
      connectionId: 'mock-conn-1',
      connectionToken: 'mock-token-1',
      negotiateVersion: 1,
      availableTransports: [{ transport: 'WebSockets', transferFormats: ['Text', 'Binary'] }],
    }),
  }))

  await page.route(/^https?:\/\/[^/]+\/api\/auth\/me(?:\?.*)?$/, route => route.fulfill({
    status: 200,
    contentType: 'application/json',
    body: JSON.stringify({ userId: selfId, username: 'alice', nickname: 'alice', isAdmin: false }),
  }))

  await page.route(/^https?:\/\/[^/]+\/api\/system\/capabilities(?:\?.*)?$/, route => route.fulfill({
    status: 200,
    contentType: 'application/json',
    body: JSON.stringify({ maxFileBytes: 26214400 }),
  }))

  await page.route(/^https?:\/\/[^/]+\/api\/meetings(?:\/[^?]*)?(?:\?.*)?$/, async route => {
    const url = new URL(route.request().url())
    const method = route.request().method()
    const path = url.pathname
    const json = (body: unknown, status = 200) => route.fulfill({ status, contentType: 'application/json', body: JSON.stringify(body) })

    if (path === '/api/meetings' && method === 'GET') {
      return json(url.searchParams.get('view') === 'history' ? [] : [
        { meetingId, name: meetingName, myDisplayName: 'alice', isCreator: true },
      ])
    }
    if (path === `/api/meetings/${meetingId}` && method === 'GET') {
      const self = { participantId: selfId, displayName: 'alice', type: 'human', isCurrentUser: true, isCreator: true, membershipState: 'joined' }
      const other = { participantId: otherId, displayName: 'bob', type: 'human', isCurrentUser: false, isCreator: false, membershipState: 'joined' }
      return json({
        meetingId, name: meetingName, description: '验证消息上屏动效与滚动表现',
        currentParticipant: self, membershipState: 'joined', freeDiscussion: false,
        permissions: { canLeave: false, canSend: true, canDelete: false, canInvite: false },
        participants: [self, other],
      })
    }
    if (path === `/api/meetings/${meetingId}/messages` && method === 'GET') {
      return json({
        items: initialItems,
        hasMoreBefore: false,
        hasMoreAfter: false,
        firstSequence: initialItems[0]?.sequence ?? 0,
        lastSequence: initialItems.at(-1)?.sequence ?? 0,
      })
    }
    if (path === `/api/meetings/${meetingId}/messages` && method === 'POST') {
      const body = (route.request().postDataJSON() ?? {}) as SubmitBody
      return json({
        replayed: false,
        message: makeDto(sequence++, selfId, 'alice', body.content ?? ''),
      })
    }
    if (path === `/api/meetings/${meetingId}/attachments` && method === 'GET') {
      return json({ items: [] })
    }
    return json({ status: 404, code: 'not_found', title: 'not_found', detail: 'Mocked endpoint' }, 404)
  })

  return {
    pushFromOther(content: string) {
      if (!activeSocket) throw new Error('WebSocket not connected yet')
      const dto = makeDto(sequence++, otherId, 'bob', content)
      activeSocket.send(JSON.stringify({ type: 1, target: 'meetingEvent', arguments: [{ type: 'AppendPublicMessage', eventId: crypto.randomUUID(), meetingId, visibleSequence: dto.sequence, payload: dto }] }) + '\x1e')
      return dto
    },
  }
}

/** 断言新上屏消息触发了入场动画，并在动画结束后稳定可见。 */
async function expectArrivalAnimation(page: Page, messageText: string) {
  const row = page.locator('.message-item[data-message-id]', { hasText: messageText })
  await expect(row).toBeVisible()
  const animCount = await row.evaluate(el => el.getAnimations({ subtree: true }).length)
  expect(animCount).toBeGreaterThan(0)
  await expect.poll(() => row.evaluate(el => getComputedStyle(el).opacity)).toBe('1')
}

test.describe('消息上屏动效与滚动场景（Mock API）', () => {
  test('未占满屏幕时：消息贴底并由下往上顶入，不触发滚动', async ({ page }) => {
    const pageErrors: Error[] = []
    page.on('pageerror', error => pageErrors.push(error))
    const { pushFromOther } = await setupRealtimeMocks(page, [makeDto(1, otherId, 'bob', '开场短消息')])

    await page.goto(`/meetings/${meetingId}`)
    await expect(page.getByText('开场短消息')).toBeVisible()

    const scroller = page.locator('.message-timeline-scroll')
    expect(await scroller.evaluate(el => el.scrollHeight > el.clientHeight)).toBe(false)

    const firstMsg = page.locator('.message-item[data-message-id]', { hasText: '开场短消息' })
    const scrollerBottom = await scroller.evaluate(el => el.getBoundingClientRect().bottom)
    const firstBoxBefore = await firstMsg.boundingBox()
    expect(firstBoxBefore).not.toBeNull()
    expect(scrollerBottom - (firstBoxBefore!.y + firstBoxBefore!.height)).toBeLessThanOrEqual(40)

    const input = page.locator('.composer-mentions textarea')
    await input.fill('未满屏自己发送的消息')
    await input.press('Enter')

    await expectArrivalAnimation(page, '未满屏自己发送的消息')
    await page.waitForTimeout(260)
    const firstBoxAfterSelf = await firstMsg.boundingBox()
    expect(firstBoxAfterSelf!.y).toBeLessThan(firstBoxBefore!.y)

    pushFromOther('未满屏他人发来的消息')
    await expectArrivalAnimation(page, '未满屏他人发来的消息')
    await page.waitForTimeout(260)
    const firstBoxAfterOther = await firstMsg.boundingBox()
    expect(firstBoxAfterOther!.y).toBeLessThan(firstBoxAfterSelf!.y)

    expect(await scroller.evaluate(el => el.scrollTop)).toBe(0)
    expect(pageErrors).toEqual([])
  })

  test('满屏时：在底部新消息平滑上屏并始终滚动到最底部，上翻历史时保持阅读位置', async ({ page }) => {
    const pageErrors: Error[] = []
    page.on('pageerror', error => pageErrors.push(error))
    const fullItems = Array.from({ length: 30 }, (_, index) =>
      makeDto(index + 1, index % 2 === 0 ? selfId : otherId, index % 2 === 0 ? 'alice' : 'bob', `历史消息 #${index + 1}`)
    )
    const { pushFromOther } = await setupRealtimeMocks(page, fullItems)

    await page.goto(`/meetings/${meetingId}`)
    await expect(page.getByText('历史消息 #30')).toBeVisible()

    const scroller = page.locator('.message-timeline-scroll')
    expect(await scroller.evaluate(el => el.scrollHeight > el.clientHeight)).toBe(true)

    // 1. 满屏底部自己发送消息：平滑上屏且视图跟随到最底部
    const input = page.locator('.composer-mentions textarea')
    await input.fill('满屏自己发送的新消息')
    await input.press('Enter')
    await expectArrivalAnimation(page, '满屏自己发送的新消息')
    await page.waitForTimeout(260)
    await expect.poll(() =>
      scroller.evaluate(el => el.scrollHeight - el.scrollTop - el.clientHeight <= 2)
    ).toBe(true)

    // 2. 满屏底部收到他人消息：平滑上屏并自动跟随到最底部
    pushFromOther('满屏底部收到的他人消息')
    await expectArrivalAnimation(page, '满屏底部收到的他人消息')
    await page.waitForTimeout(260)
    await expect.poll(() =>
      scroller.evaluate(el => el.scrollHeight - el.scrollTop - el.clientHeight <= 2)
    ).toBe(true)

    // 3. 向上翻看历史时收到他人消息：保持原位置，出现「最新消息」按钮
    await scroller.evaluate(el => { el.scrollTop = 120 })
    const jumpButton = page.getByRole('button', { name: /最新消息/ })
    await expect(jumpButton).toBeVisible()

    const scrollTopBefore = await scroller.evaluate(el => el.scrollTop)
    pushFromOther('上翻历史时收到的他人消息')
    await page.waitForTimeout(150)

    const scrollTopAfter = await scroller.evaluate(el => el.scrollTop)
    expect(Math.abs(scrollTopAfter - scrollTopBefore)).toBeLessThanOrEqual(4)
    await expect(jumpButton).toContainText('1')

    await jumpButton.click()
    await expect.poll(() =>
      scroller.evaluate(el => el.scrollHeight - el.scrollTop - el.clientHeight <= 2)
    ).toBe(true)
    expect(pageErrors).toEqual([])
  })
})
