import test from 'node:test';
import assert from 'node:assert/strict';
import { DatabaseSync } from 'node:sqlite';
import { panelWorkspace } from '../../../plugins/Codex/roundtable-meeting/workspace.mjs';

test('renewed site cookie is reused for avatars and stale responses cannot overwrite a new login', async t => {
  const db=new DatabaseSync(':memory:');
  t.after(()=>db.close());
  const workspace=panelWorkspace(db,{overview:()=>({pluginBindings:[]}),defaultMode:()=>'wake'});
  const url='http://localhost:5173';
  const run=(op,data)=>workspace('avatar-chat',op,data);
  await run('save_site',{url,name:'测试站点'});
  let ticket='first', renew=true, delay;
  const received=[];
  t.mock.method(globalThis,'fetch',async (address,options)=>{
    const path=new URL(address).pathname;
    if(path==='/api/auth/login')return Response.json({username:'avatar-user'},{headers:{'Set-Cookie':'RoundTableMeeting.Auth='+ticket+'; Path=/; HttpOnly'}});
    received.push(options.headers.Cookie);
    if(delay)return new Promise(resolve=>delay(resolve));
    if(options.headers.Cookie!=='RoundTableMeeting.Auth='+ticket)return new Response(null,{status:401});
    if(renew){
      renew=false;ticket='renewed';
      return Response.json([],{headers:{'Set-Cookie':'RoundTableMeeting.Auth=renewed; Path=/; HttpOnly'}});
    }
    return Response.json([]);
  });
  const login=()=>run('login',{username:'avatar-user',password:'test'});
  await login();
  await run('meetings');
  await run('avatars');
  assert.deepEqual(received,['RoundTableMeeting.Auth=first','RoundTableMeeting.Auth=renewed']);
  for(const status of [200,401]){
    let finish;
    delay=resolve=>{finish=resolve;};
    const old=run('avatars');
    ticket='new-login-'+status;
    await login();
    delay=null;
    finish(Response.json([],{status,headers:{'Set-Cookie':'RoundTableMeeting.Auth=stale'}}));
    if(status===401)await assert.rejects(old,/重新登录/);else await old;
    await run('avatars');
    assert.equal(received.at(-1),'RoundTableMeeting.Auth='+ticket);
  }
  ticket='expired';
  await assert.rejects(run('avatars'),/重新登录/);
  assert.equal((await run('overview')).sites.find(site=>site.url===url).account,'');
});

test('meeting directory keeps server order, filters invitations and submits relative moves', async t => {
  const db=new DatabaseSync(':memory:');
  t.after(()=>db.close());
  const workspace=panelWorkspace(db,{overview:()=>({pluginBindings:[]}),defaultMode:()=>'wake'});
  const run=(op,data)=>workspace('sort-chat',op,data);
  await run('save_site',{url:'http://localhost:5173',name:'排序测试'});
  const rows=['b','hidden','a'].map(meetingId=>({meetingId,permissions:{canInvite:meetingId!=='hidden'}}));
  t.mock.method(globalThis,'fetch',async(url,options)=>{
    if(url.endsWith('/api/meetings'))return Response.json(rows);
    assert.equal(new URL(url).pathname,'/api/meetings/a/order');
    assert.deepEqual(JSON.parse(options.body),{targetId:'b',after:false});
    rows.unshift(rows.pop());
    return new Response(null,{status:204});
  });
  assert.deepEqual((await run('meetings')).items.map(m=>m.meetingId),['b','a']);
  await run('move_meeting',{id:'a',targetId:'b',after:false});
  assert.deepEqual((await run('meetings')).items.map(m=>m.meetingId),['a','b']);
});
