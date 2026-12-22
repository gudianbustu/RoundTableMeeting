import { randomUUID } from 'node:crypto'
import { request, type IncomingMessage } from 'node:http'
import { createInterface } from 'node:readline'

export type Fields = Record<string, unknown>
export type Binding = { handle: string; session: string }

export class Rejection extends Error {
  constructor(readonly code: string) { super('场景拒绝了操作，业务码 ' + code + '。') }
}

const reservedErrors = new Set([
  'scene_changed', 'scene_unavailable', 'invalid_room', 'not_joined', 'meeting_left', 'meeting_not_found',
  'meeting_deleting', 'meeting_deleted', 'meeting_busy', 'participant_not_found', 'invitation_changed',
  'inviter_mismatch', 'agent_online', 'new_transport_required', 'validation_failed', 'internal_error',
  'participant_removed', 'invalid_invitation', 'invalid_invitation_step', 'temporary_invitation_expired',
  'invalid_peer_response', 'invalid_peer_operation', 'invalid_site_url', 'site_requires_trust', 'rate_limited',
  'not_authenticated', 'not_authorized', 'permission_denied', 'access_denied', 'forbidden', 'unauthorized',
  'unauthenticated', 'bad_request', 'method_not_found', 'invalid_params', 'invalid_request', 'parse_error',
  'cancelled', 'canceled', 'timeout', 'timed_out', 'request_timeout', 'operation_timeout', 'gateway_timeout',
])

// Only action responses can carry an assertion. Keep host and transport failures out of the plugin namespace.
function businessError(detail: unknown) {
  const code = typeof detail === 'string' && /^([a-zA-Z][a-zA-Z0-9_-]*):[ \t]*\S/.exec(detail)?.[1]
  if (!code || reservedErrors.has(code.toLowerCase())) return
  if (/^(?:membership|connection|transport|peer|mcp|rpc|http|network|auth|protocol|session)[_-]/i.test(code)) return
  return new Rejection(code)
}

function parse(text: string): unknown {
  try { return text ? JSON.parse(text) : null }
  catch { throw new Error('测试站点未返回合法的 JSON。') }
}

async function json<T>(response: IncomingMessage): Promise<T> {
  let body = ''
  for await (const chunk of response.setEncoding('utf8')) body += chunk
  return parse(body) as T
}

// A per-site client. Never follow redirects or inherit a proxy for local credentials.
export class TestSite {
  readonly origin: string
  readonly #password: string
  readonly #secrets = new Set<string>()

  constructor(site: string, password: string) {
    const url = new URL(site)
    if (url.origin !== site.replace(/\/$/, '') || url.protocol !== 'http:' || url.hostname !== '127.0.0.1' || !url.port)
      throw new Error('测试站点须使用显式端口的本机 127.0.0.1 地址。')
    this.origin = url.origin
    this.#password = password
    this.remember(password)
  }

  remember(secret: string) {
    if (secret) this.#secrets.add(secret)
  }

  #redact(text: string) {
    for (const secret of this.#secrets) text = text.replaceAll(secret, '[已隐藏]')
    return text.replace(/\/agent\/invite\?[^\s"<>]*/gi, '/agent/invite?[已隐藏]')
  }

  public<T>(value: T): T {
    const result = JSON.stringify(value, (key, item) => {
      if (/^(authorization|cookie|set-cookie|password|signedTicket|meetingCode|bearerToken|accessToken|refreshToken|privateKey|mcp-session-id|roomHandle|token)$/i.test(key))
        return '[已隐藏]'
      if (typeof item === 'string') return this.#redact(item)
      if (item && typeof item === 'object' && !Array.isArray(item))
        return Object.fromEntries(Object.entries(item).map(([k, v]) => [this.#redact(k), v]))
      return item
    })
    return JSON.parse(result)
  }

  async #send(path: string, body?: Fields, extra?: Record<string, string>, action = false, put = false) {
    const headers = { Origin: this.origin, ...(body && { 'Content-Type': 'application/json' }), ...extra }
    const response = await new Promise<IncomingMessage>((resolve, reject) => {
      const req = request(this.origin + path, { method: put ? 'PUT' : body ? 'POST' : 'GET', headers, agent: false }, resolve)
      req.on('error', () => reject(new Error('无法连接本地测试站点。')))
      req.end(body && JSON.stringify(body))
    })
    const status = response.statusCode!
    if (status >= 200 && status < 300) return response
    if (action && status === 400 && response.headers['content-type']?.split(';')[0] === 'application/problem+json') {
      const problem = await json<Fields>(response)
      if (problem?.status === 400 && !('code' in problem || 'errors' in problem))
        this.#checkRejection(problem.detail)
    } else response.destroy()
    throw new Error('本地测试请求失败（HTTP ' + status + '）。')
  }

  #checkRejection(text: unknown) {
    const error = businessError(text)
    if (error && this.#redact(error.code) === error.code) throw error
  }

  async web<T>(user: { cookie: string }, path: string, body?: Fields, version?: string, put = false) {
    return json<T>(await this.#send(path, body, {
      Cookie: user.cookie, ...(version && { 'X-Scene-Version': version }),
    }, !!version, put))
  }

  async login(username: string) {
    const response = await this.#send('/api/auth/login', { username, password: this.#password })
    response.resume()
    const cookies = response.headers['set-cookie']?.map(line => line.split(';')[0])
    if (!cookies?.length) throw new Error('未能取得本地测试账号的登录状态。')
    for (const cookie of cookies) this.remember(cookie.slice(cookie.indexOf('=') + 1))
    return cookies.join('; ')
  }

  async register(username: string) {
    await json(await this.#send('/api/auth/register', { username, password: this.#password }))
  }

  // The host can return JSON or a finite SSE response to this JSON-RPC request.
  async #rpc(agent: Binding, method: string, params: Fields) {
    const id = randomUUID()
    const response = await this.#send('/mcp', { jsonrpc: '2.0', id, method, params }, {
      Accept: 'application/json, text/event-stream', ...(agent.session && { 'Mcp-Session-Id': agent.session }),
    })
    const media = response.headers['content-type']?.split(';')[0]
    if (response.statusCode !== 200 || (media !== 'application/json' && media !== 'text/event-stream')) {
      response.destroy()
      throw Error('本地 MCP 响应类型错误。')
    }
    if (method === 'initialize') {
      agent.session = String(response.headers['mcp-session-id'] ?? '')
      this.remember(agent.session)
    }
    let value: unknown
    if (media === 'text/event-stream') {
      try {
        let data: string[] = []
        for await (const line of createInterface({ input: response, crlfDelay: Infinity })) {
          if (line.startsWith('data:')) data.push(line.slice(5).trimStart())
          if (line || !data.length) continue
          const packet = parse(data.join('\n')) as { id?: string } | null
          if (packet?.id === id) { value = packet; break }
          data = []
        }
      } finally { response.destroy() }
    } else value = await json(response)
    const packet = value as { jsonrpc: string; id: string; error?: unknown; result?: {
      isError?: boolean; content?: Array<{ type: string; text: string }> } }
    if (packet?.jsonrpc !== '2.0' || packet.id !== id || 'error' in packet || !packet.result)
      throw new Error('本地 MCP 调用失败，操作 ' + method)
    return packet.result
  }

  async initialize(agent: Binding) {
    agent.session = ''
    const result = await this.#rpc(agent, 'initialize', {
      protocolVersion: '2025-06-18', capabilities: {}, clientInfo: { name: 'roundtable-dev', version: '1' },
    })
    if (result.isError) throw new Error('本地 MCP 初始化失败。')
  }

  async tool<T>(agent: Binding, name: string, args: Fields) {
    const result = await this.#rpc(agent, 'tools/call', { name, arguments: args })
    const first = Array.isArray(result.content) && result.content.length === 1 ? result.content[0] : undefined
    if (first?.type !== 'text' || typeof first.text !== 'string') throw new Error('本地 MCP 响应格式错误。')
    const text = first.text
    if (result.isError !== undefined && result.isError !== false) {
      if (name === 'attend') throw new Error('脚本 Agent 无法加入测试房间，请检查角色名称和站点邀请码。')
      const prefix = "An error occurred invoking '" + name + "': "
      if (result.isError === true && text.startsWith(prefix)) {
        const detail = text.slice(prefix.length)
        if (name === 'scene_call') this.#checkRejection(detail)
        if (['invalid_room', 'invitation_changed', 'membership_left', 'meeting_left', 'inviter_mismatch',
          'meeting_not_found', 'participant_removed', 'participant_not_found'].includes(detail))
          agent.handle = agent.session = ''
      }
      throw new Error('本地 MCP 操作失败，请核对身份、场景代次和操作参数。')
    }
    try { return JSON.parse(text) as T }
    catch { return text as T }
  }

  async events(handle: string) {
    const stream = await this.#send('/api/agent/plugin/events', { room: handle })
    try {
      for await (const line of createInterface({ input: stream })) {
        if (!line.trim()) continue
        const event = parse(line) as Fields & { state: string }
        if (event.state === 'mode') return { state: 'idle', events: [] }
        return { state: event.state, events: [event] }
      }
      throw new Error('测试 Agent 的事件流已中断。')
    } finally { stream.destroy() }
  }
}
