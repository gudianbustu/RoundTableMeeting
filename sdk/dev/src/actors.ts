import { randomUUID } from 'node:crypto'
import { request, type IncomingMessage } from 'node:http'
import { createInterface } from 'node:readline'

type Fields = Record<string, unknown>
type Kind = 'human' | 'agent'
type Participant = { participantId: string; displayName: string }
type Actor = Participant & { actor: string; kind: Kind }
type Human = Actor & { kind: 'human'; username: string; cookie: string }
type Agent = Actor & { kind: 'agent'; handle: string; session: string }
type Member = Participant & { type: string; online: boolean; membershipState: string }
type Room = { id: string; name: string; code: string; owner: Human }
type Meeting = { meetingId: string; name: string; currentParticipant: Participant }
type Tool = { name: string; description: string; inputSchema: Fields }
type Step = { actor: string; name: string; input: Fields }

// Use a literal loopback address. Do not follow redirects or inherit a proxy for local credentials.
function localOrigin(site: string) {
  const url = new URL(site)
  if (url.origin !== site.replace(/\/$/, '') || url.protocol !== 'http:' || url.hostname !== '127.0.0.1' || !url.port)
    throw new Error('测试站点须使用显式端口的本机 127.0.0.1 地址。')
  return url.origin
}

function parse(text: string): unknown {
  try { return text ? JSON.parse(text) : null }
  catch { throw new Error('测试站点未返回合法的 JSON。') }
}

function describe({ actor, kind, participantId, displayName }: Actor) {
  return { actor, kind, participantId, displayName }
}

/** One isolated site. Human requests carry each user's cookie, scripted agents have their own MCP binding. */
export class Actors {
  readonly #site: string
  readonly #password: string
  readonly #sceneId: string
  readonly #actors = new Map<string, Human | Agent>()
  #room?: Room

  constructor(site: string, password: string, sceneId: string) {
    this.#site = localOrigin(site)
    this.#password = password
    this.#sceneId = sceneId
  }

  #current() {
    if (!this.#room) throw new Error('请先创建测试房间。')
    return this.#room
  }

  #member(actor: string) {
    const member = this.#actors.get(actor)
    if (!member) throw new Error('未找到该测试角色，请从当前房间选择。')
    return member
  }

  actorNames() {
    return Array.from(this.#actors.values(), ({ actor: name, kind }) => ({ name, kind }))
  }

  roomUrl() {
    return this.#room && this.#site + '/meetings/' + this.#room.id
  }

  username(actor: string) {
    const member = this.#member(actor)
    if (member.kind !== 'human') throw new Error('仅人类测试角色可以登录网页。')
    return member.username
  }

  // Transfer tickets, cookies and private MCP bindings must stay out of tool output and errors.
  #public<T>(value: T): T {
    const secrets = [this.#password, this.#room?.code]
    for (const member of this.#actors.values()) {
      if (member.kind === 'agent') secrets.push(member.handle, member.session)
      else for (const cookie of member.cookie.split('; ')) secrets.push(cookie.slice(cookie.indexOf('=') + 1))
    }
    return JSON.parse(JSON.stringify(value, (key, item) => {
      if (/^(authorization|cookie|set-cookie|password|signedTicket|meetingCode|bearerToken|accessToken|refreshToken|privateKey|mcp-session-id)$/i.test(key))
        return '[已隐藏]'
      if (typeof item !== 'string') return item
      for (const secret of secrets) if (secret) item = item.replaceAll(secret, '[已隐藏]')
      return item.replace(/\/agent\/invite\?[^\s"<>]*/gi, '/agent/invite?[已隐藏]')
    })) as T
  }

  async #send(path: string, body?: Fields, extra?: Record<string, string>): Promise<IncomingMessage> {
    const headers = { Origin: this.#site, ...(body && { 'Content-Type': 'application/json' }), ...extra }
    const response = await new Promise<IncomingMessage>((resolve, reject) => {
      const req = request(this.#site + path, { method: body ? 'POST' : 'GET', headers, agent: false }, resolve)
      req.on('error', () => reject(new Error('无法连接本地测试站点。')))
      req.end(body && JSON.stringify(body))
    })
    const status = response.statusCode!
    if (status >= 200 && status < 300) return response
    const message = '本地测试请求失败（HTTP ' + status + '）'
    if (status < 400 || !response.headers['content-type']?.includes('json')) {
      response.destroy()
      throw new Error(message)
    }
    const problem = await this.#json<{ code?: string; detail?: string }>(response)
    const code = problem?.code && /^[a-z_]+$/.test(problem.code) ? problem.code : ''
    const detail = path.startsWith('/api/rooms/') ? problem?.detail : undefined
    throw new Error(this.#public(message + (detail || code || '')))
  }

  async #json<T>(response: IncomingMessage): Promise<T> {
    let body = ''
    for await (const chunk of response.setEncoding('utf8')) body += chunk
    return parse(body) as T
  }

  async #web<T>(user: Human, path: string, body?: Fields, version?: string) {
    return this.#json<T>(await this.#send(path, body, {
      Cookie: user.cookie, ...(version && { 'X-Scene-Version': version }),
    }))
  }

  async #login(username: string) {
    const response = await this.#send('/api/auth/login', { username, password: this.#password })
    response.resume()
    const cookie = response.headers['set-cookie']?.map(line => line.split(';')[0]).join('; ')
    if (!cookie) throw new Error('未能取得本地测试账号的登录状态。')
    return cookie
  }

  async createRoom(name: string) {
    const owner: Human = { actor: 'alice', kind: 'human', participantId: '', displayName: '',
      username: 'alice', cookie: await this.#login('alice') }
    const created = await this.#web<{ meeting: Meeting; invitation: { meetingCode: string } }>(
      owner, '/api/meetings', { creationRequestId: randomUUID(), name, sceneId: this.#sceneId })
    const { meetingId: id, currentParticipant } = created.meeting
    owner.participantId = currentParticipant.participantId
    owner.displayName = currentParticipant.displayName
    await this.close()
    this.#room = { id, name: created.meeting.name, code: created.invitation.meetingCode, owner }
    this.#actors.set(owner.actor, owner)
    return this.snapshot()
  }

  async addMember(kind: Kind, name: string) {
    const { id, owner, code } = this.#current()
    const actor = name.trim()
    if (!actor || [...this.#actors.keys()].some(key => key.toLowerCase() === actor.toLowerCase()))
      throw new Error('测试角色名称不能为空或重复。')
    let member: Human | Agent
    if (kind === 'human') {
      const bob = actor.toLowerCase() === 'bob'
      const username = bob ? 'bob' : 'dev' + randomUUID().replaceAll('-', '')
      if (!bob) await this.#json(await this.#send('/api/auth/register', { username, password: this.#password }))
      const human: Human = { actor, kind, username, cookie: await this.#login(username), participantId: '', displayName: '' }
      const { currentParticipant } = await this.#web<Meeting>(human, '/api/meetings/join', { meetingCode: code, displayName: actor })
      human.participantId = currentParticipant.participantId
      human.displayName = currentParticipant.displayName
      member = human
    } else if (kind === 'agent') {
      const invite = await this.#web<{ signedTicket: string }>(owner, '/api/meetings/' + id + '/agent-invitations', {
        displayName: actor, avatarId: '/Avatars/' + encodeURIComponent('模型') + '/Claude.png',
      })
      const agent: Agent = { actor, kind, displayName: actor, participantId: '', handle: '', session: '' }
      await this.#initialize(agent)
      const admission = await this.#tool<{ room: string; participantId: string }>(agent, 'attend',
        { link: this.#site + '/agent/invite?t=' + encodeURIComponent(invite.signedTicket) })
      agent.handle = admission.room
      agent.participantId = admission.participantId
      member = agent
    } else throw new Error('测试角色类型必须是 human 或 agent。')
    this.#actors.set(actor, member)
    return describe(member)
  }

  // The host can return JSON or a finite SSE response to this JSON-RPC request.
  async #rpc(agent: Agent, method: string, params: Fields) {
    const id = randomUUID()
    const response = await this.#send('/mcp', { jsonrpc: '2.0', id, method, params }, {
      Accept: 'application/json, text/event-stream', ...(agent.session && { 'Mcp-Session-Id': agent.session }),
    })
    if (method === 'initialize') agent.session = String(response.headers['mcp-session-id'] ?? '')
    let value: unknown
    if (response.headers['content-type']?.includes('text/event-stream')) {
      try {
        for await (const line of createInterface({ input: response })) {
          if (!line.startsWith('data:')) continue
          const packet = parse(line.slice(5).trim()) as { id?: string } | null
          if (packet?.id === id) { value = packet; break }
        }
      } finally { response.destroy() }
    } else value = await this.#json(response)
    const packet = value as { id: string; result?: { isError?: boolean; content?: Array<{ text: string }> } }
    if (packet?.id !== id || !packet.result) throw new Error('本地 MCP 调用失败，操作 ' + method)
    return packet.result
  }

  async #initialize(agent: Agent) {
    agent.session = ''
    await this.#rpc(agent, 'initialize', {
      protocolVersion: '2025-06-18', capabilities: {}, clientInfo: { name: 'roundtable-dev', version: '1' },
    })
  }

  async #tool<T>(agent: Agent, name: string, args: Fields) {
    const result = await this.#rpc(agent, 'tools/call', { name, arguments: args })
    const text = result.content?.[0]?.text
    if (result.isError || text === undefined) {
      if (name === 'attend') throw new Error('脚本 Agent 无法加入测试房间，请检查角色名称和站点邀请码。')
      throw new Error(this.#public(text || '本地 MCP 操作失败。'))
    }
    try { return JSON.parse(text) as T }
    catch { return text as T }
  }

  async #status(human: Human) {
    const path = '/api/rooms/' + this.#current().id + '/scene'
    const status = await this.#web<{ id: string; generation: string; scenes: { id: string; version: string }[] }>(human, path)
    const scene = status.scenes.find(s => s.id === status.id)
    if (!scene || status.id !== this.#sceneId) throw new Error('测试房间未加载目标场景，请检查场景或重新创建房间。')
    return { sceneId: scene.id, sceneGeneration: status.generation, version: scene.version }
  }

  async tools(actor: string) {
    const member = this.#member(actor)
    const kind = member.kind
    if (member.kind === 'human') return { actor, kind, ...await this.#status(member), tools: [] as Tool[],
      hint: '人类通过场景网页接口操作。该接口不提供操作目录，请按前端 SDK 调用的名称和参数执行。' }
    const { sceneId, sceneGeneration, tools } = await this.#tool<{ sceneId: string; sceneGeneration: string; tools: Tool[] }>(
      member, 'scene_tools', { room: member.handle })
    if (sceneId !== this.#sceneId) throw new Error('测试房间已切换场景。')
    return this.#public({ actor, kind, sceneId, sceneGeneration, tools,
      hint: '脚本 Agent 使用真实 MCP 身份，不调用模型。处理事件后可用 acknowledge_event 和 eventId 确认。' })
  }

  async call(actor: string, name: string, input: Fields): Promise<unknown> {
    const member = this.#member(actor)
    if (!name || name === '.' || name === '..' || /[\/\\]/.test(name)) throw new Error('操作名应为单个名称。')
    if (member.kind === 'human') {
      const { sceneId, sceneGeneration, version } = await this.#status(member)
      const path = '/api/rooms/' + this.#current().id + '/scene/' + sceneId + '/' + sceneGeneration + '/' + encodeURIComponent(name)
      return this.#public(await this.#web(member, path, input, version))
    }
    const room = member.handle
    if (name === 'acknowledge_event')
      return this.#public(await this.#tool(member, name, { room, eventId: input.eventId }))
    const { sceneGeneration } = await this.tools(actor)
    return this.#public(await this.#tool(member, 'scene_call', { room, name, input, sceneGeneration }))
  }

  async events(actor: string) {
    const member = this.#member(actor)
    const kind = member.kind
    if (member.kind === 'human') {
      const { sceneGeneration } = await this.#status(member)
      const path = '/api/rooms/' + this.#current().id + '/scene/' + sceneGeneration + '/activities'
      const events = await this.#web<Fields[]>(member, path)
      return this.#public({ actor, kind, state: 'activities', events })
    }
    // The plugin stream emits a delivery immediately, or a mode frame when idle. Reading does not acknowledge it.
    const stream = await this.#send('/api/agent/plugin/events', { room: member.handle })
    try {
      for await (const line of createInterface({ input: stream })) {
        if (!line.trim()) continue
        const event = parse(line) as Fields & { state: string }
        if (event.state === 'mode') return { actor, kind, state: 'idle', events: [] }
        return this.#public({ actor, kind, state: event.state, events: [event] })
      }
      throw new Error('测试 Agent 的事件流已中断。')
    } finally { stream.destroy() }
  }

  async snapshot() {
    const { id: roomId, name, owner } = this.#current()
    const status = await this.#status(owner)
    const roster = await this.#web<{ members: Member[] }>(owner, '/api/rooms/' + roomId + '/scene/members')
    const members = roster.members.map(({ participantId, displayName, type, online, membershipState }) =>
      ({ participantId, displayName, type, online, membershipState }))
    const actors = Array.from(this.#actors.values(), describe)
    return this.#public({ roomId, name, url: this.roomUrl()!, ...status, actors, members })
  }

  async replay(steps: Step[]) {
    const results: { actor: string; name: string; result: unknown }[] = []
    for (const { actor, name, input } of steps) {
      try { results.push({ actor, name, result: await this.call(actor, name, input) }) }
      catch (error) {
        throw new Error('回放在第 ' + (results.length + 1) + ' 步停止，已执行的操作保留。' +
          (error instanceof Error ? error.message : '操作失败。'))
      }
    }
    return { completed: results.length, results }
  }

  async reconnect(site: string) {
    if (localOrigin(site) !== this.#site) throw new Error('重连必须使用原测试站点。')
    for (const member of this.#actors.values()) {
      if (member.kind === 'human') member.cookie = await this.#login(member.username)
      else {
        await this.#initialize(member)
        await this.tools(member.actor)
      }
    }
  }

  async close() {
    await Promise.allSettled(Array.from(this.#actors.values(), async member => {
      if (member.kind === 'agent') await this.#tool(member, 'leave', { room: member.handle })
    }))
    this.#actors.clear()
    this.#room = undefined
  }
}
