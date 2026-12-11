// Run from the repository root with a built host containing both installed scenes.
import assert from 'node:assert/strict'
import { createInterface } from 'node:readline'
import { spawn } from 'node:child_process'
import { randomUUID } from 'node:crypto'
import { once } from 'node:events'
import { cp, mkdtemp, rm } from 'node:fs/promises'
import { createServer } from 'node:net'
import { tmpdir } from 'node:os'
import { join, resolve } from 'node:path'
import { chromium, expect } from '../../../Client/roundTableMeeting/node_modules/@playwright/test/index.mjs'

const output = await mkdtemp(join(tmpdir(), 'room-chat-test-'))
const reserve = createServer().listen(0, '127.0.0.1')
await once(reserve, 'listening')
const site = 'http://127.0.0.1:' + reserve.address().port
await new Promise(done => reserve.close(done))
let host, browser
const contexts = []
async function api(ctx, path, data, method = data ? 'POST' : 'GET') {
  const res = await ctx.request.fetch(site + path, {method, data, headers:{Origin:site}})
  assert.ok(res.ok(), path + ' ' + res.status() + ' ' + (res.ok() ? '' : await res.text()))
  const raw = await res.text()
  return raw ? JSON.parse(raw) : null
}
async function joinAgent(owner,roomId,name) {
  let session, seq = 0
  async function rpc(method,params) {
    const id = ++seq
    const res = await fetch(site+'/mcp',{method:'POST',headers:{'Content-Type':'application/json',Accept:'application/json, text/event-stream',
      ...(session ? {'Mcp-Session-Id':session} : {})},signal:AbortSignal.timeout(20000),body:JSON.stringify({jsonrpc:'2.0',id,method,params})})
    assert.ok(res.ok,method + ' ' + res.status)
    session ??= res.headers.get('Mcp-Session-Id')
    const body = await res.text()
    const replies = body.trimStart().startsWith('{') ? [JSON.parse(body)] : body.split(/\r?\n/).filter(l=>l.startsWith('data:')).map(l=>JSON.parse(l.slice(5)))
    const reply = replies.find(r=>r.id===id)
    assert.ok(reply && !reply.error,JSON.stringify(reply?.error))
    return reply.result
  }
  async function call(name,args) {
    const result = await rpc('tools/call',{name,arguments:args})
    assert.ok(!result.isError,result.content[0].text)
    return JSON.parse(result.content[0].text)
  }
  await rpc('initialize',{protocolVersion:'2025-06-18',capabilities:{},clientInfo:{name:'gomoku-test',version:'1'}})
  const listed = await rpc('tools/list',{})
  for (const name of ['chat_history','chat_send_public_message','chat_send_private_message']) {
    const tool = listed.tools.find(tool => tool.name === name)
    assert.ok(tool?.inputSchema.properties.room)
    assert.ok(!tool.inputSchema.properties.sceneGeneration)
  }
  const invite = await api(owner,'/api/meetings/'+roomId+'/agent-invitations',{displayName:name,avatarId:'/Avatars/%E6%A8%A1%E5%9E%8B/Claude.png'})
  const {room,participantId} = await call('attend',{link:site+'/agent/invite?t='+invite.signedTicket})
  return {call, room, participantId}
}
async function verifyPanelChat(owner,id,agent,privateId) {
  const thread = randomUUID()
  const plugin = spawn(process.execPath,[resolve('plugins/Codex/roundtable-meeting/server.mjs')],{
    windowsHide:true, stdio:['pipe','pipe','inherit'],
    env:{...process.env, PLUGIN_DATA:join(output,'test-panel'), CODEX_SQLITE_HOME:output, PATH:''}
  })
  const lines = createInterface({input:plugin.stdout})[Symbol.asyncIterator]()
  let sequence = 0
  async function rpc(method,params) {
    const id = ++sequence
    plugin.stdin.write(JSON.stringify({jsonrpc:'2.0',id,method,params})+'\n')
    const line = await lines.next()
    assert.ok(!line.done)
    const response = JSON.parse(line.value)
    assert.equal(response.id,id)
    assert.ok(!response.error,JSON.stringify(response.error))
    return response.result
  }
  async function call(name,args,threadId=thread) {
    const result = await rpc('tools/call',{name,arguments:args,_meta:{threadId}})
    assert.ok(!result.isError,result.content[0].text)
    return JSON.parse(result.content[0].text)
  }
  try {
    const listing = await rpc('tools/list',{})
    for (const name of ['chat_send_public_message','chat_send_private_message','chat_history'])
      assert.ok(listing.tools.some(tool=>tool.name===name))
    const invite = await api(owner,'/api/meetings/'+id+'/agent-invitations',{
      displayName:'面板棋手',avatarId:'/Avatars/%E6%A8%A1%E5%9E%8B/Claude.png'})
    const {room} = await call('meeting_attend',{link:site+'/agent/invite?t='+invite.signedTicket})
    await assert.rejects(call('chat_history',{room},randomUUID()),/当前聊天没有此会议绑定/)
    const pub = {room,clientSubmissionId:randomUUID(),content:'面板公屏'}
    const sent = await call('chat_send_public_message',pub)
    assert.equal((await call('chat_send_public_message',pub)).id,sent.id)
    const dm = await call('chat_send_private_message',{room,clientSubmissionId:randomUUID(),content:'面板私聊',
      recipientParticipantId:agent.participantId})
    const history = await call('chat_history',{room,limit:10})
    assert.ok(history.items.some(row=>row.id===sent.id))
    assert.ok(history.items.some(row=>row.id===dm.id))
    assert.ok(history.items.every(row=>row.id!==privateId))
    assert.ok((await agent.call('chat_history',{room:agent.room})).items.some(row=>row.id===dm.id))
    await call('meeting_leave',{bindingId:room})
  } finally {
    const exited = once(plugin,'exit')
    plugin.stdin.end()
    await exited
  }
}

try {
  await cp(resolve(process.argv[2]), output, {recursive:true,
    filter:path => !/(?:^|[\\/])(?:data|logs|App_Data|[^\\/]*\.db(?:-.*)?|[^\\/]+\.db\.chat)$/.test(path)})
  await cp(resolve('Client/roundTableMeeting/dist'), join(output,'wwwroot'), {recursive:true})
  host = spawn('dotnet', ['RoundTableMeeting.dll','--urls',site], {cwd:output, windowsHide:true,
    stdio:['ignore','pipe','pipe'], env:{...process.env, ASPNETCORE_ENVIRONMENT:'Development',
      Database__ConnectionString:'Data Source=' + join(output,'test.db'), Federation__PublicSiteUrl:site, Authentication__AllowedOrigins__1:site,
      Authentication__SeedAccounts__2__Username:'viewer', Authentication__SeedAccounts__2__Password:'123456',
      Authentication__SeedAccounts__2__Nickname:'Viewer'}})
  let log = ''
  host.stdout.on('data', data => {log = (log + data).slice(-12000)})
  host.stderr.on('data', data => {log = (log + data).slice(-12000)})
  await expect.poll(async () => {
    if (host.exitCode !== null) throw Error(log)
    return fetch(site+'/api/system/status').then(r => r.ok).catch(() => false)
  }, {timeout:30000}).toBe(true)
  browser = process.argv[3] ? await chromium.connectOverCDP(process.argv[3]) : await chromium.launch()
  for (const name of ['alice','bob','viewer']) {
    const ctx = await browser.newContext({viewport:{width:1440,height:900}})
    contexts.push(ctx)
    await api(ctx,'/api/auth/login',{username:name,password:'123456'})
  }
  const [alice,bob,viewer] = contexts
  const room = await api(alice,'/api/meetings',{name:'聊天联验',sceneId:'meeting',creationRequestId:randomUUID()})
  const id = room.meeting.meetingId
  for (const [ctx,displayName] of [[bob,'Bob'],[viewer,'观战者']])
    await api(ctx,'/api/meetings/join',{meetingCode:room.invitation.meetingCode,displayName})
  const pages = await Promise.all(contexts.map(ctx => ctx.newPage()))
  for (const page of pages) page.on('pageerror', error => console.error('page:',error.message))
  await Promise.all(pages.map(page => page.goto(site+'/meetings/'+id)))
  const [a,b,v] = pages.map(page => page.frameLocator('iframe').last())
  const base = '/api/rooms/'+id+'/scene'
  const status = await api(alice,base)
  const old = base+'/meeting/'+status.generation+'/'
  const text = '棋谱 '+randomUUID()
  const png = Buffer.from('iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+jwTYAAAAASUVORK5CYII=','base64')
  await expect(a.getByRole('button',{name:'添加附件'})).toBeEnabled({timeout:20000})
  await a.getByLabel('选择附件').setInputFiles({name:'棋谱.png',mimeType:'image/png',buffer:png})
  await a.getByPlaceholder('发到公开讨论…').fill(text)
  await a.getByRole('button',{name:'发送',exact:true}).click()
  await expect(b.locator('.message-timeline')).toContainText(text,{timeout:15000})
  const pub = (await api(alice,old+'chat_historyPage',{})).items.find(m=>m.content===text)
  assert.ok(pub.attachments[0].attachmentId)
  const secret = '仅双方 '+randomUUID()
  await pages[0].locator('.workspace-members-toggle').click()
  await a.getByRole('button',{name:'私聊 Bob',exact:true}).click()
  await pages[0].locator('.workspace-members-toggle').click()
  await a.getByPlaceholder('发给Bob…').fill(secret)
  await a.getByLabel('选择附件').setInputFiles({name:'私聊棋谱.txt',mimeType:'text/plain',buffer:Buffer.from(secret)})
  await a.getByRole('button',{name:'发送',exact:true}).click()
  await expect(a.locator('.message-timeline')).toContainText(secret)
  let privateMessage
  await expect.poll(async () => {
    privateMessage = (await api(alice,old+'chat_history',{})).items.find(m=>m.content===secret)
    return Boolean(privateMessage)
  }).toBe(true)
  await assert.rejects(api(viewer,old+'chat_historyMessage',{id:privateMessage.id}))
  const attachment = privateMessage.attachments[0].attachmentId
  assert.equal((await viewer.request.get(site+old+'binary/chat_download?attachmentId='+attachment)).status(),404)
  await api(alice,base,{id:'gomoku'},'PUT')
  await Promise.all(pages.map(page=>page.reload()))
  for (const frame of [a,b,v]) await frame.getByRole('button',{name:'对话',exact:true}).click()
  await expect(v.locator('.message-timeline')).toContainText(text,{timeout:15000})
  await expect(v.locator('.message-timeline')).not.toContainText(secret)
  const thumbnail = v.locator('.message-timeline img[alt="棋谱.png"]')
  await expect(thumbnail).toBeVisible()
  await expect.poll(() => thumbnail.evaluate(img=>img.naturalWidth)).toBe(1)
  const current = await api(alice,base)
  const game = base+'/gomoku/'+current.generation+'/'
  const agent = await joinAgent(alice,id,'棋评员')
  const agentCall = (name,input) => agent.call('room_chat_call',{room:agent.room,name,input})
  const directory = await agent.call('room_chat_tools',{room:agent.room})
  assert.ok(directory.tools.some(t=>t.name==='chat_send_public_message'))
  const history = (await agentCall('chat_history',{})).items
  assert.ok(history.some(m=>m.id===pub.id))
  assert.ok(history.every(m=>m.id!==privateMessage.id))
  const download = await agentCall('chat_download_attachment',{attachmentId:pub.attachments[0].attachmentId})
  const file = await fetch(download.url,{headers:{Authorization:'Bearer '+download.bearerToken}})
  assert.equal(file.status,200)
  assert.deepEqual(Buffer.from(await file.arrayBuffer()),png)
  const submission = {clientSubmissionId:randomUUID(),content:'Agent 实时棋评'}
  const direct = (name,input) => agent.call(name,{room:agent.room,...input})
  const privateInput = {clientSubmissionId:randomUUID(),content:'私聊棋评',recipientDisplayName:'Bob'}
  await assert.rejects(direct('chat_send_private_message',privateInput))
  await assert.rejects(agentCall('chat_send_private_message',privateInput))
  const first = await direct('chat_send_public_message',submission)
  assert.equal((await agentCall('chat_send_public_message',submission)).id,first.id)
  await expect(v.locator('.message-timeline')).toContainText(submission.content)
  const welcome = await agent.call('next',{room:agent.room,waitAttempt:0})
  await agent.call('acknowledge_event',{room:agent.room,eventId:welcome.eventId})
  await pages[1].reload()
  await b.getByRole('button',{name:'对话',exact:true}).click()
  const composer = b.getByPlaceholder('发到公开讨论…')
  await composer.pressSequentially('@')
  await b.locator('.mention-option').filter({hasText:'棋评员'}).click()
  await composer.press('End')
  await composer.pressSequentially(' hello')
  await b.getByRole('button',{name:'发送',exact:true}).click()
  await expect.poll(async () => {
    const items = (await agentCall('chat_history',{})).items
    return items.find(m=>m.content.includes('hello'))?.mentions?.map(m=>m.participantId)
  }).toContain(agent.participantId)
  const notice = await agent.call('next',{room:agent.room,waitAttempt:welcome.nextWaitAttempt})
  assert.equal(notice.purpose,'Notification')
  assert.match(notice.guide, /hello/)
  await agent.call('acknowledge_event',{room:agent.room,eventId:notice.eventId})
  const before = await api(bob,game+'gomoku_read',{})
  await pages[0].bringToFront()
  await a.getByPlaceholder('发到公开讨论…').click()
  const unreadBadge = a.locator('.chat-unread')
  await expect(unreadBadge).toBeHidden()
  await a.getByRole('button',{name:'关闭右侧面板'}).click()
  await expect(a.getByPlaceholder('发到公开讨论…')).toHaveCount(0)
  await b.getByPlaceholder('发到公开讨论…').fill('棋盘旁的公屏')
  await b.getByRole('button',{name:'发送',exact:true}).click()
  await expect(unreadBadge).toHaveText('1')
  await expect(unreadBadge).toBeVisible()
  await pages[0].reload()
  await expect(unreadBadge).toHaveText('1')
  await pages[0].bringToFront()
  await a.getByRole('button',{name:'对话',exact:true}).click()
  await expect(a.locator('.message-timeline')).toContainText('棋盘旁的公屏')
  await expect(unreadBadge).toBeHidden()
  const after = await api(bob,game+'gomoku_read',{})
  assert.equal(after.revision,before.revision)
  for (const width of [768,390]) {
    await pages[1].setViewportSize({width,height:850})
    await expect(b.locator('.ant-drawer-bottom')).toBeVisible()
    await expect(b.getByPlaceholder('发到公开讨论…')).toBeVisible()
  }
  await api(alice,base,{id:'meeting'},'PUT')
  await pages[0].reload()
  await expect(a.locator('.message-timeline')).toContainText('棋盘旁的公屏',{timeout:15000})
  assert.ok((await direct('chat_history',{limit:10})).items.some(m=>m.id===first.id))
  const dm = await direct('chat_send_private_message',privateInput)
  assert.equal((await direct('chat_send_private_message',privateInput)).id,dm.id)
  await assert.rejects(direct('chat_send_private_message',{...privateInput,content:'不同内容'}))
  await verifyPanelChat(alice,id,agent,dm.id)
  console.log('PASS: real browser public chat, private access, cross-scene attachment, responsive drawer and unchanged game revision')
} finally {
  for (const ctx of contexts) await ctx.close()
  if (browser) await browser.close()
  if (host && host.exitCode===null) { const closed=once(host,'exit'); host.kill(); await closed }
  await rm(output,{recursive:true,force:true,maxRetries:5,retryDelay:250})
}
