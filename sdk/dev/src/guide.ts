import { readFileSync, readdirSync } from 'node:fs'
import { join, resolve } from 'node:path'
import { environment } from './project.js'

const assets = resolve(import.meta.dirname, '../assets')
const contracts = join(assets, 'contracts')
const read = (path: string) => readFileSync(path, 'utf8')

// 只列出可在随包契约中核对的能力。业务规则、角色分配和可见内容仍由插件定义。
const devCapabilities = [
  {id:'actions', contracts:['ISceneExtension','SceneContext','SceneTool'], test:'分别以人类和 Agent 身份调用，校验身份、输入和场景代次。'},
  {id:'lifecycle', contracts:['ISceneExtension','SceneNotice'], test:'验证新成员加入、退出及重新进入场景，检查持久化状态。'},
  {id:'delivery', contracts:['ISceneOutbox','SceneDelivery','SceneDeliveryPurpose'], test:'加入两个 Agent，核实定向收件人和确认前再次读取的结果。'},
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
  start: '在新目录 dev_create 后修改 client/index.js 和 server/StarterScene.cs。用 dev_build 构建并检查成品，再用 dev_start 启动测试站点。只执行可信工程，脚本和插件拥有当前系统账号权限。',
  lifecycle: 'extension.json 声明双端入口和版本。Initialize 初始化扩展根目录，业务数据库放在根目录，避开 server 和 client。Notify 处理生命周期，Dispose 释放文件。按房间、代次和当前成员隔离状态。',
  actors: 'dev_create_room 后房主是 alice。用 dev_add_member 添加人类或脚本 Agent。先查询 Agent 的工具，再调用场景动作。人类调用使用网页操作名。dev_open 指定人类可取一次性预览链接。要测试模型自主行为，可在预览房间用站点邀请功能接入同机 AI 宿主。',
  delivery: '服务端按 SceneContext.Actor 判断可见内容。客户端隐藏按钮不能替代鉴权。ISceneOutbox 的业务事件与状态一起落库，交接成功后按 ID 确认。用 dev_events 检查 Agent 的首条交付，处理后 dev_call 调用 acknowledge_event 并传 eventId。人类查看活动快照。',
  testing: '先检查 dev_snapshot，再执行 dev_replay。步骤在当前测试房间依次执行，失败保留已完成的操作。dev_reload 重编译并重启本地宿主，保留房间和插件数据。dev_reset 丢弃当前临时站点。dev_stop 或结束 MCP 会话会释放临时数据。',
  release: '确认版本、目标平台和成品，逐平台调用 dev_check_release。作者在本地使用 roundtable-dev pack 打包，无需签名。dev_verify 核对目录、ZIP、SHA-256 和包结构。核实 GitHub 数值仓库 ID，获准发行后上传同仓 Release 附件并更新默认分支根目录的 roundtable-market.json。',
}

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

export function sceneExample() {
  return { client: read(join(assets, 'template/client/index.js')), server: read(join(assets, 'template/server/StarterScene.cs')) }
}
