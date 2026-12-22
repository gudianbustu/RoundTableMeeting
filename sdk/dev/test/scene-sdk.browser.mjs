// 在圆桌源码仓库运行：node --test test/scene-sdk.browser.mjs（已纳入 npm run test:browser）
// 用真实浏览器核对 SDK 文档在沙箱 iframe 中的挂载标记、失败清理、pagehide 的 sceneDisposed 与失效、公屏示例。
// 宿主用拦截的回环或 https origin：沙箱页面源不透明，是否为安全上下文随宿主，SDK 的 crypto.randomUUID 依赖它。
import test from 'node:test'
import assert from 'node:assert/strict'
import { join, resolve } from 'node:path'
import { pathToFileURL } from 'node:url'
import { chromium, expect } from '../../../Client/roundTableMeeting/node_modules/@playwright/test/index.mjs'
import { sceneExample } from '../dist/guide.js'

const repo = resolve(import.meta.dirname, '../../..')
const { createSceneDocument } = await import(pathToFileURL(join(repo, 'Client/roundtable-scene-sdk/index.js')).href)
const secureOrigin = 'https://scene.test'
const sceneContext = { meetingId: 'room', participantId: 'me', members: [] }
const appearance = { palette: 'test', mode: 'light', colors: {} }
const secret = 'SECRET-TOKEN-7f3a'
const guardOff = { kind: 'roomSwitchGuard', enabled: false }
const disposedSignal = { kind: 'sceneDisposed' }
const kinds = items => items.map(item => item.kind)

// 宿主页只负责创建沙箱 iframe、交付模块和端口，并按 bindSceneBridge 的形状应答请求。
const hostHtml = `<!doctype html><meta charset="utf-8"><body><script>
window.received = []
window.chat = { store: new Map(), sequence: 0, sends: [], failNext: false, failReadCount: 0, delayNext: 0, failReadAfterNext: 0 }
window.answer = function (data) {
  if (data.kind === 'activities') return { value: [] }
  if (data.kind === 'action' && data.name === 'chat_historyPage') {
    const all = [...window.chat.store.values()].sort((a, b) => a.sequence - b.sequence)
    const input = data.input || {}
    const limit = input.limit ?? 100
    if (input.after || input.before) {
      const anchor = all.find(row => row.id === (input.after || input.before))
      if (!anchor) return { error: 'Error: 当前会话没有此分页游标。' }
      const scoped = input.after ? all.filter(row => row.sequence > anchor.sequence) : all.filter(row => row.sequence < anchor.sequence)
      const items = input.after ? scoped.slice(0, limit) : scoped.slice(-limit)
      return { value: { items, hasMore: scoped.length > limit } }
    }
    return { value: { items: all.slice(-limit), hasMore: all.length > limit } }
  }
  if (data.kind === 'action' && data.name === 'chat_send') {
    const input = data.input
    window.chat.sends.push(input)
    if (window.chat.failNext) { window.chat.failNext = false; return { error: 'Error: 场景请求失败 (503)' } }
    const prior = [...window.chat.store.values()].find(row => row.submissionId === input.submissionId)
    if (prior) return prior.content === input.content ? { value: prior } : { error: 'Error: 该标识已用于其他正文。' }
    const message = { id: 'm' + ++window.chat.sequence, sequence: window.chat.sequence, visibility: 'public', recipient: null, content: input.content,
      authorKind: 'human', authorDisplayName: '我', authorParticipantId: 'me', replyToMessageId: null, originalTextAttachmentId: null,
      createdAt: '', mentions: [], responses: [], attachments: [], submissionId: input.submissionId }
    window.chat.store.set(message.id, message)
    return { value: message }
  }
  return { error: 'Error: 未知的场景操作。' }
}
window.openScene = function ({ doc, module, context, appearance }) {
  const frame = document.createElement('iframe')
  frame.setAttribute('sandbox', 'allow-scripts allow-downloads')
  frame.srcdoc = doc
  frame.onload = () => {
    const channel = new MessageChannel()
    window.port = channel.port1
    channel.port1.onmessage = ({ data }) => {
      window.received.push(data)
      if (typeof data.id !== 'string') return
      const reply = window.answer(data)
      const send = () => channel.port1.postMessage({ id: data.id, ...reply })
      if (window.chat.delayNext && data.name === 'chat_send') { const wait = window.chat.delayNext; window.chat.delayNext = 0; setTimeout(send, wait) }
      else if (window.chat.failReadAfterNext && data.name === 'chat_historyPage') { const wait = window.chat.failReadAfterNext; window.chat.failReadAfterNext = 0; setTimeout(() => channel.port1.postMessage({ id: data.id, error: 'Error: 场景请求失败 (503)' }), wait) }
      else if (window.chat.failReadCount > 0 && data.name === 'chat_historyPage') { window.chat.failReadCount--; channel.port1.postMessage({ id: data.id, error: 'Error: 场景请求失败 (503)' }) }
      else send()
    }
    frame.contentWindow.postMessage({ module, context, state: 'connected', appearance }, '*', [channel.port2])
  }
  document.body.append(frame)
}
window.seed = function (content, extra) {
  const message = { id: 'm' + ++window.chat.sequence, sequence: window.chat.sequence, visibility: 'public', recipient: null, content,
    authorKind: 'agent', authorDisplayName: '小智', authorParticipantId: 'p1', replyToMessageId: null, originalTextAttachmentId: null,
    createdAt: '', mentions: [], responses: [], attachments: [], ...extra }
  window.chat.store.set(message.id, message)
  return message
}
// 与宿主一致：事件只带 id 和 content，经端口推送给页面；重复事件不应重复渲染。
window.notify = function (message) {
  for (let i = 0; i < 2; i++) window.port.postMessage({ kind: 'sceneEvent', event: { id: 'e' + message.id + i, name: 'message.appended', payload: { id: message.id, content: message.content } } })
}
</script></body>`

async function open(browser, module, origin = secureOrigin) {
  const browserContext = await browser.newContext()
  await browserContext.route('**/*', route => new URL(route.request().url()).origin === origin
    ? route.fulfill({ contentType: 'text/html; charset=utf-8', body: hostHtml }) : route.abort())
  const page = await browserContext.newPage()
  const errors = []
  page.on('pageerror', error => errors.push(error.message))
  await page.goto(origin + '/')
  await page.evaluate(args => window.openScene(args), { doc: createSceneDocument(), module, context: sceneContext, appearance })
  const frame = page.frames().find(item => item !== page.mainFrame())
  const html = frame.locator('html')
  return {
    page, frame, html, errors,
    settle: async expected => {
      await expect(html).toHaveAttribute('data-scene-state', expected, { timeout: 5000 })
      await page.waitForTimeout(50)
    },
    messages: () => page.evaluate(() => window.received),
    actions: () => page.evaluate(() => window.received.filter(item => item.kind === 'action').map(item => [item.name, item.input])),
    close: () => browserContext.close(),
  }
}

// 失败的收尾顺序固定：sceneFailed、（尚未可见时）sceneVisible、禁用切房守卫；sceneVisible 每页最多一次。
function assertFailure(received, phase) {
  assert.ok(!received.some(item => item.kind === 'sceneMounted'), '失败时不得报告挂载成功')
  assert.deepEqual(received.filter(item => item.kind === 'sceneFailed'), [{ kind: 'sceneFailed', phase }])
  assert.equal(received.filter(item => item.kind === 'sceneVisible').length, 1, 'sceneVisible 只发一次')
  assert.deepEqual(received.at(-1), guardOff)
  assert.ok(received.every(item => ['sceneVisible', 'sceneFailed', 'roomSwitchGuard'].includes(item.kind)), '失败路径不产生其他消息')
  assert.equal(received.filter(item => item.kind === 'roomSwitchGuard' && item.enabled === false).length, 1)
}

test('挂载成功只在 mount 完成后报告，sceneVisible 仍按首屏约定先发出，pagehide 在关闭端口前发送一次 sceneDisposed 并调用一次卸载函数', async t => {
  const browser = await chromium.launch()
  t.after(() => browser.close())
  const scene = await open(browser, `export function mount(root, client) {
    window.__cleaned = 0
    const heading = document.createElement('h1')
    heading.textContent = '场景已就绪'
    root.replaceChildren(heading)
    return () => { window.__cleaned++; root.replaceChildren() }
  }`)
  await scene.settle('mounted')
  assert.equal(await scene.html.getAttribute('data-scene-phase'), null)
  assert.deepEqual(kinds(await scene.messages()), ['sceneVisible', 'sceneMounted'])
  await expect(scene.frame.locator('main h1')).toHaveText('场景已就绪')
  await scene.frame.evaluate(() => dispatchEvent(new Event('pagehide')))
  await expect(scene.frame.locator('main')).toBeEmpty()
  assert.equal(await scene.frame.evaluate(() => window.__cleaned), 1)
  assert.deepEqual((await scene.messages()).slice(2), [disposedSignal, guardOff], '卸载信号在守卫禁用和关端口之前')
  // 健康页只发一次：再次 pagehide 不重复任何终态，清理也不重复。
  await scene.frame.evaluate(() => dispatchEvent(new Event('pagehide')))
  await scene.page.waitForTimeout(50)
  assert.equal((await scene.messages()).length, 4)
  assert.equal(await scene.frame.evaluate(() => window.__cleaned), 1)
  assert.deepEqual(scene.errors, [])
  await scene.close()
})

for (const [name, module, phase] of [
  ['模块语法错误', 'export function mount( {', 'import'],
  ['模块顶层抛出异常', `throw new Error('${secret}'); export function mount() {}`, 'import'],
  ['缺少 mount 导出', 'export const other = 1', 'entry'],
  ['mount 不是函数', 'export const mount = 42', 'entry'],
  ['mount 同步抛出', `export function mount(root, client) { throw new Error('${secret}') }`, 'mount'],
  ['mount 异步拒绝', `export async function mount(root, client) { await new Promise(r => setTimeout(r, 20)); throw new Error('${secret}') }`, 'mount'],
  ['先渲染再同步抛出', `export function mount(root, client) { root.replaceChildren(document.createTextNode('半成品 ${secret}')); throw new Error('${secret}') }`, 'mount'],
  ['先渲染再异步拒绝', `export async function mount(root, client) { root.replaceChildren(document.createTextNode('半成品')); await new Promise(r => setTimeout(r, 20)); throw new Error('${secret}') }`, 'mount'],
  ['mount 返回非函数', `export function mount(root, client) { root.replaceChildren(document.createTextNode('内容')); return { dispose() {} } }`, 'mount'],
]) {
  test(`失败阶段「${name}」报告 ${phase}，固定提示可见后释放宿主，sceneVisible 只发一次，页面不泄露异常`, async t => {
    const browser = await chromium.launch()
    t.after(() => browser.close())
    const scene = await open(browser, module)
    await scene.settle('failed')
    assert.equal(await scene.html.getAttribute('data-scene-phase'), phase)
    const received = await scene.messages()
    assertFailure(received, phase)
    const page = await scene.frame.evaluate(() => document.documentElement.outerHTML)
    assert.match(page, /场景加载失败。/)
    assert.ok(!page.includes(secret) && !JSON.stringify(received).includes(secret), '不得泄露异常正文')
    assert.doesNotMatch(page, /at \S+ \(/, '不得显示堆栈')
    await expect(scene.frame.locator('main [role=alert]')).toHaveCount(1)
    assert.doesNotMatch(page, /半成品/, '先渲染的内容被失败说明替换')
    // 端口已关闭：宿主继续推送的事件不再到达页面；已失败的页面再次 pagehide 不重复发终态，也不发卸载信号。
    const before = received.length
    await scene.page.evaluate(() => window.port.postMessage({ kind: 'sceneEvent', event: { id: 'late', name: 'state.changed', payload: {} } }))
    await scene.frame.evaluate(() => dispatchEvent(new Event('pagehide')))
    await scene.page.waitForTimeout(50)
    assert.deepEqual(await scene.messages(), received)
    assert.deepEqual(scene.errors, [])
    await scene.close()
  })
}

test('场景先注册切房守卫和事件监听再失败时，宿主收到禁用守卫，迟到的场景事件不再送达', async t => {
  const browser = await chromium.launch()
  t.after(() => browser.close())
  const scene = await open(browser, `export async function mount(root, client) {
    window.__events = 0
    client.onBeforeRoomSwitch(() => '确认切换房间？')
    client.onEvent(() => { window.__events++ })
    await new Promise(r => setTimeout(r, 20))
    throw new Error('${secret}')
  }`)
  await scene.settle('failed')
  const received = await scene.messages()
  assert.deepEqual(received[0], { kind: 'roomSwitchGuard', enabled: true })
  assertFailure(received.filter(item => item.kind !== 'roomSwitchGuard' || item.enabled !== true), 'mount')
  assert.equal(received.filter(item => item.kind === 'roomSwitchGuard' && item.enabled === false).length, 1)
  await scene.page.evaluate(() => window.port.postMessage({ kind: 'sceneEvent', event: { id: 'late', name: 'state.changed', payload: {} } }))
  await scene.frame.evaluate(() => dispatchEvent(new Event('pagehide')))
  await scene.page.waitForTimeout(50)
  assert.equal(await scene.frame.evaluate(() => window.__events), 0)
  assert.deepEqual(await scene.messages(), received, '失败后的 pagehide 不发 sceneDisposed，也不重复禁用守卫')
  assert.ok(!JSON.stringify(received).includes(secret))
  assert.deepEqual(scene.errors, [])
  await scene.close()
})

// pagehide 发送一次 sceneDisposed；之后到达的任何结果都不是信号：不报告成功或失败，不抛异常，守卫与端口总是释放。
async function pagehideDuring(browser, t, module, { probe = 'mounting', wait = 400 } = {}) {
  const scene = await open(browser, module)
  await expect(scene.html).toHaveAttribute('data-probe', probe)
  await scene.frame.evaluate(() => dispatchEvent(new Event('pagehide')))
  await scene.page.waitForTimeout(wait)
  assert.equal(await scene.html.getAttribute('data-scene-state'), 'loading', 'pagehide 后不再变成 mounted 或 failed')
  const received = await scene.messages()
  assert.ok(!received.some(item => item.kind === 'sceneMounted' || item.kind === 'sceneFailed'), '失效后不发成功或失败信号')
  assert.deepEqual(received.slice(-2), [disposedSignal, guardOff], '卸载信号先于守卫禁用与关端口')
  assert.ok(received.every(item => item.kind === 'sceneDisposed' || item.kind === 'roomSwitchGuard'), '失效路径不产生其他消息')
  assert.ok(!JSON.stringify(received).includes(secret))
  assert.deepEqual(scene.errors, [], '不得产生页面异常')
  return scene
}

test('异步 mount 期间 pagehide：迟到返回函数时清理恰好执行一次', async t => {
  const browser = await chromium.launch()
  t.after(() => browser.close())
  const scene = await pagehideDuring(browser, t, `export async function mount(root, client) {
    document.documentElement.dataset.probe = 'mounting'
    await new Promise(r => setTimeout(r, 120))
    root.replaceChildren(document.createTextNode('迟到的内容'))
    return () => { window.__cleaned = (window.__cleaned ?? 0) + 1 }
  }`)
  assert.equal(await scene.frame.evaluate(() => window.__cleaned), 1)
  await expect(scene.frame.locator('main')).toHaveText('迟到的内容')
  await scene.close()
})

test('异步 mount 期间 pagehide：迟到返回非函数对象不抛异常', async t => {
  const browser = await chromium.launch()
  t.after(() => browser.close())
  const scene = await pagehideDuring(browser, t, `export async function mount(root, client) {
    document.documentElement.dataset.probe = 'mounting'
    await new Promise(r => setTimeout(r, 120))
    return { dispose() { window.__disposed = true } }
  }`)
  assert.equal(await scene.frame.evaluate(() => window.__disposed), undefined, '非函数返回值不会被当作清理调用')
  await scene.close()
})

test('异步 mount 期间 pagehide：迟到拒绝不报告失败，也不产生页面异常', async t => {
  const browser = await chromium.launch()
  t.after(() => browser.close())
  const scene = await pagehideDuring(browser, t, `export async function mount(root, client) {
    document.documentElement.dataset.probe = 'mounting'
    await new Promise(r => setTimeout(r, 120))
    throw new Error('${secret}')
  }`)
  await scene.close()
})

test('导入期间 pagehide：模块就绪后不调用 mount，失败也不报告', async t => {
  const browser = await chromium.launch()
  t.after(() => browser.close())
  const scene = await pagehideDuring(browser, t, `document.documentElement.dataset.probe = 'importing'
  await new Promise(r => setTimeout(r, 150))
  export function mount(root, client) { document.documentElement.dataset.probe = 'mounted-too-late'; root.replaceChildren(document.createTextNode('不应出现')) }`, { probe: 'importing' })
  assert.equal(await scene.html.getAttribute('data-probe'), 'importing', '模块就绪后不得调用 mount')
  await expect(scene.frame.locator('main')).toBeEmpty()
  await scene.close()
})

test('导入期间 pagehide：迟到的导入失败不报告，也不产生页面异常', async t => {
  const browser = await chromium.launch()
  t.after(() => browser.close())
  const scene = await pagehideDuring(browser, t, `document.documentElement.dataset.probe = 'importing'
  await new Promise(r => setTimeout(r, 150))
  throw new Error('${secret}')`, { probe: 'importing' })
  await expect(scene.frame.locator('main')).toBeEmpty()
  await scene.close()
})

for (const [name, cleanup] of [
  ['同步抛出', `() => { root.replaceChildren(); throw new Error('${secret}') }`],
  ['异步拒绝', `async () => { root.replaceChildren(); throw new Error('${secret}') }`],
  ['返回已拒绝的 Promise', `() => Promise.reject(new Error('${secret}'))`],
]) {
  test(`已挂载场景的清理函数${name}：pagehide 仍关闭端口并禁用守卫，异常不外泄`, async t => {
    const browser = await chromium.launch()
    t.after(() => browser.close())
    const scene = await open(browser, `export function mount(root, client) {
      client.onBeforeRoomSwitch(() => '确认切换房间？')
      root.replaceChildren(document.createTextNode('已挂载'))
      return ${cleanup}
    }`)
    await scene.settle('mounted')
    await scene.frame.evaluate(() => dispatchEvent(new Event('pagehide')))
    await scene.page.waitForTimeout(100)
    const received = await scene.messages()
    assert.deepEqual(received.slice(-2), [disposedSignal, guardOff], '清理异常后仍在关端口前发送一次卸载信号并禁用守卫')
    assert.deepEqual(received.filter(item => item.kind === 'sceneDisposed'), [disposedSignal])
    assert.equal(received.filter(item => item.kind === 'roomSwitchGuard' && item.enabled === false).length, 1)
    assert.deepEqual(received.filter(item => item.kind === 'sceneMounted'), [{ kind: 'sceneMounted' }])
    assert.ok(!received.some(item => item.kind === 'sceneFailed'), '清理异常不变成失败信号')
    assert.ok(!JSON.stringify(received).includes(secret))
    assert.deepEqual(scene.errors, [], '清理函数的异常不得成为页面异常')
    // 端口已关闭：之后宿主推送的事件不再到达页面。
    await scene.page.evaluate(() => window.port.postMessage({ kind: 'sceneEvent', event: { id: 'late', name: 'state.changed', payload: {} } }))
    await scene.page.waitForTimeout(50)
    assert.equal((await scene.messages()).length, received.length)
    await scene.close()
  })
}

test('普通场景取消换房守卫只更新守卫，不发送 sceneDisposed，端口保持可用；随后 pagehide 才发送一次', async t => {
  const browser = await chromium.launch()
  t.after(() => browser.close())
  const scene = await open(browser, `export function mount(root, client) {
    window.__events = 0
    client.onEvent(() => { window.__events++ })
    const cancel = client.onBeforeRoomSwitch(() => '确认切换房间？')
    root.replaceChildren(document.createTextNode('已挂载'))
    setTimeout(cancel, 0)
  }`)
  await scene.settle('mounted')
  await expect.poll(() => scene.messages().then(items => items.filter(item => item.kind === 'roomSwitchGuard'))).toEqual([{ kind: 'roomSwitchGuard', enabled: true }, guardOff])
  // 取消守卫后页面仍然有效：宿主事件照常送达，没有卸载信号，状态仍是 mounted。
  await scene.page.evaluate(() => window.port.postMessage({ kind: 'sceneEvent', event: { id: 'live', name: 'state.changed', payload: {} } }))
  await expect.poll(() => scene.frame.evaluate(() => window.__events)).toBe(1)
  assert.equal(await scene.html.getAttribute('data-scene-state'), 'mounted')
  assert.ok(!(await scene.messages()).some(item => item.kind === 'sceneDisposed'), '取消守卫不是卸载')
  await expect(scene.frame.locator('main')).toHaveText('已挂载')
  // 真正离开页面时才发送一次 sceneDisposed，然后禁用守卫并关闭端口。
  await scene.frame.evaluate(() => dispatchEvent(new Event('pagehide')))
  await scene.page.waitForTimeout(100)
  const received = await scene.messages()
  assert.deepEqual(received.slice(-2), [disposedSignal, guardOff])
  assert.equal(received.filter(item => item.kind === 'sceneDisposed').length, 1)
  assert.deepEqual(received.filter(item => item.kind === 'sceneMounted'), [{ kind: 'sceneMounted' }], '卸载不变成额外的成功信号')
  assert.ok(!received.some(item => item.kind === 'sceneFailed'), '卸载不变成失败信号')
  await scene.page.evaluate(() => window.port.postMessage({ kind: 'sceneEvent', event: { id: 'late', name: 'state.changed', payload: {} } }))
  await scene.page.waitForTimeout(50)
  assert.equal(await scene.frame.evaluate(() => window.__events), 1, '端口关闭后事件不再送达')
  assert.deepEqual(scene.errors, [])
  await scene.close()
})

test('安全上下文随宿主 origin：http://127.0.0.1 可用 crypto.randomUUID，http 加普通主机名不可用', async t => {
  const browser = await chromium.launch()
  t.after(() => browser.close())
  const module = `export function mount(root, client) {
    root.replaceChildren(document.createTextNode(JSON.stringify({ secure: isSecureContext, uuid: typeof crypto.randomUUID, origin: location.origin })))
  }`
  const loopback = await open(browser, module, 'http://127.0.0.1')
  await loopback.settle('mounted')
  assert.equal(await loopback.frame.locator('main').textContent(), '{"secure":true,"uuid":"function","origin":"null"}')
  assert.deepEqual(loopback.errors, [])
  await loopback.close()
  const insecure = await open(browser, module, 'http://scene.test')
  await insecure.settle('mounted')
  assert.equal(await insecure.frame.locator('main').textContent(), '{"secure":false,"uuid":"undefined","origin":"null"}')
  await insecure.close()
})

test('公屏示例在沙箱 iframe 中真实运行：默认分页、公开文字筛选与原始页游标、重复事件去重、在途回车与输入法、新稿保留、状态分离、断线补读、卸载隔离', async t => {
  const browser = await chromium.launch()
  t.after(() => browser.close())
  const scene = await open(browser, sceneExample().publicChat.source)
  await scene.settle('mounted')
  assert.equal(await scene.frame.evaluate(() => [isSecureContext, typeof crypto.randomUUID, location.origin].join(' ')), 'true function null')
  const { page, frame } = scene
  const items = frame.locator('main ol li')
  const readStatus = frame.locator('main [role=status][aria-label=读取状态]')
  const sendStatus = frame.locator('main [role=status][aria-label=发送状态]')
  await expect.poll(() => scene.actions()).toEqual([['chat_historyPage', {}]])
  await expect(items).toHaveCount(0)

  // 私聊和纯附件消息不显示，但游标取原始页末条 m3。
  await page.evaluate(() => { window.seed('大家好'); window.seed('私聊样本', { visibility: 'private', recipient: 'me', authorDisplayName: '对端' }); window.seed('  ', { attachments: [{ id: 'a1' }] }) })
  await page.evaluate(() => window.notify(window.chat.store.get('m1')))
  await expect(items).toHaveCount(1)
  await expect(items.first()).toHaveText('小智：大家好')
  await expect(frame.locator('main')).not.toContainText('私聊样本')
  await expect(readStatus).toHaveText('')
  await expect.poll(() => scene.actions().then(calls => calls.slice(1))).toEqual([['chat_historyPage', {}], ['chat_historyPage', { after: 'm3' }]])

  const input = frame.locator('input')
  const send = frame.locator('button:has-text("发送")')
  const sends = () => page.evaluate(() => window.chat.sends.splice(0))
  // 在途：回车发起后按钮禁用，再次回车和点击都不重复提交；期间输入的新稿不会被回执清空。
  await input.fill('  来自网页  ')
  await page.evaluate(() => { window.chat.delayNext = 300 })
  await input.press('Enter')
  await expect(send).toBeDisabled()
  await input.press('Enter')
  await send.click({ force: true })
  await input.fill('发送期间的新稿')
  await expect(items).toHaveCount(2)
  await expect(items.last()).toHaveText('我：来自网页')
  await expect(input).toHaveValue('发送期间的新稿')
  await expect(send).toBeEnabled()
  const [first] = await sends()
  assert.equal(first.content, '来自网页')
  assert.match(first.submissionId, /^[0-9a-f-]{36}$/)
  // 输入法组词中的回车不发送。
  await input.dispatchEvent('keydown', { key: 'Enter', isComposing: true })
  await page.waitForTimeout(50)
  assert.deepEqual(await sends(), [])
  await input.press('Enter')
  await expect(items).toHaveCount(3)
  await expect(items.last()).toHaveText('我：发送期间的新稿')
  await expect(input).toHaveValue('')
  assert.notEqual((await sends())[0].submissionId, first.submissionId)
  // 发送失败只显示固定文字（不直出宿主错误正文），保留原文并复用 submissionId；改稿换新标识。
  await input.fill('失败重试')
  await page.evaluate(() => { window.chat.failNext = true })
  await send.click()
  await expect(sendStatus).toHaveText('发送失败，原文已保留，可重试。')
  await expect(frame.locator('main')).not.toContainText('503')
  await expect(input).toHaveValue('失败重试')
  const [failedAttempt] = await sends()
  await send.click()
  await expect(items).toHaveCount(4)
  assert.equal((await sends())[0].submissionId, failedAttempt.submissionId)
  await expect(sendStatus).toHaveText('')
  await input.fill('失败重试，改稿')
  await send.click()
  await expect(items).toHaveCount(5)
  assert.notEqual((await sends())[0].submissionId, failedAttempt.submissionId)
  // 读取与发送状态分开：发送失败的提示不被成功的补读抹掉；读取失败只写读取状态。
  await input.fill('再次失败')
  await page.evaluate(() => { window.chat.failNext = true })
  await send.click()
  await expect(sendStatus).toHaveText('发送失败，原文已保留，可重试。')
  await page.evaluate(() => window.notify(window.seed('补读成功不清发送状态')))
  await expect(items.last()).toHaveText('小智：补读成功不清发送状态')
  await expect(sendStatus).toHaveText('发送失败，原文已保留，可重试。')
  await sendStatus.evaluate(element => { element.textContent = '' })
  // 两次补读都失败：读取失败只写读取状态，消息不渲染。
  await page.evaluate(() => { window.chat.failReadCount = 2 })
  await page.evaluate(() => window.notify(window.seed('读取失败时不渲染')))
  await expect(readStatus).toHaveText('读取失败，稍后重试。')
  await expect(frame.locator('main')).not.toContainText('读取失败时不渲染')
  await expect(sendStatus).toHaveText('')
  await expect(items).toHaveCount(6)
  // 补读中断时处理已排队的刷新：在途补读失败后，排队的那次刷新会以同一游标重新发起并取回消息。
  await page.evaluate(() => { window.chat.failReadAfterNext = 300 })
  await page.evaluate(() => window.notify(window.seed('排队刷新取回的消息')))
  await expect(items).toHaveCount(8)
  await expect(items.last()).toHaveText('小智：排队刷新取回的消息')
  await expect(readStatus).toHaveText('')

  const retried = await scene.actions()
  const afterCalls = retried.filter(([name, input]) => name === 'chat_historyPage' && input.after).map(([, input]) => input.after)
  assert.ok(afterCalls.length >= 2 && afterCalls.at(-1) === afterCalls.at(-2), '失败的那次补读以同一游标重新发起')
  // 断线期间没有事件：恢复 connected 后只靠补读取回消息。
  await page.evaluate(() => window.port.postMessage({ kind: 'connectionState', state: 'reconnecting' }))
  await page.evaluate(() => window.seed('断线期间的消息'))
  await page.waitForTimeout(100)
  await expect(items).toHaveCount(8)
  await page.evaluate(() => window.port.postMessage({ kind: 'connectionState', state: 'connected' }))
  await expect(items).toHaveCount(9)
  await expect(items.last()).toHaveText('小智：断线期间的消息')
  // 卸载（pagehide 触发 SDK 调用清理）后，旧面板上的按钮和回车不再向宿主发送。
  await frame.evaluate(() => { window.__old = [...document.querySelectorAll('button, input')] })
  await frame.evaluate(() => dispatchEvent(new Event('pagehide')))
  await expect(frame.locator('main')).toBeEmpty()
  const before = (await scene.actions()).length
  const sentBefore = await page.evaluate(() => window.chat.sends.length)
  await frame.evaluate(() => {
    for (const element of window.__old) {
      if (element.tagName === 'INPUT') { element.value = '卸载后的旧按钮'; element.dispatchEvent(new KeyboardEvent('keydown', { key: 'Enter' })) }
      element.dispatchEvent(new MouseEvent('click'))
    }
  })
  await page.waitForTimeout(100)
  assert.equal((await scene.actions()).length, before)
  assert.equal(await page.evaluate(() => window.chat.sends.length), sentBefore)
  assert.deepEqual(scene.errors, [])
  await scene.close()
})

test('沙箱不含 allow-forms 与 allow-same-origin：页面无法提交表单，也读不到站点存储和 Cookie', async t => {
  const browser = await chromium.launch()
  t.after(() => browser.close())
  const scene = await open(browser, `export function mount(root, client) {
    const form = document.createElement('form')
    form.innerHTML = '<input name="q" value="x"><button>提交</button>'
    form.addEventListener('submit', event => { event.preventDefault(); root.append('submit-fired') })
    root.replaceChildren(form)
    let storage = 'ok', cookies = 'read'
    try { localStorage.length } catch { storage = 'blocked' }
    try { cookies = document.cookie } catch { cookies = 'blocked' }
    root.append(document.createTextNode(JSON.stringify({ cookies, storage })))
  }`)
  await scene.settle('mounted')
  assert.equal(await scene.page.evaluate(() => document.querySelector('iframe').getAttribute('sandbox')), 'allow-scripts allow-downloads')
  await expect(scene.frame.locator('main')).toContainText('"storage":"blocked"')
  await expect(scene.frame.locator('main')).toContainText('"cookies":"blocked"')
  await scene.frame.locator('form button').click()
  await scene.page.waitForTimeout(100)
  await expect(scene.frame.locator('main')).not.toContainText('submit-fired')
  assert.deepEqual(scene.errors, [])
  await scene.close()
})
