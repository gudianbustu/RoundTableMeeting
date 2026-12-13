import { randomUUID } from 'node:crypto'
import { expect, test, type Page } from '@playwright/test'

async function login(page: Page, username: 'alice' | 'bob') {
  await page.goto('/market')
  await expect(page).toHaveURL(/\/login$/)
  await page.getByLabel('用户名', { exact: true }).fill(username)
  await page.getByLabel('密码', { exact: true }).fill('123456')
  await page.getByRole('button', { name: /登\s*录/ }).click()
  await expect(page).toHaveURL(/\/market$/)
  await expect(page.getByRole('heading', { name: '插件市场' })).toBeVisible()
}

test('管理员可刷新市场并预览地址，错误来源不改变已订阅列表', async ({ page }) => {
  await login(page, 'alice')
  await page.reload()
  await expect(page.getByRole('button', { name: '添加 GitHub 源' })).toBeVisible()
  const before = await (await page.request.get('/api/market')).json()
  expect(before.canManage).toBe(true)
  await page.getByRole('tab', { name: /插件源/ }).click()
  if (before.sources.length === 0) await expect(page.getByText('尚未订阅 GitHub 插件源')).toBeVisible()
  await page.getByRole('button', { name: '添加 GitHub 源' }).click()
  await page.getByLabel('公开仓库地址').fill('https://example.invalid/owner/repo')
  const result = page.waitForResponse(response => response.url().endsWith('/api/market/preview'))
  await page.getByRole('button', { name: '预览插件' }).click()
  expect((await result).status()).toBe(400)
  await expect(page.getByRole('dialog').getByRole('alert')).toContainText('GitHub')
  const after = await (await page.request.get('/api/market')).json()
  expect(after.sources).toEqual(before.sources)
})

test('普通用户在窄屏可以浏览插件，页面和接口均禁止管理', async ({ page, baseURL }) => {
  await page.setViewportSize({ width: 360, height: 780 })
  await login(page, 'bob')
  const market = await (await page.request.get('/api/market')).json()
  expect(market.canManage).toBe(false)
  await expect(page.getByRole('button', { name: '添加 GitHub 源' })).toHaveCount(0)
  for (const tab of [/发现/, /已安装/, /插件源/]) {
    await page.getByRole('tab', { name: tab }).click()
    await expect(page.getByRole('tab', { name: tab })).toHaveAttribute('aria-selected', 'true')
    expect(await page.evaluate(() => document.documentElement.scrollWidth <= document.documentElement.clientWidth)).toBe(true)
  }
  await expect(page.getByRole('button', { name: '取消订阅' })).toHaveCount(0)
  const response = await page.request.post('/api/market/preview', {
    headers: { Origin: new URL(baseURL!).origin }, data: { repository: 'https://example.invalid/owner/repo' },
  })
  expect(response.status()).toBe(403)
})

test('访客只访问公开目录，登录后回到社区', async ({ page }) => {
  const marketCalls: string[] = []
  page.on('request', request => {
    if (new URL(request.url()).pathname.startsWith('/api/market')) marketCalls.push(request.url())
  })
  const guest = page.waitForResponse(response => response.url().endsWith('/api/community'))
  await page.goto('/community')
  await expect(page.getByRole('heading', { name: '插件社区' })).toBeVisible()
  const snapshot = await (await guest).json()
  expect(snapshot.signedIn).toBe(false)
  expect(snapshot).not.toHaveProperty('installed')
  expect(snapshot).not.toHaveProperty('sources')
  await expect(page.getByRole('button', { name: '写评价' })).toHaveCount(0)
  await page.getByRole('link', { name: '登录', exact: true }).click()
  await page.getByLabel('用户名', { exact: true }).fill('bob')
  await page.getByLabel('密码', { exact: true }).fill('123456')
  await page.getByRole('button', { name: /登\s*录/ }).click()
  await expect(page).toHaveURL(/\/community$/)
  await expect(page.getByRole('link', { name: '插件市场' })).toBeVisible()
  expect(marketCalls).toEqual([])
  await page.getByRole('link', { name: '插件市场' }).click()
  await page.getByRole('link', { name: '插件社区' }).click()
  await expect(page).toHaveURL(/\/community$/)
})

test('房主从账号菜单进入市场，刷新后可回到原会议', async ({ page, baseURL }) => {
  await login(page, 'alice')
  const scenes = await (await page.request.get('/api/scenes')).json() as { id: string }[]
  test.skip(!scenes.length, '创建测试房间需要宿主载入至少一个场景。')
  const name = '插件市场返回 ' + randomUUID()
  const headers = { Origin: new URL(baseURL!).origin }
  const created = await page.request.post('/api/meetings', {
    headers, data: { creationRequestId: randomUUID(), name, sceneId: scenes.find(scene => scene.id === 'meeting')?.id ?? scenes[0].id },
  })
  await expect(created).toBeOK()
  const { meeting: { meetingId } } = await created.json()
  const path = '/meetings/' + meetingId
  try {
    await page.goto(path)
    await expect(page.getByLabel('切换场景')).toBeVisible()
    const scene = page.getByTitle('当前房间场景')
    await expect(scene).toHaveClass(/is-visible/)
    await page.locator('.account-trigger').click()
    const link = page.getByRole('link', { name: '插件市场' })
    // 展开期间菜单覆盖场景 iframe，等定位动画结束再执行真实鼠标点击。
    await link.evaluate(async anchor => {
      const animations = anchor.closest('.ant-dropdown')?.getAnimations({ subtree: true }) ?? []
      await Promise.allSettled(animations.map(animation => animation.finished))
    })
    await link.click()
    await expect(page).toHaveURL(/\/market$/)
    await page.reload()
    await page.getByRole('link', { name: '返回', exact: true }).click()
    await expect(page).toHaveURL(path)
    await expect(page.getByLabel('切换场景')).toBeVisible()
    await expect(scene).toHaveClass(/is-visible/)
  } finally {
    const cleanup = await page.request.post('/api/meetings/' + meetingId + '/deletion', {
      headers, data: { confirmationName: name, operationId: randomUUID() },
    })
    await expect(cleanup).toBeOK()
  }
})
