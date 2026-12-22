import { readFileSync, readdirSync } from 'node:fs'
import { join, resolve } from 'node:path'
import { environment } from './project.js'

const assets = resolve(import.meta.dirname, '../assets')
const contracts = join(assets, 'contracts')
const publicChatEntry = new URL('./examples/publicChat.js', import.meta.url)
const read = (path: string | URL) => readFileSync(path, 'utf8')

// 只列出可在随包契约中核对的能力。业务规则、角色分配和可见内容仍由插件定义。
const devCapabilities = [
  {id:'actions', contracts:['ISceneExtension','SceneContext','SceneTool'], test:'分别以人类和 Agent 身份调用，校验身份、输入和场景代次。'},
  {id:'lifecycle', contracts:['ISceneExtension','SceneNotice'], test:'验证 enter、exit、memberJoined、memberLeft、roomDeleted 经 SceneChanges 落库并按顺序重投：重复通知不产生重复副作用，同一成员多次离开再进入后持久化状态正确；agent.activity 只即时送达，验证同一房间和代次内按 Member 和 ActivityId 比较 Version，并遵守 Recipients 的可见范围。'},
  {id:'delivery', contracts:['ISceneOutbox','SceneDelivery','SceneDeliveryPurpose'], test:'加入两个 Agent，核实定向收件人和确认前再次读取的结果，并区分交接确认与 Agent 处理后的 acknowledge_event。'},
  {id:'web-events', contracts:['ISceneWebEventSource','SceneWebEvent'], test:'在真实浏览器检查订阅、房间切换和重复事件处理。'},
  {id:'chat', contracts:['ISceneChatSendRule','ISceneChatDeliveryRule'], test:'分别检查可发送者、消息可见范围和需要收到待办的 Agent。'},
  {id:'binary', contracts:['ISceneBinaryExtension','SceneBinaryRequest','SceneBinaryResult'], test:'检查不同成员的上传、读取和下载授权。'},
]

export function checkSceneDesign(requested?: string[]) {
  const known = new Set(readdirSync(contracts))
  const capabilities = devCapabilities.filter(item => item.contracts.every(symbol => known.has(symbol + '.cs')))
  if (!requested) return capabilities
  return {
    matched: capabilities.filter(item => requested.includes(item.id)),
    unknown: requested.filter(id => !capabilities.some(item => item.id === id)),
    note: '仅匹配本版本 SDK 的能力清单。未匹配项需另查契约。实际实现和权限仍需在房间中验证。',
  }
}

export const developerGuide = {
  start: '在新目录 dev_create 后修改 client/index.js 和 server/StarterScene.cs。用 dev_build 构建并检查成品，再用 dev_start 启动测试站点；需要同时装载其他可信工程时传 additionalProjects 相对路径数组，CLI 的 start 可重复指定 --with-project，只构建同一工作区内由作者指定的工程。只执行可信工程，脚本和插件拥有当前系统账号权限。',
  lifecycle: 'extension.json 声明双端入口和版本。Initialize 初始化扩展根目录，业务数据库放在根目录，避开 server 和 client。Notify 收到的 SceneNotice 只有 Kind、Room、Generation、Member、Agents 和 Activity 字段，没有统一的通知 ID。enter、exit、memberJoined、memberLeft、roomDeleted 五种在核心事务内写入 SceneChanges，再由宿主按房间顺序交接：失败保留并在一秒后重试，重启后恢复，所以同一通知可能重复送达，必须按持久状态做幂等转换。enter 和 exit 的 Member 为空，代次分别是新代次和旧代次，enter 的 Agents 列出在会 Agent 及其离场代次；memberJoined 和 memberLeft 带成员 ID，Agent 成员另带 Agents；同一人类成员在同一代次可以多次离开再进入，不能按成员一次性去重；roomDeleted 的代次为全零 GUID。agent.activity 不经 SceneChanges：状态变化时宿主直接调用 Notify，异常只记日志，不重投也不在重启后补发，在同一房间、同一代次内按 Member 和 ActivityId 分别比较 Version，只接受更高的版本。连接基态的 ActivityId 为空。EventId 标识关联的待办，同一待办可以有多个活动，不能用它合并活动。Recipients 为 null 表示公开活动，空数组表示没有人可见，非空时只对列出的成员有效；这只决定网页端推送给谁，扩展的 Notify 都会收到。Outbox 的 SceneDelivery 用自己的 Id 标识，与通知无关。Dispose 释放文件。按房间、代次和当前成员隔离状态。',
  actors: 'dev_create_room 后房主是 alice。用 dev_add_member 添加人类或脚本 Agent，脚本不调用模型。先查询 Agent 的工具，再调用场景动作。人类调用使用网页操作名。dev_open 指定人类可取一次性预览链接，不指定时取私密工作台链接，同一浏览器会切换登录账号。用 dev_leave、dev_rejoin、dev_remove_member 和 dev_switch_scene 测试离会、重新加入、移出成员和切场，它们以最新快照的 roomId 和 sceneGeneration 为准：房主不能离会，脚本 Agent 重新加入需重新签发邀请，切场后改用新代次和工具。要测试模型自主行为，可在预览房间用站点邀请功能接入同机 AI 宿主。',
  delivery: '服务端按 SceneContext.Actor 判断可见内容，IsCreator 由宿主核实。客户端隐藏按钮不能替代鉴权。ISceneOutbox 的业务事件与状态在同一事务落库，提交后触发 OutboxChanged，宿主读取 Pending，逐条交给收件人的收件箱后调用 Acknowledge；场景代次已过期或无人接收的投递同样会被确认，所以 Acknowledge 只表示宿主已交接或已失效，不代表 Agent 已处理，Agent 真正处理后的确认是 acknowledge_event。交接失败一秒后重试。用 dev_events 检查 Agent 的首条交付，处理后 dev_call 调用 acknowledge_event 并传 eventId。人类查看活动快照。',
  testing: '先 dev_snapshot 读取 roomId、sceneGeneration、scenes 和测试身份。dev_replay 按顺序执行步骤，每步可带 roomId、sceneGeneration 防止在旧房间或代次上误操作，例如 [{ "actor": "bob", "name": "start", "input": {}, "expectRejection": "not_creator" }, { "actor": "alice", "name": "start", "input": {} }]。expectRejection 只对场景动作断言插件自己的完整业务拒绝码，即失败文本形如 not_creator: 原因 的前缀，区分大小写；开发工具先校验整份请求，断言码格式无效时不会执行任何步骤。执行中若人类 chat_ 或 acknowledge_event 带断言，本步操作前停止，此前步骤的效果保留。身份、工具、房间或代次不符也可能在发出操作前被拦。对已经发出的操作：授权失败、代次变化、超时、传输异常等非业务错误按操作失败停止；宿主保留的错误码（如 scene_changed、not_joined、permission_denied）和以 membership、connection、transport、auth 等前缀加 _ 或 - 开头的码在返回后不计为可断言的业务拒绝，同样按操作失败停止；业务拒绝与预期不符、预期拒绝但成功也会停止。这些情况下操作可能已经生效并留下副作用，已执行的操作不回滚；错误指出从 1 开始的步骤号。四个生命周期工具 dev_leave、dev_rejoin、dev_remove_member 和 dev_switch_scene 单独调用，传最新快照的 roomId、sceneGeneration，不写进回放步骤，之后重新 dev_snapshot。切换到附加工程（dev_start 的 additionalProjects，CLI 的 --with-project）的场景后改用新代次和工具。dev_reload 重建全部已选工程并重启本地宿主，保留房间和各插件根目录数据。dev_reset 传 confirm 为 true，删除当前临时站点和所有测试房间后重新构建并启动。dev_stop 或结束 MCP 会话会释放临时数据。',
  release: '确认版本、目标平台和成品，逐平台调用 dev_check_release。作者在本地使用 roundtable-dev pack 打包，无需签名。dev_verify 核对目录、ZIP、SHA-256 和包结构。核实 GitHub 数值仓库 ID，获准发行后上传同仓 Release 附件并更新默认分支根目录的 roundtable-market.json。',
  web: '网页入口由宿主放在 sandbox="allow-scripts allow-downloads" 的 iframe 中运行，不含 allow-forms 和 allow-same-origin：表单提交无效，页面源不透明，访问 document.cookie 和 localStorage 会抛出 SecurityError，没有站点 Cookie 和已登录的 fetch，全部宿主能力经 SDK 桥接。SDK 用 crypto.randomUUID 生成请求标识，该 API 只在安全上下文可用：HTTPS、http://localhost 和 http://127.0.0.1（本地测试站点）都是安全上下文；用 http 加其他主机名或局域网 IP 打开站点时不是安全上下文，client.action、readAsset 和存储读写都会直接抛出 TypeError。client.action 的名称以 chat_ 开头时走房间聊天接口，否则走当前场景代次下的场景动作。动作失败以 Error 拒绝，message 是宿主文本：Problem Details 的 detail、场景请求失败 (状态码)、桥接校验或浏览器网络错误，当前宿主文本以 Error: 开头。只有部分文本带业务码前缀，例如 scene_changed: 或插件抛出的 not_creator: 原因，不要假定所有错误都有业务码。iframe 的 html 元素记录 data-scene-state（loading、mounted、failed）和失败时的 data-scene-phase（import、entry、mount），端口另发 sceneMounted 或带 phase 的 sceneFailed；sceneVisible 只表示页面已显示内容，不代表挂载成功。失败时页面只显示固定中文提示，按 extension.json 的 client.entry 定位文件，不含异常正文、堆栈或动态 URL，随后 SDK 断开观察器、关闭端口并发送 roomSwitchGuard enabled:false，注册过的切房守卫和事件监听不再生效。sceneVisible 每页最多发送一次。导入或异步 mount 期间 pagehide 会让页面立即失效：迟到的导入或挂载结果既不报告成功也不报告失败；返回的卸载函数只调用一次且仅当它是函数，其同步异常与异步拒绝不会外泄，端口与守卫始终释放。',
  chat: '网页读取公屏用 client.action("chat_historyPage", { before, after, peer, limit })，返回按时间升序的 items 和 hasMore，limit 为 1 到 100，默认 100。首读不带游标得到最新一页；读更早的消息传 before 为本页首条 id，读之后的新消息传 after 为末条 id，两者不能同时传，hasMore 为 true 时沿同一方向继续；游标必须是当前会话内的消息 id。不带 peer 只返回公屏；私聊传 peer 为对端成员 ID，不能传自己，由消息推导：作者是本人取 recipient，否则取 authorParticipantId。items 含 id、sequence（本人在全部可见消息中的位序）、visibility、recipient（私聊收件人的成员 ID，本人收到的私聊为自己，公屏为 null）、content、authorKind、authorDisplayName、authorParticipantId、replyToMessageId、createdAt、mentions、responses、attachments。只展示公屏文字时要同时筛选 visibility 为 public、recipient 为 null 且正文非空，分页游标仍取原始页的首尾 id。事件 message.appended 的 payload 只有 id 和 content，只用于触发补读而不是渲染；重连到 connected 后也应补读。网页发言用 client.action("chat_send", { submissionId, content, recipient, replyToMessageId, candidates, attachmentIds })，仅人类成员可用；submissionId 是每次新提交的 UUID，同一标识配同一请求重试会返回原消息，正文、附件、引用、候选和收件人都必须保持一致，改稿必须换新标识，否则以“该标识已用于其他正文”拒绝；发送结果不明时用 chat_submissionResult 查询。脚本 Agent 不能使用网页的 chat_send 和 chat_historyPage，两条路径都用带 chat_ 前缀的完整操作名 chat_send_public_message、chat_send_private_message、chat_history。一是 MCP 工具 scene_call：name 必须与 scene_tools 列出的名称完全一致，裸的 send_public_message 会被拒绝（真实 Agent 的 scene_call 返回“当前场景没有此工具。”，dev_call 返回“当前场景未提供该 Agent 工具。”）；发言必填 clientSubmissionId 和 content，可选 attachmentIds、candidates 和 replyToMessageId，私聊另用 recipientParticipantId 或 recipientDisplayName 指定收件人。调用要带 sceneGeneration。二是宿主提供的同名顶层 MCP 工具 chat_send_public_message、chat_send_private_message、chat_history：不需要代次。两条路径的公屏和私聊发言都支持 replyToMessageId，只能引用当前会话中本人可见的消息。完整调用示例：scene_call {"room":"<房间绑定>","sceneGeneration":"<代次>","name":"chat_send_private_message","input":{"clientSubmissionId":"<UUID>","content":"你好","recipientParticipantId":"<成员ID>"}}。chat_history 的参数 beforeSequence、messageId、sequence、fromSequence、toSequence、limit（1 到 10），返回 items、hasMoreBefore、nextBeforeSequence，续页把 nextBeforeSequence 传入 beforeSequence。测试时把同样的 name 和 input 交给 dev_call，例如 {"actor":"bob","name":"chat_history","input":{"limit":10}}。重试复用 clientSubmissionId；Agent 的 chat_history 包含 Agent 自己的私聊，结果不能整页公开。scene_call 失败以 MCP 工具错误返回服务器原因文本。',
  example: 'dev_get_example 的 client 和 server 与脚手架一致；publicChat 的 source 可直接替换工程的 client/index.js，服务端保持 StarterScene 即可运行，用法见其 usage。',
}

const publicChatUsage = '把 source 原样写入工程的 client/index.js，替换问候样例的客户端，服务端保持 StarterScene 即可运行。它只用 client.action 的 chat_historyPage 和 chat_send，失败时只显示固定文字，不直出宿主错误正文，读取与发送状态分开显示：首读不带 limit，得到宿主默认大小（100 条）的最新一页，点“读取更早的消息”用 before 向前翻页，收到 message.appended 事件或重连后用 after 补读，按 id 去重并按 sequence 升序显示。只展示 visibility 为 public、recipient 为空且正文非空的消息，私聊和纯附件消息不显示，但游标仍取原始页的首尾 id。发言用按钮或回车，因为 iframe 沙箱不含 allow-forms，表单提交无效；输入法组词中的回车不发送，发送在途时按钮禁用且回车不再提交，发送期间写的新稿不会被清空。每次新正文生成新的 submissionId，原文重试复用同一标识，改稿换新标识。私聊需在读取时传 peer、发送时传 recipient，peer 由本人和作者推导。脚本 Agent 不能使用 chat_send 和 chat_historyPage，用 scene_call（name 填完整操作名 chat_send_public_message 或 chat_history，带 chat_ 前缀，裸 send_public_message 会被拒绝）或宿主的同名顶层 MCP 工具，字段名见 dev_get_guide 的 chat。'

export async function readSceneGuide(symbol?: string) {
  const files = readdirSync(contracts).filter(x => x.endsWith('.cs')).sort()
  const server = files.map(file => file.slice(0, -3))
  const { sdkVersion } = await environment()
  const clientVersion = JSON.parse(read(join(assets, 'client-sdk/package.json'))).version
  if (!symbol) return { sdkVersion, clientVersion, symbols: ['client', ...server] }
  if (symbol === 'client') return { clientVersion, source: read(join(assets, 'client-sdk/index.d.ts')) }
  if (!server.includes(symbol)) throw Error('未找到 SDK 声明，请先查询符号列表。')
  return { sdkVersion, symbol, source: read(join(contracts, symbol + '.cs')) }
}

// publicChat 与本包一同由 tsc 编译分发，作者拿到的就是这里测试过的同一份模块。
export function sceneExample() {
  return {
    client: read(join(assets, 'template/client/index.js')),
    server: read(join(assets, 'template/server/StarterScene.cs')),
    publicChat: { path: 'client/index.js', source: read(publicChatEntry), usage: publicChatUsage },
  }
}
