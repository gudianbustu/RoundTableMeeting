import { spawn, type ChildProcess } from 'node:child_process'
import { randomBytes } from 'node:crypto'
import { cpSync, existsSync, mkdirSync, mkdtempSync, readdirSync, renameSync, rmSync } from 'node:fs'
import { tmpdir } from 'node:os'
import { createServer } from 'node:net'
import { once } from 'node:events'
import { join, resolve } from 'node:path'
import { createInterface } from 'node:readline'
import { Actors } from './actors.js'
import { installNativeAssets, nativeRuntime } from './native.js'
import { buildProject, environment, inspectProject } from './project.js'

type Build = Awaited<ReturnType<typeof buildProject>>

// ASP.NET Core needs the browser origin before it starts accepting requests.
async function devLoopback() {
  const probe = createServer().listen(0, '127.0.0.1')
  await once(probe, 'listening')
  const addr = probe.address()
  await new Promise<void>(done => probe.close(() => done()))
  if (!addr || typeof addr === 'string') throw Error('无法取得本地端口。')
  return 'http://127.0.0.1:' + addr.port
}

// Do not inherit a developer's production connection strings, hosting URLs or authentication settings.
function devHostEnvironment(password: string) {
  const env: NodeJS.ProcessEnv = {}
  for (const [key, value] of Object.entries(process.env))
    if (/^(path|systemroot|windir|temp|tmp|home|userprofile|localappdata|appdata|lang|lc_all|dotnet_root(_x64|_arm64)?)$/i.test(key))
      env[key] = value
  return {
    ...env, Authentication__InitialAdminUsername: 'alice', Authentication__NewAccountInitialPassword: password,
    Authentication__SeedAccounts__0__Username: 'alice', Authentication__SeedAccounts__0__Nickname: 'Alice',
    Authentication__SeedAccounts__0__Password: password, Authentication__SeedAccounts__1__Username: 'bob',
    Authentication__SeedAccounts__1__Nickname: 'Bob', Authentication__SeedAccounts__1__Password: password,
    AllowedHosts: '127.0.0.1',
  }
}

export class DevHost {
  readonly logs: string[] = []
  readonly root: string
  readonly #password = randomBytes(24).toString('hex')
  #dir = ''
  #child?: ChildProcess
  #closed: Promise<void> = Promise.resolve()
  #build?: Build
  #actors?: Actors
  site = ''

  constructor(root: string) { this.root = root }

  get running() { return Boolean(this.#child && this.site) }
  get scene() {
    if (!this.#build) throw Error('请先启动测试站点。')
    const { id, name, version } = this.#build
    return { id, name, version }
  }
  get actors() {
    if (!this.#actors || !this.running) throw Error('测试站点未运行，请重新启动。')
    return this.#actors
  }

  async #launch(build: Build) {
    const site = this.site || await devLoopback()
    const child = spawn('dotnet', ['RoundTableMeeting.dll', '--urls', site], {
      cwd: this.#dir, env: { ...devHostEnvironment(this.#password), Authentication__AllowedOrigins__0: site },
      windowsHide: true, stdio: ['ignore', 'pipe', 'pipe'],
    })
    this.#child = child
    this.#closed = new Promise(done => child.once('close', () => { this.#child = undefined; done() }))
    const listening = await new Promise<string>((accept, reject) => {
      child.once('error', () => reject(Error('无法启动 dotnet，请检查 .NET 10 SDK。')))
      child.once('close', code => reject(Error('站点启动失败，进程退出码 ' + code + '。' + this.logs.at(-1))))
      for (const stream of [child.stdout, child.stderr]) {
        createInterface({ input: stream }).on('line', line => {
          let event: Record<string, unknown>
          try { event = JSON.parse(line) } catch { return }
          if (!event || typeof event !== 'object') return
          // 仅记录诊断类别，避免把请求体、认证信息、插件打印的任意文本转发给助手。
          const level = event['@l']
          if (level === 'Error' || level === 'Warning' || level === 'Fatal') {
            const category = String(event.SourceContext || event.ExceptionType || 'Host')
            if (/^[A-Za-z.0-9_]+$/.test(category)) this.logs.push(level + ' · ' + category)
          }
          const address = String(event.address ?? event.Address ?? '')
          if (event.SourceContext === 'Microsoft.Hosting.Lifetime' && address === site)
            accept(address)
        })
      }
    })
    this.site = listening
    const headers = { Origin: this.site, 'Content-Type': 'application/json' }
    const login = await this.login('alice')
    const cookie = login.map(x => x.split(';')[0]).join('; ')
    const response = await fetch(this.site + '/api/market', { headers: { ...headers, Cookie: cookie }, redirect: 'error' })
    if (!response.ok) throw Error('无法读取测试站点场景状态，HTTP ' + response.status)
    const view = await response.json() as { installed: Array<{ id: string; version: string; loaded: boolean }>; issues: Array<{id:string; message:string}> }
    if (!view.installed.some(x => x.id === build.id && x.version === build.version && x.loaded))
      throw Error(view.issues.find(x => x.id === build.id)?.message || '插件未能加载，请检查服务端入口。')
    this.logs.push('已加载 ' + build.id + ' ' + build.version)
  }

  async login(username: string) {
    if (!this.running) throw Error('测试站点未启动。')
    const response = await fetch(this.site + '/api/auth/login', { method: 'POST', redirect: 'error',
      headers: { Origin: this.site, 'Content-Type': 'application/json' },
      body: JSON.stringify({ username, password: this.#password }) })
    await response.body?.cancel()
    const cookies = response.headers.getSetCookie()
    if (!response.ok || !cookies.length) throw Error('测试账号登录失败，HTTP ' + response.status)
    return cookies
  }

  async start() {
    const { platform } = await environment()
    const runtime = nativeRuntime(platform)
    const build = await buildProject(this.root, platform)
    this.#dir = mkdtempSync(join(tmpdir(), 'roundtable-dev-'))
    try {
      cpSync(resolve(import.meta.dirname, '../assets/host'), this.#dir, { recursive: true })
      installNativeAssets(runtime, this.#dir)
      // 模拟 Agent 邀请需要一个有效的公共头像，复用站点图标。
      const avatars = join(this.#dir, 'AvatarSeed', 'Dev')
      mkdirSync(avatars, { recursive: true })
      cpSync(join(this.#dir, 'wwwroot', 'roundtable-mark.png'), join(avatars, 'Agent.png'))
      const target = join(this.#dir, 'extensions', build.id)
      mkdirSync(target, { recursive: true })
      cpSync(build.directory, target, { recursive: true })
      await this.#launch(build)
      this.#build = build
      this.#actors = new Actors(this.site, this.#password, build.id)
    } catch (error) { await this.close(); throw error }
  }

  async #stop() {
    this.#child?.kill()
    await this.#closed
  }

  async reload() {
    const old = this.#build
    if (!old || !this.running) throw Error('请先启动测试站点。')
    if ((await inspectProject(this.root)).id !== old.id) throw Error('场景 ID 已改变，请启动新的测试环境。')
    const next = await buildProject(this.root, old.platform)
    if (next.id !== old.id) throw Error('构建不能改变正在调试的场景 ID。')
    const target = join(this.#dir, 'extensions', old.id)
    const backup = join(this.#dir, 'previous')
    await this.#stop()
    let moved = false
    try {
      renameSync(target, backup)
      moved = true
      cpSync(next.directory, target, { recursive: true })
      for (const item of readdirSync(backup, { withFileTypes: true })) {
        if (['server', 'client', 'extension.json'].includes(item.name)) continue
        cpSync(join(backup, item.name), join(target, item.name), { recursive: true })
      }
      await this.#launch(next)
      await this.actors.reconnect(this.site)
      this.#build = next
    } catch (error) {
      await this.#stop()
      if (moved) {
        rmSync(target, { recursive: true, force: true })
        renameSync(backup, target)
      }
      await this.#launch(old)
      await this.actors.reconnect(this.site)
      this.logs.push('重载失败，已恢复原插件和业务数据。')
      throw error
    }
    rmSync(backup, { recursive: true, force: true })
  }

  async close() {
    if (this.running) await this.#actors?.close()
    await this.#stop()
    this.#actors = undefined
    this.site = ''
    if (this.#dir && existsSync(this.#dir)) rmSync(this.#dir, { recursive: true, force: true })
    this.#dir = ''
  }
}
