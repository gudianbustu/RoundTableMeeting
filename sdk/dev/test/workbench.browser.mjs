// 在圆桌源码仓库运行。工作台自身和已安装的 npm 包均不依赖浏览器自动化库。
import test from 'node:test'
import assert from 'node:assert/strict'
import { readFile } from 'node:fs/promises'
import { randomUUID } from 'node:crypto'
import { chromium, expect } from '../../../Client/roundTableMeeting/node_modules/@playwright/test/index.mjs'

test('本地工作台覆盖会话、成员视角、场景调用、操作回放与房间预览', async function workbenchProbe(t) {
  const browser = await chromium.launch()
  t.after(() => browser.close())
  const context = await browser.newContext()
  const origin = 'http://127.0.0.1'
  const token = randomUUID()
  const state = { scene: { id: 'hello', name: '问候', version: '0.1.0' }, running: true,
    site: 'http://127.0.0.1:4200', actors: [], logs: ['场景加载完成'] }
  const errors = []
  const calls = []
  const files = { '/': 'text/html', '/styles.css': 'text/css', '/app.js': 'text/javascript' }
  await context.route('**/*', async route => {
    const req = route.request()
    const { origin: host, pathname: path, searchParams } = new URL(req.url())
    if (host !== origin) {
      errors.push('不应请求外部地址')
      return route.abort()
    }
    if (Object.hasOwn(files, path)) {
      const src = new URL('../workbench' + (path === '/' ? '/index.html' : path), import.meta.url)
      return route.fulfill({ body: await readFile(src), contentType: files[path] + '; charset=utf-8',
        headers: { 'Content-Security-Policy': "default-src 'none'; style-src 'self'; script-src 'self'; connect-src 'self'" } })
    }
    if (path === '/preview') {
      if (req.headers().referer || req.headers()['x-dev-token']) errors.push('预览请求泄露了来源或凭据')
      return route.fulfill({ body: '房间预览', contentType: 'text/html; charset=utf-8' })
    }
    if (req.headers()['x-dev-token'] !== token || req.url().includes(token)) {
      errors.push('工作台令牌未放入专用请求头')
      return route.fulfill({ status: 401 })
    }
    if (path === '/api/state') {
      if (searchParams.has('actor') && searchParams.get('actor') !== 'alice') errors.push('预览身份不正确')
      return route.fulfill({ json: state })
    }
    const { name, arguments: args } = req.postDataJSON()
    calls.push({ name, args })
    switch (name) {
      case 'dev_create_room':
        state.roomId = randomUUID()
        state.sceneGeneration = randomUUID()
        state.scenes = [state.scene, { id: 'away', name: '另一个场景', version: '1.0.0' }]
        state.actors = [{ kind: 'human', name: 'alice', isCreator: true, membershipState: 'joined' }]
        state.roomUrl = '/preview#' + randomUUID()
        break
      case 'dev_add_member':
        state.actors.push({ kind: args.kind, name: args.name, membershipState: 'joined' })
        break
      case 'dev_list_tools':
        return route.fulfill({ json: { result: { tools: [{ name: 'greet', description: '问候当前成员', inputSchema: { type: 'object' } }] } } })
      case 'dev_call':
        return route.fulfill({ json: { result: { message: '你好，' + args.actor } } })
      case 'dev_events':
        return route.fulfill({ json: { result: { actor: args.actor, events: ['<script>alert(1)</script>'] } } })
      case 'dev_replay':
        return route.fulfill({ json: { result: args.steps } })
      case 'dev_reload':
        state.scene.version = '0.2.0'
        break
    }
    return route.fulfill({ json: { result: { roomId: state.roomId } } })
  })
  const page = await context.newPage()
  page.on('pageerror', error => errors.push(error.message))
  await page.goto(origin)
  await expect(page.locator('#notice')).toContainText('dev_open')
  await page.goto(origin + '/?start#token=' + token)
  await expect(page.locator('#room-name')).toBeVisible()
  assert.equal(page.url(), origin + '/')
  await page.reload()
  await page.locator('#room-name').fill('演示房间')
  await page.getByRole('button', { name: '创建房间' }).click()
  await expect(page.locator('#as')).toHaveText('alice')
  await page.locator('#add').click()
  await page.locator('#name').fill('Tom')
  await page.getByRole('button', { name: '加入房间' }).click()
  await expect(page.locator('#as')).toHaveText('Tom')
  await expect(page.locator('#preview')).toBeDisabled()
  await page.locator('#tools').click()
  await expect(page.locator('#description')).toHaveText('问候当前成员')
  await page.locator('#input').fill('[]')
  await page.getByRole('button', { name: '执行调用' }).click()
  await expect(page.locator('#notice')).toContainText('JSON 对象')
  assert.ok(!calls.some(c => c.name === 'dev_call'))
  await page.locator('#input').fill('{"language":"zh"}')
  await page.getByRole('button', { name: '执行调用' }).click()
  await expect(page.locator('#output')).toContainText('你好，Tom')
  const step = { roomId: state.roomId, sceneGeneration: state.sceneGeneration, actor: 'Tom', name: 'greet', input: { language: 'zh' } }
  assert.deepEqual(calls.at(-1), { name: 'dev_call', args: step })
  await page.getByRole('button', { name: '成员事件' }).click()
  await expect(page.locator('#output')).toContainText('<script>alert(1)</script>')
  await expect(page.locator('#output script')).toHaveCount(0)
  await page.getByRole('button', { name: '操作回放' }).click()
  assert.deepEqual(JSON.parse(await page.locator('#steps').inputValue()), [step])
  await page.getByRole('button', { name: '执行回放' }).click()
  await expect(page.locator('#output')).toContainText('greet')
  assert.deepEqual(calls.at(-1), { name: 'dev_replay', args: { steps: [step] } })
  await page.getByRole('button', { name: '操作回放' }).click()
  await page.locator('#steps').fill(JSON.stringify([{ actor: 'Tom', name: 'greet', input: {}, expectRejection: 'not_creator' }]))
  await page.getByRole('button', { name: '执行回放' }).click()
  await expect(page.locator('#output')).toContainText('not_creator')
  assert.deepEqual(calls.at(-1).args.steps, [{ ...step, input: {}, expectRejection: 'not_creator' }])
  await expect(page.locator('#manage')).toBeHidden()
  state.actors[1].membershipState = 'unknown'
  await page.locator('#sync').click()
  await expect(page.locator('#identity')).toContainText('核对成员 ID')
  await expect(page.locator('#tools')).toBeDisabled()
  await expect(page.locator('#rejoin')).toBeHidden()
  state.actors[1].membershipState = 'joined'
  await page.locator('#reload').click()
  await expect(page.locator('#version')).toHaveText('v0.2.0')
  await expect(page.locator('#as')).toHaveText('Tom')
  await page.getByRole('button', { name: '房间快照' }).click()
  await expect(page.locator('#output')).toContainText(state.roomId)
  await page.getByRole('button', { name: '宿主日志' }).click()
  await expect(page.locator('#output')).toContainText('场景加载完成')
  await page.setViewportSize({ width: 360, height: 760 })
  await page.getByRole('button', { name: /alice/ }).click()
  assert.ok(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth))
  const preview = context.waitForEvent('page')
  await page.locator('#preview').click()
  const tab = await preview
  await expect(tab.locator('body')).toContainText('房间预览')
  assert.equal(await tab.evaluate(() => opener === null), true)
  assert.equal(await tab.evaluate(() => sessionStorage.length), 0)
  await tab.close()
  state.roomUrl = 'https://example.org/preview'
  await page.locator('#preview').click()
  await expect(page.locator('#notice')).toContainText('本地测试站点')
  await page.locator('#new-room').click()
  await page.getByRole('button', { name: '创建房间' }).click()
  await expect(page.locator('#actors button')).toHaveCount(1)
  await expect(page.locator('#steps')).toHaveValue('[]')
  assert.deepEqual(errors, [])
})
