import test from 'node:test'
import assert from 'node:assert/strict'
import {mkdtempSync,rmSync} from 'node:fs'
import {join} from 'node:path'
import {tmpdir} from 'node:os'
import {DatabaseSync} from 'node:sqlite'

test('wake checks without local notices, retries failed claims and deduplicates concurrent deliveries', async t=>{
  const directory=mkdtempSync(join(tmpdir(),'activity-test-'))
  process.env.PLUGIN_DATA=process.env.CODEX_SQLITE_HOME=directory
  const {host}=await import('../../../plugins/Codex/roundtable-meeting/host.mjs')
  host.listen=false
  host.goals=false
  const {attend,act,shutdown}=await import('../../../plugins/Codex/roundtable-meeting/participation.mjs')
  const db=new DatabaseSync(join(directory,'bindings.sqlite'))
  t.after(()=>{
    db.close()
    shutdown()
    rmSync(directory,{recursive:true,force:true,maxRetries:3})
  })
  const finished=[]
  const queue=['welcome','job','second']
  let fail=true, broken=false
  const event=eventId=>({state:'event',eventId,businessAction:eventId!=='welcome',purpose:eventId==='welcome'?'Notification':'ActionRequired'})
  t.mock.method(globalThis,'fetch',async(url,options)=>{
    const {eventId}=JSON.parse(options.body)
    const operation=url.split('/').pop()
    if(operation==='join')return Response.json({room:'local',participantId:'p'})
    if(operation==='plugin-control')return Response.json({mode:'wake'})
    if(operation==='leave')return Response.json({state:'left'})
    if(operation==='complete'){finished.push(eventId);return Response.json(true)}
    if(operation==='check'){
      if(broken)return Response.json({error:'unavailable'},{status:503})
      return Response.json(queue.length?event(queue[0]):{state:'idle'})
    }
    assert.equal(operation,'read')
    if(queue[0]===eventId)queue.shift()
    if(eventId==='job' && fail){fail=false;throw Error('lost response')}
    return Response.json(event(eventId))
  })
  const {id}=await attend('T','http://localhost/agent/invite?t=dummy','wake')
  const next=()=>act('T','next',{})
  assert.equal((await next()).eventId,'welcome')
  await assert.rejects(next(),/lost response/)
  assert.equal((await next()).eventId,'job')
  db.prepare("INSERT INTO notices VALUES(?,?,'wake')").run(id,'job')
  const pair=await Promise.all([next(),next()])
  assert.deepEqual(pair.map(e=>e.eventId||e.state).sort(),['idle','second'])
  assert.deepEqual(finished,['welcome'])
  broken=true
  await assert.rejects(next(),/unavailable/)
  assert.equal(db.prepare('SELECT mode FROM binding_modes').get().mode,'wake')
  await act('T','leave',{bindingId:id})
  assert.equal(db.prepare('SELECT count(*) n FROM receipts').get().n,0)
})

test('SDK merges live changes during refresh and rejects late work after completion or reconnect',async ()=>{
  const {connectScene}=await import('../../roundtable-scene-sdk/index.js')
  const requests=[]
  const port={postMessage:data=>requests.push(data)}
  const client=connectScene(port,{},'connected',{})
  let visible
  const stop=client.onAgentActivity(items=>{visible=items})
  const send=data=>port.onmessage({data})
  const data={member:'alpha',activityId:'one',scope:'public',state:'working',version:1,text:'准备'}
  const sync=async items=>{
    const {id,kind}=requests.shift()
    assert.equal(kind,'activities')
    send({id,value:items})
    await Promise.resolve()
  }
  const live=values=>send({kind:'agentActivity',activity:{...data,...values}})
  live({version:2,text:'复核'})
  await sync([data])
  assert.equal(visible[0].text,'复核')
  live({version:1})
  live({activityId:'two',expiresAt:new Date(0).toISOString()})
  assert.deepEqual(visible.map(a=>a.text),['复核'])
  send({kind:'activitySync'})
  live({version:3,state:'completed'})
  await sync([data])
  live({version:2})
  assert.deepEqual(visible,[])
  live({activityId:'other'})
  send({kind:'connectionState',state:'reconnecting'})
  assert.deepEqual(visible,[])
  send({kind:'connectionState',state:'connected'})
  await sync([{...data,activityId:'third'}])
  live({activityId:'other',version:2})
  assert.deepEqual(visible.map(a=>a.activityId),['third'])
  stop()
  live({activityId:'after-dispose'})
  assert.deepEqual(visible.map(a=>a.activityId),['third'])
})
