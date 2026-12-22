import { randomUUID } from 'node:crypto'
import { Rejection, TestSite, type Binding, type Fields } from './site.js'

type Kind = 'human' | 'agent'
type Participant = { participantId: string; displayName: string }
type Identity = Participant & { actor: string }
type Human = Identity & { kind: 'human'; username: string; cookie: string }
type Agent = Identity & Binding & { kind: 'agent' }
type Actor = Human | Agent
type Member = Participant & { type: Kind; online: boolean; membershipState: string; isCreator: boolean }
type Room = { id: string; name: string; code: string; owner: Human }
type Meeting = { meetingId: string; name: string; currentParticipant: Participant }
type Tool = { name: string; description: string; inputSchema: Fields }
type Scene = { id: string; name: string; version: string }
type Scope = { roomId: string; sceneGeneration: string }
type Step = Partial<Scope> & { actor: string; name: string; input: Fields; expectRejection?: string }
type View = Awaited<ReturnType<Actors['snapshot']>>

function checkScene(view: Scope, expected: Partial<Scope>) {
  if (expected.roomId !== undefined && expected.roomId !== view.roomId)
    throw Error('房间已变化，请重新读取快照。')
  if (expected.sceneGeneration !== undefined && expected.sceneGeneration !== view.sceneGeneration)
    throw Error('场景代次已变化，请重新读取快照。')
}

function sameName(a: string, b: string) {
  return a.normalize().toUpperCase() === b.normalize().toUpperCase()
}

/** Only this room's authenticated test identities may act. The roster also includes external members. */
export class Actors {
  readonly #site: TestSite
  readonly #sceneId: string
  readonly #actors = new Map<string, Actor>()
  #room?: Room

  constructor(site: string, password: string, sceneId: string) {
    this.#site = new TestSite(site, password)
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
    return this.#room && this.#site.origin + '/meetings/' + this.#room.id
  }

  username(actor: string) {
    const member = this.#member(actor)
    if (member.kind !== 'human') throw new Error('仅人类测试角色可以登录网页。')
    return member.username
  }

  async createRoom(name: string) {
    const owner: Human = { actor: 'alice', kind: 'human', participantId: '', displayName: '',
      username: 'alice', cookie: await this.#site.login('alice') }
    const created = await this.#site.web<{ meeting: Meeting; invitation: { meetingCode: string } }>(
      owner, '/api/meetings', { creationRequestId: randomUUID(), name, sceneId: this.#sceneId })
    const { meetingId: id, currentParticipant } = created.meeting
    owner.participantId = currentParticipant.participantId
    owner.displayName = currentParticipant.displayName
    await this.close()
    const code = created.invitation.meetingCode
    this.#site.remember(code)
    this.#room = { id, name: created.meeting.name, code, owner }
    this.#actors.set(owner.actor, owner)
    const view = await this.snapshot()
    this.#owner(view, owner.actor)
    if (view.sceneId !== this.#sceneId) throw Error('房间未加载主场景。')
    return view
  }

  async #attend(actor: string, displayName: string, expectedId?: string): Promise<Agent> {
    const { id, owner } = this.#current()
    const agent: Agent = { actor, kind: 'agent', displayName, participantId: '', handle: '', session: '' }
    await this.#site.initialize(agent)
    const invite = await this.#site.web<{ signedTicket: string }>(owner, '/api/meetings/' + id + '/agent-invitations', {
      displayName, avatarId: '/Avatars/Dev/Agent.png',
    })
    this.#site.remember(invite.signedTicket)
    const admission = await this.#site.tool<{ state: string; room: string; participantId: string }>(agent, 'attend',
      { link: this.#site.origin + '/agent/invite?t=' + encodeURIComponent(invite.signedTicket) })
    this.#site.remember(admission?.room)
    if (admission?.state !== 'joined' || !admission.room || !admission.participantId ||
        (expectedId && admission.participantId !== expectedId))
      throw Error('无法确认原 Agent 身份，请核对房间成员。')
    agent.handle = admission.room
    agent.participantId = admission.participantId
    return agent
  }

  async addMember(kind: Kind, name: string, scope: Partial<Scope> = {}) {
    const { code } = this.#current()
    const actor = name.trim()
    const before = await this.snapshot(scope)
    if (!actor || before.actors.some(m => sameName(m.actor, actor)) || before.members.some(m => sameName(m.displayName, actor)))
      throw new Error('测试角色名称不能为空或重复，已有身份请使用重新加入。')
    let member: Actor
    if (kind === 'human') {
      const bob = actor.toLowerCase() === 'bob'
      const username = bob ? 'bob' : 'dev' + randomUUID().replaceAll('-', '')
      if (!bob) await this.#site.register(username)
      const cookie = await this.#site.login(username)
      const { currentParticipant, meetingId } = await this.#site.web<Meeting>({ cookie }, '/api/meetings/join',
        { meetingCode: code, displayName: actor })
      if (meetingId !== before.roomId || !currentParticipant?.participantId) throw Error('未确认人类成员身份。')
      member = { actor, kind, username, cookie, participantId: currentParticipant.participantId, displayName: currentParticipant.displayName }
    } else if (kind === 'agent') member = await this.#attend(actor, actor)
    else throw new Error('测试角色类型必须是 human 或 agent。')
    if (before.members.some(m => m.participantId === member.participantId))
      throw Error('站点返回已有成员，不能绑定为新测试角色。')
    this.#actors.set(actor, member)
    const after = await this.snapshot(before)
    this.#joined(after, actor)
    return after.actors.find(m => m.actor === actor)!
  }

  async #status(human: Human) {
    const path = '/api/rooms/' + this.#current().id + '/scene'
    const status = await this.#site.web<{ id: string; generation: string; scenes: Scene[] }>(human, path)
    const scenes = status.scenes.map(({ id, name, version }) => ({ id, name, version }))
    const scene = scenes.find(s => s.id === status.id)
    if (!scene?.version || !status.generation) throw Error('测试房间未加载当前场景。')
    return { sceneId: scene.id, sceneGeneration: status.generation, version: scene.version, scenes }
  }

  async snapshot(scope: Partial<Scope> = {}) {
    const { id: roomId, name, owner } = this.#current()
    const status = await this.#status(owner)
    checkScene({ roomId, ...status }, scope)
    const roster = await this.#site.web<{ members: Member[] }>(owner, '/api/rooms/' + roomId + '/scene/members')
    const members = roster.members.map(({ participantId, displayName, type, online, membershipState, isCreator }) =>
      ({ participantId, displayName, type, online, membershipState, isCreator }))
    const actors = Array.from(this.#actors.values(), member => {
      const { actor, kind, participantId } = member
      const match = members.find(m => m.participantId === participantId && m.type === kind)
      if (match) member.displayName = match.displayName
      if (kind === 'agent' && match?.membershipState === 'left') member.handle = member.session = ''
      const membershipState = match?.membershipState === 'left' ? 'left'
        : match?.membershipState === 'joined' && (kind === 'human' || member.handle) ? 'joined' : 'unknown'
      return { actor, kind, participantId, displayName: member.displayName, membershipState,
        online: match?.online ?? null, isCreator: match?.isCreator === true }
    })
    return this.#site.public({ roomId, name, url: this.roomUrl()!, ...status, actors, members })
  }

  #joined(view: View, actor: string) {
    const member = this.#member(actor)
    const state = view.actors.find(a => a.actor === actor)?.membershipState
    if (state === 'left') throw Error('测试身份已离会，请显式重新加入。')
    if (state !== 'joined')
      throw Error('测试身份未确认，请查看 dev_snapshot。若同一成员 ID 仍在会，可由房主移出后显式重新加入。')
    return member
  }

  #owner(view: View, actor: string) {
    const owner = this.#current().owner
    if (this.#joined(view, actor) !== owner || !view.actors.some(a => a.actor === actor && a.isCreator))
      throw Error('只有测试房主可以执行此操作。')
    return owner
  }

  async #afterMembership(scope: Scope, actor: string, state: 'joined' | 'left') {
    const view = await this.snapshot(scope)
    if (view.actors.find(a => a.actor === actor)?.membershipState !== state)
      throw Error('未能确认成员操作结果，请核对房间快照。')
    return view
  }

  async leave(actor: string, scope: Scope) {
    const before = await this.snapshot(scope)
    const member = this.#joined(before, actor)
    if (member === this.#current().owner) throw Error('房主不能离会。')
    if (member.kind === 'human')
      await this.#site.web(member, '/api/meetings/' + before.roomId + '/leave', { operationId: randomUUID() })
    else {
      const result = await this.#site.tool(member, 'leave', { room: member.handle })
      if (result !== 'left') throw Error('未能确认 Agent 离会，请读取快照。')
      member.handle = member.session = ''
    }
    return this.#afterMembership(scope, actor, 'left')
  }

  async rejoin(actor: string, scope: Scope) {
    const before = await this.snapshot(scope)
    const member = this.#member(actor)
    if (before.actors.find(a => a.actor === actor)?.membershipState !== 'left')
      throw Error('仅已离会的测试身份可重新加入。')
    if (member.kind === 'human')
      await this.#site.web(member, '/api/meetings/' + before.roomId + '/rejoin', {})
    else {
      // Keep the old seat on failure. A lost response is not evidence of a usable binding.
      const next = await this.#attend(actor, member.displayName, member.participantId)
      this.#actors.set(actor, next)
    }
    return this.#afterMembership(scope, actor, 'joined')
  }

  async remove(actor: string, target: string, scope: Scope) {
    const before = await this.snapshot(scope)
    const owner = this.#owner(before, actor)
    const member = this.#member(target)
    if (member === owner) throw Error('不能移出房主。')
    // A known seat may still be joined after a lost attend response, even without a usable handle.
    if (!before.members.some(m => m.participantId === member.participantId && m.type === member.kind &&
        !m.isCreator && m.membershipState === 'joined')) throw Error('目标成员不在会或身份未确认。')
    await this.#site.web(owner, '/api/meetings/' + before.roomId + '/participants/' + member.participantId + '/remove',
      { operationId: randomUUID() })
    if (member.kind === 'agent') member.handle = member.session = ''
    return this.#afterMembership(scope, target, 'left')
  }

  async switchScene(actor: string, sceneId: string, scope: Scope) {
    const before = await this.snapshot(scope)
    const owner = this.#owner(before, actor)
    if (before.sceneId === sceneId || !before.scenes.some(s => s.id === sceneId))
      throw Error('请选择已加载的其他场景。')
    await this.#site.web(owner, '/api/rooms/' + before.roomId + '/scene', { id: sceneId }, undefined, true)
    const view = await this.snapshot({ roomId: before.roomId })
    if (view.sceneId !== sceneId || view.sceneGeneration === before.sceneGeneration)
      throw Error('未能确认场景切换，请重新读取快照。')
    return view
  }

  async #agentTools(member: Agent, view: View) {
    const result = await this.#site.tool<{ sceneId: string; sceneGeneration: string; tools: Tool[] }>(
      member, 'scene_tools', { room: member.handle })
    if (result.sceneId !== view.sceneId || result.sceneGeneration !== view.sceneGeneration || !Array.isArray(result.tools))
      throw Error('Agent 的场景或代次与当前快照不一致。')
    return result.tools
  }

  async tools(actor: string, scope: Partial<Scope> = {}) {
    const view = await this.snapshot(scope)
    const member = this.#joined(view, actor)
    const { sceneId, sceneGeneration, version } = view
    if (member.kind === 'human') return { actor, kind: member.kind, sceneId, sceneGeneration, version, tools: [] as Tool[],
      hint: '人类通过场景网页接口操作。该接口不提供操作目录，请按前端 SDK 调用的名称和参数执行。' }
    return this.#site.public({ actor, kind: member.kind, sceneId, sceneGeneration, version,
      tools: await this.#agentTools(member, view),
      hint: '脚本 Agent 使用真实 MCP 身份，不调用模型。处理事件后可用 acknowledge_event 和 eventId 确认。' })
  }

  async call(actor: string, name: string, input: Fields, scope: Partial<Scope> = {}): Promise<unknown> {
    if (!name || name === '.' || name === '..' || /[\/\\]/.test(name)) throw new Error('操作名应为单个名称。')
    const view = await this.snapshot(scope)
    const member = this.#joined(view, actor)
    const { roomId, sceneId, sceneGeneration, version } = view
    if (member.kind === 'human') {
      if (!/^[A-Za-z0-9_-]+$/.test(name)) throw Error('网页操作名无效。')
      const base = '/api/rooms/' + roomId
      if (name.startsWith('chat_'))
        return this.#site.public(await this.#site.web(member, base + '/chat/' + name.slice(5), input))
      const path = base + '/scene/' + sceneId + '/' + sceneGeneration + '/' + name
      return this.#site.public(await this.#site.web(member, path, input, version))
    }
    const room = member.handle
    if (name === 'acknowledge_event')
      return this.#site.public(await this.#site.tool(member, name, { room, eventId: input.eventId }))
    const tools = await this.#agentTools(member, view)
    if (!tools.some(t => t.name === name)) throw Error('当前场景未提供该 Agent 工具。')
    return this.#site.public(await this.#site.tool(member, 'scene_call', { room, name, input, sceneGeneration }))
  }

  async events(actor: string, scope: Partial<Scope> = {}) {
    const view = await this.snapshot(scope)
    const member = this.#joined(view, actor)
    const kind = member.kind
    if (member.kind === 'human') {
      const path = '/api/rooms/' + view.roomId + '/scene/' + view.sceneGeneration + '/activities'
      const events = await this.#site.web<Fields[]>(member, path)
      return this.#site.public({ actor, kind, state: 'activities', events })
    }
    return this.#site.public({ actor, kind, ...await this.#site.events(member.handle) })
  }

  async replay(steps: Step[]) {
    const results: { actor: string; name: string; result?: unknown; rejected?: string }[] = []
    for (const step of steps) {
      const { actor, name, input, expectRejection } = step
      const stop = (reason: string) => Error('回放在第 ' + (results.length + 1) + ' 步停止，已执行的操作保留。' + reason)
      if (expectRejection !== undefined) {
        if (name === 'acknowledge_event' || (name.startsWith('chat_') && this.#actors.get(actor)?.kind === 'human'))
          throw stop('网页房间聊天和事件确认不支持业务拒绝断言，本步未执行。')
        if (!/^[A-Za-z][A-Za-z0-9_-]*$/.test(expectRejection)) throw stop('请指定完整的业务拒绝码。')
      }
      let result: unknown
      try { result = await this.call(actor, name, input, step) }
      catch (error) {
        if (!(error instanceof Rejection)) throw stop('操作失败，请检查身份、代次、工具和站点连接。')
        if (expectRejection === undefined) throw stop('场景返回业务拒绝。')
        if (error.code !== expectRejection) throw stop('业务拒绝与预期不符。')
        results.push({ actor, name, rejected: error.code })
        continue
      }
      if (expectRejection !== undefined) throw stop('预期业务拒绝，但操作成功。')
      results.push({ actor, name, result })
    }
    return this.#site.public({ completed: results.length, results })
  }

  async reconnect(site: string) {
    if (site.replace(/\/$/, '') !== this.#site.origin) throw new Error('重连必须使用原测试站点。')
    if (!this.#room) return
    const owner = this.#room.owner
    owner.cookie = await this.#site.login(owner.username)
    const view = await this.snapshot()
    this.#owner(view, owner.actor)
    for (const actor of view.actors) {
      if (actor.membershipState !== 'joined') continue
      const member = this.#member(actor.actor)
      if (member.kind === 'agent') {
        await this.#site.initialize(member)
        await this.#agentTools(member, view)
      } else if (member !== owner) member.cookie = await this.#site.login(member.username)
    }
  }

  async close() {
    await Promise.allSettled(Array.from(this.#actors.values(), async member => {
      if (member.kind === 'agent' && member.handle) await this.#site.tool(member, 'leave', { room: member.handle })
    }))
    this.#actors.clear()
    this.#room = undefined
  }
}
