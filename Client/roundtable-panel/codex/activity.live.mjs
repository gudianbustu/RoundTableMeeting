// Run from the repository root after building the host and the meeting extension.
import assert from 'node:assert/strict'
import { randomUUID } from 'node:crypto'
import { cp, mkdir, mkdtemp, readdir, rm } from 'node:fs/promises'
import { resolve, join, dirname } from 'node:path'
import { spawn } from 'node:child_process'
import { createServer } from 'node:net'
import { once } from 'node:events'
import { setTimeout as delay } from 'node:timers/promises'
import { createInterface } from 'node:readline'
import { build } from '../../../sdk/client/room-chat/node_modules/vite/dist/node/index.js'
import { chromium } from '../../roundTableMeeting/node_modules/@playwright/test/index.mjs'

const scratch = resolve('.tmp/item106')
await mkdir(scratch, {recursive:true})
const root = await mkdtemp(join(scratch,'lab-'))
const source = resolve('Server/RoundTableMeeting/bin/Debug/net10.0')
const chat = resolve('sdk/client/room-chat')
const meeting = join(root,'extensions/meeting')
const id = randomUUID
const interactive = process.argv.includes('--interactive')
const mode = process.argv.includes('--next') ? 'next' : 'wake'
const listening = !interactive && mode==='wake' && process.argv.includes('--listen')
let server, browser, plugin
const reserve = createServer()
reserve.listen(0,'127.0.0.1')
await once(reserve,'listening')
const site = 'http://127.0.0.1:' + reserve.address().port
await new Promise(done => reserve.close(done))

async function start() {
  for (const file of await readdir(source)) {
    if (file.endsWith('.dll') || ['RoundTableMeeting.deps.json','RoundTableMeeting.runtimeconfig.json',
      'appsettings.json','runtimes'].includes(file))
      await cp(join(source,file),join(root,file),{recursive:true})
  }
  await cp(join(source,'AvatarSeed/模型/Claude.png'),join(root,'AvatarSeed/模型/Claude.png'))
  await cp('extensions/meeting/extension.json',join(meeting,'extension.json'))
  await cp('extensions/meeting/server/Meeting.Scene.Extension/bin/Debug/net10.0/Meeting.Scene.Extension.dll',
    join(meeting,'server/Meeting.Scene.Extension.dll'))
  await build({root:chat,logLevel:'error',build:{outDir:join(meeting,'client'),emptyOutDir:false,
    lib:{entry:resolve('extensions/meeting/client/src/index.tsx')}}})
  const password = id()
  const env = {...process.env,TEMP:root,TMP:root,ASPNETCORE_ENVIRONMENT:'Testing',
    Authentication__InitialAdminUsername:'alice',Authentication__AllowedOrigins__0:site,
    Authentication__NewAccountInitialPassword:id(),Database__ConnectionString:'Data Source='+join(root,'test.db')+';Pooling=False',
    Attachment__RootPath:join(root,'files')}
  for(const [index,user] of ['alice','bob'].entries()){
    const prefix='Authentication__SeedAccounts__'+index+'__'
    Object.assign(env,{[prefix+'Username']:user,[prefix+'Nickname']:user,[prefix+'Password']:password})
  }
  server=spawn('dotnet',['RoundTableMeeting.dll','--urls',site],{windowsHide:true,cwd:root,env,stdio:'ignore'})
  while (true) {
    assert.equal(server.exitCode,null,'isolated server failed to start')
    if(await fetch(site+'/api/system/status').then(r=>r.ok,()=>false))break
    await delay(100)
  }
  browser=await chromium.launch({headless:true,executablePath:chromium.executablePath()})
  async function human(username) {
    const context=await browser.newContext()
    const api=async (path,data) => {
      const r=await context.request.fetch(site+path,{headers:{Origin:site},method:data?'POST':'GET',data})
      assert.ok(r.ok(),path+' returned '+r.status())
      return r.status()===204 ? null : r.json()
    }
    await api('/api/auth/login',{username,password})
    return {api,context}
  }
  return Promise.all(['alice','bob'].map(human))
}

async function observe({api,context},room,generation,creator){
  const page=await context.newPage()
  const base='/api/rooms/'+room+'/scene'
  const {members}=await api(base+'/members')
  const participantId=members.find(m=>m.type==='human' && m.isCreator===creator).participantId
  await page.route('**/*',route=>{
    const url=new URL(route.request().url())
    if(url.origin!==site)return route.abort()
    if(url.pathname==='/lab')return route.fulfill({contentType:'text/html',body:'<!doctype html><div id="root" style="height:700px"></div>'})
    const files={'/sdk.js':resolve('Client/roundtable-scene-sdk/index.js'),'/client.js':join(meeting,'client/index.js'),
      '/signalr.js':resolve('Client/roundTableMeeting/node_modules/@microsoft/signalr/dist/browser/signalr.min.js')}
    return files[url.pathname]?route.fulfill({path:files[url.pathname],contentType:'text/javascript'}):route.continue()
  })
  await page.goto(site+'/lab')
  await page.addScriptTag({url:site+'/signalr.js'})
  page.on('pageerror',e=>console.error(e.message.slice(0,150)))
  await page.evaluate(async ({room,generation,base,participantId,members})=>{
    const {connectScene}=await import('/sdk.js')
    const {mount}=await import('/client.js')
    const channel=new MessageChannel()
    const send=data=>channel.port2.postMessage(data)
    const hub=new signalR.HubConnectionBuilder().withUrl('/hubs/scene-events?room='+room+'&generation='+generation).build()
    window.changes=[]
    window.syncs=0
    hub.on('agentActivity',activity=>{window.changes.push(activity);send({kind:'agentActivity',activity})})
    hub.on('membersChanged',()=>send({kind:'membersChanged'}))
    const ready=new Promise(done=>hub.on('sceneReady',done))
    await hub.start()
    await ready
    channel.port2.onmessage=async({data:{kind,id,name,input}})=>{
      try{
        let value=null
        if(kind==='activities'){
          value=await fetch(base+'/'+generation+'/activities').then(r=>r.json())
          window.syncs++
        }
        if(kind==='room' && name==='members')value=await fetch(base+'/members').then(r=>r.json())
        if(kind==='action'){
          const path=name.startsWith('chat_')?'/api/rooms/'+room+'/chat/'+name.slice(5):base+'/meeting/'+generation+'/'+name
          value=await fetch(path,{method:'POST',headers:{'Content-Type':'application/json'},body:JSON.stringify(input)}).then(r=>r.json())
        }
        send({id,value})
      }catch{send({id,error:'lab bridge error'})}
    }
    const client=connectScene(channel.port1,{meetingId:room,participantId,members},'connected',{mode:'light',palette:'blue',colors:{}})
    mount(document.getElementById('root'),client)
    window.sceneSend=send
    window.reconnect=async()=>{
      send({kind:'connectionState',state:'reconnecting'})
      await hub.stop()
      const resumed=new Promise(done=>hub.on('sceneReady',done))
      await hub.start()
      await resumed
      send({kind:'connectionState',state:'connected'})
    }
  },{room,generation,base,participantId,members})
  await page.waitForSelector('textarea, [contenteditable=true]',{state:'attached'})
  return page
}

async function run(){
  const [owner,peer]=await start()
  const created=await owner.api('/api/meetings',{name:'活动联验',sceneId:'meeting',creationRequestId:id()})
  const roomId=created.meeting.meetingId
  await peer.api('/api/meetings/join',{meetingCode:created.invitation.meetingCode,displayName:'Bob'})
  const endpoint='/api/rooms/'+roomId
  const {generation}=await owner.api(endpoint+'/scene')
  const invite=async name=>{
    const result=await owner.api('/api/meetings/'+roomId+'/agent-invitations',{displayName:name,avatarId:'/Avatars/%E6%A8%A1%E5%9E%8B/Claude.png'})
    return site+'/agent/invite?t='+result.signedTicket
  }
  process.env.PLUGIN_DATA=process.env.CODEX_SQLITE_HOME=join(root,'plugin')
  const {host}=await import('../../../plugins/Codex/roundtable-meeting/host.mjs')
  const wakeups=[]
  host.listen=listening
  host.deliver=async thread=>{
    wakeups.push(thread)
    if(wakeups.length===2)throw Error('simulated desktop rejection')
  }
  async function waitForWake(count){
    if(!listening)return
    const timeout=AbortSignal.timeout(30000)
    while(wakeups.length<count)await delay(100,undefined,{signal:timeout})
    assert.ok(wakeups.slice(0,count).every(thread=>thread==='actor'))
  }
  host.goals=false
  plugin=await import('../../../plugins/Codex/roundtable-meeting/participation.mjs')
  const {room,participantId}=await plugin.attend('actor',await invite('Alpha'),mode)
  const scene=(name,input)=>plugin.runSceneTool('actor','scene_call',{room,sceneGeneration:generation,name,input})
  const report=input=>scene('report_activity',input)
  const next=()=>plugin.act('actor','next',{})
  const snapshot=person=>person.api(endpoint+'/scene/'+generation+'/activities')
  async function take(){
    const signal=AbortSignal.timeout(30000)
    while (true){
      const event=await plugin.act('actor','next',{},signal)
      if(event.state==='event')return event
      assert.equal(event.state,'idle')
      await delay(100)
    }
  }
  await waitForWake(1)
  const welcome=await take()
  assert.equal(welcome.purpose,'Notification')
  assert.match(welcome.guide,/report_activity/)
  if(mode==='wake')assert.equal((await next()).state,'idle')
  const creator=await observe(owner,roomId,generation,true)
  const partner=await observe(peer,roomId,generation,false)
  const message=await owner.api(endpoint+'/chat/send',{submissionId:id(),content:'@Alpha 请整理四段配乐的剪辑方案',
    candidates:[{participantId,startOffset:0,length:6}]})
  await waitForWake(3)
  assert.ok(!(await snapshot(owner)).some(a=>a.state==='processing'))
  const task=await take()
  assert.equal(task.purpose,'ActionRequired')
  assert.match(task.guide,/report_activity/)
  const taskId=task.eventId
  const bar=creator.locator('.agent-activity-bar')
  await bar.getByText('正在处理公开消息…').waitFor()
  if(mode==='wake')assert.equal((await next()).state,'idle')
  assert.ok((await snapshot(owner)).some(a=>a.eventId===taskId && a.state==='processing'))
  const status=async()=>console.log('VIEW',await bar.allTextContents())
  let activityId
  if(interactive){
    console.log('READY', '任务为整理四段配乐的剪辑方案，使用本地模拟材料，仅进行进度联验。','\n输入 start 描述、update 描述、status、finish、reply 正文、exit。')
    const lines=createInterface({input:process.stdin})
    for await(const line of lines){
      const [action,...rest]=line.trim().split(' ')
      const text=rest.join(' ')
      if(action==='exit'){
        await plugin.act('actor','leave',{bindingId:room})
        break
      }
      if(action==='start')activityId=(await report({action,taskId,text})).activityId
      else if(action==='update')await report({action,activityId,text})
      else if(action==='finish')await report({action,activityId})
      else if(action==='reply')await scene('reply',{taskId,content:text})
      if(['start','update'].includes(action))await bar.getByText(text).waitFor()
      if(action==='finish'||action==='reply')await bar.waitFor({state:'hidden'})
      await status()
    }
    lines.close()
    return
  }
  const chat=(name,input)=>plugin.runSceneTool('actor','chat_'+name,{room,...input})
  const pending=async (person, scope)=>{
    const signal=AbortSignal.timeout(30000)
    while(true){
      signal.throwIfAborted()
      const event=(await snapshot(person)).find(a=>a.scope===scope && a.state==='pending')
      if(event)return event.eventId
      await delay(100)
    }
  }
  const catalog=await plugin.runSceneTool('actor','scene_tools',{room})
  const names=catalog.tools.map(tool=>tool.name)
  assert.equal(new Set(names).size,names.length)
  for(const tool of ['history','upload_attachment','download_attachment']){
    assert.ok(names.includes('chat_'+tool))
    assert.ok(!names.includes(tool))
  }
  assert.ok(names.includes('report_activity'))
  console.log('scene_tools verified',names.length,'unique tools')
  const history=await chat('history',{messageId:message.id})
  assert.match(history.guide,/report_activity/)
  assert.equal(history.items.length,1)
  assert.equal((await snapshot(owner)).filter(a=>a.state==='working').length,0)
  const first=await report({action:'start',messageId:message.id,text:'核对配乐'})
  activityId=first.activityId
  assert.equal(first.taskId,taskId)
  await bar.getByText('核对配乐').waitFor()
  const updated=await report({action:'update',activityId,text:'生成视频'})
  assert.ok(updated.version>first.version)
  await bar.getByText('生成视频').waitFor()
  const views=(await snapshot(owner)).filter(a=>a.eventId===taskId)
  assert.equal(views.length,2)
  assert.ok(views.some(a=>a.activityId===taskId && a.state==='processing' && a.version===2))
  assert.ok(views.some(a=>a.activityId===activityId && a.state==='working' && a.version===updated.version))
  assert.notEqual(taskId,activityId)
  assert.equal(await bar.locator('.agent-activity-pill').count(),1)
  assert.deepEqual(await bar.locator('.agent-activity-name').allTextContents(),['Alpha'])
  // Another delivery must be available even before the first one is answered.
  const second=await owner.api(endpoint+'/chat/send',{submissionId:id(),content:'@Alpha 另一个任务',
    candidates:[{participantId,startOffset:0,length:6}]})
  const concurrent=await take()
  assert.notEqual(concurrent.eventId,taskId)
  await assert.rejects(scene('reply',{taskId:concurrent.eventId,content:''}))
  assert.ok((await snapshot(owner)).some(a=>a.eventId===concurrent.eventId && a.state==='processing'))
  await chat('send_public_message',{clientSubmissionId:id(),replyToMessageId:second.id,content:'已完成另一项'})
  assert.ok(!(await snapshot(owner)).some(a=>a.eventId===concurrent.eventId))
  await bar.getByText('生成视频').waitFor()
  async function sendAttachment(activityId) {
    const ticket=await scene('chat_upload_attachment',{name:'sound.txt',uploadRequestId:id(),activityId})
    const url=new URL(ticket.url,site)
    assert.equal(url.origin,site)
    const upload=await fetch(url,{method:'POST',headers:{Authorization:'Bearer '+ticket.bearerToken},
      body:'local audio test',redirect:'error'})
    assert.equal(upload.status,200)
    return (await upload.json()).attachmentId
  }
  await scene('chat_upload_attachment',{name:'unused.txt',uploadRequestId:id(),activityId})
  assert.equal(await creator.evaluate(()=>changes.some(a=>a.transfer)),false)
  await sendAttachment(activityId)
  await creator.waitForFunction(()=>changes.some(a=>a.transfer && a.state==='working') &&
    changes.some(a=>a.transfer && a.state==='completed'))
  await bar.getByText('生成视频').waitFor()
  await creator.evaluate(()=>sceneSend({kind:'header',target:'members'}))
  await creator.locator('.participant-activity-text').filter({hasText:'生成视频'}).first().waitFor()
  await report({action:'finish',activityId})
  await bar.waitFor({state:'hidden'})
  const prior=await creator.evaluate(()=>syncs)
  await creator.evaluate(()=>window.reconnect())
  await creator.waitForFunction(n=>syncs>n,prior)
  assert.ok(!(await snapshot(owner)).some(a=>a.eventId===taskId))
  await bar.waitFor({state:'hidden'})
  await assert.rejects(report({action:'update',activityId,text:'迟到'}))
  const saved=await scene('reply',{taskId,content:'完成'})
  const historyWork=await report({action:'start',messageId:message.id,text:'复盘剪辑'})
  assert.ok(historyWork.taskId==null)
  await bar.getByText('复盘剪辑').waitFor()
  const replay=await scene('reply',{taskId,content:'完成'})
  assert.equal(replay.id,saved.id)
  assert.ok((await snapshot(owner)).some(a=>a.activityId===historyWork.activityId),'旧回复重试清除了同一消息的新独立工作')
  const [duplicate,,continued]=await Promise.all([
    scene('reply',{taskId,content:'完成'}),
    chat('send_public_message',{clientSubmissionId:id(),replyToMessageId:message.id,content:'另行引用'}),
    report({action:'update',activityId:historyWork.activityId,text:'复盘剪辑第二步'})
  ])
  assert.equal(duplicate.id,saved.id)
  assert.equal(continued.activityId,historyWork.activityId)
  assert.equal(continued.version,historyWork.version+1)
  await bar.getByText('复盘剪辑第二步').waitFor()
  assert.ok((await snapshot(owner)).some(a=>a.activityId===continued.activityId && a.version===continued.version))
  assert.deepEqual((await chat('history',{limit:10})).items.filter(m=>m.content==='完成').map(m=>m.id),[saved.id])
  assert.equal(await creator.evaluate(key=>changes.some(a=>a.activityId===key && a.state==='completed'),continued.activityId),false)
  await assert.rejects(report({action:'start',taskId,text:'旧待办'}))
  await assert.rejects(report({action:'start',messageId:message.id,scope:'public',text:'伪造范围'}))
  await assert.rejects(plugin.runSceneTool('actor','scene_call',{room,sceneGeneration:id(),name:'report_activity',
    input:{action:'update',activityId:historyWork.activityId,text:'场景已切换'}}))
  const other=await plugin.attend('other',await invite('Beta'),'wake')
  const outsider=input=>plugin.runSceneTool('other','scene_call',{room:other.room,sceneGeneration:generation,name:'report_activity',input})
  await assert.rejects(outsider({action:'start',messageId:message.id,text:'未被点名'}))
  await assert.rejects(outsider({action:'finish',activityId:historyWork.activityId}))
  // An unrelated public task must never pick up an unbound upload for a future private message.
  const publicTransfers=()=>creator.evaluate(()=>changes.filter(a=>a.transfer).length)
  const beforeUpload=await publicTransfers()
  const attachment=await sendAttachment()
  const peerId=(await owner.api(endpoint+'/scene/members')).members.find(m=>m.type==='human' && !m.isCreator).participantId
  await chat('send_private_message',{clientSubmissionId:id(),recipientParticipantId:peerId,content:'私发附件',attachmentIds:[attachment]})
  assert.equal(await publicTransfers(),beforeUpload)
  async function fixture(person,n){
    const path=site+endpoint+'/chat/binary/upload?name=music-'+n+'.txt&uploadRequestId='+id()
    const uploaded=await person.context.request.post(path,{headers:{Origin:site},data:'track '+n})
    assert.ok(uploaded.ok())
    return (await uploaded.json()).attachmentId
  }
  async function download(currentRoom,attachmentId,n,viewer,scope){
    const before=await viewer.evaluate(()=>changes.length)
    const ticket=await plugin.runSceneTool('actor','scene_call',{room:currentRoom,sceneGeneration:generation,
      name:'chat_download_attachment',input:{attachmentId}})
    const url=new URL(ticket.url,site)
    assert.equal(url.origin,site)
    assert.equal(await viewer.evaluate(start=>changes.slice(start).some(a=>a.transfer),before),false)
    const file=await fetch(url,{headers:{Authorization:'Bearer '+ticket.bearerToken},redirect:'error'})
    assert.equal(file.status,200)
    assert.equal(await file.text(),'track '+n)
    if(!scope)return
    await viewer.waitForFunction(start=>changes.slice(start).some(a=>a.transfer && a.state==='completed'),before)
    const events=await viewer.evaluate(start=>changes.slice(start).filter(a=>a.transfer),before)
    assert.deepEqual(events.map(a=>[a.scope,a.state]),[[scope,'working'],[scope,'completed']])
    assert.equal(events[0].activityId,events[1].activityId)
    assert.ok(events[1].version>events[0].version)
  }
  const privateFile=await fixture(peer,0)
  const hidden=await peer.api(endpoint+'/chat/send',{submissionId:id(),content:'私聊材料',
    recipient:participantId,attachmentIds:[privateFile]})
  const secretId=await pending(peer,'private')
  await assert.rejects(outsider({action:'start',messageId:hidden.id,text:'私聊越权'}))
  await assert.rejects(outsider({action:'start',taskId:secretId,text:'待办越权'}))
  const privateWork=await report({action:'start',messageId:hidden.id,text:'私下处理'})
  assert.equal(privateWork.taskId,secretId)
  await assert.rejects(plugin.runSceneTool('other','scene_call',{room:other.room,sceneGeneration:generation,
    name:'chat_upload_attachment',input:{name:'foreign.txt',uploadRequestId:id(),activityId:privateWork.activityId}}))
  await sendAttachment(privateWork.activityId)
  await partner.waitForFunction(()=>changes.some(a=>a.transfer && a.scope==='private' && a.state==='completed'))
  assert.equal(await publicTransfers(),beforeUpload)
  if(mode==='wake')assert.equal((await next()).state,'idle')
  assert.ok((await snapshot(peer)).some(a=>a.text==='私下处理'))
  assert.ok(!(await snapshot(owner)).some(a=>a.scope==='private'))
  await partner.waitForFunction(()=>changes.some(a=>a.text==='私下处理'))
  assert.equal(await creator.evaluate(()=>changes.some(a=>a.scope==='private')),false)
  assert.equal(await creator.locator('.participant-activity-text').filter({hasText:'私下处理'}).count(),0)
  await bar.getByText('复盘剪辑').waitFor()
  await partner.locator('.agent-activity-bar').getByText('复盘剪辑').waitFor()
  await partner.evaluate(()=>sceneSend({kind:'header',target:'members'}))
  await partner.getByRole('button',{name:'私聊 Alpha'}).click()
  await partner.locator('.agent-activity-bar').getByText('私下处理').waitFor()
  await download(room,privateFile,0,partner,'private')
  await partner.locator('.agent-activity-bar').getByText('私下处理').waitFor()
  assert.equal(await publicTransfers(),beforeUpload)
  await report({action:'finish',activityId:historyWork.activityId})
  await bar.waitFor({state:'hidden'})
  await partner.locator('.agent-activity-bar').getByText('私下处理').waitFor()
  const draftId=id(), content='已处理'
  await scene('chat_stage_text_part',{draftId,index:0,partCount:1,totalBytes:Buffer.byteLength(content),content})
  const staged={draftId,destination:'reply',taskId:secretId}
  const privateReply=await scene('chat_submit_staged_text',staged)
  assert.equal(privateReply.visibility,'private')
  await partner.locator('.agent-activity-bar').waitFor({state:'hidden'})
  await assert.rejects(report({action:'update',activityId:privateWork.activityId,text:'迟到'}))
  const followup=await report({action:'start',messageId:hidden.id,text:'私下复盘'})
  assert.ok(followup.taskId==null)
  assert.notEqual(followup.activityId,privateWork.activityId)
  const privateBar=partner.locator('.agent-activity-bar')
  await privateBar.getByText('私下复盘').waitFor()
  const repeated=await scene('chat_submit_staged_text',staged)
  assert.equal(repeated.id,privateReply.id)
  await chat('send_private_message',{clientSubmissionId:id(),recipientParticipantId:peerId,
    replyToMessageId:hidden.id,content:'私下另行引用'})
  const resumedPrivate=await report({action:'update',activityId:followup.activityId,text:'私下继续复盘'})
  await privateBar.getByText('私下继续复盘').waitFor()
  assert.equal(resumedPrivate.activityId,followup.activityId)
  assert.equal(resumedPrivate.version,followup.version+1)
  assert.deepEqual((await chat('history',{limit:10})).items.filter(m=>m.content===content).map(m=>m.id),[privateReply.id])
  assert.ok((await snapshot(peer)).some(a=>a.activityId===followup.activityId && a.version===resumedPrivate.version && a.scope==='private'))
  assert.ok(!(await snapshot(owner)).some(a=>a.scope==='private'))
  assert.equal(await partner.evaluate(key=>changes.some(a=>a.activityId===key && a.state==='completed'),followup.activityId),false)
  await report({action:'finish',activityId:followup.activityId})
  await privateBar.waitFor({state:'hidden'})
  assert.equal(await creator.evaluate(()=>changes.some(a=>a.scope==='private')),false)
  await plugin.act('other','leave',{bindingId:other.room})
  const tracks=[]
  for(let n=1;n<=4;n++)tracks.push(await fixture(owner,n))
  const original=await owner.api(endpoint+'/chat/send',{submissionId:id(),content:'@Alpha 离场检查',attachmentIds:tracks,
    candidates:[{participantId,startOffset:0,length:6}]})
  const open=await take()
  const abandoned=await report({action:'start',taskId:open.eventId,text:'离场前'})
  await bar.getByText('离场前').waitFor()
  await plugin.act('actor','leave',{bindingId:room})
  await bar.waitFor({state:'hidden'})
  const rejoin=await plugin.attend('actor',await invite('Alpha'),'wake')
  assert.equal(rejoin.participantId,participantId)
  assert.equal((await take()).purpose,'Notification')
  assert.equal((await next()).state,'idle')
  assert.equal((await next()).state,'idle')
  const again=input=>plugin.runSceneTool('actor','scene_call',{room:rejoin.room,sceneGeneration:generation,name:'report_activity',input})
  await assert.rejects(again({action:'start',taskId:open.eventId,text:'旧任务'}))
  await assert.rejects(again({action:'update',activityId:abandoned.activityId,text:'旧活动'}))
  const old=await plugin.runSceneTool('actor','chat_history',{room:rejoin.room,messageId:original.id})
  assert.equal(old.items[0].id,original.id)
  assert.deepEqual(old.items[0].attachments.map(file=>file.attachmentId),tracks)
  assert.equal(old.items[0].mentions[0].participantId,participantId)
  assert.ok(!(await snapshot(owner)).some(a=>a.member===participantId && a.activityId))
  await bar.waitFor({state:'hidden'})
  const resumed=await again({action:'start',messageId:old.items[0].id,text:'重入后接手'})
  assert.ok(resumed.taskId==null)
  await bar.getByText('重入后接手').waitFor()
  await again({action:'update',activityId:resumed.activityId,text:'校对成片'})
  await bar.getByText('校对成片').waitFor()
  await partner.waitForFunction(()=>changes.some(a=>a.scope==='public' && a.text==='校对成片'))
  assert.ok((await snapshot(peer)).some(a=>a.member===participantId && a.scope==='public' && a.text==='校对成片'))
  await assert.rejects(plugin.runSceneTool('actor','scene_call',{room:rejoin.room,sceneGeneration:generation,
    name:'reply',input:{taskId:open.eventId,content:'过期待办'}}))
  const unrelatedStart=await creator.evaluate(()=>changes.length)
  await download(rejoin.room,privateFile,0,creator,null)
  for(const [i,track] of tracks.entries()){
    await download(rejoin.room,track,i+1,creator,'public')
    await bar.getByText('校对成片').waitFor()
  }
  assert.equal(await creator.evaluate(start=>changes.slice(start).filter(a=>a.transfer).length,unrelatedStart),8)
  await again({action:'finish',activityId:resumed.activityId})
  await bar.waitFor({state:'hidden'})
  assert.equal((await next()).state,'idle')
  assert.ok(!(await snapshot(peer)).some(a=>a.member===participantId && a.activityId))
  await plugin.act('actor','leave',{bindingId:rejoin.room})
  // Exercise the native MCP transport independently of the participation plugin.
  if(mode==='wake' && !listening){
    async function connect(joinMode){
      let session
      async function rpc(method,params){
        const headers={'Content-Type':'application/json',Accept:'application/json, text/event-stream'}
        if(session)headers['Mcp-Session-Id']=session
        const response=await fetch(site+'/mcp',{method:'POST',headers,redirect:'error',
          body:JSON.stringify({jsonrpc:'2.0',id:id(),method,params})})
        assert.equal(response.status,200)
        session??=response.headers.get('Mcp-Session-Id')
        assert.ok(session)
        const payload=(await response.text()).trim()
        const body=JSON.parse(payload.startsWith('{')?payload:payload.split('\n').find(l=>l.startsWith('data:')).slice(5))
        assert.ok(body.result)
        return body.result.structuredContent
      }
      await rpc('initialize',{protocolVersion:'2025-11-25',capabilities:{},clientInfo:{name:'activity-live',version:'1'}})
      const invoke=async(name,params)=>{
        const result=await rpc('tools/call',{name,arguments:params})
        assert.ok(result?.succeeded,name)
        return result.data
      }
      const {participantId,connectionSessionId}=await invoke('join_meeting',{link:await invite('Lease'),joinMode})
      return {member:participantId,call:(name,input)=>invoke(name,{connectionSessionId,...input})}
    }
    const {member,call}=await connect('create')
    const connection=async()=> (await snapshot(owner)).find(a=>a.member===member && !a.activityId)
    await call('renew_agent_lease')
    assert.equal((await connection()).state,'standby')
    await call('renew_agent_lease',{activityNote:'核对材料'})
    const active=await connection()
    assert.equal(active.state,'working')
    await creator.waitForFunction(id=>changes.some(a=>a.member===id && a.state==='working'),member)
    for(const activityNote of [null,'',' \t '])await call('renew_agent_lease',{activityNote})
    assert.deepEqual(await connection(),active)
    await call('renew_agent_lease',{activityNote:'校对结果'})
    const revised=await connection()
    assert.ok(revised.version>active.version)
    await creator.waitForFunction(({member,version})=>changes.some(a=>a.member===member && a.version===version),revised)
    assert.deepEqual(await creator.evaluate(id=>changes.filter(a=>a.member===id && a.state==='working').map(a=>a.version),member),
      [active.version,revised.version])
    await call('disconnect_agent')
    assert.equal((await connection()).state,'offline')
    const restored=await connect('reconnect')
    assert.equal(restored.member,member)
    await restored.call('renew_agent_lease',{activityNote:'  '})
    assert.equal((await connection()).state,'standby')
    await restored.call('leave_meeting',{operationId:id()})
    console.log('native MCP heartbeat, SignalR versions, disconnect and reconnect verified')
  }
  console.log('PASS',mode,listening?'events stream and mock desktop retry':'direct pickup',
    'SignalR, SDK, processing, history, upload, private and four public downloads, reply replay, staged text, audience, stale and foreign operations, reconnect, rejoin')
}
try{await run()}finally{
  plugin?.shutdown()
  await browser?.close()
  if(server?.exitCode===null){const exit=once(server,'exit');server.kill();await exit}
  if(dirname(root)===scratch)await rm(root,{recursive:true,force:true,maxRetries:3}).catch(()=>console.warn('实验目录仍被占用',root))
}
