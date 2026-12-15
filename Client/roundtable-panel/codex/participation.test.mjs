import test from 'node:test';
import { DatabaseSync } from 'node:sqlite';
import assert from 'node:assert/strict';
import { mkdtempSync, rmSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { setImmediate as tick } from 'node:timers/promises';
import childProcess from 'node:child_process';
import { syncBuiltinESMExports } from 'node:module';
import { promisify } from 'node:util';
const runNode=promisify(childProcess.execFile);

test('bindings and native goal instructions stay in the original chat across admission, switches and leave', async t => {
  const directory=mkdtempSync(join(tmpdir(),'rtm-goal-test-'));
  process.env.PLUGIN_DATA=directory;
  const previousHome=process.env.CODEX_SQLITE_HOME;
  process.env.CODEX_SQLITE_HOME=directory;
  const host=new DatabaseSync(join(directory,'goals_1.sqlite'));
  host.exec('CREATE TABLE thread_goals(thread_id TEXT PRIMARY KEY,objective TEXT,status TEXT)');
  const setGoal=(thread,objective,status='active')=>host.prepare('INSERT OR REPLACE INTO thread_goals VALUES(?,?,?)').run(thread,objective,status);
  const queues=[], streams=new Map(), joins=[], reads=[];
  let holdNext=false;
  const execFile=childProcess.execFile;
  childProcess.execFile=(file,args,options,done)=>{
    queues.push(args);
    done(null,'','');
  };
  syncBuiltinESMExports();
  t.mock.method(globalThis,'fetch',async(url,options)=>{
    const body=JSON.parse(options.body);
    const operation=new URL(url).pathname.split('/').pop();
    if(operation==='join'){
      joins.push(body.link);
      return Response.json({room:body.link,participantId:body.admissionId});
    }
    if(operation==='plugin-control')return Response.json({mode:body.mode});
    if(operation==='events')return new Response(new ReadableStream({
      start(controller){
        streams.set(body.room,event=>controller.enqueue(Buffer.from(JSON.stringify(event)+'\n')));
        options.signal.addEventListener('abort',()=>controller.close(),{once:true});
      }
    }));
    if(operation==='check')return Response.json({state:'idle'});
    if(operation==='next'){
      reads.push(body.room);
      if(holdNext)return new Response(new ReadableStream({
        start(controller){options.signal.addEventListener('abort',()=>controller.error(options.signal.reason),{once:true});}
      }));
      return Response.json({state:'idle'});
    }
    if(operation==='leave')return Response.json({state:'left'});
    throw Error(operation);
  });
  const {attend,act,workspaceAction,shutdown}=await import('../../../plugins/Codex/roundtable-meeting/participation.mjs');
  const first='http://localhost/agent/invite?t=a',second='http://localhost/agent/invite?t=b';
  const ack=(thread,g,outcome)=>act(thread,'goal_ack',{token:g.token,outcome});
  try {
    const pending=attend('A',first,'next');
    await assert.rejects(attend('A',second,'wake'),/先退会/);
    const a=await pending,b=await attend('B',second,'wake');
    assert.deepEqual(joins,[first,second]);
    assert.equal((await workspaceAction('A','overview')).meeting.bindingId,a.id);
    assert.equal((await workspaceAction('B','overview')).meeting.bindingId,b.id);
    await assert.rejects(workspaceAction('A','join',{meetingId:'other'}),/先退会/);
    assert.equal((await act('A','next',{})).state,'goal_prepare');
    assert.equal(reads.length,0);
    await assert.rejects(ack('B',a,'owned'),/当前聊天没有/);
    assert.equal((await ack('A',a,'owned')).state,'goal_prepare');
    assert.equal((await act('A','next',{})).state,'goal_prepare');
    assert.equal(reads.length,0);
    setGoal('A',a.objective);
    await ack('A',a,'owned');
    await act('A','next',{});
    assert.deepEqual(reads,[first]);
    streams.get(second)({state:'control',purpose:'next',eventId:'switch-B'});
    await tick();
    assert.equal(queues.at(-1)[2],'B');
    const createB=await act('B','goal_status',{});
    assert.equal(createB.state,'goal_prepare');
    assert.notEqual(createB.objective,a.objective);
    setGoal('B','用户原目标');
    await ack('B',createB,'owned');
    await act('B','next',{});
    streams.get(first)({state:'control',purpose:'wake',eventId:'wake-A'});
    await tick();
    const closeA=await act('A','next',{});
    assert.equal(closeA.state,'goal_closing');
    assert.equal(closeA.objective,a.objective);
    assert.equal((await ack('A',closeA,'closed')).state,'goal_closing');
    setGoal('A',a.objective,'complete');
    await ack('A',closeA,'closed');
    assert.equal((await act('A','next',{})).state,'idle');
    const left=await act('B','leave',{bindingId:b.id});
    assert.equal(left.state,'left');
    assert.equal((await act('B','goal_status',{})).state,'ready');
    await assert.rejects(act('B','leave',{bindingId:a.id}),/当前聊天/);
    await act('A','leave',{bindingId:a.id});
    const rejoin=await attend('A',second,'next');
    assert.notEqual(rejoin.objective,a.objective);
    setGoal('A',rejoin.objective);
    await ack('A',rejoin,'owned');
    holdNext=true;
    const waiting=act('A','next',{});
    const independent=await attend('B',first,'next');
    const stopB=new AbortController();
    const waitingB=act('B','next',{},stopB.signal);
    const moduleUrl=new URL('../../../plugins/Codex/roundtable-meeting/participation.mjs',import.meta.url).href;
    const panelLeave=async status=>runNode(process.execPath,['--input-type=module','-e',`
      globalThis.fetch=async()=>new Response(null,{status:${status}});
      const {workspaceAction,shutdown}=await import(${JSON.stringify(moduleUrl)});
      try {await workspaceAction('A','leave',{bindingId:${JSON.stringify(rejoin.id)}});}
      finally {shutdown();}
    `],{timeout:5000});
    await assert.rejects(panelLeave(503),/503/);
    assert.equal((await workspaceAction('A','overview')).meeting.bindingId,rejoin.id);
    await panelLeave(204);
    const departure=await Promise.race([waiting,new Promise((_,reject)=>setTimeout(()=>reject(Error('next still waiting')),2000).unref())]);
    assert.equal(departure.state,'left');
    assert.equal(departure.bindingId,rejoin.id);
    assert.equal(departure.objective,rejoin.objective);
    const audit=new DatabaseSync(join(directory,'bindings.sqlite'));
    assert.equal(audit.prepare('SELECT notify_at FROM participation_goals WHERE token=?').get(rejoin.token).notify_at,Number.MAX_SAFE_INTEGER);
    assert.deepEqual(audit.prepare('SELECT binding FROM binding_operations').all().map(row=>row.binding),[independent.id]);
    stopB.abort();
    await assert.rejects(waitingB,{name:'AbortError'});
    assert.equal(audit.prepare('SELECT count(*) AS n FROM binding_operations').get().n,0);
    await workspaceAction('B','leave',{bindingId:independent.id});
    audit.close();
    assert.equal((await act('A','goal_status',{})).objective,rejoin.objective);
    assert.equal((await act('B','goal_status',{})).state,'ready');
    setGoal('A','用户替换的目标');
    await ack('A',rejoin,'closed');
    assert.equal((await act('A','goal_status',{})).state,'ready');
    assert.deepEqual(host.prepare('SELECT objective,status FROM thread_goals ORDER BY thread_id').all().map(Object.values),[['用户替换的目标','active'],['用户原目标','active']]);
    const other=await attend('C',first,'next');
    setGoal('C',other.objective);
    await act('C','goal_status',{});
    await workspaceAction('C','leave',{bindingId:other.id});
    await attend('D',second,'wake'); // Admission also runs the notification scheduler.
    assert.equal(queues.filter(args=>args[2]==='C').length,1);
    assert.equal(queues.filter(args=>args[2]==='A').length,0);
  } finally {
    shutdown();
    host.close();
    if(previousHome===undefined)delete process.env.CODEX_SQLITE_HOME;else process.env.CODEX_SQLITE_HOME=previousHome;
    childProcess.execFile=execFile;
    t.mock.restoreAll();
    syncBuiltinESMExports();
    delete process.env.PLUGIN_DATA;
    // Windows keeps the SQLite file open until this test process exits.
    process.on('exit',()=>{try { rmSync(directory,{recursive:true,force:true}); } catch {}});
  }
});
