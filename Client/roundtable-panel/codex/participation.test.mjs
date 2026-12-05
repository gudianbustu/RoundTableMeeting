import test from 'node:test';
import assert from 'node:assert/strict';
import { mkdtempSync, rmSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { setImmediate as tick } from 'node:timers/promises';
import childProcess from 'node:child_process';
import { syncBuiltinESMExports } from 'node:module';

test('bindings and native goal instructions stay in the original chat across admission, switches and leave', async t => {
  const directory=mkdtempSync(join(tmpdir(),'rtm-goal-test-'));
  process.env.PLUGIN_DATA=directory;
  const queues=[], streams=new Map(), joins=[], reads=[];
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
    if(operation==='next'){reads.push(body.room);return Response.json({state:'idle'});}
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
    await ack('A',a,'owned');
    await act('A','next',{});
    assert.deepEqual(reads,[first]);
    streams.get(second)({state:'control',purpose:'next',eventId:'switch-B'});
    await tick();
    assert.equal(queues.at(-1)[2],'B');
    const createB=await act('B','goal_status',{});
    assert.equal(createB.state,'goal_prepare');
    assert.notEqual(createB.objective,a.objective);
    await ack('B',createB,'preserved');
    await act('B','next',{});
    streams.get(first)({state:'control',purpose:'wake',eventId:'wake-A'});
    await tick();
    const closeA=await act('A','next',{});
    assert.equal(closeA.state,'goal_closing');
    assert.equal(closeA.objective,a.objective);
    await ack('A',closeA,'closed');
    assert.equal((await act('A','next',{})).state,'idle');
    const left=await act('B','leave',{bindingId:b.id});
    assert.equal(left.state,'left');
    assert.equal((await act('B','goal_status',{})).state,'ready');
    await assert.rejects(act('B','leave',{bindingId:a.id}),/当前聊天/);
    await act('A','leave',{bindingId:a.id});
    const rejoin=await attend('A',second,'next');
    assert.notEqual(rejoin.objective,a.objective);
    await ack('A',rejoin,'owned');
    await workspaceAction('A','leave',{bindingId:rejoin.id});
    assert.equal((await act('A','goal_status',{})).objective,rejoin.objective);
    assert.equal((await act('B','goal_status',{})).state,'ready');
    await ack('A',rejoin,'closed');
  } finally {
    shutdown();
    childProcess.execFile=execFile;
    t.mock.restoreAll();
    syncBuiltinESMExports();
    delete process.env.PLUGIN_DATA;
    // Windows keeps the SQLite file open until this test process exits.
    process.on('exit',()=>{try { rmSync(directory,{recursive:true,force:true}); } catch {}});
  }
});
