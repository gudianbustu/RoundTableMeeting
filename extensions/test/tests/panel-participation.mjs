// Invoked by installed.mjs against its isolated Kestrel host. Capture desktop wakeups locally.
import assert from 'node:assert/strict'
import {randomUUID} from 'node:crypto'
import {setTimeout as delay} from 'node:timers/promises'
import {host} from '../../../plugins/Codex/roundtable-meeting/host.mjs'

const [, , site, directory] = process.argv
const wakeups = []
Object.assign(host, {directory, goals:false, stableChatId:true,
  deliver:async (thread,message)=>{wakeups.push({thread,message})}})
const {workspaceAction, act, runSceneTool, shutdown} = await import('../../../plugins/Codex/roundtable-meeting/participation.mjs')
const login = await fetch(site+'/api/auth/login',{method:'POST',headers:{Origin:site,'Content-Type':'application/json'},
  body:JSON.stringify({username:'alice',password:'123456'})})
assert.equal(login.status,200)
const cookie = login.headers.getSetCookie().map(line=>line.split(';')[0]).join('; ')
async function owner(path, body, method='POST') {
  const response = await fetch(site+path,{method,headers:{Origin:site,Cookie:cookie,'Content-Type':'application/json'},body:JSON.stringify(body)})
  assert.ok(response.ok, path+' '+response.status)
  return response.json()
}

async function exercise(mode) {
  const thread=randomUUID()
  const panel=(op,data)=>workspaceAction(thread,op,data)
  await panel('save_site',{name:'Test',url:site})
  await panel('login',{username:'alice',password:'123456'})
  const avatars=await panel('avatars')
  const view=await panel('save_profile',{name:'Panel '+mode,avatar:avatars.items[0].id})
  await panel('set_default_mode',{mode})
  const scenes=await panel('scenes')
  assert.ok(scenes.items.some(scene=>scene.id==='test'))
  const {meetingId}=await panel('create',{name:'Panel '+mode,requestId:randomUUID(),sceneId:'test'})
  const request=await panel('join',{meetingId,identity:view.identity})
  const beforeJoin = await panel('overview')
  const joinedSignal = workspaceAction(thread, 'wait_state', {version:beforeJoin.changeVersion, watchId:randomUUID()}, AbortSignal.timeout(12000))
  const joined=await panel('confirm_join',request)
  assert.notEqual((await joinedSignal).version, beforeJoin.changeVersion)
  assert.equal(joined.state,'joined')
  assert.equal(joined.mode,mode)
  assert.match(joined.guide,/meeting_panel\.scene_tools.*\bscene_call\b/)
  const replay=await panel('confirm_join',request)
  assert.equal(replay.room,joined.room)
  assert.equal(replay.participantId,joined.participantId)
  async function receive(){
    const signal=AbortSignal.timeout(12000)
    if(mode==='wake'){
      while(!wakeups.some(w=>w.thread===thread))await delay(50,undefined,{signal})
      wakeups.splice(wakeups.findIndex(w=>w.thread===thread),1)
    }
    return act(thread,'next',{},signal)
  }
  const welcome=await receive()
  assert.equal(welcome.purpose,'Notification')
  assert.equal(welcome.room,joined.room)
  assert.match(welcome.afterHandling,/meeting_panel\.scene_tools.*\bscene_call\b/)
  const rename = {room:welcome.room,displayName:'小圆桌'}
  await assert.rejects(act(randomUUID(),'rename_self',rename),/当前聊天没有此会议绑定/)
  assert.deepEqual(await act(thread,'rename_self',rename),{status:'renamed'})
  const details = await owner('/api/meetings/'+meetingId,undefined,'GET')
  assert.equal(details.participants.find(p=>p.participantId===joined.participantId)?.displayName,rename.displayName)
  const catalog=await runSceneTool(thread,'scene_tools',{room:welcome.room})
  assert.equal(catalog.sceneId,'test')
  const taskId=randomUUID()
  const route='/api/rooms/'+meetingId+'/scene/test/'+catalog.sceneGeneration
  await owner(route+'/assign',{amount:5,recipient:joined.participantId,operationId:taskId})
  // In wake mode, the next call acknowledges the welcome before the listener can offer the assignment.
  const nextEvent=async()=>{
    if(mode==='wake'){
      const result=await act(thread,'next',{})
      if(result.state!=='idle')return result
    }
    return receive()
  }
  const task=await nextEvent()
  assert.equal(task.eventId,taskId)
  assert.equal(task.purpose,'ActionRequired')
  const result=await runSceneTool(thread,'scene_call',{room:task.room,sceneGeneration:catalog.sceneGeneration,name:'test_apply',input:{taskId}})
  assert.equal(result.value,5)
  await owner(route+'/increment',{operationId:randomUUID(),recipient:joined.participantId})
  assert.equal((await nextEvent()).purpose,'Notification')
  const beforeLeave = await panel('overview')
  const leftSignal = workspaceAction(thread, 'wait_state', {version:beforeLeave.changeVersion, watchId:randomUUID()}, AbortSignal.timeout(12000))
  await panel('leave',{bindingId:joined.room})
  await leftSignal
  assert.ok(!(await panel('overview')).meeting)
}
try {
  await exercise('wake')
  await exercise('next')
  console.log('Panel create, confirm, welcome and scene assignment passed in wake and next modes.')
} finally {shutdown()}
