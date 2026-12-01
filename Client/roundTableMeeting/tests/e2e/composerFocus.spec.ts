import { expect, test, type Page } from '@playwright/test'

const meetingId = '11111111-1111-1111-1111-111111111111'
const userId = '22222222-2222-2222-2222-222222222222'
const meetingName = '发送焦点测试会议'

type SubmitBody = { content?: string; clientSubmissionId?: string }

/** 用固定会议数据替换后端，避免依赖播种账号与真实消息推送。 */
async function setupWorkspaceMocks(page: Page) {
  const posted: SubmitBody[] = []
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
        meetingId, name: meetingName, description: '验证发送后输入框保持聚焦',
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
      posted.push(body)
      // 留出可观察的 sending 阶段，覆盖按钮点击导致的失焦
      await new Promise(resolve => setTimeout(resolve, 150))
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

  return { posted }
}

test.describe('消息发送后保持输入焦点（Mock API）', () => {
  test('回车与点击发送后输入框保持聚焦并清空', async ({ page }) => {
    const pageErrors: Error[] = []
    page.on('pageerror', error => pageErrors.push(error))
    const { posted } = await setupWorkspaceMocks(page)

    await page.goto(`/meetings/${meetingId}`)
    const input = page.locator('.composer-mentions textarea')
    await expect(input).toBeVisible()

    await input.fill('第一条消息')
    await input.press('Enter')
    await expect(page.getByRole('log', { name: '会议消息' }).getByText('第一条消息')).toBeVisible()
    await expect(input).toBeFocused()
    await expect(input).toBeEmpty()

    await input.fill('第二条消息')
    await page.getByRole('button', { name: '发送', exact: true }).click()
    await expect(page.getByRole('log', { name: '会议消息' }).getByText('第二条消息')).toBeVisible()
    await expect(input).toBeFocused()
    await expect(input).toBeEmpty()

    expect(posted.map(item => item.content)).toEqual(['第一条消息', '第二条消息'])
    expect(pageErrors).toEqual([])
  })
})
