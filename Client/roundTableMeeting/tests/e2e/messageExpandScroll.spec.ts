import { expect, test, type Page } from '@playwright/test'

const meetingId = '11111111-1111-1111-1111-111111111111'
const userId = '22222222-2222-2222-2222-222222222222'
const meetingName = '长消息展开滚动测试会议'

const longMarkdown = Array.from({ length: 64 }, (_, index) =>
  `第 ${index + 1} 段：这是用于验证长消息展开全部时不会把滚动条强行拉到底部的测试内容。`
).join('\n\n')

type SubmitBody = { content?: string; clientSubmissionId?: string }

/** 用固定会议数据替换后端，避免依赖真实服务状态。 */
async function setupWorkspaceMocks(page: Page) {
  let sequence = 1

  await page.route(/^https?:\/\/[^/]+\/hubs\//, route => route.abort())

  await page.route(/^https?:\/\/[^/]+\/api\/auth\/me(?:\?.*)?$/, route => route.fulfill({
    status: 200,
    contentType: 'application/json',
    body: JSON.stringify({ userId, username: 'alice', nickname: 'alice', isAdmin: false }),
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
      const participant = { participantId: userId, displayName: 'alice', type: 'human', isCurrentUser: true, isCreator: true, membershipState: 'joined' }
      return json({
        meetingId, name: meetingName, description: '验证点击展开全部后视图保持原位置',
        currentParticipant: participant, membershipState: 'joined', freeDiscussion: false,
        permissions: { canLeave: false, canSend: true, canDelete: false, canInvite: false },
        participants: [participant],
      })
    }
    if (path === `/api/meetings/${meetingId}/messages` && method === 'GET') {
      return json({ items: [], hasMoreBefore: false, hasMoreAfter: false, firstSequence: 0, lastSequence: 0 })
    }
    if (path === `/api/meetings/${meetingId}/messages` && method === 'POST') {
      const body = (route.request().postDataJSON() ?? {}) as SubmitBody
      return json({
        replayed: false,
        message: {
          messageId: `55555555-5555-4555-8555-${String(sequence).padStart(12, '0')}`,
          meetingId, sequence: sequence++,
          author: { participantId: userId, displayName: 'alice', kind: 'human' },
          content: body.content ?? '', mentions: [], attachments: [], visibility: 'public',
          createdAt: new Date().toISOString(),
        },
      })
    }
    if (path === `/api/meetings/${meetingId}/attachments` && method === 'GET') {
      return json({ items: [] })
    }
    return json({ status: 404, code: 'not_found', title: 'not_found', detail: 'Mocked endpoint' }, 404)
  })
}

test.describe('长消息展开全部保持阅读位置（Mock API）', () => {
  test('在底部点击展开全部后不跳到底部', async ({ page }) => {
    const pageErrors: Error[] = []
    page.on('pageerror', error => pageErrors.push(error))
    await setupWorkspaceMocks(page)

    await page.goto(`/meetings/${meetingId}`)
    const input = page.locator('.composer-mentions textarea')
    await expect(input).toBeVisible()

    await input.fill('第一条前置短消息。')
    await input.press('Enter')
    await input.fill(longMarkdown)
    await input.press('Enter')

    const expandButton = page.getByRole('button', { name: '展开全部' })
    await expect(expandButton).toBeVisible()
    // 等待新消息上屏动画结束后再记录初始滚动高度
    await page.waitForTimeout(300)

    const scroller = page.locator('.message-timeline-scroll')
    const before = await scroller.evaluate(el => ({
      scrollTop: el.scrollTop,
      scrollHeight: el.scrollHeight,
      clientHeight: el.clientHeight,
    }))

    await expandButton.click()
    const collapseButton = page.getByRole('button', { name: '收起' })
    await expect(collapseButton).toBeVisible()

    // 等待 ResizeObserver 完成布局同步
    await page.waitForTimeout(150)

    const after = await scroller.evaluate(el => ({
      scrollTop: el.scrollTop,
      scrollHeight: el.scrollHeight,
      clientHeight: el.clientHeight,
      rectBottom: el.getBoundingClientRect().bottom,
    }))

    expect(after.scrollHeight).toBeGreaterThan(before.scrollHeight + 400)
    expect(Math.abs(after.scrollTop - before.scrollTop)).toBeLessThanOrEqual(4)
    expect(after.scrollTop + after.clientHeight).toBeLessThan(after.scrollHeight - 100)

    // 粘性吸底：即使消息向下展开很长，「收起」仍停留在消息视口底部（与输入框交界处）
    const collapseBox = await collapseButton.boundingBox()
    expect(collapseBox).not.toBeNull()
    expect(collapseBox!.y + collapseBox!.height).toBeLessThanOrEqual(after.rectBottom)
    expect(collapseBox!.y + collapseBox!.height).toBeGreaterThanOrEqual(after.rectBottom - 40)
    expect(pageErrors).toEqual([])
  })
})
