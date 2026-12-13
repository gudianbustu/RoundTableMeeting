import test from 'node:test'
import assert from 'node:assert/strict'
import { mkdtempSync, readFileSync, writeFileSync, rmSync, existsSync } from 'node:fs'
import { execFileSync } from 'node:child_process'
import { tmpdir } from 'node:os'
import { join } from 'node:path'
import { Client } from '@modelcontextprotocol/sdk/client/index.js'
import { StdioClientTransport } from '@modelcontextprotocol/sdk/client/stdio.js'
import { currentPlatform } from '../dist/native.js'
import { installRelease } from './distribution.mjs'

// 仅用打包后安装的入口驱动开发工具。MCP 客户端属于测试进程。
test('独立 npm 安装、stdio、真实房间、重载与本地签名', async t => {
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
  assert.match((await run('dev_get_sdk', {symbol:'client'})).source, /Scene/)
  assert.match((await run('dev_get_example')).server, /greet/)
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
  await run('dev_build', {project})
  await run('dev_check_release', {project})
  const file = join(work, project, 'server/StarterScene.cs')
  const {site, workbenchUrl} = await run('dev_start', {project})
  const origin = new URL(workbenchUrl).origin
  const token = new URLSearchParams(new URL(workbenchUrl).hash.slice(1)).get('token')
  const headers = { Origin: origin, 'X-Dev-Token': token, 'Content-Type': 'application/json' }
  assert.equal((await fetch(origin + '/api/state')).status, 403)
  assert.equal((await fetch(origin + '/api/state', {headers:{...headers,Origin:site}})).status, 403)
  assert.equal((await fetch(origin + '/api/tool', {headers,method:'POST',body:JSON.stringify({name:'dev_reset', arguments:{confirm:true}})})).status, 403)
  const room = await run('dev_create_room', {name:'包安装测试'})
  const {roomUrl} = await run('dev_open', {actor:'alice'})
  const redeem = () => fetch(origin + '/api/preview', {headers:{Origin:origin,'Content-Type':'application/json'},
    method:'POST',body:JSON.stringify({code:new URL(roomUrl).hash.slice(1)})})
  const response = await redeem()
  assert.equal(response.status, 200)
  assert.match(response.headers.get('set-cookie') ?? '', /RoundTableMeeting\.Dev\./)
  assert.equal((await redeem()).status, 403)
  const siteHeaders = { Origin: site, Cookie: response.headers.getSetCookie().map(c => c.split(';')[0]).join('; ') }
  const avatars = await fetch(site + '/api/avatars', { headers: siteHeaders, redirect: 'error' })
  assert.equal(avatars.status, 200)
  assert.deepEqual((await avatars.json()).map(item => item.imageUrl), ['/Avatars/Dev/Agent.png'])

  // 仅有临时站点的通用头像时也应能邀请模拟 Agent。
  await run('dev_add_member', {kind:'human',name:'bob'})
  await run('dev_add_member', {kind:'agent',name:'助手'})
  assert((await run('dev_list_tools', {actor:'助手'})).tools.some(tool => tool.name === 'greet'))
  const step = {actor:'助手',name:'greet',input:{}}
  assert.match((await run('dev_call', step)).message, /助手/)
  assert.equal((await run('dev_replay', {steps:[{...step,actor:'alice'},step]})).completed, 2)
  await run('dev_events', {actor:'bob'})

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
  const source = readFileSync(file, 'utf8')
  writeFileSync(file, source.replace('Initialize(string root) { }', 'Initialize(string root) => throw new Exception("fixture");'))
  await run('dev_reload', {}, true)
  assert.match((await run('dev_call', step)).message, /你好/)
  writeFileSync(file, source.replace('你好', '重载成功'))
  await run('dev_reload')
  assert.match((await run('dev_call', step)).message, /重载成功/)
  const snapshot = await run('dev_snapshot')
  assert.equal(snapshot.roomId, room.roomId)
  assert.equal(snapshot.sceneGeneration, room.sceneGeneration)
  const key = join(work, 'author.pem')
  const { fingerprint } = cli('keygen', key)
  cli('pack', project, '--key', key, '--output', 'release', '--market-name', '测试源')
  const {report} = await run('dev_verify', {directory:'release', id})
  assert.ok(report.includes(fingerprint))
  assert.ok(!report.includes('PRIVATE KEY'))
  await run('dev_reset', {confirm:false}, true)
  await run('dev_reset', {confirm:true})
  await run('dev_snapshot', {}, true)
  await run('dev_stop')
  await assert.rejects(fetch(site + '/api/system/status'))
  await assert.rejects(fetch(origin + '/api/state'))
})
