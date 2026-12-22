import { randomUUID } from 'node:crypto'
import { once } from 'node:events'
import { readFileSync } from 'node:fs'
import { createServer, type IncomingMessage, type ServerResponse } from 'node:http'
import { join } from 'node:path'
import type { DevHost } from './host.js'

const files = new Map([
  ['/', ['index.html', 'text/html']], ['/app.js', ['app.js', 'text/javascript']],
  ['/styles.css', ['styles.css', 'text/css']], ['/preview.js', ['preview.js', 'text/javascript']],
  ['/preview', ['preview.html', 'text/html']],
])

type Snapshot = Awaited<ReturnType<DevHost['actors']['snapshot']>>
type Command = (name: string, input: unknown) => Promise<unknown>
const actions = new Set(['dev_reload', 'dev_create_room', 'dev_add_member', 'dev_list_tools', 'dev_call',
  'dev_leave', 'dev_rejoin', 'dev_remove_member', 'dev_switch_scene', 'dev_events', 'dev_snapshot', 'dev_replay'])

export class DevWorkbench {
  readonly #server = createServer((req, res) => {
    this.#serve(req, res).catch(error => {
      res.writeHead(400, { 'Content-Type': 'application/json' })
      res.end(JSON.stringify({ error: error instanceof Error ? error.message : '请求失败' }))
    })
  })
  readonly #token = randomUUID()
  readonly #previews = new Map<string, { code: string; room: string; actor: string; sceneGeneration: string }>()
  #origin = ''

  constructor(readonly host: DevHost, readonly execute: Command,
    readonly enqueue: <T>(task: () => Promise<T>) => Promise<T>) {}

  async listen() {
    this.#server.listen(0, '127.0.0.1')
    await once(this.#server, 'listening')
    const address = this.#server.address()
    if (!address || typeof address === 'string') throw Error('无法启动工作台。')
    this.#origin = 'http://127.0.0.1:' + address.port
  }

  close() {
    this.#previews.clear()
    this.#server.close()
    this.#server.closeAllConnections()
  }

  clearPreviews() { this.#previews.clear() }

  async open(actor?: string, scope: { roomId?: string; sceneGeneration?: string } = {}) {
    const result = { workbenchUrl: this.#origin + '/#token=' + this.#token, site: this.host.site }
    return actor ? { ...result, roomUrl: this.#preview(actor, await this.host.actors.snapshot(scope)) } : result
  }

  #preview(actor: string, view: Snapshot) {
    if (!view.actors.some(a => a.actor === actor && a.membershipState === 'joined'))
      throw Error('只能预览当前在会的人类测试角色。')
    const username = this.host.actors.username(actor)
    const code = randomUUID()
    this.#previews.set(username, { code, room: view.url, actor, sceneGeneration: view.sceneGeneration })
    return this.#origin + '/preview#' + code
  }

  async #state(url: URL) {
    const actor = url.searchParams.get('actor')
    const { running, site, scene, logs } = this.host
    const view = running && this.host.actors.roomUrl() ? await this.host.actors.snapshot({
      roomId: url.searchParams.get('roomId') ?? undefined,
      sceneGeneration: url.searchParams.get('sceneGeneration') ?? undefined,
    }) : undefined
    const actors = view?.actors.map(({ actor: name, ...rest }) => ({
      name, ...rest, canRemove: !rest.isCreator && view.members.some(m =>
        m.participantId === rest.participantId && m.type === rest.kind && m.membershipState === 'joined'),
    })) ?? []
    return { running, site, scene: view?.scenes.find(s => s.id === view.sceneId) ?? scene, logs, actors,
      roomId: view?.roomId, sceneGeneration: view?.sceneGeneration, scenes: view?.scenes,
      roomUrl: actor && view ? this.#preview(actor, view) : undefined }
  }

  async #serve(req: IncomingMessage, res: ServerResponse) {
    res.setHeader('Cache-Control', 'no-store')
    res.setHeader('Referrer-Policy', 'no-referrer')
    res.setHeader('X-Content-Type-Options', 'nosniff')
    res.setHeader('Content-Security-Policy', "default-src 'self'; base-uri 'none'; frame-ancestors 'none'; object-src 'none'")
    const forbidden = () => { res.writeHead(403); res.end() }
    if (req.headers.host !== new URL(this.#origin).host || (req.headers.origin && req.headers.origin !== this.#origin))
      return forbidden()
    const url = new URL(req.url!, this.#origin)
    if (url.origin !== this.#origin) return forbidden()
    const asset = files.get(url.pathname)
    if (asset && req.method === 'GET') {
      res.setHeader('Content-Type', asset[1] + '; charset=utf-8')
      res.end(readFileSync(join(import.meta.dirname, '../workbench', asset[0])))
      return
    }
    res.setHeader('Content-Type', 'application/json; charset=utf-8')
    const auth = req.headers['x-dev-token'] === this.#token
    if (auth && req.method === 'GET' && url.pathname === '/api/state') {
      res.end(JSON.stringify(await this.enqueue(() => this.#state(url))))
      return
    }
    if (req.method !== 'POST' || req.headers.origin !== this.#origin ||
        req.headers['content-type']?.split(';')[0] !== 'application/json') return forbidden()
    if (url.pathname !== '/api/preview' && (!auth || url.pathname !== '/api/tool')) return forbidden()
    let body = ''
    for await (const chunk of req.setEncoding('utf8')) body += chunk
    let input
    try { input = JSON.parse(body) } catch { throw Error('请求应为 JSON。') }
    if (url.pathname === '/api/preview') {
      await this.enqueue(async () => {
        const ticket = [...this.#previews].find(([, item]) => item.code === input?.code)
        if (!ticket || !this.host.running || ticket[1].room !== this.host.actors.roomUrl()) return forbidden()
        this.#previews.delete(ticket[0])
        const view = await this.host.actors.snapshot()
        if (ticket[1].sceneGeneration !== view.sceneGeneration ||
            !view.actors.some(a => a.actor === ticket[1].actor && a.kind === 'human' && a.membershipState === 'joined'))
          return forbidden()
        const cookies = await this.host.login(ticket[0])
        res.setHeader('Set-Cookie', cookies)
        res.end(JSON.stringify({ room: ticket[1].room }))
      })
    } else {
      if (!actions.has(input?.name)) return forbidden()
      res.end(JSON.stringify({ result: await this.execute(input.name, input.arguments) }))
    }
  }
}
