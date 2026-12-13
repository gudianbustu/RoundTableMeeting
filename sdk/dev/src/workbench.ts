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

type Command = (name: string, input: unknown) => Promise<unknown>
const actions = new Set(['dev_reload', 'dev_create_room', 'dev_add_member', 'dev_list_tools', 'dev_call',
  'dev_events', 'dev_snapshot', 'dev_replay'])

export class DevWorkbench {
  readonly #server = createServer((req, res) => {
    this.#serve(req, res).catch(error => {
      res.writeHead(400, { 'Content-Type': 'application/json' })
      res.end(JSON.stringify({ error: error instanceof Error ? error.message : '请求失败' }))
    })
  })
  readonly #token = randomUUID()
  readonly #previews = new Map<string, { code: string, room: string }>()
  #origin = ''

  constructor(readonly host: DevHost, readonly execute: Command) {}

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

  open(actor?: string) {
    const result = { workbenchUrl: this.#origin + '/#token=' + this.#token, site: this.host.site }
    return actor ? { ...result, roomUrl: this.#preview(actor) } : result
  }

  #preview(actor: string) {
    const room = this.host.actors.roomUrl()
    if (!room) throw Error('请先创建房间。')
    const username = this.host.actors.username(actor)
    const code = randomUUID()
    this.#previews.set(username, { code, room })
    return this.#origin + '/preview#' + code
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
      const actor = url.searchParams.get('actor')
      const { running, site, scene, logs } = this.host
      const room = running ? this.host.actors.roomUrl() : undefined
      res.end(JSON.stringify({ running, site, scene, logs, actors: running ? this.host.actors.actorNames() : [],
        roomId: room?.split('/').at(-1), roomUrl: actor && room ? this.#preview(actor) : undefined }))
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
      const ticket = [...this.#previews].find(([, item]) => item.code === input?.code)
      if (!ticket || ticket[1].room !== this.host.actors.roomUrl()) return forbidden()
      this.#previews.delete(ticket[0])
      const cookies = await this.host.login(ticket[0])
      res.setHeader('Set-Cookie', cookies)
      res.end(JSON.stringify({ room: ticket[1].room }))
    } else {
      if (!actions.has(input?.name)) return forbidden()
      res.end(JSON.stringify({ result: await this.execute(input.name, input.arguments) }))
    }
  }
}
