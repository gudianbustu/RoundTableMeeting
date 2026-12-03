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
    const message = '实时投递 ' + randomUUID()
    await alice.locator('.composer-mentions textarea').fill(message)
    await alice.getByRole('button', { name: '发送', exact: true }).click()
    await expect(log.getByText(message, { exact: true })).toBeVisible()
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
