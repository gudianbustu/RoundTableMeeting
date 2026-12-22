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
  readonly roots: readonly string[]
  readonly #password = randomBytes(24).toString('hex')
  #dir = ''
  #child?: ChildProcess
  #closed: Promise<void> = Promise.resolve()
  #builds: Build[] = []
  #actors?: Actors
  site = ''

  constructor(roots: readonly string[]) { this.roots = [...roots] }

  get running() { return Boolean(this.#child && this.site) }
  get scene() {
    if (!this.#builds.length) throw Error('请先启动测试站点。')
    const { id, name, version } = this.#builds[0]
    return { id, name, version }
  }
  get actors() {
    if (!this.#actors || !this.running) throw Error('测试站点未运行，请重新启动。')
    return this.#actors
  }

  async #build(platform: string) {
    const expected = await Promise.all(this.roots.map(root => inspectProject(root)))
    if (new Set(expected.map(p => p.id)).size !== expected.length) throw Error('调试工程的场景 ID 不能重复。')
    if (this.#builds.length && expected.some((p, i) => p.id !== this.#builds[i].id))
      throw Error('场景 ID 已改变，请启动新的测试环境。')
    const builds: Build[] = []
    for (const project of expected) {
      const build = await buildProject(project.root, platform)
      if (build.id !== project.id) throw Error('构建不能改变正在调试的场景 ID。')
      builds.push(build)
    }
    return builds
  }

  async #launch(builds: Build[]) {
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
    const view = await response.json() as { installed: Array<{ id: string; version: string; loaded: boolean }> }
    for (const build of builds) {
      if (!view.installed.some(x => x.id === build.id && x.version === build.version && x.loaded))
        throw Error('插件 ' + build.id + ' 未能加载指定版本，请检查服务端入口。')
    }
    for (const build of builds) this.logs.push('已加载 ' + build.id + ' ' + build.version)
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
    const builds = await this.#build(platform)
    this.#dir = mkdtempSync(join(tmpdir(), 'roundtable-dev-'))
    try {
      cpSync(resolve(import.meta.dirname, '../assets/host'), this.#dir, { recursive: true })
      installNativeAssets(runtime, this.#dir)
      // 模拟 Agent 邀请需要一个有效的公共头像，复用站点图标。
      const avatars = join(this.#dir, 'AvatarSeed', 'Dev')
      mkdirSync(avatars, { recursive: true })
      cpSync(join(this.#dir, 'wwwroot', 'roundtable-mark.png'), join(avatars, 'Agent.png'))
      this.#install(builds)
      await this.#launch(builds)
      this.#builds = builds
      this.#actors = new Actors(this.site, this.#password, builds[0].id)
    } catch (error) { await this.close(); throw error }
  }

  async #stop() {
    this.#child?.kill()
    await this.#closed
  }

  #install(builds: Build[], previous?: string) {
    for (const build of builds) {
      const target = join(this.#dir, 'extensions', build.id)
      cpSync(build.directory, target, { recursive: true })
      if (!previous) continue
      const old = join(previous, build.id)
      for (const item of readdirSync(old)) {
        if (['server', 'client', 'extension.json'].includes(item)) continue
        cpSync(join(old, item), join(target, item), { recursive: true })
      }
    }
  }

  async reload() {
    const old = this.#builds
    if (!old.length || !this.running) throw Error('请先启动测试站点。')
    const next = await this.#build(old[0].platform)
    const target = join(this.#dir, 'extensions')
    const backup = join(this.#dir, 'previous')
    await this.#stop()
    let moved = false
    try {
      renameSync(target, backup)
      moved = true
      this.#install(next, backup)
      await this.#launch(next)
      await this.actors.reconnect(this.site)
      this.#builds = next
    } catch (error) {
      await this.#stop()
      if (moved) {
        rmSync(target, { recursive: true, force: true })
        renameSync(backup, target)
      }
      try {
        await this.#launch(old)
        await this.actors.reconnect(this.site)
      } catch {
        await this.#stop()
        throw Error('重载失败，原宿主或身份未能恢复，请核对日志。')
      }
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
