import assert from 'node:assert/strict'
import { once } from 'node:events'
import { createServer } from 'node:http'
import { test } from 'node:test'
import { Actors } from '../dist/actors.js'

const alice = { participantId: 'a', displayName: 'Alice', type: 'human', isCreator: true, membershipState: 'joined' }
const scope = { roomId: 'one', sceneGeneration: 'g' }
const status = { id: 'demo', generation: 'g', scenes: [{ id: 'demo', version: '2.0.0' }] }

async function localSite(t, handle) {
  const server = createServer(async (req, res) => {
    let data = ''
    for await (const chunk of req.setEncoding('utf8')) data += chunk
    res.setHeader('Content-Type', 'application/json')
    const result = handle(req, res, data && JSON.parse(data))
    if (result !== undefined) res.end(JSON.stringify(result))
  }).listen(0, '127.0.0.1')
  await once(server, 'listening')
  t.after(() => { server.closeAllConnections(); server.close() })
  return 'http://127.0.0.1:' + server.address().port
}

test('测试角色仅连接指定的本机站点，登录请求不跟随跳转', async t => {
  for (const address of ['https://external.invalid', 'http://127.0.0.1:9000@external.invalid', 'http://127.0.0.1:9000/mcp'])
    assert.throws(() => new Actors(address, 'secret', 'demo'), /127\.0\.0\.1/)
  let received = false
  const other = await localSite(t, () => { received = true; return {} })
  const site = await localSite(t, (_, res) => {
    res.writeHead(307, { Location: other })
    res.end()
  })
  const actors = new Actors(site, 'secret', 'demo')
  assert.equal(actors.roomUrl(), undefined)
  await assert.rejects(actors.createRoom('房间'), /HTTP 307/)
  await assert.rejects(actors.reconnect(other), /原测试站点/)
  assert.equal(received, false)
})

test('网页角色隔离 Cookie，回放失败停在对应步骤，输出隐藏私有凭据', async t => {
  const calls = []
  const members = [alice]
  const site = await localSite(t, (req, res, input) => {
    switch (req.url) {
      case '/api/auth/login':
        res.setHeader('Set-Cookie', 'auth=' + input.username + '-secret; HttpOnly')
        return {}
      case '/api/meetings':
        return { meeting: { meetingId: 'one', name: input.name, currentParticipant: { participantId: 'a', displayName: 'Alice' } },
          invitation: { meetingCode: 'code-secret' } }
      case '/api/meetings/join':
        members.push({ participantId: 'b', displayName: input.displayName, type: 'human', membershipState: 'joined' })
        return { meetingId: 'one', currentParticipant: members.at(-1) }
      case '/api/rooms/one/scene/members': return { members }
      case '/api/rooms/one/scene': return { id: 'demo', generation: 'g', scenes: [{ id: 'demo', version: '2.0.0' }] }
      case '/api/rooms/one/scene/demo/g/run':
        calls.push([req.headers.cookie, req.headers['x-scene-version']])
        return { ok: true, bearerToken: 'transfer-secret', message: 'password-secret alice-secret code-secret /agent/invite?t=invite-secret' }
      default: throw Error('意外请求 ' + req.url)
    }
  })
  const actors = new Actors(site, 'password-secret', 'demo')
  t.after(() => actors.close())
  const room = await actors.createRoom('房间')
  await actors.addMember('human', 'bob')
  await assert.rejects(actors.addMember('agent', 'Bob'), /重复/)
  assert.equal(actors.username('bob'), 'bob')
  assert.deepEqual((await actors.tools('bob')).tools, [])
  const one = { actor: 'alice', name: 'run', input: {} }
  const two = { ...one, actor: 'bob' }
  const result = await actors.replay([one, two])
  assert.equal(result.completed, 2)
  assert.equal(result.results[1].result.ok, true)
  assert.doesNotMatch(JSON.stringify([room, result, actors]), /secret/)
  assert.deepEqual(calls, [['auth=alice-secret', '2.0.0'], ['auth=bob-secret', '2.0.0']])
  await assert.rejects(actors.replay([one, { ...one, name: '../invalid' }, two]), /第 2 步/)
  assert.equal(calls.length, 3)
})

test('脚本 Agent 的私有绑定不会外泄，非阻塞读取保留待办，显式确认后才空闲', async t => {
  let pending = true
  const members = [alice]
  const site = await localSite(t, (req, res, input) => {
    switch (req.url) {
      case '/api/auth/login':
        res.setHeader('Set-Cookie', 'auth=alice-secret; HttpOnly')
        return {}
      case '/api/meetings':
        return { meeting: { meetingId: 'one', name: input.name, currentParticipant: { participantId: 'a', displayName: 'Alice' } },
          invitation: { meetingCode: 'code-secret' } }
      case '/api/rooms/one/scene/members': return { members }
      case '/api/rooms/one/scene': return { id: 'demo', generation: 'g', scenes: [{ id: 'demo', version: '1.0.0' }] }
      case '/api/meetings/one/agent-invitations': return { signedTicket: 'invite-secret' }
      case '/mcp': {
        assert.equal(req.headers.cookie, undefined)
        const { id, method, params } = input
        if (method === 'initialize') {
          res.setHeader('Mcp-Session-Id', 'session-secret')
          return { jsonrpc: '2.0', id, result: {} }
        }
        assert.equal(req.headers['mcp-session-id'], 'session-secret')
        const args = params.arguments
        const reply = value => {
          res.setHeader('Content-Type', 'text/event-stream')
          res.end('data: ' + JSON.stringify({ id, jsonrpc: '2.0', result: { content: [{ type: 'text', text: JSON.stringify(value) }] } }) + '\n\n')
        }
        if (params.name === 'attend') {
          assert.equal(args.link, site + '/agent/invite?t=invite-secret')
          members.push({ participantId: 'robot', displayName: 'Bot', type: 'agent', membershipState: 'joined' })
          return reply({ state: 'joined', room: 'binding-secret', participantId: 'robot' })
        }
        assert.equal(args.room, 'binding-secret')
        if (params.name === 'leave') return reply('left')
        if (params.name === 'scene_tools') return reply({ sceneId: 'demo', sceneGeneration: 'g', tools: [{ name: 'read' }] })
        if (params.name === 'acknowledge_event') {
          assert.equal(args.eventId, 'pending')
          pending = false
          return reply(true)
        }
        assert.equal(params.name, 'scene_call')
        assert.equal(args.sceneGeneration, 'g')
        return reply({ data: 'binding-secret session-secret' })
      }
      case '/api/agent/plugin/events':
        assert.equal(input.room, 'binding-secret')
        assert.equal(req.headers.cookie, undefined)
        // 模拟未关闭的推送流，读取首帧后必须能继续调用。
        res.write(JSON.stringify(pending
          ? { state: 'event', eventId: 'pending', purpose: 'ActionRequired' }
          : { state: 'mode', mode: 'wake' }) + '\n')
        return
      default: throw Error('意外请求 ' + req.url)
    }
  })
  const actors = new Actors(site, 'password-secret', 'demo')
  await actors.createRoom('房间')
  const member = await actors.addMember('agent', 'Bot')
  assert.throws(() => actors.username('Bot'), /人类/)
  const first = await actors.events('Bot')
  assert.equal(first.events[0].eventId, 'pending')
  assert.deepEqual(await actors.events('Bot'), first)
  const response = await actors.call('Bot', 'read', {})
  assert.doesNotMatch(JSON.stringify([member, first, response, actors]), /secret/)
  await actors.call('Bot', 'acknowledge_event', { eventId: first.events[0].eventId })
  assert.deepEqual((await actors.events('Bot')).events, [])
  await actors.close()
  assert.deepEqual(actors.actorNames(), [])
})

function fixture(t) {
  const robot = { participantId: 'r', displayName: 'Bot', type: 'agent', membershipState: 'joined' }
  const state = { members: [alice], admissions: 0, calls: [], response: '', failure: '', status: 400, prepare: false }
  const site = localSite(t, (req, res, body) => {
    switch (req.url) {
      case '/api/auth/login':
        res.setHeader('Set-Cookie', 'auth=alice-secret; HttpOnly')
        return {}
      case '/api/meetings':
        return { meeting: { meetingId: 'one', name: body.name, currentParticipant: alice },
          invitation: { meetingCode: 'code-secret' } }
      case '/api/rooms/one/scene/members': return { members: state.members }
      case '/api/rooms/one/scene': return status
      case '/api/meetings/one/agent-invitations': return { signedTicket: 'invite-secret' }
      case '/api/rooms/one/chat/send':
        state.calls.push('chat_send')
        return {}
      case '/api/rooms/one/scene/demo/g/run':
        state.calls.push('alice')
        if (!body.deny) return { result: 'private-secret' }
        if (state.failure === 'disconnect') { res.destroy(); return }
        res.writeHead(state.status, { 'Content-Type': 'application/problem+json' })
        return { status: state.status, detail: state.response, ...state.problem }
      case '/api/meetings/one/participants/r/remove':
        assert.equal(req.headers.cookie, 'auth=alice-secret')
        assert.ok(body.operationId)
        robot.membershipState = 'left'
        res.writeHead(204)
        res.end()
        return
      case '/mcp': {
        const { id, method, params } = body
        const reply = result => ({ jsonrpc: '2.0', id, result })
        const success = v => reply({ content: [{ type: 'text', text: JSON.stringify(v) }] })
        const reject = () => reply({ isError: true, content: [{ type: 'text', text:
          "An error occurred invoking 'scene_call': " + state.response }] })
        if (method === 'initialize') return reply({})
        if (params.name === 'attend') {
          state.admissions++
          if (state.failure === 'denied') return reject()
          robot.membershipState = 'joined'
          state.members = [alice, robot]
          if (state.failure === 'lost') { res.destroy(); return }
          return success({ state: 'joined', room: 'binding-secret-' + state.admissions,
            participantId: state.failure === 'changed' ? 'other' : 'r' })
        }
        assert.equal(params.arguments.room, 'binding-secret-' + state.admissions)
        if (params.name === 'leave') {
          robot.membershipState = 'left'
          return success('left')
        }
        if (params.name === 'scene_tools') return state.prepare ? reject() :
          success({ sceneId: 'demo', sceneGeneration: 'g', tools: [{ name: 'run' }] })
        if (params.name === 'acknowledge_event') {
          state.calls.push('acknowledge_event')
          return success(true)
        }
        assert.equal(params.name, 'scene_call')
        state.calls.push('Bot')
        if (state.failure === 'truncated') {
          res.setHeader('Content-Type', 'text/event-stream')
          res.end('data: ' + JSON.stringify(reject()) + '\n')
          return
        }
        if (state.failure === 'rpc') return { jsonrpc: '2.0', id, error: { code: -1, message: state.response } }
        if (params.arguments.input.deny) return reject()
        return success({ result: 'private-secret' })
      }
      default: throw Error('意外请求 ' + req.url)
    }
  })
  return site.then(async address => {
    const actors = new Actors(address, 'password-secret', 'demo')
    t.after(() => actors.close())
    await actors.createRoom('房间')
    await actors.addMember('agent', 'Bot')
    return { actors, state, address }
  })
}

test('只有实际动作返回精确业务拒绝码才继续，错误不带私密正文', async t => {
  const { actors, state } = await fixture(t)
  const ok = { actor: 'alice', name: 'run', input: {} }
  const deny = { ...ok, input: { deny: true, message: 'private-secret' }, expectRejection: 'not_creator' }
  for (const [actor, name] of [['alice', 'chat_send'], ['Bot', 'acknowledge_event']]) {
    state.calls = []
    await assert.rejects(actors.replay([ok, { ...deny, actor, name }, ok]), /第 2 步.*不支持.*未执行/)
    assert.deepEqual(state.calls, ['alice'])
  }
  const reason = 'not_creator: private-secret'
  for (const actor of ['alice','Bot']) {
    const step = { ...deny, actor }
    state.response = reason
    const result = await actors.replay([step, ok])
    assert.equal(result.completed, 2)
    assert.deepEqual(result.results[0], { actor, name: 'run', rejected: 'not_creator' })
    const fails = async (bad = step) => {
      state.calls = []
      await assert.rejects(actors.replay([ok, bad, ok]), e => {
        assert.match(e.message, /第 2 步.*保留/)
        assert.doesNotMatch(e.message, /secret/)
        return true
      })
      assert.ok(state.calls.length <= 2)
      assert.equal(state.calls[0], 'alice')
    }
    await fails({ ...step, input: {} })
    await assert.rejects(actors.replay([ok, { ...step, expectRejection: undefined }, ok]), e => {
      assert.match(e.message, /第 2 步.*场景返回业务拒绝/)
      assert.doesNotMatch(e.message, /预期|secret/)
      return true
    })
    await fails({ ...step, sceneGeneration: 'old' })
    await fails({ ...step, roomId: 'other' })
    await fails({ ...step, name: 'acknowledge_event' })
    for (const response of ['NOT_CREATOR: x','not_creator_more: x','error: not_creator: x','not_creator','not_creator: ']) {
      state.response = response
      await fails()
    }
    for (const code of ['scene_changed','invalid_room','membership_left','participant_removed','unauthorized','invalid_peer_response','peer_timeout','timeout']) {
      state.response = code + ': private-secret'
      await fails({ ...step, expectRejection: code })
    }
    state.response = reason
    if (actor === 'alice') {
      for (const status of [401,403,404,408,409,500,504]) {
        state.status = status
        await fails()
      }
      state.status = 400
      state.problem = { code: 'validation_failed' }
      await fails()
      state.failure = 'disconnect'
      await fails()
    } else {
      state.prepare = true
      await fails()
      state.prepare = false
      state.failure = 'rpc'
      await fails()
      state.failure = 'truncated'
      await fails()
    }
    state.failure = ''
  }
})

test('重连不替离会者入会，拒绝、响应丢失和错误成员 ID 都不能冒用旧 Agent', async t => {
  const { actors, state, address } = await fixture(t)
  await assert.rejects(actors.leave('alice', scope), /房主/)
  await assert.rejects(actors.remove('Bot', 'alice', scope), /房主/)
  await assert.rejects(actors.remove('alice', 'missing', scope), /未找到/)
  await assert.rejects(actors.leave('Bot', { ...scope, sceneGeneration: 'old' }), /代次/)
  await assert.rejects(actors.rejoin('Bot', scope), /离会/)
  await actors.leave('Bot', scope)
  await actors.reconnect(address)
  assert.equal(state.admissions, 1)
  await assert.rejects(actors.events('Bot'), /离会/)
  state.failure = 'denied'
  await assert.rejects(actors.rejoin('Bot', scope), /无法加入/)
  assert.equal((await actors.snapshot()).actors[1].membershipState, 'left')
  for (const failure of ['lost', 'changed']) {
    state.failure = failure
    await assert.rejects(actors.rejoin('Bot', scope))
    await actors.reconnect(address)
    const view = await actors.snapshot()
    assert.equal(view.actors[1].membershipState, 'unknown')
    assert.equal(view.members[1].membershipState, 'joined')
    await assert.rejects(actors.call('Bot', 'run', {}), /未确认.*dev_snapshot.*房主移出/)
    await actors.remove('alice', 'Bot', scope)
  }
  state.failure = ''
  await actors.rejoin('Bot', scope)
  await actors.call('Bot', 'run', {})
  assert.deepEqual(state.calls, ['Bot'])
})
