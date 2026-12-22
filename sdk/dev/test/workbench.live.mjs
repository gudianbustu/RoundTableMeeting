// 先生成 sdk/dev 的 assets 和 dist，再从仓库根目录运行 node --test sdk/dev/test/workbench.live.mjs。
import test from 'node:test'
import assert from 'node:assert/strict'
import { mkdtemp, readFile, rm, writeFile } from 'node:fs/promises'
import { tmpdir } from 'node:os'
import { join } from 'node:path'
import { chromium, expect } from '../../../Client/roundTableMeeting/node_modules/@playwright/test/index.mjs'
import { addRejection, rejectionSteps } from './lifecycle.mjs'
import { DevSession } from '../dist/session.js'

test('真实工作台创建房间，预览不同用户，模拟 Agent，跨重载保留房间及身份', async function workbenchLiveProbe(t) {
  const root = await mkdtemp(join(tmpdir(), 'roundtable-workbench-'))
  const session = new DevSession(root)
  t.after(async () => {
    await session.close()
    await rm(root, { recursive: true, force: true })
  })
  const project = 'hello'
  await session.execute('dev_create', { project, id: 'hello', name: '调试问候' })
  addRejection(root, project)
  await session.execute('dev_create', { project: 'other', id: 'away', name: '切场测试' })
  const { publicChat } = await session.execute('dev_get_example', {})
  await writeFile(join(root, 'other', publicChat.path), publicChat.source)
  const { workbenchUrl, site } = await session.execute('dev_start', { project, additionalProjects: ['other'] })
  const browser = await chromium.launch()
  t.after(() => browser.close())
  const context = await browser.newContext()
  // 同一 IP 上不同端口的服务共享 Cookie，测试预览不得覆盖常规站点的登录。
  const sentinel = { name: 'RoundTableMeeting.Auth', value: 'unrelated-site', url: site + '/', httpOnly: true }
  await context.addCookies([sentinel])
  const page = await context.newPage()
  const errors = []
  page.on('pageerror', e => errors.push(e.name))
  const button = name => page.getByRole('button', { name, exact: true })
  const output = page.locator('#output')
  await page.goto(workbenchUrl)
  await expect(page.locator('#status')).toHaveText('本地运行中')
  assert.equal(new URL(page.url()).hash, '')
  await page.reload()
  await page.locator('#room-name').fill('独立宿主联调')
  await button('创建房间').click()
  await expect(page.locator('#as')).toHaveText('alice')
  const roomId = await page.locator('#room-id').textContent()

  const greet = async name => {
    await page.locator('#action').fill('greet')
    await button('执行调用').click()
    await expect(output).toContainText('你好，' + name)
  }
  let devCookieName
  const preview = async name => {
    const pending = context.waitForEvent('page')
    await button('预览房间').click()
    const tab = await pending
    await tab.waitForURL(url => url.origin === site && url.pathname === '/meetings/' + roomId)
    await expect(tab.frameLocator('iframe.scene-frame').locator('html')).toHaveAttribute('data-scene-state', 'mounted')
    await expect(tab.frameLocator('iframe.scene-frame').getByRole('heading')).toContainText('你好，' + name)
    assert.equal(await tab.evaluate(() => opener === null), true)
    assert.equal(await tab.evaluate(() => sessionStorage.getItem('roundtable.dev.token')), null)
    const cookies = await context.cookies(site)
    assert.ok(cookies.some(c => c.name === sentinel.name && c.value === sentinel.value))
    const auth = cookies.find(c => c.name.startsWith('RoundTableMeeting.Dev.'))
    assert.ok(auth?.httpOnly)
    devCookieName ??= auth.name
    assert.equal(auth.name, devCookieName)
    await tab.close()
  }
  const add = async (name, kind) => {
    await page.locator('#add').click()
    await page.locator('#kind').selectOption(kind)
    await page.locator('#name').fill(name)
    await button('加入房间').click()
    await expect(page.locator('#as')).toHaveText(name)
  }

  await greet('Alice')
  await preview('Alice')
  await add('Taylor', 'agent')
  await button('查看可用工具').click()
  await expect(output).toContainText('greet')
  await greet('Taylor')
  await button('成员事件').click()
  await expect(output).toContainText('events')
  await button('操作回放').click()
  assert.deepEqual(JSON.parse(await page.locator('#steps').inputValue()).map(step => step.actor), ['alice', 'Taylor'])
  await button('执行回放').click()
  await expect(output).toContainText('你好，Taylor')
  await button('房间快照').click()
  await expect(output).toContainText(roomId)
  await button('宿主日志').click()
  await expect(output).toContainText('hello')
  await add('Bob', 'human')

  for (const name of ['Bob', 'Taylor']) {
    await page.getByRole('button', { name: new RegExp(name) }).click()
    await button('本人离会').click()
    await expect(button('重新加入')).toBeVisible()
    await expect(button('执行调用')).toBeDisabled()
    await expect(button('预览房间')).toBeDisabled()
    await button('重新加入').click()
    await expect(button('本人离会')).toBeVisible()
    await button('操作回放').click()
    await page.locator('#steps').fill(JSON.stringify(rejectionSteps(name)))
    await button('执行回放').click()
    await expect(output).toContainText('not_creator')
    await expect(output).toContainText('你好，' + name)
    await expect(output).not.toContainText('private-fixture')
    await page.getByRole('button', { name: /alice/ }).click()
    await expect(button('本人离会')).toBeHidden()
    await page.locator('#target').selectOption(name)
    await button('移出成员').click()
    const entry = page.getByRole('button', { name: new RegExp(name) })
    await expect(entry).toContainText('已离会')
    await entry.click()
    await button('重新加入').click()
    await greet(name)
  }
  await page.getByRole('button', { name: /alice/ }).click()
  const first = await session.execute('dev_snapshot', {})
  for (const id of ['away', 'hello']) {
    await page.locator('#next-scene').selectOption(id)
    await button('切换场景').click()
    await expect(page.locator('#scene-id')).toHaveText(id)
    await expect(page.locator('#room-id')).toHaveText(roomId)
    await greet('Alice')
    if (id === 'away') {
      const pending = context.waitForEvent('page')
      await button('预览房间').click()
      const tab = await pending
      const frame = tab.frameLocator('iframe.scene-frame')
      await expect(frame.locator('html')).toHaveAttribute('data-scene-state', 'mounted')
      await frame.getByRole('textbox', { name: '公屏消息' }).fill('网页公屏测试')
      await frame.getByRole('button', { name: '发送' }).click()
      await expect(frame.getByRole('list')).toContainText('网页公屏测试')
      const chat = (actor, name, input = {}) => session.execute('dev_call', { actor, name, input })
      const id = name => first.actors.find(a => a.actor === name).participantId
      const seen = (page, value) => page.items.some(row => row.content === value)
      await chat('Bob', 'chat_send', {
        submissionId: crypto.randomUUID(), recipient: id('Taylor'), content: '网页定向样本',
      })
      await chat('Taylor', 'chat_send_private_message', {
        clientSubmissionId: crypto.randomUUID(), recipientParticipantId: id('alice'), content: '脚本定向样本',
      })
      const history = await chat('Taylor', 'chat_history')
      assert.ok(seen(history, '网页公屏测试'))
      assert.ok(seen(history, '网页定向样本') && seen(history, '脚本定向样本'))
      const privatePage = actor => chat(actor, 'chat_historyPage', { peer: id('Taylor') })
      const owner = await privatePage('alice')
      const other = await privatePage('Bob')
      assert.ok(seen(owner, '脚本定向样本') && !seen(owner, '网页定向样本'))
      assert.ok(seen(other, '网页定向样本') && !seen(other, '脚本定向样本'))
      await session.execute('dev_call', { actor:'Taylor', name:'chat_send_public_message',
        input:{clientSubmissionId:crypto.randomUUID(),content:'脚本公屏测试'} })
      await expect(frame.getByRole('list')).toContainText('脚本公屏测试')
      await expect(frame.getByRole('list')).not.toContainText('定向样本')
      for (const actor of ['alice', 'Bob']) {
        const messages = await chat(actor, 'chat_historyPage')
        assert.ok(seen(messages, '脚本公屏测试'))
        assert.ok(messages.items.every(row => row.visibility === 'public' && !row.content.includes('定向样本')))
      }
      await tab.close()
    }
  }
  const current = await session.execute('dev_snapshot', {})
  assert.notEqual(first.sceneGeneration, current.sceneGeneration)
  await button('操作回放').click()
  await button('恢复本页记录').click()
  await button('执行回放').click()
  await expect(page.locator('#notice')).toContainText('第 1 步')
  await page.getByRole('button', { name: /Bob/ }).click()

  const manifest = join(root, project, 'extension.json')
  const scene = JSON.parse(await readFile(manifest, 'utf8'))
  const version = scene.version.split('.').map(Number)
  version[2]++
  scene.version = version.join('.')
  await writeFile(manifest, JSON.stringify(scene, null, 2).replaceAll('\n', '\r\n') + '\r\n')
  const reloaded = page.waitForResponse(r => r.url().endsWith('/api/tool') && r.request().postDataJSON().name === 'dev_reload')
  await button('重新加载插件').click()
  assert.equal((await reloaded).status(), 200)
  await expect(page.locator('#version')).toHaveText('v' + scene.version)
  await expect(page.locator('#room-id')).toHaveText(roomId)
  await expect(page.locator('#as')).toHaveText('Bob')
  await greet('Bob')
  await preview('Bob')
  await page.getByRole('button', { name: /Taylor/ }).click()
  await greet('Taylor')
  await page.setViewportSize({ width: 360, height: 760 })
  assert.ok(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth))
  assert.deepEqual(errors, [])
})

test('真实 iframe 分辨加载、入口和挂载失败，定向事件和两个回环站点的身份隔离', async t => {
  const root = await mkdtemp(join(tmpdir(), 'roundtable-preview-'))
  const browser = await chromium.launch()
  const sessions = [new DevSession(root), new DevSession(root)]
  t.after(async () => {
    await browser.close()
    await Promise.all(sessions.map(session => session.close()))
    await rm(root, { recursive: true, force: true })
  })
  const fixtures = {
    loading: 'throw Error("private-fixture"); export function mount() {}',
    entry: 'export const mount = JSON.parse("false")',
    mounting: 'export async function mount(root) { root.textContent = "已显示"; await Promise.resolve(); throw Error("private-fixture") }',
  }
  for (const [project, source] of Object.entries(fixtures)) {
    await sessions[0].execute('dev_create', { project, id: project, name: project })
    await writeFile(join(root, project, 'client/index.js'), source)
  }
  const prepare = async (session, project, additionalProjects, actor, phase) => {
    const { site } = await session.execute('dev_start', { project, additionalProjects })
    const room = await session.execute('dev_create_room', { name: project })
    if (actor !== 'alice') await session.execute('dev_add_member', { kind: 'human', name: actor })
    const context = await browser.newContext()
    const page = await context.newPage()
    const check = async phase => {
      const { roomUrl } = await session.execute('dev_open', { actor })
      await page.goto(roomUrl)
      await page.waitForURL(url => url.origin === site && url.pathname === '/meetings/' + room.roomId)
      const frame = page.frameLocator('iframe.scene-frame')
      await expect(frame.locator('html')).toHaveAttribute('data-scene-state', 'failed')
      await expect(frame.locator('html')).toHaveAttribute('data-scene-phase', phase)
      await expect(frame.getByRole('alert')).toContainText('场景加载失败')
      await expect(frame.locator('body')).not.toContainText('private-fixture')
    }
    await check(phase)
    const cookie = (await context.cookies(site)).find(c => c.name.startsWith('RoundTableMeeting.Dev.'))
    assert.ok(cookie)
    return { cookie, site, check, room }
  }
  const a = await prepare(sessions[0], 'loading', ['entry'], 'alice', 'import')
  const b = await prepare(sessions[1], 'mounting', [], 'bob', 'mount')
  await sessions[0].execute('dev_switch_scene', { actor: 'alice', roomId: a.room.roomId,
    sceneGeneration: a.room.sceneGeneration, sceneId: 'entry' })
  await a.check('entry')
  // Exercise real targeted delivery without putting the recipient's message into the shared snapshot.
  const session = sessions[0]
  const target = await session.execute('dev_add_member', { kind: 'agent', name: '目标' })
  await session.execute('dev_add_member', { kind: 'agent', name: '旁观' })
  const events = actor => session.execute('dev_events', { actor })
  await session.execute('dev_call', { actor: 'alice', name: 'chat_send',
    input: { submissionId: crypto.randomUUID(), recipient: target.participantId, content: '定向测试' } })
  await expect.poll(async () => (await events('目标')).events.length).toBe(1)
  const [delivery] = (await events('目标')).events
  assert.ok(delivery.eventId)
  await assert.rejects(session.execute('dev_replay', { steps: [
    { actor: '目标', name: 'acknowledge_event', input: { eventId: delivery.eventId }, expectRejection: 'not_creator' },
  ] }), /第 1 步.*不支持.*未执行/)
  assert.equal((await events('目标')).events[0].eventId, delivery.eventId)
  assert.deepEqual((await events('旁观')).events, [])
  const history = actor => session.execute('dev_call', { actor, name: 'chat_history', input: {} })
  assert.ok((await history('目标')).items.some(row => row.content === '定向测试'))
  assert.ok(!(await history('旁观')).items.some(row => row.content === '定向测试'))
  assert.doesNotMatch(JSON.stringify(await session.execute('dev_snapshot', {})), /定向测试/)
  await session.execute('dev_call', { actor: '目标', name: 'acknowledge_event', input: { eventId: delivery.eventId } })
  assert.deepEqual((await events('目标')).events, [])
  assert.notEqual(a.cookie.name, b.cookie.name)
  for (const [local, other] of [[a,b],[b,a]]) {
    const status = async (name, value) => {
      const response = await fetch(local.site + '/api/auth/me', {
        headers: { Origin: local.site, Cookie: name + '=' + value }, redirect: 'error',
      })
      await response.body?.cancel()
      return response.status
    }
    assert.equal(await status(local.cookie.name, local.cookie.value), 200)
    assert.equal(await status(other.cookie.name, other.cookie.value), 401)
    assert.equal(await status(local.cookie.name, other.cookie.value), 401)
  }
})
