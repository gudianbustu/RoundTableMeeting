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
const action = { actor, name: text, input: z.record(z.string(), z.unknown()) }
const empty = {}
type Tool = { description: string; schema: z.ZodObject; readOnly: boolean; run(input: unknown): Promise<unknown> }
function devTool<S extends z.ZodRawShape>(description: string, shape: S, run: (args: z.output<z.ZodObject<S>>) => unknown, readOnly = false): Tool {
  const schema = z.strictObject(shape)
  return { description, schema, readOnly, async run(input) { return run(schema.parse(input)) } }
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
      dev_get_example: devTool('读取与脚手架一致的双端问候场景代码。', empty, sceneExample, true),
      dev_get_capabilities: devTool('列出本版本 SDK 的场景能力、对应契约和测试建议。', empty, () => checkSceneDesign(), true),
      dev_check_design: devTool('将设计所需的能力 ID 与 SDK 能力清单比对，返回未匹配项和测试建议。', {capabilities:z.array(text)}, a => checkSceneDesign(a.capabilities), true),
      dev_diagnose: devTool('检查 Node、.NET SDK、当前平台及工作区。', empty, async () => ({ workspace: this.workspace, ...await environment() }), true),
      dev_create: devTool('在空白位置创建独立场景工程。目录不能已存在。', {project: text, id: text, name: text},
        a => createProject(path(a.project), a.id, a.name)),
      dev_inspect: devTool('检查工程清单、入口声明与 SDK 版本。', {project}, a => inspectProject(path(a.project)), true),
      dev_build: devTool('执行可信工程的 build.mjs 并用市场校验器检查成品。', {project,platform},
        async a => buildProject(path(a.project), a.platform ?? (await environment()).platform)),
      dev_validate: devTool('检查现有构建目录、清单、目标平台和 SDK，不启动插件。', {project,platform}, validate, true),
      dev_check_release: devTool('检查当前平台成品并提供打包和发行指引，不读取私钥。', {project,platform},
        async a => ({ build: await validate(a), next: developerGuide.release }), true),
      dev_release_guide: devTool('获取作者本地打包和手动发布指引。', empty, () => developerGuide.release, true),
      dev_verify: devTool('校验工作区内已生成的发行目录及指定插件附件。', {directory: text,id:text}, a => verifyRelease(path(a.directory), a.id), true),
      dev_start: devTool('构建可信插件，在临时目录启动本地测试站点和工作台，执行本地代码。', {project}, a => this.start(path(a.project))),
      dev_stop: devTool('停止当前站点并清理本次测试的临时数据。', empty, async () => { await this.close(); return {stopped:true} }),
      dev_reset: devTool('删除当前临时站点和所有测试房间，重新构建并启动。', {confirm: z.literal(true)}, async () => {
        const root = host().root
        await this.close()
        return this.start(root)
      }),
      dev_open: devTool('取得私密工作台链接。指定人类角色获取一次性房间预览链接，同一浏览器会切换登录账号。', {actor:actor.optional()}, a => {
        host()
        return this.#board!.open(a.actor)
      }),
      dev_logs: devTool('查看本次加载状态与宿主诊断类别。', empty, () => ({running:host().running, logs:[...host().logs]}), true),
      dev_reload: devTool('构建可信工程并重启本地测试宿主，保留房间和插件根目录数据。', empty, async () => {
        await host().reload()
        return { scene:host().scene, running:host().running }
      }),
      dev_create_room: devTool('以 alice 创建并切换到新测试房间。', {name:text}, a => host().actors.createRoom(a.name)),
      dev_add_member: devTool('添加人类或脚本 Agent，脚本不调用模型。', {kind:z.enum(['human','agent']),name:text}, a => host().actors.addMember(a.kind,a.name)),
      dev_list_tools: devTool('查看 Agent 在当前代次可用的工具。人类网页操作没有枚举接口。', {actor}, a => host().actors.tools(a.actor), true),
      dev_call: devTool('按测试身份执行一次场景动作或显式确认 Agent 事件。', action, a => host().actors.call(a.actor,a.name,a.input)),
      dev_events: devTool('查看首个待交付的 Agent 事件或人类活动快照，不自动确认。', {actor}, a => host().actors.events(a.actor)),
      dev_snapshot: devTool('查询当前测试房间、场景代次、版本和成员。', empty, () => host().actors.snapshot(), true),
      dev_replay: devTool('依次执行测试操作。失败时停止，保留已执行的操作。', {steps:z.array(z.strictObject(action))}, a => host().actors.replay(a.steps)),
    }
  }

  async start(root: string) {
    if (this.#host) throw Error('已有测试站点，请先停止或重载。')
    const host = new DevHost(root)
    await host.start()
    const board = new DevWorkbench(host, (name, args) => this.execute(name, args))
    try { await board.listen() }
    catch (error) { await host.close(); throw error }
    this.#host = host
    this.#board = board
    return { ...board.open(), scene: host.scene }
  }

  execute(name: string, input: unknown) {
    const next = this.#queue.then(() => {
      if (!Object.hasOwn(this.tools, name)) throw Error('未知开发工具。')
      return this.tools[name].run(input)
    })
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
