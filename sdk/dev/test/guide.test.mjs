import assert from 'node:assert/strict'
import { existsSync, readFileSync } from 'node:fs'
import { join, resolve } from 'node:path'
import { test } from 'node:test'
import { pathToFileURL } from 'node:url'
import { checkSceneDesign, developerGuide, readSceneGuide, sceneExample } from '../dist/guide.js'

const assets = resolve(import.meta.dirname, '../assets')
const repo = resolve(import.meta.dirname, '../../..')
const server = join(repo, 'Server/RoundTableMeeting')
const guide = Object.values(developerGuide).join('\n')
const source = relative => readFileSync(join(server, relative), 'utf8')

// 与服务端 HistoryPage 相同的分页语义：items 升序，首读为最新一页（默认 100 条），游标必须在当前会话内。
function fakeChat() {
  const store = new Map()
  const calls = []
  let sequence = 0
  let failNextSend = false
  let failNextRead = false
  let hold
  let release
  const rows = () => [...store.values()].sort((a, b) => a.sequence - b.sequence)
  const seed = (content, extra = {}) => {
    const message = { id: 'm' + ++sequence, sequence, visibility: 'public', recipient: null, content,
      authorKind: 'human', authorDisplayName: '成员' + sequence, authorParticipantId: 'p' + sequence,
      replyToMessageId: null, originalTextAttachmentId: null, createdAt: '2026-01-01T00:00:00Z',
      mentions: [], responses: [], attachments: [], ...extra }
    store.set(message.id, message)
    return message
  }
  const client = {
    context: { meetingId: 'room', participantId: 'me', members: [] },
    events: new Set(),
    connections: new Set(),
    action: async (name, input = {}) => {
      calls.push([name, input])
      if (hold && hold.name === name) { const pending = hold; hold = undefined; await new Promise(done => { release = done }); if (pending.fail) throw Error('Error: 场景请求失败 (503)') }
      const limit = input.limit ?? 100
      if (name === 'chat_historyPage') {
        if (failNextRead) { failNextRead = false; throw Error('Error: 场景请求失败 (503)') }
        const all = rows()
        const position = id => all.find(row => row.id === id)?.sequence
        let items, hasMore
        if (input.before && input.after) throw Error('Error: 只能提供一个分页游标。')
        if (input.before || input.after) {
          const anchor = position(input.before ?? input.after)
          if (anchor === undefined) throw Error('Error: 当前会话没有此分页游标。')
          const older = all.filter(row => row.sequence < anchor)
          const newer = all.filter(row => row.sequence > anchor)
          items = input.before ? older.slice(-limit) : newer.slice(0, limit)
          hasMore = (input.before ? older : newer).length > limit
        } else { items = all.slice(-limit); hasMore = all.length > limit }
        return { items, hasMore }
      }
      if (name === 'chat_send') {
        if (failNextSend) { failNextSend = false; throw Error('Error: 场景请求失败 (503)') }
        const prior = rows().find(row => row.submissionId === input.submissionId)
        if (prior) {
          if (prior.content !== input.content) throw Error('Error: 该标识已用于其他正文。')
          return prior
        }
        return seed(input.content, { authorDisplayName: '我', authorParticipantId: 'me', submissionId: input.submissionId })
      }
      throw Error('Error: 未知的场景操作。')
    },
    onEvent: listener => { client.events.add(listener); return () => client.events.delete(listener) },
    onConnectionStateChanged: listener => { client.connections.add(listener); listener('connected'); return () => client.connections.delete(listener) },
  }
  return {
    client, calls, seed, store,
    failSend: () => { failNextSend = true },
    failRead: () => { failNextRead = true },
    // 下一次对 name 的请求挂起，返回释放函数；fail 为 true 时释放后以宿主错误拒绝。
    holdNext: (name, fail = false) => { hold = { name, fail }; return () => release() },
    sent: () => calls.filter(([name]) => name === 'chat_send').map(([, input]) => input),
  }
}

// 示例只用到这些 DOM 能力；用最小实现即可在 node 中执行同一份源码。
function fakeDom() {
  class Element {
    constructor(tag) { this.tag = tag; this.children = []; this.style = {}; this.attributes = {}; this.listeners = {}; this.value = ''; this.disabled = false; this.type = '' }
    setAttribute(name, value) { this.attributes[name] = value }
    getAttribute(name) { return this.attributes[name] ?? null }
    append(...nodes) { for (const node of nodes) this.children.push(node) }
    replaceChildren(...nodes) { this.children = []; this.append(...nodes) }
    addEventListener(type, listener) { (this.listeners[type] ??= []).push(listener) }
    get textContent() { return this.children.map(child => typeof child === 'string' ? child : child.textContent).join('') }
    set textContent(value) { this.children = value ? [value] : [] }
    fire(type, event = {}) { for (const listener of this.listeners[type] ?? []) listener(event) }
    click() { this.fire('click') }
  }
  const root = new Element('main')
  return { root, document: { createElement: tag => new Element(tag), createTextNode: text => text } }
}

async function loadExample(source) {
  return import('data:text/javascript;base64,' + Buffer.from(source).toString('base64'))
}

const tick = () => new Promise(resolve => setTimeout(resolve, 0))

// 隐式构造只看 Enqueue 和 Notify 的通知参数，避免把普通投递等对象算作场景通知。
function noticeKinds(text) {
  const kinds = new Set()
  const constructors = /\b(?:new\s+SceneNotice|(?:Enqueue|Notify)\s*\([^,()]+,\s*new)\s*\(\s*([^,]+)/g
  for (const [, argument] of text.matchAll(constructors)) {
    for (const [, kind] of argument.matchAll(/"([^"]+)"/g)) kinds.add(kind)
  }
  return [...kinds].sort()
}

test('示例保持脚手架问候代码，并附带可直接替换 client/index.js 的自足公屏示例', async () => {
  const example = sceneExample()
  assert.equal(example.client, readFileSync(join(assets, 'template/client/index.js'), 'utf8'))
  assert.equal(example.server, readFileSync(join(assets, 'template/server/StarterScene.cs'), 'utf8'))
  assert.equal(example.publicChat.path, 'client/index.js')
  assert.match(example.publicChat.source, /^\/\*\* @type \{import\('\.\.\/sdk\/scene'\)\.SceneModule\['mount'\]\} \*\//)
  assert.match(example.publicChat.source, /^export function mount\(root, client\)/m)
  assert.doesNotMatch(example.publicChat.source, /^import /m)
  for (const word of ['chat_historyPage', 'chat_send', 'submissionId', 'message.appended', 'before', 'after', 'allow-forms', '组词', '在途', '不会被清空', '默认大小（100 条）', 'chat_send_public_message', 'chat_history', '裸 send_public_message 会被拒绝', '宿主错误正文'])
    assert.ok(example.publicChat.usage.includes(word), '用法说明缺少 ' + word)
  const module = await loadExample(example.publicChat.source)
  assert.deepEqual(Object.keys(module), ['mount'])
  assert.equal(typeof module.mount, 'function')
})

test('公屏示例沿用默认分页，只显示公屏文字而游标取原始页，翻页与事件补读去重，状态分离且不直出宿主错误', async t => {
  const { mount } = await loadExample(sceneExample().publicChat.source)
  const chat = fakeChat()
  for (let i = 0; i < 105; i++) chat.seed('消息' + (i + 1))
  chat.seed('私聊不显示', { visibility: 'private', recipient: 'me', authorDisplayName: '对端', authorParticipantId: 'peer' })
  chat.seed('  ', { attachments: [{ id: 'a1' }] })
  const { root, document } = fakeDom()
  globalThis.document = document
  t.after(() => { delete globalThis.document })
  const unmount = mount(root, chat.client)
  assert.equal(typeof unmount, 'function')
  await tick()
  assert.deepEqual(chat.calls.shift(), ['chat_historyPage', {}])
  const panel = root.children[0]
  const earlier = panel.children[1]
  const list = panel.children[2]
  const readStatus = panel.children[3]
  const sendStatus = panel.children[4]
  const [input, send] = panel.children[5].children
  assert.notEqual(readStatus, sendStatus)
  // 最新一页是 m8 到 m107，其中私聊和纯附件各一条不显示。
  assert.equal(list.children.length, 98)
  assert.equal(list.children[0].textContent, '成员8：消息8')
  assert.ok(!list.children.some(item => /私聊不显示|对端/.test(item.textContent)))
  assert.equal(earlier.disabled, false)

  earlier.click()
  await tick()
  assert.deepEqual(chat.calls.shift(), ['chat_historyPage', { before: 'm8' }])
  assert.equal(list.children.length, 105)
  assert.equal(list.children[0].textContent, '成员1：消息1')
  assert.equal(earlier.disabled, true)

  // message.appended 只触发补读：after 用原始页末条 m107，而不是筛后最后一行 m105；重复事件不重复渲染。
  chat.seed('消息108')
  for (const listener of chat.client.events) {
    listener({ id: 'event-1', name: 'message.appended', payload: { id: 'm108', content: '消息108' } })
    listener({ id: 'event-1', name: 'message.appended', payload: { id: 'm108', content: '消息108' } })
  }
  await tick()
  assert.deepEqual(chat.calls.shift(), ['chat_historyPage', { after: 'm107' }])
  assert.deepEqual(chat.calls.shift(), ['chat_historyPage', { after: 'm108' }])
  assert.equal(list.children.filter(item => item.textContent === '成员108：消息108').length, 1)
  assert.equal(list.children.length, 106)
  assert.equal(readStatus.textContent, '')

  // 发送在途：回车和按钮都不再提交；发送期间写的新稿不会被回执清空。
  chat.calls.length = 0
  const release = chat.holdNext('chat_send')
  input.value = '  大家好  '
  input.fire('keydown', { key: 'Enter', isComposing: false })
  await tick()
  assert.equal(chat.sent().length, 1)
  assert.equal(send.disabled, true)
  input.fire('keydown', { key: 'Enter', isComposing: false })
  send.click()
  await tick()
  assert.equal(chat.sent().length, 1)
  input.value = '下一条'
  release()
  await tick()
  await tick()
  assert.equal(list.children.at(-1).textContent, '我：大家好')
  assert.equal(input.value, '下一条')
  assert.equal(send.disabled, false)
  const first = chat.sent()[0]
  assert.equal(first.content, '大家好')
  assert.match(first.submissionId, /^[0-9a-f-]{36}$/)

  // 输入法组词中的回车不是发送；正常回车发送新稿并换新标识。
  input.value = '输入法测试'
  input.fire('keydown', { key: 'Enter', isComposing: true })
  await tick()
  assert.equal(chat.sent().length, 1)
  input.fire('keydown', { key: 'Enter', isComposing: false })
  await tick()
  await tick()
  assert.equal(chat.sent().length, 2)
  assert.notEqual(chat.sent()[1].submissionId, first.submissionId)
  assert.equal(input.value, '')
  assert.equal(list.children.at(-1).textContent, '我：输入法测试')

  // 发送失败：只显示固定文字，不直出宿主错误正文；原文重试复用 submissionId，改稿换新标识。
  input.value = '失败重试'
  chat.failSend()
  send.click()
  await tick()
  await tick()
  assert.equal(sendStatus.textContent, '发送失败，原文已保留，可重试。')
  assert.doesNotMatch(sendStatus.textContent + readStatus.textContent, /Error|503|场景请求失败/)
  assert.equal(input.value, '失败重试')
  const retried = chat.sent().at(-1).submissionId
  send.click()
  await tick()
  await tick()
  assert.equal(chat.sent().at(-1).submissionId, retried)
  assert.equal(sendStatus.textContent, '')
  input.value = '失败重试，改稿'
  send.click()
  await tick()
  await tick()
  assert.notEqual(chat.sent().at(-1).submissionId, retried)

  // 读取与发送状态分开：发送失败的提示不会被成功的补读抹掉，读取失败也不改发送状态。
  input.value = '再次失败'
  chat.failSend()
  send.click()
  await tick()
  await tick()
  assert.equal(sendStatus.textContent, '发送失败，原文已保留，可重试。')
  const added = chat.seed('消息109')
  for (const listener of chat.client.events) listener({ id: 'event-2', name: 'message.appended', payload: { id: 'm109', content: '消息109' } })
  await tick()
  assert.equal(sendStatus.textContent, '发送失败，原文已保留，可重试。')
  assert.equal(list.children.at(-1).textContent, added.authorDisplayName + '：' + added.content)
  sendStatus.textContent = ''
  chat.failRead()
  chat.seed('读取失败时的消息')
  for (const listener of chat.client.events) listener({ id: 'event-3', name: 'message.appended', payload: { id: 'm110', content: '读取失败时的消息' } })
  await tick()
  assert.equal(readStatus.textContent, '读取失败，稍后重试。')
  assert.doesNotMatch(readStatus.textContent, /Error|503/)
  assert.equal(sendStatus.textContent, '')
  assert.ok(!list.children.some(item => item.textContent.endsWith('：读取失败时的消息')))

  // 补读中断时仍处理已排队的刷新：在途补读失败后，期间排队的刷新会在下一轮重试并取回消息。
  chat.calls.length = 0
  const releaseFailed = chat.holdNext('chat_historyPage', true)
  for (const listener of chat.client.events) listener({ id: 'event-4', name: 'message.appended', payload: { id: 'm110', content: '' } })
  await tick()
  assert.deepEqual(chat.calls.at(-1), ['chat_historyPage', { after: 'm113' }])
  chat.seed('排队刷新取回的消息')
  for (const listener of chat.client.events) listener({ id: 'event-5', name: 'message.appended', payload: { id: 'm111', content: '' } })
  await tick()
  assert.equal(chat.calls.length, 1, '在途期间只排队，不并发请求')
  releaseFailed()
  await tick()
  await tick()
  assert.deepEqual(chat.calls.slice(1), [['chat_historyPage', { after: 'm113' }]])
  assert.equal(readStatus.textContent, '')
  assert.equal(list.children.at(-1).textContent, '成员115：排队刷新取回的消息')

  // 断线期间没有事件，只靠重连补读取回漏掉的消息。
  chat.calls.length = 0
  const before = list.children.length
  for (const listener of chat.client.connections) listener('reconnecting')
  chat.seed('重连期间的消息')
  await tick()
  assert.equal(list.children.length, before)
  for (const listener of chat.client.connections) listener('connected')
  await tick()
  assert.deepEqual(chat.calls.shift(), ['chat_historyPage', { after: 'm115' }])
  assert.equal(list.children.at(-1).textContent, '成员' + chat.store.size + '：重连期间的消息')

  // 卸载后迟到的发送回执不再更新界面；旧面板上的按钮、回车和事件都不再向宿主发送。
  const releaseLate = chat.holdNext('chat_send')
  input.value = '卸载后到达'
  send.click()
  await tick()
  unmount()
  releaseLate()
  await tick()
  await tick()
  assert.equal(root.children.length, 0)
  assert.equal(chat.client.events.size, 0)
  assert.equal(chat.client.connections.size, 0)
  chat.calls.length = 0
  input.value = '卸载后的旧按钮'
  send.click()
  earlier.click()
  input.fire('keydown', { key: 'Enter', isComposing: false })
  for (const listener of chat.client.events) listener({ id: 'late', name: 'message.appended', payload: {} })
  for (const listener of chat.client.connections) listener('connected')
  await tick()
  assert.deepEqual(chat.calls, [])
})

test('通知提取只读取 SceneNotice，不把其他投递或工具当成通知', () => {
  const sample = `
    var notice = new SceneNotice(joined ? "memberJoined" : "memberLeft", room, generation, member);
    lifecycle.Enqueue(id, new("enter", room, generation, null));
    catalog.Notify(entry, new("agent.activity", room, generation, member));
    var tool = new SceneTool("example", guide, schema);
    return new("event", Guide: guide, EventId: id);
  `
  assert.deepEqual(noticeKinds(sample), ['agent.activity', 'enter', 'memberJoined', 'memberLeft'])
})

test('指南按真实服务端源码区分落库重投的五类通知与即时 agent.activity，并说明交接确认语义', () => {
  if (existsSync(server)) {
    assert.deepEqual(noticeKinds(source('Scenes/SceneLifecycle.cs') + source('Scenes/SceneRuntime.cs') + source('Scenes/SceneActivities.cs')),
      ['agent.activity', 'enter', 'exit', 'memberJoined', 'memberLeft', 'roomDeleted'])
    // 五种生命周期通知写入 SceneChanges 并按位置交接；agent.activity 直调 Notify，异常只记日志。
    const lifecycle = source('Scenes/SceneLifecycle.cs')
    assert.match(lifecycle, /db\.SceneChanges\.Add\(new\(\) \{ Room = notice\.Room, ExtensionId = id, Payload = JsonSerializer\.Serialize\(notice\) \}\)/)
    const changes = source('Scenes/SceneRoomChanges.cs')
    assert.match(changes, /\.OrderBy\(change => change\.Position\)\.ToArrayAsync\(ct\)/)
    assert.match(changes, /await db\.SceneChanges\.Where\(row => row\.Position == change\.Position\)\.ExecuteDeleteAsync\(ct\)/)
    assert.match(changes, /if \(failed\) await Task\.Delay\(TimeSpan\.FromSeconds\(1\), stoppingToken\)/)
    // 通知成功后才删除记录：交接失败的记录保留，一秒后重试，因此同一通知可能重复送达。
    assert.ok(changes.indexOf('Extension.Notify(notice)') < changes.indexOf('ExecuteDeleteAsync'))
    const publish = source('Scenes/SceneActivities.cs').match(/internal async Task Publish\([\s\S]*?\r?\n    }\r?\n/)?.[0] ?? ''
    assert.match(publish, /catalog\.Notify\(entry,\s*new\("agent\.activity"/)
    assert.match(publish, /catch \(Exception ex\) \{ logger\.LogWarning\(ex/)
    // Recipients 只有 null 表示公开；空数组筛掉所有人，只影响网页端推送，Notify 在筛选之前。
    assert.match(publish, /catalog\.Notify\(entry,\s*new\("agent\.activity"[\s\S]*?if \(activity\.Recipients is \{ \} recipients\)\s+members = members\.Where\(m => recipients\.Contains\(m\.ID\)\)/)
    assert.doesNotMatch(publish, /SceneChanges/)
    // 传输从已有活动派生，保留待办并使用独立活动标识及版本。
    assert.match(source('Scenes/MeetingProgress.cs'), /source\.View with \{ ActivityId = id, Transfer = true/)
    // 宿主对已交接、过期或无人接收的投递都调用 Acknowledge。
    assert.match(source('Scenes/SceneOutboxWorker.cs'), /if \(owner != null\) await [^\n]*\n\s*extension\.Acknowledge\(delivery\.Id\)/)
    assert.match(readFileSync(join(repo, 'Client/roundTableMeeting/src/features/meetingWorkspace/components/RoomSceneWorkspace.tsx'), 'utf8'), /sandbox="allow-scripts allow-downloads"/)
  }
  for (const word of ['没有统一的通知 ID', '写入 SceneChanges', '一秒后重试', '重启后恢复', '幂等转换', '多次离开再进入', '不经 SceneChanges', '异常只记日志', '不重投也不在重启后补发', 'Member 和 ActivityId 分别比较 Version', '连接基态的 ActivityId 为空', 'EventId 标识关联的待办', 'Recipients 为 null 表示公开活动', '空数组表示没有人可见', '只对列出的成员有效', '扩展的 Notify 都会收到', 'SceneDelivery 用自己的 Id'])
    assert.ok(developerGuide.lifecycle.includes(word), '生命周期说明缺少 ' + word)
  const [lifecycle] = checkSceneDesign(['lifecycle']).matched
  assert.match(lifecycle.test, /Member 和 ActivityId 比较 Version/)
  for (const word of ['OutboxChanged', 'Pending', 'Acknowledge', '已过期或无人接收的投递同样会被确认', '不代表 Agent 已处理', 'acknowledge_event', '一秒后重试'])
    assert.ok(developerGuide.delivery.includes(word), '交付说明缺少 ' + word)
})

test('指南的聊天说明与服务端一致：scene_call 内层须用带 chat_ 前缀的完整名，宿主另有同名顶层工具，收件人与整请求重试', () => {
  const chatSource = join(repo, 'Server/RoundTableMeeting.RoomChat/Extension')
  const hostSource = join(repo, 'Server/RoundTableMeeting')
  if (existsSync(chatSource)) {
    const scene = readFileSync(join(chatSource, 'MeetingScene.cs'), 'utf8')
    const sendTool = scene.match(/private static SceneTool SendTool\(bool privateMessage\)[\s\S]*?\r?\n    }\r?\n/)?.[0] ?? ''
    assert.match(sendTool, /"send_private_message" : "send_public_message"/)
    for (const field of ['clientSubmissionId', 'content', 'replyToMessageId', 'attachmentIds', 'candidates', 'recipientParticipantId', 'recipientDisplayName'])
      assert.ok(sendTool.includes('["' + field + '"]'), 'SendTool 缺少 ' + field)
    assert.match(sendTool, /required = new\[\] \{ "clientSubmissionId", "content" \}/)
    assert.match(scene, /input\.TryGetProperty\("replyToMessageId", out var reference\)/)
    assert.match(scene, /Visible\(db, context\)\.SingleOrDefault\(m => m\.ID == referenceId\)/)
    assert.match(scene, /if \(peer != originalPeer\) throw new ArgumentException/)
    assert.match(sendTool, /additionalProperties = false/)
    // 对外名称统一加 chat_ 前缀；Agent 调用必须是目录中的完整名，裸名被拒。
    assert.match(readFileSync(join(chatSource, 'RoomChatActions.cs'), 'utf8'), /tool with \{ Name = "chat_" \+ tool\.Name \}/)
    if (existsSync(hostSource)) {
      assert.match(source('Scenes/SceneRuntime.cs'), /if \(agent && !ChatTools\(extension, policyId\)\.Any\(t=>t\.Name==action\)\) throw new BadHttpRequestException\("当前场景没有此工具。",404\)/)
      const tools = source('AgentCollaboration/MultiMeetingTools.cs')
      for (const name of ['chat_send_public_message', 'chat_send_private_message', 'chat_history', 'scene_call', 'scene_tools'])
        assert.ok(tools.includes('[McpServerTool(Name = "' + name + '"'), '宿主缺少顶层工具 ' + name)
      assert.match(tools, /Name = "chat_send_public_message"\)\][\s\S]*?Guid\[\]\? attachmentIds = null, MentionCandidateDto\[\]\? candidates = null, Guid\? replyToMessageId = null\)/)
      const tests = join(repo, 'Server/Tests/RoundTableMeeting.IntegrationTests/CurrentMcpTests.cs')
      if (existsSync(tests)) assert.match(readFileSync(tests, 'utf8'), /"scene_tools", "scene_call", "room_chat_tools", "room_chat_call",\s*"chat_history", "chat_send_public_message", "chat_send_private_message"/)
    }
    // 重试必须整请求一致：正文、引用、收件人和附件序列任一不同即视为其他正文。
    assert.match(scene, /prior\.ReplyToMessageId != replyTo \|\| prior\.Content != content \|\| prior\.RecipientParticipantId != peer \|\| !linked/)
    const history = readFileSync(join(chatSource, 'MeetingScene.History.cs'), 'utf8')
    assert.match(history, /const int limit = \d+;|limit = input\.TryGetProperty\("limit"[^\n]*: 100;/)
    assert.match(history, /m\.Visibility == "private" && \(m\.AuthorParticipantId == peer \|\| m\.RecipientParticipantId == peer\)/)
  }
  for (const word of ['chat_historyPage', 'before', 'after', 'hasMore', 'peer', 'sequence', 'message.appended', 'chat_send', 'submissionId', '该标识已用于其他正文', 'chat_submissionResult', 'chat_history', 'beforeSequence', 'nextBeforeSequence', 'limit', 'chat_send_public_message', 'chat_send_private_message', 'scene_call', 'scene_tools', '当前场景没有此工具。', '当前场景未提供该 Agent 工具。', '带 chat_ 前缀的完整操作名', '同名顶层 MCP 工具', '不需要代次', '"name":"chat_send_private_message"', '"name":"chat_history","input":{"limit":10}', 'dev_call', 'clientSubmissionId', 'recipientParticipantId', 'recipientDisplayName', '公屏和私聊发言都支持 replyToMessageId', '只能引用当前会话中本人可见的消息', '不能传自己', '作者是本人取 recipient', '本人收到的私聊为自己', '原始页的首尾 id', '不能整页公开', '正文、附件、引用、候选和收件人都必须保持一致'])
    assert.ok(developerGuide.chat.includes(word), '聊天说明缺少 ' + word)
  assert.doesNotMatch(developerGuide.chat, /内层工具 send_public_message|MCP 对应 chat_send|没有 replyToMessageId/)
})

test('发行指引按市场契约打包和验包', () => {
  assert.equal(developerGuide.release, '确认版本、目标平台和成品，逐平台调用 dev_check_release。作者在本地使用 roundtable-dev pack 打包，无需签名。dev_verify 核对目录、ZIP、SHA-256 和包结构。核实 GitHub 数值仓库 ID，获准发行后上传同仓 Release 附件并更新默认分支根目录的 roundtable-market.json。')
})

test('指南的测试与网页说明按实测描述断言停止时机、安全上下文和失败清理', () => {
  const actors = readFileSync(join(repo, 'sdk/dev/src/actors.ts'), 'utf8')
  assert.match(actors, /if \(name === 'acknowledge_event' \|\| \(name\.startsWith\('chat_'\) && this\.#actors\.get\(actor\)\?\.kind === 'human'\)\)\s*throw stop\('网页房间聊天和事件确认不支持业务拒绝断言，本步未执行。'\)/)
  assert.match(actors, /try \{ result = await this\.call\(actor, name, input, step\) \}\s*catch \(error\) \{\s*if \(!\(error instanceof Rejection\)\) throw stop\('操作失败，请检查身份、代次、工具和站点连接。'\)/)
  // dev_call 以 Agent 身份调用时同样要求目录中的完整名。
  assert.match(actors, /if \(!tools\.some\(t => t\.name === name\)\) throw Error\('当前场景未提供该 Agent 工具。'\)/)
  // 整份请求先经 schema 校验（断言码格式无效时任何步骤都不执行）；房间、代次与身份在发出操作前核对，但不保证所有失败都在操作前拦下。
  const session = readFileSync(join(repo, 'sdk/dev/src/session.ts'), 'utf8')
  assert.match(session, /const expectRejection = z\.string\(\)\.regex\(\/\^\[A-Za-z\]\[A-Za-z0-9_-\]\*\$\/\)/)
  assert.match(session, /const parsed = schema\.safeParse\(input\)\r?\n\s+if \(!parsed\.success\) throw Error\('开发工具参数不符合契约，请检查工具字段和步骤。'\)\r?\n\s+return run\(parsed\.data\)/)
  assert.match(actors, /function checkScene\(view: Scope, expected: Partial<Scope>\) \{[\s\S]*?房间已变化，请重新读取快照。[\s\S]*?场景代次已变化，请重新读取快照。/)
  assert.match(actors, /const view = await this\.snapshot\(scope\)\r?\n\s+const member = this\.#joined\(view, actor\)\r?\n\s+const \{ roomId, sceneId, sceneGeneration, version \} = view\r?\n\s+if \(member\.kind === 'human'\) \{/)
  // 宿主保留码不作为业务拒绝返回，而是按操作失败停止。
  assert.match(readFileSync(join(repo, 'sdk/dev/src/site.ts'), 'utf8'), /if \(!code \|\| reservedErrors\.has\(code\.toLowerCase\(\)\)\) return/)
  for (const word of ['dev_snapshot', 'roomId', 'sceneGeneration', '"expectRejection": "not_creator"', '区分大小写', 'scene_changed', 'not_joined', 'permission_denied', 'chat_', 'acknowledge_event', '先校验整份请求', '不会执行任何步骤', '本步操作前停止', '此前步骤的效果保留', '也可能在发出操作前被拦', '对已经发出的操作', '非业务错误', '不计为可断言的业务拒绝', '可能已经生效并留下副作用', '不回滚', 'dev_leave', 'dev_rejoin', 'dev_remove_member', 'dev_switch_scene', '不写进回放步骤', 'additionalProjects', '--with-project', 'dev_reload', 'confirm', 'dev_reset', 'dev_stop'])
    assert.ok(developerGuide.testing.includes(word), '测试说明缺少 ' + word)
  assert.doesNotMatch(developerGuide.testing, /带断言时在本步执行前停止|其余停止都发生在操作已经发出之后/)
  for (const word of ['dev_switch_scene', 'dev_leave', 'dev_rejoin', 'dev_remove_member'])
    assert.ok(developerGuide.actors.includes(word), '指南缺少 ' + word)
  assert.match(developerGuide.start, /additionalProjects[\s\S]*--with-project/)
  for (const word of ['sandbox="allow-scripts allow-downloads"', '不含 allow-forms', 'allow-same-origin', 'SecurityError', 'TypeError', 'HTTPS、http://localhost 和 http://127.0.0.1', '不是安全上下文', 'data-scene-state', 'data-scene-phase', 'sceneMounted', 'sceneFailed', 'sceneVisible', '不要假定所有错误都有业务码', 'scene_changed:', 'extension.json 的 client.entry', '动态 URL', 'roomSwitchGuard enabled:false', '每页最多发送一次', 'pagehide', '不报告成功也不报告失败', '仅当它是函数', '同步异常与异步拒绝不会外泄', '端口与守卫始终释放'])
    assert.ok(developerGuide.web.includes(word), '网页说明缺少 ' + word)
})

test('SDK 文档用固定中文阶段说明失败并释放宿主，清理只调用真函数且不外泄异常，失效后不再发信号', async () => {
  const sdk = join(repo, 'Client/roundtable-scene-sdk/index.js')
  if (!existsSync(sdk)) return
  const { createSceneDocument } = await import(pathToFileURL(sdk).href)
  const document = createSceneDocument()
  assert.doesNotMatch(document, /鍦烘櫙|鍔犺浇|澶辫触|client 入口文件/)
  for (const word of ['data-scene-state="loading"', 'sceneMounted', 'sceneFailed', 'sceneVisible', 'roomSwitchGuard', 'enabled: false', 'port.onmessage = null', 'port.close()', 'observer.disconnect()', "addEventListener('pagehide'", 'disposed', '场景加载失败。', 'extension.json 的 client.entry 所指文件的语法和顶层代码', '导出 mount(root, client) 函数', 'mount 函数的初始化逻辑'])
    assert.ok(document.includes(word), '文档缺少 ' + word)
  assert.doesNotMatch(document, /\.stack|error\.message|err\.message|reason\.message/)
  const script = document.match(/<script type="module">([\s\S]*)<\/script>/)?.[1] ?? ''
  // sceneVisible 每页最多一次；清理只调用真函数，同步异常与异步拒绝都被吞掉；pagehide 始终 shutdown；失效后 fail 不发信号。
  assert.match(script, /const reportVisible = \(\) => \{ if \(visible\) return; visible = true; port\.postMessage\(\{ kind: 'sceneVisible' \}\) \}/)
  assert.match(script, /if \(typeof unmount !== 'function'\) return\s+try \{ Promise\.resolve\(unmount\(\)\)\.catch\(\(\) => \{\}\) \} catch \{\}/)
  assert.match(script, /const shutdown = \(\) => \{\s+if \(closed\) return\s+closed = true/)
  assert.match(script, /try \{ release\(\) \} finally \{ shutdown\(\) \}/)
  assert.match(script, /const fail = phase => \{\s+if \(disposed\) return/)
  assert.match(script, /catch \{ return fail\('import'\) \}/)
  assert.match(script, /catch \{ return fail\('mount'\) \}/)
  assert.match(script, /if \(disposed\) \{ cleanup = unmount; release\(\); return \}/)
  assert.ok(!/unmount\?\.\(\)/.test(script), '不得对可能是非函数的返回值直接调用')
  const declarations = readFileSync(join(repo, 'Client/roundtable-scene-sdk/index.d.ts'), 'utf8')
  for (const word of ['SceneChatMessage', 'SceneChatPage', 'SceneChatHistoryInput', 'SceneChatSendInput', "'chat_historyPage'", "'chat_send'", "'chat_submissionResult'", 'data-scene-state', 'sceneVisible 仅表示页面已显示内容', '每页最多发一次', '不报告成功也不报告失败', '仅当它是函数', '同步异常与异步拒绝不会外泄', 'http://127.0.0.1', 'Promise<void | (() => void)>', '本人收到的私聊为自己', '不能传自己', '整个请求保持一致', 'scene_call', '完整操作名 chat_send_public_message', '同名顶层 MCP 工具', 'roomSwitchGuard enabled:false'])
    assert.ok(declarations.includes(word), '声明缺少 ' + word)
  assert.doesNotMatch(declarations, /不是顶层 MCP 工具名/)
})

test('分发的前端声明与仓库源码一致，契约查询覆盖符号目录、聊天声明与未知符号的拒绝', async () => {
  const client = join(repo, 'Client/roundtable-scene-sdk')
  if (existsSync(join(client, 'index.js'))) {
    for (const file of ['index.js', 'index.d.ts', 'package.json'])
      assert.equal(readFileSync(join(assets, 'client-sdk', file), 'utf8'), readFileSync(join(client, file), 'utf8'), file + ' 与源码不一致，请先运行 npm run assets')
  }
  const catalog = await readSceneGuide()
  assert.equal(catalog.symbols[0], 'client')
  assert.ok(catalog.symbols.includes('SceneNotice'))
  assert.match((await readSceneGuide('client')).source, /action\(name: 'chat_historyPage'/)
  await assert.rejects(() => readSceneGuide('NotAContract'), /未找到 SDK 声明/)
  const design = checkSceneDesign(['actions', 'delivery', 'teleport'])
  assert.deepEqual(design.matched.map(item => item.id), ['actions', 'delivery'])
  assert.deepEqual(design.unknown, ['teleport'])
  assert.ok(checkSceneDesign().every(item => item.contracts.every(symbol => existsSync(join(assets, 'contracts', symbol + '.cs')))))
})

test('指南、示例和 SDK 文档不包含凭据、邀请链接或内部地址', async () => {
  const example = sceneExample()
  const texts = [guide, example.publicChat.source, example.publicChat.usage, example.client, example.server]
  const sdk = join(repo, 'Client/roundtable-scene-sdk/index.js')
  if (existsSync(sdk)) texts.push(readFileSync(sdk, 'utf8'))
  for (const text of texts) {
    assert.doesNotMatch(text, /-----BEGIN|Bearer |password=|Cookie:|Set-Cookie|\/agent\/invite\?|127\.0\.0\.1:\d+|localhost:\d+/i)
  }
})
