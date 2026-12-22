import { isAbsolute, relative, resolve, sep } from 'node:path'
import { realpathSync } from 'node:fs'
import { z } from 'zod'
import { DevHost } from './host.js'
import { DevWorkbench } from './workbench.js'
import { buildProject, createProject, environment, inspectProject, validateProject, verifyRelease } from './project.js'
import { checkSceneDesign, developerGuide, readSceneGuide, sceneExample } from './guide.js'

const text = z.string().trim().min(1)
const actor = text.describe('当前测试角色名，房主为 alice')
const project = text.describe('工作区内的场景工程相对路径，默认当前目录').optional()
const platform = text.describe('目标 .NET RID，默认本机').optional()
const roomId = text.describe('dev_snapshot 返回的当前房间 ID')
const sceneGeneration = text.describe('dev_snapshot 返回的当前场景代次')
const scope = { roomId: roomId.optional(), sceneGeneration: sceneGeneration.optional() }
const lifecycle = { actor, roomId, sceneGeneration }
const expectRejection = z.string().regex(/^[A-Za-z][A-Za-z0-9_-]*$/).describe('精确业务拒绝码，区分大小写。人类 chat_ 操作和 acknowledge_event 不支持').optional()
const action = { ...scope, actor, name: text, input: z.record(z.string(), z.unknown()) }
const empty = {}
type Tool = { description: string; schema: z.ZodObject; readOnly: boolean; run(input: unknown): Promise<unknown> }
function devTool<S extends z.ZodRawShape>(description: string, shape: S, run: (args: z.output<z.ZodObject<S>>) => unknown, readOnly = false): Tool {
  const schema = z.strictObject(shape)
  return { description, schema, readOnly, async run(input) {
    const parsed = schema.safeParse(input)
    if (!parsed.success) throw Error('开发工具参数不符合契约，请检查工具字段和步骤。')
    return run(parsed.data)
  } }
}

export class DevSession {
  readonly workspace: string
  readonly tools: Record<string, Tool>
  #host?: DevHost
  #board?: DevWorkbench
  #queue = Promise.resolve()

  constructor(workspace: string) {
    this.workspace = realpathSync(workspace)
    const path = (value = '.') => {
      const target = resolve(this.workspace, value)
      const rest = relative(this.workspace, target)
      if (isAbsolute(value) || isAbsolute(rest) || rest === '..' || rest.startsWith('..' + sep))
        throw Error('请使用工作区内的相对路径。')
      return target
    }
    const host = () => {
      if (!this.#host) throw Error('请先用 dev_start 启动可信工程。')
      return this.#host
    }
    const validate = async (args: {project?: string; platform?: string}) =>
      validateProject(path(args.project), args.platform ?? (await environment()).platform)
    this.tools = {
      dev_get_guide: devTool('查询本地开发流程、身份、事件、测试与发布指引。', empty, () => developerGuide, true),
      dev_get_sdk: devTool('查询配套版本和符号列表，传 client 获取前端声明，传符号名获取 C# 契约。', {symbol: text.optional()}, a => readSceneGuide(a.symbol), true),
      dev_get_example: devTool('读取问候场景 client、server 和公屏示例 publicChat。', empty, sceneExample, true),
      dev_get_capabilities: devTool('列出本版本 SDK 的场景能力、对应契约和测试建议。', empty, () => checkSceneDesign(), true),
      dev_check_design: devTool('将设计所需的能力 ID 与 SDK 能力清单比对，返回未匹配项和测试建议。', {capabilities:z.array(text)}, a => checkSceneDesign(a.capabilities), true),
      dev_diagnose: devTool('检查 Node、.NET SDK、当前平台及工作区。', empty, async () => ({ workspace: this.workspace, ...await environment() }), true),
      dev_create: devTool('在空白位置创建独立场景工程。目录不能已存在。', {project: text, id: text, name: text},
        a => createProject(path(a.project), a.id, a.name)),
      dev_inspect: devTool('检查工程清单、入口声明与 SDK 版本和内容。', {project}, a => inspectProject(path(a.project)), true),
      dev_build: devTool('执行可信工程的 build.mjs，静态检查成品网页入口和市场包，不验证实际挂载。', {project,platform},
        async a => buildProject(path(a.project), a.platform ?? (await environment()).platform)),
      dev_validate: devTool('静态检查实际成品入口、清单、目标平台和 SDK，不执行网页模块。', {project,platform}, validate, true),
      dev_check_release: devTool('检查当前平台成品并提供打包和发行指引，不读取私钥。', {project,platform},
        async a => ({ build: await validate(a), next: developerGuide.release }), true),
      dev_release_guide: devTool('获取作者本地打包和手动发布指引。', empty, () => developerGuide.release, true),
      dev_verify: devTool('校验工作区内已生成的发行目录及指定插件附件。', {directory: text,id:text}, a => verifyRelease(path(a.directory), a.id), true),
      dev_start: devTool('构建主工程及明确指定的附加工程，启动临时站点和工作台。只选择可信工程，将执行本地代码。',
        {project, additionalProjects:z.array(text).describe('工作区内用于切场的其他可信工程相对路径').optional()},
        a => this.start([path(a.project), ...(a.additionalProjects ?? []).map(p => path(p))])),
      dev_stop: devTool('停止当前站点并清理本次测试的临时数据。', empty, async () => { await this.close(); return {stopped:true} }),
      dev_reset: devTool('删除当前临时站点和所有测试房间，重新构建并启动。', {confirm: z.literal(true)}, async () => {
        const roots = host().roots
        await this.close()
        return this.start(roots)
      }),
      dev_open: devTool('取得私密工作台链接。指定人类角色获取一次性房间预览链接，同一浏览器会切换登录账号。', {...scope, actor:actor.optional()}, a => {
        host()
        return this.#board!.open(a.actor, a)
      }),
      dev_logs: devTool('查看本次加载状态与宿主诊断类别。', empty, () => ({running:host().running, logs:[...host().logs]}), true),
      dev_reload: devTool('重建全部已选工程并重启临时宿主，保留房间和各插件根目录数据。', empty, async () => {
        const instance = host()
        await instance.reload()
        const view = instance.actors.roomUrl() ? await instance.actors.snapshot() : undefined
        const scene = view ? view.scenes.find(s => s.id === view.sceneId)! : instance.scene
        return { scene, running:instance.running }
      }),
      dev_create_room: devTool('以 alice 创建并切换到新测试房间。', {name:text}, a => host().actors.createRoom(a.name)),
      dev_add_member: devTool('添加新的人类或脚本 Agent，脚本不调用模型。', {...scope, kind:z.enum(['human','agent']),name:text},
        a => host().actors.addMember(a.kind,a.name,a)),
      dev_leave: devTool('本人离会，房主不能离会。由最新快照提供房间和代次。', lifecycle,
        a => host().actors.leave(a.actor,a)),
      dev_rejoin: devTool('显式以原成员身份重新加入，脚本 Agent 需重新签发邀请。', lifecycle,
        a => host().actors.rejoin(a.actor,a)),
      dev_remove_member: devTool('房主移出指定在会测试成员。绑定未确认时，先按快照核实原成员 ID。', {...lifecycle,target:text.describe('目标测试角色名')},
        a => host().actors.remove(a.actor,a.target,a)),
      dev_switch_scene: devTool('房主切换到快照 scenes 中的其他场景，成功后使用新代次和工具。', {...lifecycle,sceneId:text},
        a => host().actors.switchScene(a.actor,a.sceneId,a)),
      dev_list_tools: devTool('查看 Agent 在当前代次可用的工具。人类网页操作没有枚举接口。', {...scope,actor},
        a => host().actors.tools(a.actor,a), true),
      dev_call: devTool('按测试身份执行场景动作或显式确认 Agent 事件。可带房间和代次防止误操作。', action,
        a => host().actors.call(a.actor,a.name,a.input,a)),
      dev_events: devTool('读取人类活动快照，或同步脚本 Agent 监听状态并取首个待交付事件，不自动确认。', {...scope,actor},
        a => host().actors.events(a.actor,a)),
      dev_snapshot: devTool('读取当前场景、代次、版本、可切换场景和成员。按 participantId 对照 actors 与 members，unknown 表示身份未确认。', empty,
        () => host().actors.snapshot(), true),
      dev_replay: devTool('顺序执行。expectRejection 精确匹配场景动作的业务拒绝码。人类 chat_ 操作和事件确认带断言时不执行该步。其他失败或意外成功时停止，不回滚。',
        {steps:z.array(z.strictObject({...action,expectRejection}))}, a => host().actors.replay(a.steps)),
    }
  }

  async start(roots: readonly string[]) {
    if (this.#host) throw Error('已有测试站点，请先停止或重载。')
    const host = new DevHost(roots)
    await host.start()
    const board = new DevWorkbench(host, (name, args) => this.execute(name, args, host), task => this.#enqueue(task))
    try { await board.listen() }
    catch (error) { await host.close(); throw error }
    this.#host = host
    this.#board = board
    return { ...await board.open(), scene: host.scene }
  }

  execute(name: string, input: unknown, source?: DevHost) {
    return this.#enqueue(() => {
      if (source && source !== this.#host) throw Error('工作台所关联的测试站点已关闭。')
      if (!Object.hasOwn(this.tools, name)) throw Error('未知开发工具。')
      if (['dev_create_room', 'dev_leave', 'dev_rejoin', 'dev_remove_member', 'dev_switch_scene', 'dev_reload'].includes(name))
        this.#board?.clearPreviews()
      return this.tools[name].run(input)
    })
  }

  #enqueue<T>(task: () => Promise<T>) {
    const next = this.#queue.then(task)
    this.#queue = next.then(() => {}, () => {})
    return next
  }

  async close() {
    this.#board?.close()
    await this.#host?.close()
    this.#board = undefined
    this.#host = undefined
  }
}
