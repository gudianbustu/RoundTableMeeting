// End-to-end desktop assembly, simulated local CLI, isolated MCP processes and Chromium.
import assert from 'node:assert/strict';
import { mkdtempSync, readFileSync, writeFileSync, mkdirSync, chmodSync, unlinkSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { pathToFileURL } from 'node:url';
import { spawn,execFileSync } from 'node:child_process';
import { once } from 'node:events';
import { createServer } from 'node:http';
import { createInterface } from 'node:readline';
import { DatabaseSync } from 'node:sqlite';
import { chromium } from '../roundTableMeeting/node_modules/@playwright/test/index.mjs';

const root=mkdtempSync(join(tmpdir(),'roundtable-orca-'));
console.log('Isolated output',root);
const build=join(root,'build');
execFileSync(process.execPath,['plugins/build-desktop.mjs'],{env:{...process.env,ROUNDTABLE_PLUGIN_OUTPUT:build}});
const dir=join(build,'Orca','roundtable-meeting');
const asURL=filename=>pathToFileURL(join(dir,filename)).href;
const ids=['alpha','bravo','charlie','delta'].map(x=>'session-'+x+'-01234567');
let agents=ids.map((orcaSessionId,i)=>({orcaSessionId,kind:'chat',title:'untrusted',workspace:'工作区A',
  agent:'Codex',state:'done',updatedAt:1731234567000+i,lastAssistantMessage:'private'}));
let chats=ids.map(id=>({id,title:'开发例会',lastAsked:'private',lastSaid:'private'}));
const cliFile=join(root,'cli.json'), sent=join(root,'sent.txt');
writeFileSync(sent,'');
const sync=(options={})=>writeFileSync(cliFile,JSON.stringify({agents,chats,...options}));
sync();
const mock=join(root,'mock.mjs');
writeFileSync(mock,`
import cp from 'node:child_process';
import {readFileSync,appendFileSync} from 'node:fs';
import {syncBuiltinESMExports} from 'node:module';
import {promisify} from 'node:util';
const local=fetch;
globalThis.fetch=(url,params)=>{
  if(url==='http://127.0.0.1:1/api/meetings' && params.method==='GET')
    return Response.json([{name:'另一站点的会议',meetingId:'other',permissions:{canInvite:true}}]);
  if(new URL(url).origin!==process.env.TEST_SITE)throw Error('external URL refused');
  return local(url,params);
};
const fake=async(file,args)=>{
  if(file!==process.execPath && file!==process.env.TEST_WORKER_CLI)throw Error('real CLI disabled');
  const {agents,chats,deny,fail,offline,uncertain}=JSON.parse(readFileSync(process.env.CLI_DATA));
  let result;
  switch(args.slice(0,2).join(' ')){
    case 'agent list':
      if(offline)throw Error('private');
      result={agents:[...agents,{kind:'terminal',orcaSessionId:'excluded'}]};break;
    case 'bot list':result={bots:[{name:'圆桌总管',id:'bot'},{name:'remote',id:'remote',server:{}}]};break;
    case 'bot chats':
      if(deny || !args.includes('bot'))throw Error('private');
      result={chats};break;
    case 'agent send':
      if(fail)throw Object.assign(Error('private'),{stderr:JSON.stringify({error:{code:'agent_unknown'}})});
      appendFileSync(process.env.SENT,JSON.stringify(args)+'\\n');
      const replay=args.includes('--retry-request')?args[args.indexOf('--retry-request')+1]:undefined;
      if(uncertain && !replay)throw Object.assign(Error('private'),{
        stdout:JSON.stringify({ok:false,error:{code:'operation_unknown',data:{orchestrationRequestId:uncertain.id}}})
      });
      result={status:'accepted',receipt:{requestId:replay||'receipt'}};break;
    default:throw Error('unexpected CLI');
  }
  return {stdout:JSON.stringify({ok:true,result})};
};
cp.execFile=Object.assign(()=>{throw Error('real CLI disabled')},{[promisify.custom]:fake});
syncBuiltinESMExports();
`.replace(/\r?\n/g,'\r\n'));
const meetings=[{name:'设计评审',meetingId:'meeting',permissions:{canInvite:true}}];
let tickets=0,creates=0,refuse=false,loseJoin=false,failJoin=false,failMode=0,atInvitation,holdControl,holdJoin;
const admissions=[],controls=[],streams=new Set();
const service=createServer(async(req,res)=>{
  let payload='';for await(const chunk of req)payload+=chunk;
  const data=JSON.parse(payload||'{}');
  const json=value=>res.end(JSON.stringify(value));
  if(req.url==='/api/auth/login'){
    res.setHeader('Set-Cookie','RoundTableMeeting.Auth=private');return json({username:'local'});
  }
  if(req.url==='/api/scenes')return json([{id:'meeting',name:'会议'}]);
  if(req.url==='/api/meetings'){
    if(req.method==='GET')return json(meetings);
    const meeting={meetingId:'meeting-'+(++creates),name:data.name,permissions:{canInvite:true}};
    meetings.push(meeting);return json({meeting});
  }
  if(req.url.endsWith('/agent-invitations')){atInvitation?.();return json({signedTicket:'ticket-'+(++tickets)})}
  if(req.url.startsWith('/api/meetings/') && req.method==='GET'){
    const m=meetings.find(m=>req.url.endsWith('/'+m.meetingId));
    return json({...m,participants:m===meetings[0]?[{participantId:'direct-member',displayName:'直入成员'}]:[]});
  }
  if(req.url==='/api/agent/plugin/join'){
    admissions.push(data.admissionId);
    if(holdJoin){const handle=holdJoin;holdJoin=undefined;handle(res);return}
    if(loseJoin){res.destroy();return}
    if(failJoin){res.statusCode=503;return json({error:'private-join-detail'})}
    if(refuse){res.statusCode=403;return json({error:'未获准入'})}
    return json({room:'private-'+data.admissionId,participantId:data.link.endsWith('direct')?'direct-member':'member'});
  }
  if(req.url==='/api/agent/plugin-control')controls.push(data.mode);
  if(req.url==='/api/agent/plugin-control' && holdControl){
    const handle=holdControl;holdControl=undefined;handle(res);return;
  }
  if(req.url==='/api/agent/plugin-control' && failMode){res.statusCode=failMode;return json({})}
  if(req.url==='/api/agent/plugin-control')return json({mode:data.mode});
  if(req.url==='/api/agent/plugin/events'){
    streams.add(res);res.on('close',()=>streams.delete(res));res.write('\n');return;
  }
  if(req.url.endsWith('/control/next')){
    for(const stream of streams)stream.write(JSON.stringify({state:'mode',mode:'next'})+'\n');
    return json({});
  }
  if(req.url.endsWith('/leave'))return json({state:'left'});
  res.statusCode=404;json({});
});
service.listen(0,'127.0.0.1');await once(service,'listening');
const site='http://127.0.0.1:'+service.address().port;
Object.assign(process.env,{ORCA_USER_DATA_PATH:root,ORCA_CLI_COMMAND:process.execPath,TEST_SITE:site,CLI_DATA:cliFile,SENT:sent});
const clients=[];
function client(id){
  const child=spawn(process.execPath,['--import',pathToFileURL(mock).href,join(dir,'mcp/server.mjs')],
    {env:{...process.env,ORCA_AGENT_SESSION_ID:id},stdio:['pipe','pipe','inherit']});
  clients.push(child);
  const lines=createInterface({input:child.stdout})[Symbol.asyncIterator]();
  return async(name,args)=>{
    child.stdin.write(JSON.stringify({id:1,jsonrpc:'2.0',method:'tools/call',params:{name,arguments:args}})+'\n');
    const {result,error}=JSON.parse((await lines.next()).value);
    if(error || result.isError)throw Error(error?.message||result.content[0].text);
    return JSON.parse(result.content[0].text);
  };
}
const browser=await chromium.launch();
let db,shutdown;
try{
  await import(pathToFileURL(mock).href);
  const handlers=new Map();
  const {default:activate}=await import(asURL('src/worker.mjs'));
  ({shutdown}=await import(asURL('participation.mjs')));
  activate({panels:{handle:(name,fn)=>handlers.set(name,fn)}});
  const call=(name,data={})=>handlers.get(name)({expectedSite:site,...data});
  const state=()=>handlers.get('state')({});
  assert.equal(handlers.has('confirm_join'),false);
  await handlers.get('save_site')({url:site,name:'本机站点'});
  await call('login',{username:'local',password:'synthetic'});
  db=new DatabaseSync(join(root,'plugins-data','roundtable-meeting','bindings.sqlite'));
  db.exec('PRAGMA busy_timeout=5000'); // same lock handling as participation.mjs
  db.prepare('INSERT INTO profiles(site,id,name,avatar,image,rolePrompt) VALUES(?,?,?,?,?,?)')
    .run(site,'profile','设计师','avatar','data:image/gif;base64,R0lGODlhAQABAAD/ACwAAAAAAQABAAACADs=','逐项核对设计');
  const original=agents;
  await call('set_default_mode',{mode:'next'});
  assert.equal((await state()).defaultMode,'next');
  await call('set_default_mode',{mode:'wake'});
  await call('select_profile',{id:'profile'});
  const bindings=()=>db.prepare('SELECT * FROM bindings').all();
  const list=async()=>call('chats.list');
  const {resolveCli,requireChat}=await import(asURL('src/host.mjs'));
  const node=process.execPath;
  assert.equal(resolveCli(),node);
  await requireChat(ids[0]);
  delete process.env.ORCA_CLI_COMMAND;
  assert.throws(resolveCli,/命令行/);assert.throws(resolveCli,/命令行/);
  process.env.ORCA_CLI_COMMAND='node';assert.throws(resolveCli,/命令行/);
  delete process.env.ORCA_CLI_COMMAND;
  process.execPath=join(root,process.platform==='win32'?'Orca.exe':'orca');
  const cli=join(root,'resources/bin',process.platform==='win32'?'orca.exe':'orca');
  mkdirSync(join(root,'resources/bin'),{recursive:true});
  assert.throws(resolveCli,/命令行/);
  writeFileSync(cli,'synthetic');chmodSync(cli,0o700);
  process.env.TEST_WORKER_CLI=cli;
  assert.equal(resolveCli(),cli);
  await requireChat(ids[0]);
  unlinkSync(cli);
  await assert.rejects(requireChat(ids[0]));
  process.execPath=node;process.env.ORCA_CLI_COMMAND=node;
  const meta=await list();
  assert.equal(meta.items.length,4);
  assert.ok(meta.items.every(i=>i.title==='开发例会'));
  assert.doesNotMatch(JSON.stringify(meta),/private|untrusted|remote/);
  sync({chats:[]});
  assert.ok((await list()).items.every(i=>!i.title && !i.bot));
  const project={...agents[0],repo:'Project',title:'Project chat'};
  sync({agents:[project],chats:[]});
  assert.equal((await list()).items[0].title,'Project chat');
  sync({agents:[project]});assert.equal((await list()).items[0].title,'开发例会');
  sync({agents:[project],deny:true});assert.ok(!(await list()).items[0].title);
  sync({agents:[{...project,title:'unknown'}],chats:[]});assert.ok(!(await list()).items[0].title);
  sync({agents:[...agents,agents[0]]});
  assert.equal((await list()).items.length,3);
  sync({deny:true});
  assert.ok((await list()).items.every(i=>!i.title));
  sync({offline:true});await assert.rejects(list,/检查本机权限/);
  sync({chats:[...chats,{...chats[0],title:'歧义'}]});assert.ok(!(await list()).items[0].title);
  agents=[];sync();
  const page=await browser.newPage({viewport:{width:320,height:700}});
  page.setDefaultTimeout(6000);
  page.on('pageerror',error=>console.error(error));
  await page.route('**/*',route=>route.request().url()===asURL('panel/index.html')?route.continue():route.abort());
  await page.exposeFunction('request',async(name,input)=>handlers.get(name)(input));
  await page.addInitScript(()=>{
    window.orca={plugin:{request:window.request},on:(name,fn)=>{window[name]=fn}};
  });
  await page.goto(asURL('panel/index.html'));
  const paint=async dark=>{
    await page.addStyleTag({content:':root{--orca-font-sans:system-ui;--orca-ring:#3986f4;--orca-background:'+
      (dark?'#1c1d22;--orca-secondary:#2b2c33;--orca-muted-foreground:#b7bbc8;--orca-foreground:#f3f3f4;--orca-border:#444650':
        '#fff;--orca-secondary:#f5f6f8;--orca-muted-foreground:#525764;--orca-foreground:#171a22;--orca-border:#d8dae0')+'}'});
  };
  await paint(false);
  const click=name=>page.getByRole('button',{name,exact:true}).click();
  const see=text=>page.getByText(text,{exact:false}).first().waitFor();
  const shot=async name=>page.screenshot({path:join(root,name+'.png')});
  await see('设计评审');
  await shot('home');
  await click('新建会议并加入');
  await page.getByLabel('会议名称').fill('新建会');
  await click('创建并加入');
  await see('没有可投递的聊天');
  assert.equal(creates,1);assert.equal(readFileSync(sent,'utf8'),'');
  await click('取消');
  await click('加入「新建会」');
  agents=original;sync();
  await click('刷新');
  const radios=page.getByRole('radio');
  await radios.nth(3).waitFor();assert.equal(await radios.count(),4);
  assert.equal(await page.locator('input:checked').count(),0);
  await shot('picker');
  await paint(true);await shot('dark-picker');await paint(false);
  await page.getByLabel('搜索参会聊天').fill('工作区A');
  await radios.first().focus();await page.keyboard.press('Space');
  chats[0].title='改名后';agents=[...agents].reverse();sync();
  await click('刷新');await see('改名后');
  assert.equal(await page.locator('input:checked').inputValue(),ids[0]);
  agents=[original[1]];sync();await click('刷新');await see('所选聊天已关闭');
  assert.equal(await page.locator('input:checked').count(),0);
  agents=original;sync();await click('刷新');
  await page.getByLabel('搜索参会聊天').fill('改名后');
  await radios.first().check();
  sync({fail:true});await click('发送确认请求');await see('请求未送达');
  assert.equal(creates,1);sync();await click('重试投递');await see('已受理请求');
  await see('指定聊天 · 改名后');await shot('waiting');
  assert.equal(await page.getByText('重试投递').count(),0);
  assert.equal(creates,1);
  const delivery=JSON.parse(readFileSync(sent,'utf8').trim());
  assert.equal(delivery[delivery.indexOf('--id')+1],ids[0]);
  assert.doesNotMatch(JSON.stringify(delivery),/ticket-|private/);
  const requestId=delivery[delivery.indexOf('--text')+1].match(/requestId=([\da-f-]+)/)[1];
  assert.equal((await state()).attending.length,0);
  assert.equal((await call('start_join',{target:ids[0],requestId,retry:true})).state,'delivered');
  assert.equal(JSON.parse(readFileSync(sent,'utf8').trim())[1],'send');
  const A=client(ids[0]),B=client(ids[1]),missing=client('');
  const confirm=(peer,id=requestId)=>peer('meeting_confirm_join',{requestId:id});
  await assert.rejects(missing('meeting_attend',{link:site+'/agent/invite?t=direct'}),/聊天 ID/);
  await assert.rejects(confirm(B),/仅指定/);
  await assert.rejects(call('start_join',{target:ids[1],requestId}),/不符/);
  await assert.rejects(B('meeting_confirm_join',{requestId,threadId:ids[0]}),/仅接受/);
  agents=[original[1]];sync();await assert.rejects(confirm(A),/已关闭/);
  assert.equal(admissions.length,0);agents=original;sync();
  const result=await confirm(A);
  assert.match(result.guide,/逐项核对/);
  assert.equal((await confirm(A)).bindingId,result.bindingId);
  assert.equal(admissions.length,1);
  await see('退出会议');
  await paint(true);await shot('joined');
  assert.doesNotMatch(JSON.stringify(await state()),/private|ticket-/);
  await page.getByRole('switch').click();
  await see('通过 next 等待消息');
  await click('退出会议');
  await see('设计评审');
  await assert.rejects(confirm(A),/已取消/);
  console.log('target confirmation, UI mode change and leave OK');
  await click('加入「设计评审」');
  await click('由聊天主动认领');
  const command=await page.getByLabel('认领指令').inputValue();
  assert.doesNotMatch(command,/ticket-|private/);
  const claim=command.match(/requestId=([\da-f-]+)/)[1];
  assert.doesNotMatch(JSON.stringify(await state()),new RegExp(claim));
  assert.equal(bindings().length,0);
  await shot('claim');
  const race=await Promise.allSettled([confirm(A,claim),confirm(B,claim)]);
  const winners=race.filter(x=>x.status==='fulfilled');
  assert.equal(winners.length,1,JSON.stringify(race));
  const i=race.findIndex(x=>x.status==='fulfilled');
  const winner=[A,B][i];
  await see('退出会议');
  assert.equal((await state()).attending[0].thread,ids[i]);
  assert.equal((await confirm(winner,claim)).bindingId,winners[0].value.bindingId);
  assert.equal(admissions.length,2);
  await click('退出会议');await see('设计评审');
  agents=[];sync();
  db.exec("UPDATE sites SET identity=''; UPDATE profiles SET site='hidden'");
  await page.reload();
  await click('新建会议');
  await page.getByLabel('会议名称').fill('先建会');
  await click('创建会议');
  await see('先建会');
  assert.equal(creates,2);
  assert.equal(bindings().length,0);
  db.prepare("UPDATE profiles SET site=?").run(site);
  agents=original;sync();
  console.log('exclusive claim and idempotent replay OK');
  const selection=async()=>{
    const current=await state();
    return {kind:'claim',meetingId:'meeting',identity:'profile',name:current.profiles[0].name,
      account:current.sites.find(s=>s.url===site).account,mode:current.defaultMode,revision:current.revision};
  };
  const make=async()=> (await call('join',await selection())).requestId;
  const cancelled=await make(),expired=await make(),other=await make();
  await call('cancel_join',{requestId:cancelled});
  await assert.rejects(confirm(A,cancelled),/已取消/);
  db.prepare('UPDATE join_requests SET expires=0 WHERE id=?').run(expired);
  await assert.rejects(confirm(A,expired),/过期/);
  await assert.rejects(confirm(A,''),/完整/);
  await call('save_site',{url:'http://127.0.0.1:1',name:'other'});
  await assert.rejects(confirm(A,other),/已取消|站点/);
  await handlers.get('select_site')({url:site});
  await assert.rejects(confirm(A,other),/已取消|选择已变化/);
  const retry=await make();
  refuse=true;await assert.rejects(confirm(A,retry),/未获准入/);refuse=false;
  await assert.rejects(confirm(B,retry),/仅指定/);
  const joined=await confirm(A,retry);
  await call('leave',{bindingId:joined.bindingId});
  // Keep a real picker open while a second writer changes the same site.
  const account=value=>db.prepare('UPDATE sites SET account=? WHERE url=?').run(value,site);
  const rename=value=>db.prepare("UPDATE profiles SET name=? WHERE id='profile'").run(value);
  const beforeTickets=tickets;
  await page.reload();await click('加入「设计评审」');await see('由聊天主动认领');
  account('R');
  await click('由聊天主动认领');await see('返回会议列表重新选择');
  assert.equal(tickets,beforeTickets);
  account('local');
  await page.reload();await click('加入「设计评审」');await see('由聊天主动认领');
  rename('Bob');
  await click('由聊天主动认领');await see('返回会议列表重新选择');
  assert.equal(tickets,beforeTickets);
  rename('设计师');
  const stale=await selection();
  await call('set_default_mode',{mode:'next'});
  await assert.rejects(call('join',stale),/重新选择/);
  await call('set_default_mode',{mode:'wake'});
  await assert.rejects(call('join',stale),/重新选择/);
  for(const op of ['create','join_account_by_code'])
    await assert.rejects(call(op,{revision:stale.revision}),/重新选择/);
  const requestCount=()=>db.prepare('SELECT count(*) n FROM join_requests').get().n;
  const count=requestCount();
  for(const swap of [
    ()=>{const pick=db.prepare("INSERT OR REPLACE INTO preferences VALUES('',?)");pick.run('http://127.0.0.1:1');pick.run(site)},
    ()=>{account('R');account('local')},()=>{rename('Bob');rename('设计师')},
    ()=>db.exec("INSERT OR REPLACE INTO plugin_preferences VALUES('join_mode','next');INSERT OR REPLACE INTO plugin_preferences VALUES('join_mode','wake')")]){
    atInvitation=swap;
    await assert.rejects(make(),/重新选择/);
    assert.equal(requestCount(),count);
  }
  atInvitation=undefined;
  const invalidated=await make();
  account('R');account('local');
  await assert.rejects(confirm(A,invalidated),/选择已变化/);
  console.log('stale UI, same-ID rename and A-B-A guards OK');

  const attempts=()=>readFileSync(sent,'utf8').trim().split('\n').map(s=>JSON.parse(s));
  for(const kind of ['target','claim']){
    await page.reload();await click('加入「设计评审」');
    let old;
    if(kind==='target'){
      await radios.first().check();await click('发送确认请求');await see('已受理请求');
      old=attempts().at(-1).join(' ').match(/requestId=([\da-f-]+)/)[1];
    }else{
      await click('由聊天主动认领');
      old=(await page.getByLabel('认领指令').inputValue()).match(/requestId=([\da-f-]+)/)[1];
    }
    const sends=attempts().length;
    const otherSite='http://127.0.0.1:1';
    if(kind==='target')db.prepare("UPDATE sites SET account='other-user' WHERE url=?").run(otherSite);
    await handlers.get('select_site')({url:otherSite});
    await click('查看入会结果');await see('站点已更改，请返回会议列表');
    await click('取消');await see('站点已更改，请返回会议列表');
    await shot('switched-'+kind);
    await click('返回会议列表');
    if(kind==='target')await see('另一站点的会议');
    else {await see('登录圆桌');await see(otherSite)}
    assert.equal(await page.getByLabel('切换站点').inputValue(),otherSite);
    await shot('returned-'+kind);
    assert.equal(attempts().length,sends);
    const row=db.prepare('SELECT * FROM join_requests WHERE id=?').get(old);
    assert.equal(row.site,site);assert.equal(row.binding,null);
    if(kind==='target')assert.equal(JSON.parse(row.details).intent.delivery.state,'delivered');
    await assert.rejects(confirm(A,old),/站点/);
    await page.getByLabel('切换站点').selectOption(site);await see('设计评审');
    if(kind==='target')db.prepare("UPDATE sites SET account='' WHERE url=?").run(otherSite);
    await assert.rejects(confirm(A,old),/选择已变化/);
  }
  console.log('stale target and claim pages return without cross-site writes or redelivery OK');
  const cliId='b17c2416-7ee5-4d32-a3e4-d36c80cc9e71';
  for(const id of [undefined,cliId]){
    const target=ids[0];
    const data={...await selection(),kind:'target',target};
    const {requestId}=await call('join',data);
    const send=opts=>call('start_join',{target,requestId,...opts});
    const initial=attempts().length;
    sync({uncertain:{id}});
    const results=await Promise.all([send(),send()]);
    assert.ok(results.every(x=>x.state==='unknown'));
    assert.equal(attempts().length,initial+1);
    await send({retry:true});
    assert.equal(attempts().length,initial+1);
    const checked=await send({checkReceipt:true});
    if(id){
      const command=attempts().at(-1);
      assert.deepEqual(command.slice(-2),['--retry-request',cliId]);
      assert.deepEqual(command.slice(0,-2),attempts()[initial]);
      assert.equal(checked.state,'delivered');
    }else assert.equal(checked.state,'unknown');
    assert.equal(attempts().length,initial+(id?2:1));
    await call('cancel_join',{requestId});
    await assert.rejects(confirm(A,requestId),/已取消/);
    sync();
  }
  console.log('unknown sends never repeated, original receipt replay only OK');

  for(const failure of ['lost','mode','unavailable']){
    const target=ids[0];
    const {requestId}=await call('join',{...await selection(),kind:'target',target});
    loseJoin=failure==='lost';failMode=loseJoin?0:failure==='mode'?502:503;
    const initial=admissions.length;
    await assert.rejects(confirm(A,requestId),failure==='lost'?/fetch|socket|network/i:/未确认入会模式/);
    loseJoin=false;failMode=0;
    const reservation=bindings()[0];
    assert.equal(reservation.room,null);
    assert.equal(reservation.id,admissions[initial]);
    db.prepare('UPDATE join_requests SET expires=0 WHERE id=?').run(requestId);
    await assert.rejects(call('cancel_join',{requestId}),/入会未完成/);
    const sends=attempts().length;
    assert.equal((await call('start_join',{target,requestId})).state,'confirming');
    assert.equal(attempts().length,sends);
    const snapshot=await state();
    assert.equal(snapshot.attending.length,0);
    assert.equal(snapshot.recovering.length,1);
    assert.doesNotMatch(JSON.stringify(snapshot),/ticket-|private|\/agent\/invite/);
    assert.ok(!JSON.stringify(snapshot).includes(requestId));
    const resume={target,bindingId:reservation.id};
    await assert.rejects(call('recover_join',{...resume,target:ids[1]}),/唯一/);
    await assert.rejects(confirm(B,requestId),/仅指定/);
    account('R');
    assert.equal((await state()).recovering.length,0);
    await assert.rejects(call('recover_join',resume),/账号/);
    await assert.rejects(confirm(A,requestId),/账号/);
    account('local');
    await handlers.get('select_site')({url:'http://127.0.0.1:1'});
    assert.equal((await state()).recovering.length,0);
    await assert.rejects(confirm(A,requestId),/站点/);
    await handlers.get('select_site')({url:site});
    await page.reload();
    await see('入会未完成');await see('改名后');
    await see(failure==='lost'?'入会结果未知':'接收方式待确认');
    await click('获取原聊天恢复指令');
    const instruction=await page.getByLabel('恢复指令').inputValue();
    assert.ok(instruction.includes(requestId));
    assert.doesNotMatch(instruction,/ticket-|private|\/agent\/invite/);
    await shot('resume-'+failure);
    const newProcess=client(target);
    const resumed=await confirm(newProcess,requestId);
    assert.equal(resumed.bindingId,reservation.id);
    assert.equal((await confirm(A,requestId)).bindingId,reservation.id);
    assert.equal(admissions.length,initial+(failure==='lost'?2:1));
    assert.ok(admissions.slice(initial).every(id=>id===reservation.id));
    assert.equal((await state()).recovering.length,0);
    await see('已入会');await see('改名后');
    await shot('bound');
    await call('leave',{bindingId:resumed.bindingId});
    await assert.rejects(confirm(A,requestId),/已取消|结束/);
    const again=await confirm(A,await make());
    assert.notEqual(again.bindingId,reservation.id);
    await call('leave',{bindingId:again.bindingId});
    assert.equal(bindings().length,0);
    console.log(failure,'expired recovery, original ID, leave and rejoin OK');
  }
  for(const retry of [false,true]){
    const ended=await make();
    if(retry){
      failMode=502;
      await assert.rejects(confirm(A,ended),/未确认入会模式/);
      db.prepare('UPDATE join_requests SET expires=0 WHERE id=?').run(ended);
    }
    failMode=410;
    await assert.rejects(confirm(A,ended),/参会凭据已失效.*重新加入/);
    failMode=0;
    assert.equal(bindings().length,0);
    assert.equal((await state()).recovering.length,0);
    await assert.rejects(confirm(A,ended),/已取消|结束/);
    const rejoined=await confirm(A,await make());
    await call('leave',{bindingId:rejoined.bindingId});
  }
  const concurrent=client(ids[0]);
  for(const race of ['joined','rejoined','different-room','duplicate-success']){
    const original=await make();
    const held=new Promise(resolve=>{holdControl=resolve});
    const waiting=confirm(A,original);
    const res=await held;
    let current;
    if(race==='different-room'){
      db.prepare("UPDATE join_requests SET details=json_set(details,'$.intent.accepted.room',?) WHERE id=?")
        .run('replacement-private-room',original);
    }else{
      current=await confirm(concurrent,original);
      if(race==='rejoined'){
        await call('leave',{bindingId:current.bindingId});
        current=await confirm(concurrent,await make());
      }
    }
    if(race==='duplicate-success'){
      res.end(JSON.stringify({mode:'wake'}));
      assert.equal((await waiting).bindingId,current.bindingId);
    }else{
      res.statusCode=410;res.end('{}');
      await assert.rejects(waiting,/状态已变化/);
    }
    if(race==='different-room'){
      assert.equal(bindings()[0].room,null);
      assert.equal((await state()).recovering.length,1);
      current=await confirm(A,original);
      assert.equal(bindings()[0].room,'replacement-private-room');
    }
    assert.equal(bindings().length,1);
    assert.equal(bindings()[0].id,current.bindingId);
    await call('leave',{bindingId:current.bindingId});
  }
  console.log('410 cleanup and rejoin, late 410 guards, duplicate success OK');
  await page.close();
  const invite=site+'/agent/invite?t=private-direct';
  const enter=(peer=A,link=invite)=>peer('meeting_attend',{link});
  const leaveDirect=async result=>{
    await A('meeting_leave',{bindingId:result.bindingId});
    assert.equal(bindings().length,0);
    assert.equal(db.prepare('SELECT count(*) n FROM orca_direct').get().n,0);
  };
  const pendingDirect=()=>db.prepare('SELECT * FROM orca_direct').get();
  const noSecret=err=>{
    assert.doesNotMatch(err.message,/private|agent\/invite|ticket-/);
    assert.match(err.message,/原聊天.*同一完整私密邀请.*meeting_attend/);
    return true;
  };
  // Each peer is a separate stdio MCP process with the same trusted chat ID.
  // Hold both HTTP requests before releasing either response, without timers.
  async function startJoin(run,peer){
    const arrived=new Promise(resolve=>{holdJoin=resolve});
    const result=run(peer).then(value=>({value}),error=>({error}));
    const res=await Promise.race([arrived,result.then(({error})=>{throw error||Error('join bypassed the barrier')})]);
    return {res,result};
  }
  async function raceJoins(panel,peer=concurrent){
    const requestId=panel?await make():null;
    const run=peer=>panel?confirm(peer,requestId):enter(peer);
    const before=admissions.length;
    const first=await startJoin(run,A),second=await startJoin(run,peer);
    const [binding]=bindings();
    assert.deepEqual(admissions.slice(before),[binding.id,binding.id]);
    assert.equal(binding.room,null);
    return {requestId,run,first,second,id:binding.id};
  }
  async function respondJoin({res,result},status,id,overrides={}){
    if(status==='lost')res.destroy();
    else {
      res.statusCode=status;
      res.end(JSON.stringify(status===200?{room:'private-'+id,participantId:'member',...overrides}:{error:'拒绝入会'}));
    }
    return result;
  }

  const outcomes=[];
  for(const panel of [false,true]){
    const path=panel?'panel':'direct';
    const pair=await raceJoins(panel);
    const before=controls.length;
    const first=await respondJoin(pair.first,200,pair.id);
    assert.equal(first.value.bindingId,pair.id);
    const duplicate=await respondJoin(pair.second,200,pair.id);
    outcomes.push({path,sameResult:JSON.stringify(duplicate.value)===JSON.stringify(first.value),controls:controls.length-before});
    await leaveDirect(first.value);

    const denied=await raceJoins(panel);
    assert.ok((await respondJoin(denied.first,403,denied.id)).error);
    assert.equal(bindings()[0].id,denied.id);
    assert.ok((await respondJoin(denied.second,403,denied.id)).error);
    const occupied=bindings().length;
    const fresh=await (panel?confirm(A,await make()):enter(A,invite+'-fresh')).catch(()=>null);
    outcomes.push({path,occupied,newAdmission:!!fresh && fresh.bindingId!==denied.id});
    if(fresh)await leaveDirect(fresh);
    else await leaveDirect(await denied.run(A));
    if(panel && !occupied){
      await assert.rejects(confirm(B,denied.requestId),/仅指定/);
      assert.equal((await call('join_status',{requestId:denied.requestId})).state,'refused');
      assert.equal((await call('cancel_join',{requestId:denied.requestId})).state,'cancelled');
      await assert.rejects(denied.run(A),/已取消/);
    }
  }
  console.log('concurrent join outcomes',JSON.stringify(outcomes));
  assert.deepEqual(outcomes,['direct','panel'].flatMap(path=>[
    {path,sameResult:true,controls:1},{path,occupied:0,newAdmission:true}
  ]));

  for(const panel of [false,true]){
    const path=panel?'panel':'direct';
    for(const [left,right] of [[403,'lost'],['lost',403],[403,503],[503,403],[403,'interrupted']]){
      const before=admissions.length;
      const mode=(await state()).defaultMode;
      const peer=right==='interrupted'?client(ids[0]):concurrent;
      const process=right==='interrupted'?clients.at(-1):null;
      const pair=await raceJoins(panel,peer);
      assert.ok((await respondJoin(pair.first,left,pair.id)).error);
      assert.equal(bindings()[0].id,pair.id);
      if(process){
        const exited=once(process,'exit');
        process.kill();await exited; // Only the synthetic MCP child blocked on our local HTTP server.
        assert.ok((await pair.second.result).error);
        pair.second.res.destroy();
      }else assert.ok((await respondJoin(pair.second,right,pair.id)).error);
      assert.equal(bindings()[0].id,pair.id);
      if(panel){
        db.prepare('UPDATE join_requests SET expires=0 WHERE id=?').run(pair.requestId);
        await assert.rejects(call('cancel_join',{requestId:pair.requestId}),/入会未完成/);
        await assert.rejects(pair.run(B),/仅指定/);
      }else await assert.rejects(pair.run(B),/其他聊天/);
      await call('set_default_mode',{mode:mode==='wake'?'next':'wake'});
      // A further rejection must not erase the unresolved earlier attempt.
      refuse=true;await assert.rejects(pair.run(A));refuse=false;
      assert.equal(bindings()[0].id,pair.id);
      const restored=await pair.run(A);
      assert.equal(restored.bindingId,pair.id);assert.equal(restored.mode,mode);
      assert.deepEqual(admissions.slice(before),Array(4).fill(pair.id));
      await leaveDirect(restored);
      await call('set_default_mode',{mode});
    }

    const accepted=await raceJoins(panel);
    const count=admissions.length;
    failMode=503;
    assert.ok((await respondJoin(accepted.first,200,accepted.id)).error);
    failMode=0;
    assert.ok((await respondJoin(accepted.second,403,accepted.id)).error);
    if(panel)assert.equal((await state()).recovering[0].modePending,1);
    else assert.equal(pendingDirect().room,'private-'+accepted.id);
    const resumed=await accepted.run(A);
    assert.equal(resumed.bindingId,accepted.id);
    assert.equal(admissions.length,count);
    await leaveDirect(resumed);

    for(const race of ['refused-first','refused-last','different-room','different-member','newer-success','newer-refusal']){
      const pair=await raceJoins(panel);
      const firstDenied=race==='refused-first';
      const first=await respondJoin(pair.first,firstDenied?403:200,pair.id);
      let current=first.value;
      if(firstDenied){
        assert.ok(first.error);
        current=(await respondJoin(pair.second,200,pair.id)).value;
        assert.equal(current.bindingId,pair.id);
      }else{
        assert.equal(current.bindingId,pair.id);
        if(race.startsWith('newer-')){
          await leaveDirect(current);
          current=await (panel?confirm(A,await make()):enter());
          assert.notEqual(current.bindingId,pair.id);
        }
        const before=controls.length;
        const overrides=race==='different-room'?{room:'private-other'}:
          race==='different-member'?{participantId:'other-member'}:{};
        const late=await respondJoin(pair.second,['refused-last','newer-refusal'].includes(race)?403:200,pair.id,overrides);
        assert.ok(late.error,race);
        assert.equal(controls.length,before);
      }
      assert.equal(bindings().length,1);
      assert.equal(bindings()[0].id,current.bindingId);
      assert.equal(bindings()[0].room,'private-'+current.bindingId);
      await leaveDirect(current);
    }
    console.log(path,'mixed 403, loss, interruption, 503, committed and replaced binding guards OK');
  }

  // A panel draft cannot be completed by presenting the same invitation directly.
  const panelId=await make();
  const panelLink=db.prepare('SELECT link FROM join_requests WHERE id=?').get(panelId).link;
  await assert.rejects(enter(A,panelLink),/面板请求/);
  assert.equal(bindings().length,0);
  failMode=503;
  await assert.rejects(confirm(A,panelId),/未确认入会模式/);
  await assert.rejects(enter(A,panelLink),/面板请求/);
  await assert.rejects(enter(),/已经入会或正在入会/);
  assert.equal(pendingDirect(),undefined);
  failMode=0;
  const panelJoined=await confirm(A,panelId);
  await assert.rejects(enter(A,panelLink),/面板请求/);
  await call('leave',{bindingId:panelJoined.bindingId});
  const competing=await make();
  failMode=503;
  await assert.rejects(enter(),noSecret);
  await assert.rejects(confirm(A,competing),/先核对原绑定/);
  await call('cancel_join',{requestId:competing});
  failMode=0;
  await leaveDirect(await enter());
  await handlers.get('select_site')({url:'http://127.0.0.1:1'});
  assert.equal((await state()).sites.find(x=>x.url==='http://127.0.0.1:1').account,'');
  refuse=true;await assert.rejects(enter(),/拒绝入会/);refuse=false;
  assert.equal(bindings().length,0);
  for(const failure of [502,503,'lost','join-unavailable','control-lost']){
    const initial=admissions.length;
    const firstPeer=client(ids[0]),firstProcess=clients.at(-1);
    loseJoin=failure==='lost';failJoin=failure==='join-unavailable';
    const needsJoin=loseJoin || failJoin;
    failMode=typeof failure==='number'?failure:0;
    if(failure==='control-lost')holdControl=res=>res.destroy();
    await assert.rejects(enter(firstPeer),noSecret);
    firstProcess.stdin.end();
    assert.equal((await once(firstProcess,'exit'))[0],0);
    loseJoin=failJoin=false;failMode=0;
    const [binding]=bindings();
    assert.equal(binding.room,null);
    assert.equal(pendingDirect().binding,binding.id);
    assert.ok(!JSON.stringify(pendingDirect()).includes(invite));
    assert.equal(Boolean(pendingDirect().room),!needsJoin);
    const originalMode=pendingDirect().mode;
    await handlers.get('set_default_mode')({mode:originalMode==='wake'?'next':'wake'});
    const snapshot=await state();
    assert.equal(snapshot.attending.length,0);assert.equal(snapshot.recovering.length,0);
    assert.doesNotMatch(JSON.stringify(snapshot),/private|agent\/invite|ticket-/);
    await assert.rejects(enter(B),err=>{
      assert.doesNotMatch(err.message,/private-|agent\/invite|ticket-/);
      return /其他聊天/.test(err.message);
    });
    await assert.rejects(enter(A,invite+'-different'),/不匹配/);
    assert.equal(admissions.length,initial+1);
    const restarted=client(ids[0]);
    const joined=await enter(restarted);
    assert.equal(joined.bindingId,binding.id);
    assert.equal(joined.mode,originalMode);
    await handlers.get('set_default_mode')({mode:originalMode});
    assert.equal((await enter()).bindingId,binding.id);
    assert.equal(admissions.length,initial+(needsJoin?2:1));
    assert.ok(admissions.slice(initial).every(x=>x===binding.id));
    assert.doesNotMatch(JSON.stringify([joined,await state()]),/private-|agent\/invite|ticket-/);
    await leaveDirect(joined);
  }
  for(const recovery of [false,true]){
    const initial=admissions.length;
    if(recovery){failMode=503;await assert.rejects(enter(),noSecret)}
    failMode=410;
    await assert.rejects(enter(concurrent),/参会凭据已失效.*重新加入/);
    assert.equal(bindings().length,0);assert.equal(pendingDirect(),undefined);
    assert.equal(admissions.length,initial+1);
    failMode=0;
    const next=await enter(A,invite+'-fresh');
    assert.notEqual(next.bindingId,admissions[initial]);
    await leaveDirect(next);
  }
  for(const race of ['joined','rejoined','different-room','duplicate-success']){
    const held=new Promise(resolve=>{holdControl=resolve});
    const waiting=enter();
    const res=await held;
    let current;
    if(race==='different-room'){
      db.prepare('UPDATE orca_direct SET room=? WHERE binding=?').run('private-replacement',bindings()[0].id);
    }else{
      current=await enter(concurrent);
      if(race==='rejoined'){
        await concurrent('meeting_leave',{bindingId:current.bindingId});
        current=await enter(concurrent);
      }
    }
    if(race==='duplicate-success'){
      res.end(JSON.stringify({mode:'wake'}));
      assert.equal((await waiting).bindingId,current.bindingId);
    }else{
      res.statusCode=410;res.end('{}');
      await assert.rejects(waiting,race==='different-room'?noSecret:/状态已变化/);
    }
    if(race==='different-room'){
      assert.equal(pendingDirect().room,'private-replacement');
      current=await enter();
      assert.equal(bindings()[0].room,'private-replacement');
    }
    assert.equal(bindings()[0].id,current.bindingId);
    await leaveDirect(current);
  }
  await handlers.get('select_site')({url:site});
  console.log('direct invite isolation, 410, 502/503, lost responses, restart, concurrent success and leave OK');
  const direct=await A('meeting_attend',{link:site+'/agent/invite?t=direct'});
  assert.equal(direct.state,'joined');
  await call('resolve_binding',{bindingId:direct.bindingId});
  assert.equal((await state()).attending[0].name,'直入成员');
  await call('leave',{bindingId:direct.bindingId});
  assert.equal((await state()).attending.length,0);
  console.log('cancel, expiry, site changes, failure, retry and direct invitation OK');
  // The real Codex stdio server must scope the app snapshot to the trusted
  // thread, reject panel confirmation and stale writes, and keep writes gated.
  const codex=spawn(process.execPath,['--import',pathToFileURL(mock).href,'plugins/Codex/roundtable-meeting/server.mjs'],
    {env:{...process.env,PLUGIN_DATA:join(root,'codex'),CODEX_SQLITE_HOME:root},stdio:['pipe','pipe','inherit']});
  clients.push(codex);
  const lines=createInterface({input:codex.stdout})[Symbol.asyncIterator]();
  const tid='01234567-1234-4567-a123-123456789abc';
  const rpc=async(method,params)=>{
    codex.stdin.write(JSON.stringify({id:1,jsonrpc:'2.0',method,params})+'\n');
    const packet=JSON.parse((await lines.next()).value);
    assert.equal(packet.error,undefined);
    return packet.result;
  };
  const invoke=(name,args={},threadId=tid)=>rpc('tools/call',{name,arguments:args,_meta:{threadId}});
  const tools=(await rpc('tools/list',{})).tools;
  assert.ok(!tools.find(t=>t.name==='workspace').annotations?.readOnlyHint);
  assert.equal((await invoke('workspace',{op:'confirm_join'})).isError,true);
  await invoke('workspace',{op:'save_site',data:{url:site,name:'Synthetic'}});
  const attend=async token=>JSON.parse((await invoke('meeting_attend',{link:site+'/agent/invite?t='+token})).content[0].text);
  const first=await attend('first');
  const app=await invoke('panel');
  assert.equal(app._meta.roundtablePanel.meeting.bindingId,first.bindingId);
  assert.doesNotMatch(JSON.stringify(app),/private|ticket-|cookie|rolePrompt/);
  assert.equal((await invoke('panel',{threadId:tid},''))._meta,undefined);
  assert.equal((await invoke('panel',{},tid.replace('abc','def')))._meta,undefined);
  const leave=bindingId=>invoke('workspace',{op:'leave',data:{bindingId,expectedSite:site}});
  await leave(first.bindingId);
  const second=await attend('second');
  assert.equal((await leave(first.bindingId)).isError,true);
  assert.equal((await invoke('panel'))._meta.roundtablePanel.meeting.bindingId,second.bindingId);
  await leave(second.bindingId);
  console.log('Codex MCP trusted snapshot, separate chat and stale leave rejection OK');
}finally{
  for(const child of clients)child.stdin.end();
  await browser.close();
  db?.close();shutdown?.();
  service.closeAllConnections();service.close();
}
