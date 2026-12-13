import assert from 'node:assert/strict'
import { once } from 'node:events'
import { createServer } from 'node:http'
import { test } from 'node:test'
import { Actors } from '../dist/actors.js'

async function localSite(t, handle) {
  const server = createServer(async (req, res) => {
    let data = ''
    for await (const chunk of req.setEncoding('utf8')) data += chunk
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
  const site = await localSite(t, (req, res, input) => {
    switch (req.url) {
      case '/api/auth/login':
        res.setHeader('Set-Cookie', 'auth=' + input.username + '-secret; HttpOnly')
        return {}
      case '/api/meetings':
        return { meeting: { meetingId: 'one', name: input.name, currentParticipant: { participantId: 'a', displayName: 'Alice' } },
          invitation: { meetingCode: 'code-secret' } }
      case '/api/meetings/join':
        return { currentParticipant: { participantId: 'b', displayName: input.displayName } }
      case '/api/rooms/one/scene/members': return { members: [] }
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
  const site = await localSite(t, (req, res, input) => {
    switch (req.url) {
      case '/api/auth/login':
        res.setHeader('Set-Cookie', 'auth=alice-secret; HttpOnly')
        return {}
      case '/api/meetings':
        return { meeting: { meetingId: 'one', name: input.name, currentParticipant: { participantId: 'a', displayName: 'Alice' } },
          invitation: { meetingCode: 'code-secret' } }
      case '/api/rooms/one/scene/members': return { members: [] }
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
          return reply({ room: 'binding-secret', participantId: 'robot' })
        }
        assert.equal(args.room, 'binding-secret')
        if (params.name === 'leave') return reply('left')
        if (params.name === 'scene_tools') return reply({ sceneId: 'demo', sceneGeneration: 'g', tools: [] })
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
