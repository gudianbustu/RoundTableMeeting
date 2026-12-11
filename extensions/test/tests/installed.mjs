// Run with Node 24 after building the host and installing test in its output.
import assert from 'node:assert/strict'
import { execFileSync, spawn } from 'node:child_process'
import { once } from 'node:events'
import { cp, rename, mkdir, mkdtemp, readFile, rm, writeFile } from 'node:fs/promises'
import { existsSync } from 'node:fs'
import { createServer } from 'node:net'
import { tmpdir } from 'node:os'
import { basename, join, resolve } from 'node:path'
import { createInterface } from 'node:readline'
import { DatabaseSync } from 'node:sqlite'
import { setTimeout as delay } from 'node:timers/promises'
import { randomUUID } from 'node:crypto'

const root = await mkdtemp(join(tmpdir(), 'test-host-'))
const output = join(root, 'host')
const source = resolve(process.argv[2] || 'Server/RoundTableMeeting/bin/Release/net10.0')
const database = join(root, 'core.db')
const reserve = createServer()
reserve.listen(0, '127.0.0.1')
await once(reserve, 'listening')
const site = 'http://127.0.0.1:' + reserve.address().port
await new Promise(done => reserve.close(done))
let server, serverExit, harness, harnessExit, cookie
let diagnostics = ''
async function start() {
  server = spawn('dotnet', [join(output,'RoundTableMeeting.dll'),'--urls',site], {
    cwd:output, windowsHide:true, env:{...process.env, ASPNETCORE_ENVIRONMENT:'Development',
      Database__ConnectionString:'Data Source='+database+';Foreign Keys=True;Pooling=False',Authentication__AllowedOrigins__1:site},
    stdio:['ignore','pipe','pipe'],
  })
  serverExit=once(server,'exit')
  for (const stream of [server.stdout,server.stderr]) stream.on('data',chunk=>{diagnostics=(diagnostics+chunk).slice(-8000)})
  for(let i=0;i<150;i++){
    if(server.exitCode!==null)throw Error('Test host exited: '+diagnostics)
    try { if((await fetch(site+'/api/system/status')).ok)break } catch { /* waiting for Kestrel */ }
    await delay(100)
  }
  const login=await fetch(site+'/api/auth/login',{method:'POST',headers:{Origin:site,'Content-Type':'application/json'},
    body:JSON.stringify({username:'alice',password:'123456'})})
  assert.equal(login.status,200)
  cookie=login.headers.getSetCookie().map(line=>line.split(';')[0]).join('; ')
}
async function stop(){
  if(server && server.exitCode===null){ server.kill(); await serverExit }
  server=null
}
async function api(path,body,method=body===undefined?'GET':'POST',expected){
  const r=await fetch(site+path,{method,headers:{Origin:site,Cookie:cookie,'Content-Type':'application/json'},
    body:body===undefined?undefined:JSON.stringify(body)})
  const text=await r.text()
  assert.ok(expected ? r.status===expected : r.ok, method+' '+path+' '+r.status+' '+text.slice(0,100))
  return text?JSON.parse(text):null
}
async function createRoom(name){
  return (await api('/api/meetings',{name,sceneId:'alternate',creationRequestId:randomUUID()})).meeting.meetingId
}
async function checkNative(roomId) {
  let session, sequence = 0
  async function rpc(method, params) {
    const id = ++sequence
    const headers = { 'Content-Type':'application/json', Accept:'application/json, text/event-stream' }
    if (session) headers['Mcp-Session-Id'] = session
    const response = await fetch(site+'/mcp',{method:'POST',headers,
      signal:AbortSignal.timeout(15000),body:JSON.stringify({jsonrpc:'2.0',id,method,params})})
    assert.ok(response.ok,method+' '+response.status)
    session ??= response.headers.get('Mcp-Session-Id')
    const body = await response.text()
    const messages = body.startsWith('{') ? [JSON.parse(body)] : body.split(/\r?\n/).filter(line=>line.startsWith('data:'))
      .map(line=>JSON.parse(line.slice(5)))
    const reply = messages.find(value=>value.id===id)
    assert.ok(reply && !reply.error,JSON.stringify(reply?.error))
    return reply.result
  }
  async function call(name,args) {
    const result = await rpc('tools/call',{name,arguments:args})
    assert.ok(!result.isError,result.content[0].text)
    return JSON.parse(result.content[0].text)
  }
  await rpc('initialize',{protocolVersion:'2025-06-18',capabilities:{},clientInfo:{name:'scene-integration-test',version:'1'}})
  const {tools} = await rpc('tools/list',{})
  const schema = tools.find(tool => tool.name === 'scene_call').inputSchema
  assert.equal(schema.properties.input.type, 'object')
  assert.ok(schema.required.includes('input'))
  const initial = tools.map(tool => tool.name)
  assert.deepEqual(initial.filter(name=>name.startsWith('scene_')).sort(),['scene_call','scene_tools'])
  assert.ok(!initial.some(name=>name.startsWith('test_')))
  const invitation=await api('/api/meetings/'+roomId+'/agent-invitations',{
    displayName:'Native',avatarId:'/Avatars/%E6%A8%A1%E5%9E%8B/Claude.png'})
  const {room,participantId}=await call('attend',{link:site+'/agent/invite?t='+invitation.signedTicket})
  const welcome=await call('next',{room,waitAttempt:0})
  assert.equal(welcome.purpose,'Notification')
  await call('acknowledge_event',{room,eventId:welcome.eventId})
  const original = await call('scene_tools',{room})
  assert.equal(original.sceneId,'test')
  assert.ok(original.tools.find(tool=>tool.name==='test_apply').inputSchema.properties.taskId)
  const generation=await select(roomId,'alternate')
  const updated=await call('next',{room,waitAttempt:1})
  assert.equal(updated.purpose,'Notification')
  assert.notEqual(updated.eventId,welcome.eventId)
  await call('acknowledge_event',{room,eventId:updated.eventId})
  const current=await call('scene_tools',{room})
  assert.equal(current.sceneGeneration,generation)
  assert.equal(current.sceneId,'alternate')
  const stale=await rpc('tools/call',{name:'scene_call',arguments:{room,sceneGeneration:original.sceneGeneration,name:'test_read',input:{}}})
  assert.ok(stale.isError)
  assert.match(stale.content[0].text,/scene_changed/)
  const taskId=randomUUID()
  await api(base(roomId)+'/alternate/'+generation+'/assign',{recipient:participantId,amount:5,operationId:taskId})
  const task=await call('next',{room,waitAttempt:2})
  assert.equal(task.purpose,'ActionRequired')
  assert.equal(task.eventId,taskId)
  const args={room,sceneGeneration:generation,name:'test_apply',input:{taskId}}
  const invalid = await rpc('tools/call',{name:'scene_call',arguments:{...args,input:JSON.stringify(args.input)}})
  assert.equal(invalid.isError,true)
  assert.equal((await call('scene_call',{...args,name:'test_read',input:{}})).value,0)
  for(let i=0;i<2;i++) assert.equal((await call('scene_call',args)).value,5)
  await call('acknowledge_event',{room,eventId:task.eventId})
  const largeGeneration=await select(roomId,'large')
  const large=await call('scene_tools',{room})
  const chatTools = original.tools.map(tool => tool.name).filter(name => name.startsWith('chat_'))
  const catalogTools = Array.from({length: 200}, (_, i) => 'catalog_' + (i + 1))
  assert.deepEqual(large.tools.map(tool => tool.name).sort(), [...chatTools, ...catalogTools].sort())
  assert.ok(!initial.some(name=>name.startsWith('catalog_')))
  assert.deepEqual(await call('scene_call',{room,sceneGeneration:largeGeneration,name:'catalog_200',input:{}}),{action:'catalog_200'})
  await select(roomId,'test')
  const back=await call('scene_tools',{room})
  assert.deepEqual(back.tools.map(op=>op.name).sort(),[...chatTools, 'test_apply', 'test_read'].sort())
  const expired=await rpc('tools/call',{name:'scene_call',arguments:{room,sceneGeneration:original.sceneGeneration,name:'test_read',input:{}}})
  assert.ok(expired.isError)
  assert.match(expired.content[0].text,/scene_changed/)
}
async function joinAgent(room,name){
  const invitation=await api('/api/meetings/'+room+'/agent-invitations',{
    displayName:name,avatarId:'/Avatars/%E6%A8%A1%E5%9E%8B/Claude.png'})
  const agent=await api('/api/agent/plugin/join',{link:site+'/agent/invite?t='+invitation.signedTicket,admissionId:randomUUID()})
  await api('/api/agent/plugin-control',{room:agent.room,mode:'next'})
  return agent
}
const base=room=>'/api/rooms/'+room+'/scene'
async function select(room,id){
  await api(base(room),{id},'PUT')
  return (await api(base(room))).generation
}
async function delivery(agent){
  for(let i=0;i<40;i++){
    const event=await api('/api/agent/plugin/next?once=true',{room:agent.room})
    if(event.state==='event') return event
    await delay(100)
  }
  throw Error('Expected a pending event')
}
async function complete(agent,event){
  await api('/api/agent/plugin/complete',{room:agent.room,eventId:event.eventId})
}
function query(file,sql){
  const db=new DatabaseSync(file)
  try {return db.prepare(sql).get()} finally {db.close()}
}
async function startHarness(agent){
  // Exercise the real stdio dispatcher with an isolated persisted chat binding.
  // Reserve the test listener lease so no real desktop chat is woken by the fixture.
  const home=join(root,'harness')
  await mkdir(home)
  const thread=randomUUID(), binding=randomUUID()
  const source=resolve('plugins/Codex/roundtable-meeting/server.mjs')
  harness=spawn(process.execPath,[source],{windowsHide:true,env:{...process.env,PLUGIN_DATA:home,CODEX_HOME:home},stdio:['pipe','pipe','pipe']})
  harnessExit=once(harness,'exit')
  const callbacks=new Map()
  let seq=0
  createInterface({input:harness.stdout}).on('line',line=>{
    const response=JSON.parse(line)
    if(callbacks.has(response.id)){callbacks.get(response.id)(response);callbacks.delete(response.id)}
  })
  function rpc(method,params){
    const id=++seq
    return new Promise((done,fail)=>{
      const timeout=setTimeout(()=>fail(Error('stdio timeout: '+method)),10000)
      callbacks.set(id,r=>{clearTimeout(timeout);r.error?fail(Error(r.error.message)):done(r.result)})
      harness.stdin.write(JSON.stringify({jsonrpc:'2.0',id,method,params})+'\n')
    })
  }
  await rpc('initialize',{protocolVersion:'2025-11-25'})
  const db=new DatabaseSync(join(home,'bindings.sqlite'))
  try {
    db.exec('PRAGMA busy_timeout=5000')
    db.prepare('INSERT INTO bindings(id,thread,site,invitation,room,participant,owner,lease) VALUES(?,?,?,?,?,?,?,?)')
      .run(binding,thread,site,'test',agent.room,agent.participantId,'test',Date.now()+120000)
  } finally {db.close()}
  return {
    list:(chat=thread)=>rpc('tools/list',{_meta:{threadId:chat}}),
    call:(name,args,chat=thread)=>rpc('tools/call',{_meta:{threadId:chat},name,arguments:{room:binding,...args}}),
  }
}
try {
  assert.ok(existsSync(join(source,'extensions/test/extension.json')),'Build and install test first')
  await cp(source,output,{recursive:true,filter:file=>!['App_Data','logs'].includes(basename(file)) && !(basename(resolve(file, '..')) === 'extensions' && basename(file) !== 'test') && !/\.db(?:-|$)/.test(basename(file))})
  const broken=join(output,'extensions/broken')
  await mkdir(broken)
  await writeFile(join(broken,'extension.json'),'{"id":"broken","client":{"entry":"missing.js"}}')
  // The entry assembly loads successfully, but its private SQLite initialization fails.
  const faulty=join(output,'extensions/faulty')
  await cp(join(output,'extensions/test'),faulty,{recursive:true})
  const manifest=JSON.parse(await readFile(join(faulty,'extension.json'),'utf8'))
  await writeFile(join(faulty,'extension.json'),JSON.stringify({...manifest,id:'faulty'}))
  await writeFile(join(faulty,'test.db'),'invalid SQLite fixture')
  const test = join(output,'extensions/test')
  const saved = join(root,'saved-test')
  await rename(test,saved)
  await start()
  assert.deepEqual(await api('/api/scenes'), [])
  for (const sceneId of [undefined, null, 'test'])
    await api('/api/meetings',{name:'Blocked',creationRequestId:randomUUID(),sceneId},'POST',400)
  assert.deepEqual(await api('/api/meetings'), [])
  await stop()
  await rename(saved,test)
  const alternate = join(output,'extensions/alternate')
  await cp(test,alternate,{recursive:true})
  await writeFile(join(alternate,'extension.json'), JSON.stringify({...manifest,id:'alternate'}))
  const largeDir=join(output,'extensions/large')
  execFileSync('dotnet',['build',resolve('extensions/test/tests/catalog-fixture/CatalogFixture.csproj'),'-o',join(largeDir,'server'),'-v:q'],{windowsHide:true,stdio:'inherit'})
  await writeFile(join(largeDir,'index.js'),'')
  await writeFile(join(largeDir,'extension.json'),JSON.stringify({...manifest,id:'large',client:{entry:'index.js'},server:{entry:'server/CatalogFixture.dll'}}))
  await start()
  assert.deepEqual((await api('/api/scenes')).map(scene => scene.id), ['alternate','large','test'])
  const request = { name: 'Counter B', creationRequestId: randomUUID(), sceneId: 'test' }
  await api('/api/meetings', { ...request, sceneId: 'missing' }, 'POST', 400)
  const b = (await api('/api/meetings', request, 'POST', 201)).meeting.meetingId
  let other = (await api(base(b))).generation
  assert.equal((await api(base(b))).id, 'test')
  assert.equal((await api('/api/meetings', request, 'POST', 200)).meeting.meetingId, b)
  assert.equal((await api(base(b))).generation, other)
  await api('/api/meetings', { ...request, sceneId: null }, 'POST', 400)
  await checkNative(b)
  other=(await api(base(b))).generation
  const a=await createRoom('Counter A')
  const bot=await joinAgent(a,'Player'), spectator=await joinAgent(a,'Observer')
  assert.deepEqual((await api(base(a))).scenes.map(s=>s.id).sort(),['alternate','large','test'])
  const second=await joinAgent(b,'OtherRoom')
  const client=await startHarness(bot)
  const initialTools=(await client.list()).tools.map(tool=>tool.name)
  assert.deepEqual(initialTools.filter(name=>name.startsWith('scene_')).sort(),['scene_call','scene_tools'])
  assert.ok(!initialTools.includes('test_apply'))
  const generation=await select(a,'test')
  for(const recipient of [bot,spectator]){
    const guide=await delivery(recipient)
    assert.equal(guide.purpose,"Notification")
    assert.match(guide.guide,/test_read.*test_apply/)
    await complete(recipient,guide)
  }
  const late=await joinAgent(a,'LateArrival')
  const greeting=await delivery(late)
  assert.equal(greeting.purpose,"Notification")
  assert.match(greeting.guide,/test_read.*test_apply/)
  await complete(late,greeting)
  await api(base(a)+'/test/'+generation+'/increment',{operationId:randomUUID(),recipient:second.participantId},'POST',400)
  const catalog=JSON.parse((await client.call('scene_tools',{})).content[0].text)
  assert.equal(catalog.sceneGeneration,generation)
  assert.ok(catalog.tools.some(tool=>tool.name==='test_apply'))
  assert.ok((await client.call('scene_tools',{},randomUUID())).isError)
  const args={name:'test_read',sceneGeneration:generation,input:{}}
  const id=randomUUID()
  for(let i=0;i<2;i++) assert.equal((await api(base(a)+'/test/'+generation+'/increment',{operationId:id,recipient:bot.participantId})).value,1)
  assert.equal((await api(base(b)+'/test/'+other+'/test_read',{})).value,0)
  assert.equal(JSON.parse((await client.call('scene_call',args)).content[0].text).value,1)
  const received=await delivery(bot)
  assert.equal(received.eventId,id)
  await complete(bot,received)
  assert.equal((await api('/api/agent/plugin/next?once=true',{room:spectator.room})).state,'idle')
  const testDb=join(output,'extensions/test/test.db')
  // Simulate a host crash after the core committed but before the extension received its receipt.
  await stop()
  const ext=new DatabaseSync(testDb)
  try{ext.prepare('UPDATE increments SET confirmed=0 WHERE upper(id)=upper(?)').run(id)}finally{ext.close()}
  await start()
  for(let i=0;i<40 && query(testDb,'SELECT confirmed FROM increments').confirmed===0;i++)await delay(100)
  assert.equal(query(testDb,'SELECT confirmed FROM increments').confirmed,1)
  assert.equal(query(database,"SELECT count(*) AS n FROM SessionInboxEntries WHERE upper(id)=upper('"+id+"')").n,1)
  const actions = base(a)+'/test/'+generation+'/'
  assert.equal((await api(actions+'add',{amount:3,operationId:randomUUID()})).value,4)
  const apply = (agent, taskId, expected) => api('/api/agent/plugin/scene-call',
    {room:agent.room,sceneGeneration:generation,name:'test_apply',input:{taskId}},'POST',expected)
  let total = 4
  for (const [recipient, otherAgent, amount] of [[bot,spectator,5],[spectator,bot,12]]) {
    const taskId = randomUUID()
    const order = {amount,operationId:taskId,recipient:recipient.participantId}
    await api(actions+'assign',order)
    await api(actions+'assign',order)
    const notice = await delivery(recipient)
    assert.equal(notice.purpose,"ActionRequired")
    assert.equal(notice.eventId,taskId)
    assert.ok(notice.guide.includes(String(amount)))
    await apply(otherAgent,taskId,400)
    total += amount
    if (recipient===bot) assert.equal(JSON.parse((await client.call('scene_call',{sceneGeneration:generation,name:'test_apply',input:{taskId}})).content[0].text).value,total)
    else assert.equal((await apply(recipient,taskId,200)).value,total)
    assert.equal((await apply(recipient,taskId,200)).value,total)
    await complete(recipient,notice)
  }
  await api(base(a),{id:null},'PUT',400)
  await select(a,'alternate')
  const stale=await client.call('scene_call',args)
  assert.ok(stale.isError)
  assert.match(stale.content[0].text,/scene_changed/)
  harness.stdin.end(); harness.kill(); await harnessExit; harness=null
  const latest=await select(a,'test')
  await stop()
  await start()
  assert.equal((await api(base(a)+'/test/'+latest+'/test_read',{})).value,total)
  const replaceUrl = base(a)+'/members/'+bot.participantId+'/replacement'
  const replacement = await api(replaceUrl,{},'POST',200)
  const newAgent = await api('/api/agent/plugin/join',{link:site+'/agent/invite?t='+replacement.ticket,admissionId:randomUUID()})
  assert.equal(newAgent.participantId,bot.participantId)
  await api(replaceUrl,{},'POST',409)
  await api('/api/meetings/'+a+'/participants/'+spectator.participantId+'/control/leave',{},'POST',409)
  await api('/api/meetings/'+a+'/participants/'+spectator.participantId+'/remove',{operationId:randomUUID()},'POST',204)
  const aliceCookie = cookie
  const {meetingCode} = await api('/api/meetings/'+a+'/invitation',{})
  const bobLogin = await fetch(site+'/api/auth/login',{method:'POST',headers:{Origin:site,'Content-Type':'application/json'},
    body:JSON.stringify({username:'bob',password:'123456'})})
  assert.equal(bobLogin.status,200)
  cookie = bobLogin.headers.getSetCookie().map(line=>line.split(';')[0]).join('; ')
  await api('/api/meetings/join',{meetingCode,displayName:'Bob'})
  const occupied = await api('/api/meetings/'+a+'/agent-invitations',{displayName:'Player',avatarId:'/Avatars/%E6%A8%A1%E5%9E%8B/Claude.png'})
  const attempt = () => ({link:site+'/agent/invite?t='+occupied.signedTicket,admissionId:randomUUID()})
  assert.equal((await api('/api/agent/plugin/join',attempt(),'POST',409)).error,'agent_online')
  await api('/api/agent/plugin/leave',{room:newAgent.room})
  assert.equal((await api('/api/agent/plugin/join',attempt())).participantId,bot.participantId)
  assert.equal((await joinAgent(a,'LateArrival')).participantId,late.participantId)
  assert.equal((await joinAgent(a,'Observer')).participantId,spectator.participantId)
  await api('/api/agent/plugin/scene-tools',{room:late.room},'POST',410)
  cookie = aliceCookie
  await api('/api/meetings/'+a+'/deletion',{confirmationName:'Counter A',operationId:randomUUID()})
  for(let i=0;i<100 && query(testDb,'SELECT count(*) AS n FROM increments').n;i++)await delay(100)
  assert.equal(query(testDb,'SELECT count(*) AS n FROM increments').n,0)
  execFileSync(process.execPath,[resolve('extensions/test/tests/panel-participation.mjs'),site,join(root,'panel-data')],{
    stdio:'inherit',windowsHide:true,timeout:90000
  })
  console.log('Installed test, restart, isolated rooms, next, receipt replay and fixed MCP scene entry points passed.')
} finally {
  if(harness){harness.stdin.end();harness.kill();await harnessExit}
  await stop()
  await rm(root,{recursive:true,force:true,maxRetries:4,retryDelay:100})
}
