import test from 'node:test'
import assert from 'node:assert/strict'
import { mkdtempSync, readFileSync, writeFileSync, rmSync, existsSync } from 'node:fs'
import { execFileSync } from 'node:child_process'
import { tmpdir } from 'node:os'
import { join } from 'node:path'
import { Client } from '@modelcontextprotocol/sdk/client/index.js'
import { StdioClientTransport } from '@modelcontextprotocol/sdk/client/stdio.js'
import { currentPlatform } from '../dist/native.js'
import { addRejection, rejectionSteps } from './lifecycle.mjs'
import { installRelease } from './distribution.mjs'

// 仅用打包后安装的入口驱动开发工具。MCP 客户端属于测试进程。
test('独立 npm 安装、stdio、真实房间、重载与无签名打包', async t => {
  const work = mkdtempSync(join(tmpdir(), 'roundtable npm-'))
  const client = new Client({ name: 'roundtable-dev-smoke', version: '1' })
  t.after(async () => {
    // Windows cannot remove the working directory while the MCP child still uses it.
    await client.close()
    rmSync(work, { recursive: true, force: true })
  })
  const installed = installRelease(work, currentPlatform(), ['--include=optional'])
  const entry = join(installed, 'dist/cli.js')
  assert.equal(JSON.parse(readFileSync(join(installed, 'package.json'), 'utf8')).name, '@roundtablemeeting/dev')
  assert.match(readFileSync(join(installed, 'LICENSE'), 'utf8'), /MIT License/)
  assert.match(readFileSync(join(installed, 'assets/notices/web.md'), 'utf8'), /react/i)
  assert.ok(existsSync(join(installed, 'assets/notices/nuget/microsoft.data.sqlite.core')))
  const bin = join(work, 'node_modules/.bin/roundtable-dev' + (process.platform === 'win32' ? '.cmd' : ''))
  assert.ok(existsSync(bin))
  function cli(...args) {
    return JSON.parse(execFileSync(process.execPath, [entry, ...args], { cwd: work, encoding: 'utf8' }))
  }
  const transport = new StdioClientTransport({ command: process.execPath, args: [entry, 'mcp', '--workspace', work], cwd: work })
  await client.connect(transport)
  const run = async (name, args = {}, failure = false) => {
    const result = await client.callTool({name, arguments: args})
    const text = result.content[0].text
    assert.equal(!!result.isError, failure, name + (result.isError ? ': ' + text : ''))
    return failure ? text : JSON.parse(text)
  }
  const { tools } = await client.listTools()
  for (const tool of tools) {
    assert.doesNotMatch(tool.name, /(?:^|_)(?:keygen|key|sign|pack|publish)(?:_|$)/)
    assert(!Object.keys(tool.inputSchema.properties).some(key => /key|secret|password/i.test(key)))
  }
  assert.equal((await run('dev_diagnose')).platform, cli('doctor').platform)
  assert.match((await run('dev_get_sdk', {symbol:'ISceneExtension'})).source, /Initialize/)
  const guide = await run('dev_get_guide')
  assert.deepEqual(cli('guide'), guide)
  const guidance = Object.values(guide).join('\n')
  for (const term of [
    'additionalProjects', 'dev_leave', 'dev_rejoin', 'dev_remove_member', 'dev_switch_scene', 'expectRejection',
    'chat_historyPage', 'chat_send', 'submissionId', 'peer', 'beforeSequence', 'chat_send_public_message',
    'chat_send_private_message', 'clientSubmissionId', 'recipientParticipantId', 'message.appended',
    'allow-scripts', 'sceneVisible', 'sceneMounted', 'sceneFailed', 'data-scene-phase',
    'enter', 'exit', 'memberJoined', 'memberLeft', 'roomDeleted', 'agent.activity', 'EventId', 'Version',
    'Recipients', 'Acknowledge', 'acknowledge_event',
  ]) assert.ok(guidance.includes(term), '安装指南缺少 ' + term)
  const sdk = (await run('dev_get_sdk', {symbol:'client'})).source
  for (const term of ['SceneChatMessage', 'chat_historyPage', 'chat_send', 'submissionId', 'peer'])
    assert.ok(sdk.includes(term), '安装包前端声明缺少 ' + term)
  const example = await run('dev_get_example')
  assert.match(example.server, /greet/)
  assert.equal(example.publicChat.path, 'client/index.js')
  for (const term of ['chat_historyPage', 'chat_send', 'submissionId', 'message.appended'])
    assert.ok(example.publicChat.source.includes(term), '公屏示例缺少 ' + term)
  for (const name of ['dev_leave', 'dev_rejoin', 'dev_remove_member', 'dev_switch_scene']) {
    const tool = tools.find(t => t.name === name)
    assert.equal(tool.annotations.readOnlyHint, false)
    for (const field of ['roomId', 'sceneGeneration', 'actor']) assert.ok(tool.inputSchema.required.includes(field))
  }
  for (const [name, readOnly, destructive] of [
    ['dev_snapshot', true, false], ['dev_list_tools', true, false], ['dev_open', false, false],
    ['dev_events', false, false], ['dev_rejoin', false, false], ['dev_call', false, true],
    ['dev_replay', false, true], ['dev_leave', false, true], ['dev_remove_member', false, true],
    ['dev_switch_scene', false, true], ['dev_reload', false, true], ['dev_reset', false, true],
  ]) {
    const hints = tools.find(t => t.name === name).annotations
    assert.equal(hints.readOnlyHint, readOnly, name)
    assert.equal(hints.destructiveHint, destructive, name)
  }
  assert((await run('dev_get_capabilities')).some(item => item.id === 'chat'))
  const design = await run('dev_check_design', {capabilities:['delivery','not-defined']})
  assert.equal(design.matched[0].id, 'delivery')
  assert.deepEqual(design.unknown, ['not-defined'])
  await run('dev_get_sdk', {symbol:'../package.json'}, true)
  await run('dev_create', {project:'../outside', id:'sample', name:'越界'}, true)
  const project = '问候示例'
  const id = 'hello'
  await run('dev_create', {project,id,name:'问候'})
  assert.equal((await run('dev_inspect', {project})).id, id)
  const build = await run('dev_build', {project})
  await run('dev_check_release', {project})
  const web = join(build.directory, 'client/index.js')
  const original = readFileSync(web)
  writeFileSync(web, 'export function mount( { // private-fixture')
  for (const tool of ['dev_validate', 'dev_check_release']) {
    const error = await run(tool, {project}, true)
    assert.match(error, /client\/index.js.*行.*列/)
    assert.doesNotMatch(error, /private-fixture/)
  }
  writeFileSync(web, original)
  const file = addRejection(work, project)
  const other = '切场示例'
  await run('dev_create', {project:other,id:'away',name:'其他场景'})
  // Distinct plugin roots keep their own data through scene changes, restarts and a failed candidate.
  const initialize = [
    'private string store = "";',
    '    public void Initialize(string root) {',
    '        var path = Path.Combine(root, "fixture.txt");',
    '        if (!File.Exists(path)) File.WriteAllText(path, Guid.NewGuid().ToString());',
    '        store = File.ReadAllText(path);',
    '    }',
  ].join('\r\n')
  for (const entry of [file, join(work, other, 'server/StarterScene.cs')]) {
    const fixture = readFileSync(entry, 'utf8').replace('public void Initialize(string root) { }', initialize)
      .replace('return new { message', 'return new { store, message')
    writeFileSync(entry, fixture)
  }
  await run('dev_start', {project,additionalProjects:['../outside']}, true)
  await run('dev_start', {project,additionalProjects:[project]}, true)
  assert.throws(() => execFileSync(process.execPath,
    [entry, 'start', project, '--with-project', other, '--with-project', other],
    { cwd: work, encoding:'utf8', stdio:'pipe' }), e => /场景 ID 不能重复/.test(e.stderr))
  const {site, workbenchUrl} = await run('dev_start', {project,additionalProjects:[other]})
  const origin = new URL(workbenchUrl).origin
  const token = new URLSearchParams(new URL(workbenchUrl).hash.slice(1)).get('token')
  const headers = { Origin: origin, 'X-Dev-Token': token, 'Content-Type': 'application/json' }
  assert.equal((await fetch(origin + '/api/state')).status, 403)
  assert.equal((await fetch(origin + '/api/state', {headers:{...headers,Origin:site}})).status, 403)
  assert.equal((await fetch(origin + '/api/tool', {headers,method:'POST',body:JSON.stringify({name:'dev_reset', arguments:{confirm:true}})})).status, 403)
  assert.equal((await run('dev_reload')).scene.id, id)
  const room = await run('dev_create_room', {name:'包安装测试'})
  const {roomUrl} = await run('dev_open', {actor:'alice'})
  const redeem = (url = roomUrl) => fetch(origin + '/api/preview', {headers:{Origin:origin,'Content-Type':'application/json'},
    method:'POST',body:JSON.stringify({code:new URL(url).hash.slice(1)})})
  const response = await redeem()
  assert.equal(response.status, 200)
  assert.match(response.headers.get('set-cookie') ?? '', /RoundTableMeeting\.Dev\./)
  assert.equal((await redeem()).status, 403)
  const siteHeaders = { Origin: site, Cookie: response.headers.getSetCookie().map(c => c.split(';')[0]).join('; ') }
  const avatars = await fetch(site + '/api/avatars', { headers: siteHeaders, redirect: 'error' })
  assert.equal(avatars.status, 200)
  assert.deepEqual((await avatars.json()).map(item => item.imageUrl), ['/Avatars/Dev/Agent.png'])

  // 仅有临时站点的通用头像时也应能邀请模拟 Agent。
  const human = await run('dev_add_member', {kind:'human',name:'bob'})
  const agent = await run('dev_add_member', {kind:'agent',name:'助手'})
  assert((await run('dev_list_tools', {actor:'助手'})).tools.some(tool => tool.name === 'greet'))
  const step = {actor:'助手',name:'greet',input:{}}
  const greeting = await run('dev_call', step)
  assert.match(greeting.message, /助手/)
  assert.ok(greeting.store)
  assert.equal((await run('dev_replay', {steps:[{...step,actor:'alice'},step]})).completed, 2)
  await run('dev_events', {actor:'bob'})

  const context = ({roomId, sceneGeneration}) => ({roomId, sceneGeneration})
  const first = context(room)
  const owner = { ...first, actor: 'alice' }
  const submissionId = crypto.randomUUID()
  const skip = await run('dev_replay', {steps:[step, {
    actor:'bob', name:'chat_send', input:{submissionId,content:'private-fixture'}, expectRejection:'not_creator',
  }]}, true)
  assert.match(skip, /第 2 步.*不支持.*未执行/)
  assert.doesNotMatch(skip, /private-fixture/)
  const receipt = await run('dev_call', {actor:'bob', name:'chat_submissionResult', input:{submissionId}})
  assert.equal(receipt.message, null)
  assert.deepEqual(room.scenes.map(s => s.id).sort(), ['away','hello'])
  await run('dev_leave', owner, true)
  await run('dev_remove_member', {...owner,target:'alice'}, true)
  await run('dev_remove_member', {...owner,actor:'bob',target:'助手'}, true)
  await run('dev_switch_scene', {...owner,actor:'bob',sceneId:'away'}, true)
  await run('dev_switch_scene', {...owner,sceneId:'missing'}, true)
  for (const {actor, participantId} of [human, agent]) {
    const args = { ...first, actor }
    const steps = rejectionSteps(actor)
    const replay = await run('dev_replay', {steps})
    assert.equal(replay.completed, 2)
    assert.equal(replay.results[0].rejected, 'not_creator')
    assert.ok(replay.results[1].result.message.includes(actor))
    assert.ok(!JSON.stringify(replay).includes('private-fixture'))
    const denial = await run('dev_replay', {steps:[steps[1], { ...steps[0], expectRejection:undefined }]}, true)
    assert.match(denial, /第 2 步.*场景返回业务拒绝/)
    assert.doesNotMatch(denial, /预期|private-fixture|你好/)
    for (const bad of [{ ...steps[0], expectRejection:'NOT_CREATOR' }, { ...steps[0], input:{} }]) {
      const failure = await run('dev_replay', {steps:[steps[1],bad,steps[1]]}, true)
      assert.match(failure, /第 2 步.*保留/)
      assert.doesNotMatch(failure, /private-fixture|你好/)
    }
    for (const leave of [() => run('dev_leave', args), () => run('dev_remove_member', {...owner,target:actor})]) {
      const previous = actor === human.actor && await run('dev_open', {actor})
      const left = await leave()
      if (previous) assert.equal((await redeem(previous.roomUrl)).status, 403)
      assert.equal(left.members.find(m => m.participantId === participantId).membershipState, 'left')
      await run('dev_call', {...step,actor}, true)
      await run('dev_events', {actor}, true)
      await run('dev_list_tools', {actor}, true)
      await run('dev_open', {actor}, true)
      await run('dev_leave', args, true)
      const joined = await run('dev_rejoin', args)
      assert.equal(joined.actors.find(a => a.actor === actor).participantId, participantId)
      assert.equal(joined.members.find(m => m.participantId === participantId).membershipState, 'joined')
      assert.ok((await run('dev_call', {...step,actor})).message.includes(actor))
    }
  }
  const priorScene = await run('dev_open', {actor:'bob'})
  const away = await run('dev_switch_scene', {...owner,sceneId:'away'})
  assert.equal((await redeem(priorScene.roomUrl)).status, 403)
  assert.notEqual(away.sceneGeneration, first.sceneGeneration)
  await run('dev_leave', {...first,actor:'bob'}, true)
  await run('dev_call', {...first,...step}, true)
  assert.equal((await run('dev_list_tools', {actor:step.actor})).sceneId, 'away')
  const alternate = await run('dev_call', {...context(away),...step})
  assert.ok(alternate.message.includes(step.actor))
  assert.ok(alternate.store && alternate.store !== greeting.store)
  await run('dev_leave', {...context(away),actor:step.actor})
  const priorReload = await run('dev_open', {actor:'bob'})
  assert.equal((await run('dev_reload')).scene.id, 'away')
  assert.equal((await redeem(priorReload.roomUrl)).status, 403)
  const afterReload = await run('dev_snapshot')
  assert.equal(afterReload.sceneGeneration, away.sceneGeneration)
  assert.equal(afterReload.actors.find(a => a.actor === step.actor).membershipState, 'left')
  await run('dev_call', step, true)
  await run('dev_rejoin', {...context(away),actor:step.actor})
  assert.equal((await run('dev_call', step)).store, alternate.store)
  const back = await run('dev_switch_scene', {...context(away),actor:'alice',sceneId:id})
  assert.equal(back.roomId, room.roomId)
  assert.notEqual(back.sceneGeneration, first.sceneGeneration)
  await run('dev_call', {...first,...step}, true)

  // 真实上传 1×1 PNG，读回缩放结果，验证安装包内的 SkiaSharp 原生库可用。
  const pixel = Buffer.from('iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNk+A8AAQUBAScY42YAAAAASUVORK5CYII=', 'base64')
  const form = new FormData()
  form.append('file', new Blob([pixel], { type: 'image/png' }), 'pixel.png')
  const upload = await fetch(site + '/api/account/avatar', { method: 'POST', headers: siteHeaders, body: form, redirect: 'error' })
  assert.equal(upload.status, 200)
  const { avatarUrl } = await upload.json()
  assert.match(avatarUrl, /^\/api\/avatars\/[a-f0-9]+\/image$/)
  const photo = await fetch(site + avatarUrl, { headers: siteHeaders, redirect: 'error' })
  assert.equal(photo.status, 200)
  assert.equal(photo.headers.get('content-type'), 'image/png')
  const png = Buffer.from(await photo.arrayBuffer())
  assert.deepEqual(png.subarray(0, 8), pixel.subarray(0, 8))
  assert.equal(png.readUInt32BE(16), 256)
  assert.equal(png.readUInt32BE(20), 256)

  // 先让候选版本初始化失败，再修正并使用同一角色调用新代码。
  await run('dev_leave', {...context(back),actor:'bob'})
  const source = readFileSync(file, 'utf8')
  writeFileSync(file, source.replace('store = File.ReadAllText(path);',
    'File.WriteAllText(path, "changed"); throw new Exception("private-fixture");'))
  assert.doesNotMatch(await run('dev_reload', {}, true), /private-fixture/)
  const restored = await run('dev_call', step)
  assert.match(restored.message, /你好/)
  assert.equal(restored.store, greeting.store)
  writeFileSync(file, source.replace('你好', '重载成功'))
  await run('dev_reload')
  const upgraded = await run('dev_call', step)
  assert.match(upgraded.message, /重载成功/)
  assert.equal(upgraded.store, greeting.store)
  const snapshot = await run('dev_snapshot')
  assert.equal(snapshot.roomId, room.roomId)
  assert.equal(snapshot.sceneGeneration, back.sceneGeneration)
  assert.equal(snapshot.actors.find(a => a.actor === 'bob').membershipState, 'left')
  await run('dev_rejoin', {...context(back),actor:'bob'})
  const ticket = await run('dev_open', {actor:'bob'})
  const second = await run('dev_create_room', {name:'第二房间'})
  assert.equal(second.sceneId, id)
  assert.deepEqual(second.actors.map(a => a.actor), ['alice'])
  assert.equal((await redeem(ticket.roomUrl)).status, 403)
  await run('dev_call', step, true)
  await run('dev_add_member', {kind:'agent',name:'助手'})
  await run('dev_call', {...step, roomId:back.roomId}, true)
  await run('dev_leave', {actor:'助手', ...context(second), roomId:back.roomId}, true)
  assert.ok((await run('dev_call', {...step,...context(second)})).message.includes('助手'))
  // An independent preview can leave outside the tool. Rejoining must revoke any earlier preview ticket.
  const guest = await run('dev_add_member', {kind:'human', name:'访客'})
  const preview = () => run('dev_open', {actor:guest.actor, ...context(second)})
  const login = await redeem((await preview()).roomUrl)
  assert.equal(login.status, 200)
  const oldTicket = await preview()
  const left = await fetch(site + '/api/meetings/' + second.roomId + '/leave', {
    method:'POST', redirect:'error', body:JSON.stringify({operationId:crypto.randomUUID()}),
    headers:{Origin:site,'Content-Type':'application/json',Cookie:login.headers.getSetCookie().map(c => c.split(';')[0]).join('; ')},
  })
  assert.ok(left.ok)
  await left.body?.cancel()
  const fresh = await run('dev_rejoin', {actor:guest.actor, ...context(second)})
  assert.equal(fresh.actors.find(a => a.actor === guest.actor).participantId, guest.participantId)
  assert.equal((await redeem(oldTicket.roomUrl)).status, 403)
  assert.equal((await redeem((await preview()).roomUrl)).status, 200)
  cli('pack', project, '--output', 'release', '--market-name', '测试源')
  const {report} = await run('dev_verify', {directory:'release', id})
  assert.match(report, /SHA-256 [a-f0-9]{64}/)
  assert.ok(!report.includes('PRIVATE KEY'))
  await run('dev_reset', {confirm:false}, true)
  await run('dev_reset', {confirm:true})
  await run('dev_snapshot', {}, true)
  const reset = await run('dev_create_room', {name:'重置房间'})
  assert.deepEqual(reset.scenes.map(s => s.id).sort(), ['away','hello'])
  await run('dev_stop')
  await assert.rejects(fetch(site + '/api/system/status'))
  await assert.rejects(fetch(origin + '/api/state'))
})
