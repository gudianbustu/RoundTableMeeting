import { panelWorkspace } from './workspace.mjs';
import { DatabaseSync } from 'node:sqlite';
import { createHash, randomUUID } from 'node:crypto';
import { closeSync, mkdirSync, openSync, readFileSync, watch, writeFileSync } from 'node:fs';
import { host } from './host.mjs';
import { join } from 'node:path';
import { Readable } from 'node:stream';
import { createInterface } from 'node:readline';
import { EventEmitter, once } from 'node:events';

const directory = host.directory;
mkdirSync(directory, { recursive: true, mode: 0o700 });
// The panel, MCP and wake worker can be separate processes sharing this directory.
const marker = join(directory,'participation.changed');
closeSync(openSync(marker,'a',0o600));
const events = new EventEmitter();
events.setMaxListeners(0);
let stopped=false, scheduleTimer, renewalTimer, scheduledAt=Infinity;
const panelWaits=new Map();
const revision=()=>readFileSync(marker,'utf8');
let lastRevision=revision();
function publishRevision(value){
  if(stopped || value===lastRevision)return;
  lastRevision=value;
  events.emit('changed');
  scheduleAt(Date.now());
}
function changed(){
  if(stopped)return;
  const value=randomUUID();
  writeFileSync(marker,value);
  publishRevision(value);
}
const watcher=watch(marker,()=>{
  const value=revision();
  if(value)publishRevision(value);
});
const db = new DatabaseSync(join(directory, 'bindings.sqlite'));
db.exec(`PRAGMA busy_timeout=5000;
CREATE TABLE IF NOT EXISTS bindings (
 id TEXT PRIMARY KEY, thread TEXT NOT NULL, site TEXT NOT NULL, invitation TEXT NOT NULL,
 room TEXT, participant TEXT, owner TEXT, lease INTEGER NOT NULL DEFAULT 0,
 accepted TEXT, UNIQUE(site, invitation)
);`);
db.exec("CREATE TABLE IF NOT EXISTS binding_modes(binding TEXT PRIMARY KEY, mode TEXT NOT NULL)");
db.exec(`CREATE TABLE IF NOT EXISTS notices(
  binding TEXT NOT NULL, event TEXT NOT NULL, kind TEXT NOT NULL, PRIMARY KEY(binding,event)
);`);
db.exec("CREATE TABLE IF NOT EXISTS plugin_preferences(key TEXT PRIMARY KEY, value TEXT NOT NULL)");
function defaultMode() {
  return db.prepare("SELECT value FROM plugin_preferences WHERE key='join_mode'").get()?.value ?? 'wake';
}
db.exec('CREATE TABLE IF NOT EXISTS delivered(binding TEXT PRIMARY KEY, event TEXT NOT NULL)');
db.exec('CREATE TABLE IF NOT EXISTS receipts(binding TEXT NOT NULL, event TEXT NOT NULL, PRIMARY KEY(binding,event))');
const received = db.prepare('SELECT 1 FROM receipts WHERE binding=? AND event=?');
const wakePrompt = '圆桌有来信，请调用 meeting_next';
const owner = randomUUID();
const workers = new Map();
const binding = id => db.prepare('SELECT * FROM bindings WHERE id=?').get(id);
// Panel and chat can run in different MCP processes. Leases expire on process loss.
db.exec(`CREATE TABLE IF NOT EXISTS binding_operations(
  id TEXT PRIMARY KEY, binding TEXT NOT NULL, kind TEXT NOT NULL, expires INTEGER NOT NULL)`);
function registerOperation(bindingId, kind, ttl) {
  const id=randomUUID();
  db.prepare('INSERT INTO binding_operations VALUES(?,?,?,?)').run(id,bindingId,kind,Date.now()+ttl);
  return id;
}
function finishOperation(id){ db.prepare('DELETE FROM binding_operations WHERE id=?').run(id); changed(); }

// A separate generation per next-mode interval also distinguishes a later rejoin.
db.exec(`CREATE TABLE IF NOT EXISTS participation_goals(
  token TEXT PRIMARY KEY, binding TEXT NOT NULL, thread TEXT NOT NULL,
  phase TEXT NOT NULL, notify_at INTEGER NOT NULL DEFAULT 0);
  CREATE UNIQUE INDEX IF NOT EXISTS current_participation_goal
    ON participation_goals(binding) WHERE phase <> 'closing';`);
function beginGoal(row) {
  db.prepare("INSERT OR IGNORE INTO participation_goals(token,binding,thread,phase) SELECT ?,id,thread,'prepare' FROM bindings WHERE id=?")
    .run(randomUUID(),row.id);
}
function retireGoal(id, notifyAt = 0) {
  db.prepare("DELETE FROM participation_goals WHERE binding=? AND phase='preserved'").run(id);
  db.prepare("UPDATE participation_goals SET phase='closing',notify_at=? WHERE binding=? AND phase IN ('prepare','owned')").run(notifyAt,id);
}
function goalStep(thread, bindingId=null) {
  if (host.goals === false) return null;
  const pending=db.prepare(`SELECT token,phase FROM participation_goals WHERE thread=? AND phase IN ('prepare','closing')
    AND (? IS NULL OR binding=?) ORDER BY (phase='closing') DESC,rowid`);
  for(const goal of pending.all(thread,bindingId,bindingId)){
    const objective='持续调用 meeting_next() 等待并处理圆桌消息，直到切回来信唤醒或退会。【圆桌 '+goal.token+'】';
    const native=host.readGoal(thread, objective, goal.phase);
    if (native?.unavailable && goal.phase === 'closing') {
      return {state:'goal_closing',token:goal.token,objective,guide:'原聊天目标暂不可读。恢复本聊天后调用 meeting_goal_status 核对圆桌目标。'};
    }
    if(native?.manual && goal.phase==='prepare'){
      db.prepare("UPDATE participation_goals SET phase='preserved' WHERE token=?").run(goal.token);
      return {state:'manual_goal', objective, guide:'请先向本地用户提供可手动设置的目标示例：'+objective+'。随后调用 meeting_next() 持续参会。'};
    }
    const matches=native?.objective===objective;
    if(goal.phase==='closing' && !matches){
      db.prepare("DELETE FROM participation_goals WHERE thread=? AND token=? AND phase='closing'").run(thread,goal.token);
      continue;
    }
    if(goal.phase==='prepare' && native && (!matches || native.status==='active')){
      db.prepare("UPDATE participation_goals SET phase=? WHERE thread=? AND token=? AND phase='prepare'")
        .run(matches?'owned':'preserved',thread,goal.token);
      continue;
    }
    const guide=goal.phase==='closing'
      ? '先用宿主 get_goal 核对当前目标。仅在完整文本仍与 objective 相同时，用宿主 update_goal 将该圆桌目标设为 complete。然后调用 meeting_goal_status 复核；保留任何其他目标。'
      : '请现在调用宿主的目标工具 get_goal。若没有未完成目标，调用 create_goal，用 objective 完整原文创建目标；需要授权时先询问用户。已有其他目标时保持原样。随后调用 meeting_goal_status，由插件核实。若无法创建或恢复目标，告知用户，可手动设置此目标或切回来信唤醒。';
    return {state:'goal_'+goal.phase,token:goal.token,objective,guide};
  }
  return null;
}
function acknowledgeGoal(thread,{token}) {
  if(!db.prepare('SELECT 1 FROM participation_goals WHERE token=? AND thread=?').get(token,thread))
    throw Error('当前聊天没有此目标记录，请调用 meeting_goal_status 核对');
  return goalStep(thread) || {state:'acknowledged',guide:'调用 meeting_next()；收到 idle 且当前为来信唤醒或已退会时结束本轮。'};
}
function removeBinding(row) {
  db.exec('BEGIN IMMEDIATE');
  try {
    retireGoal(row.id);
    db.prepare('DELETE FROM meeting_views WHERE binding=?').run(row.id);
    db.prepare('DELETE FROM join_requests WHERE binding=?').run(row.id);
    db.prepare('DELETE FROM notices WHERE binding=?').run(row.id);
    db.prepare('DELETE FROM receipts WHERE binding=?').run(row.id);
    db.prepare('DELETE FROM delivered WHERE binding=?').run(row.id);
    db.prepare('DELETE FROM binding_modes WHERE binding=?').run(row.id);
    db.prepare('DELETE FROM bindings WHERE id=? AND thread=?').run(row.id,row.thread);
    db.exec('COMMIT');
  } catch(error){db.exec('ROLLBACK');throw error;}
  workers.get(row.id)?.abort();
  changed();
}
async function request(row, operation, data = {}, signal = AbortSignal.timeout(30000)) {
  const response = await fetch(row.site + '/api/agent/plugin/' + operation, {
    method: 'POST', headers: {'Content-Type':'application/json'}, redirect:'error', signal,
    body: JSON.stringify({...data, ...(row.room ? {room:row.room} : {})})
  });
  if (!response.ok) {
    const detail = await response.json().catch(() => ({}));
    const error = new Error(detail.error || detail.detail || '圆桌请求失败（' + response.status + '）');
    error.status = response.status;
    throw error;
  }
  if (operation === 'events' || operation.split('?')[0] === 'next') return response;
  return response.status === 204 ? null : response.json();
}

export function overview(thread) {
  return {thread, readAt:new Date().toISOString(), pluginBindings:
    db.prepare('SELECT id, site, participant, mode FROM bindings LEFT JOIN binding_modes ON binding_modes.binding=id WHERE thread=? AND room IS NOT NULL').all(thread)};
}

function reserveAdmission(thread, link, expectedId) {
  const url = new URL(link);
  if (!['https:', 'http:'].includes(url.protocol) || url.username || url.password ||
      !url.pathname.endsWith('/agent/invite') || !url.searchParams.get('t')) throw Error('请输入完整的圆桌邀请链接');
  const site = new URL('../', url).href.replace(/\/$/, '');
  const invitation = createHash('sha256').update(url.searchParams.get('t')).digest('hex');
  // SQLite serializes this conditional insert across every plugin process.
  if(!expectedId)db.prepare(`INSERT OR IGNORE INTO bindings(id,thread,site,invitation)
    SELECT ?,?,?,? WHERE NOT EXISTS (SELECT 1 FROM bindings WHERE thread=?)`)
    .run(randomUUID(),thread,site,invitation,thread);
  const row = db.prepare('SELECT * FROM bindings WHERE site=? AND invitation=?').get(site,invitation);
  if(expectedId && row?.id!==expectedId)throw Error('原邀请或入会记录不匹配，请核对原聊天');
  if (!row) throw Error('当前聊天已经入会或正在入会，请先退会再换会议');
  if (row.thread !== thread) throw Error('这份邀请已绑定其他聊天');
  return row;
}

export async function attend(thread, link, mode = defaultMode(), admission) {
  if(!admission && host.attendDirect)
    return host.attendDirect({db,thread,link,mode,reserveAdmission,finishAdmission});
  const row=reserveAdmission(thread,link,admission?.bindingId);
  return finishAdmission(row,link,mode,admission);
}

async function finishAdmission(row,link,mode,admission) {
  const {thread,site}=row;
  if (!row.room) {
    let result=admission?.accepted;
    try {
      if(!result){
        result=await request(row,'join',{link,admissionId:row.id});
        admission?.checkpoint(result);
      }
    }
    catch(error){
      if ([400,401,403,404,409,410,422,429].includes(error.status)){
        if(admission)admission.refuse();
        else db.prepare('DELETE FROM bindings WHERE id=? AND room IS NULL').run(row.id);
      }
      throw error;
    }
    const response = await fetch(site + '/api/agent/plugin-control', {method:'POST',redirect:'error',
      headers:{'Content-Type':'application/json'}, signal:AbortSignal.timeout(30000),
      body:JSON.stringify({room:result.room,mode})});
    if(response.status===410 && admission){
      if(admission.expire(result.room))throw Error('参会凭据已失效，请在面板重新加入');
      throw Error('入会状态已变化，请刷新面板核对');
    }
    if (!response.ok) throw Error('服务端未确认入会模式');
    const status = await response.json();
    if (!['wake','next'].includes(status.mode)) throw Error('服务端返回未知入会模式');
    db.exec('BEGIN IMMEDIATE');
    try {
      if(!admission || !binding(row.id)?.room){
        db.prepare('INSERT OR REPLACE INTO binding_modes VALUES(?,?)').run(row.id,status.mode);
        if(status.mode==='next')beginGoal(row);
        const saved=db.prepare('UPDATE bindings SET room=?,participant=? WHERE id=?').run(result.room,result.participantId,row.id);
        if(!saved.changes)throw Error('该入会请求已结束');
        admission?.record(row.id,result.room);
      }
      db.exec('COMMIT');
    } catch (error) { db.exec('ROLLBACK'); throw error; }
  }
  changed();
  schedule();
  return admissionResult(thread, row.id);
}

function admissionResult(thread, id) {
  const row = binding(id);
  if (!row?.room || row.thread !== thread) throw Error('该入会请求已结束');
  const mode = db.prepare('SELECT mode FROM binding_modes WHERE binding=?').get(id)?.mode;
  const step = goalStep(thread);
  const waiting = mode === 'next'
    ? '持续参会时继续调用 meeting_next() 等待事件。'
    : '来信唤醒时调用 meeting_next() 检查来信；返回 idle 后结束本轮，等待下次唤醒。';
  return { state:'joined', ...step, id, room:id, bindingId:id, site:row.site, participantId:row.participant, mode,
    guide:[step?.guide, '用 meeting_next() 领取场景欢迎通知或任务。按通知了解角色和下一步。',host.sceneRoomGuide ?? '用事件中的 room 调用当前面板的 scene_tools 和 scene_call。','调用 scene_call 时传入 sceneGeneration、操作名和业务参数对象。读完通知或办理行动后继续调用 meeting_next()。默认会议行动用 reply 回复，可选行动可 skip。复杂工作开始前、阶段切换和耗时调用前用 report_activity 简述当前工作，普通回复无需上报。',waiting].filter(Boolean).join(' ') };
}

function leaveInstruction(row,result){
  const guide='调用 meeting_leave，参数为 '+JSON.stringify({bindingId:row.id})+'。收到退会确认后结束本轮。';
  return {...result,room:row.id,bindingId:row.id,guide,afterHandling:guide};
}

// Save the reference before claiming it. A failed HTTP response can then be retried
// by event ID even after the server has advanced past the claimed action.
async function claim(row, eventId, signal) {
  const forget = db.prepare('DELETE FROM notices WHERE binding=? AND event=?');
  if (received.get(row.id,eventId)) { forget.run(row.id,eventId); return; }
  db.prepare("INSERT OR IGNORE INTO notices VALUES(?,?,'read')").run(row.id,eventId);
  const result = await request(row,'read',{eventId},signal);
  if (result.state==='leave_requested') return leaveInstruction(row,result);
  if (result.state==='stale') { forget.run(row.id,eventId); return; }
  if (result.state!=='event' || result.eventId!==eventId) throw Error('领取回执与待办不匹配');
  db.exec('BEGIN IMMEDIATE');
  try {
    if (!binding(row.id)) throw Error('该会议绑定已结束');
    const fresh = db.prepare('INSERT OR IGNORE INTO receipts VALUES(?,?)').run(row.id,eventId).changes;
    forget.run(row.id,eventId);
    if (fresh && !result.businessAction)
      db.prepare('INSERT OR REPLACE INTO delivered VALUES(?,?)').run(row.id,eventId);
    db.exec('COMMIT');
    if (!fresh) return;
  } catch (error) { db.exec('ROLLBACK'); throw error; }
  const afterHandling = result.businessAction
    ? '默认会议用 reply 回复，只有可选任务能 skip。复杂工作在开始前、阶段切换和耗时调用前用 report_activity 简述进度。再次 meeting_next 不会完成这项行动。普通回复无需汇报，不要求定时汇报，不含内部思考。'
    : [host.sceneRoomGuide,'通知读完或任务执行成功后调用 meeting_next() 确认。'].filter(Boolean).join(' ');
  return {...result,room:row.id,bindingId:row.id,mode:row.mode,
    afterHandling:afterHandling+(row.mode==='wake'?' 继续调用 meeting_next()，idle 时结束本轮。':' 继续调用 meeting_next() 等待。')};
}

async function nextForChat(thread, signal) {
  while (true) {
    signal?.throwIfAborted();
    const delivery = await nextAttempt(thread,signal);
    if (delivery) return delivery;
  }
}

async function nextAttempt(thread, signal) {
  const step=goalStep(thread);
  if(step)return step;
  for (const row of db.prepare('SELECT b.*,d.event FROM delivered d JOIN bindings b ON b.id=d.binding WHERE b.thread=?').all(thread)) {
    await request(row,'complete',{eventId:row.event},signal);
    db.prepare('DELETE FROM delivered WHERE binding=? AND event=?').run(row.id,row.event);
    db.prepare('DELETE FROM notices WHERE binding=? AND event=?').run(row.id,row.event);
  }
  const pending = db.prepare(`SELECT b.*, n.event, n.kind FROM notices n JOIN bindings b ON b.id=n.binding
    WHERE b.thread=? ORDER BY n.rowid`);
  const forget = db.prepare('DELETE FROM notices WHERE binding=? AND event=?');
  const modes = db.prepare('INSERT OR REPLACE INTO binding_modes VALUES(?,?)');
  const notices = pending.all(thread);
  const row = db.prepare(`SELECT b.*, m.mode FROM bindings b LEFT JOIN binding_modes m ON b.id=m.binding
    WHERE b.thread=? AND b.room IS NOT NULL`).get(thread);
  const control=notices.find(n=>n.id===row?.id && n.kind==='next');
  if (!row) return {state:'idle',guide:'当前没有待办，结束本轮。'};
  for (const notice of notices.filter(n=>n.kind!=='next')) {
    const delivery=await claim(row,notice.event,signal);
    if(delivery)return delivery;
  }
  if (row.mode!=='next' && !control) {
    const result=await request(row,'check',{},signal);
    if(result.state==='leave_requested')return leaveInstruction(row,result);
    if(result.state==='event')return claim(row,result.eventId,signal);
    if(result.state!=='idle')throw Error(result.error || '待办核对未完成');
    return {state:'idle',guide:'当前没有待办，结束本轮，等待来信。'};
  }
  beginGoal(row);
  const generation=db.prepare("SELECT token FROM participation_goals WHERE binding=? AND phase<>'closing'").get(row.id)?.token;
  const prepare=goalStep(thread);
  if(prepare)return prepare;
  const result=await waitForDelivery(row,control?.event,signal);
  if(result.state==='left')return result;
  const acceptedControl=control && forget.run(row.id,control.event).changes;
  if(result.state==='mode_changed'){
    const latest=db.prepare("SELECT token FROM participation_goals WHERE binding=? AND phase<>'closing'").get(row.id);
    if(latest && latest.token!==generation)return goalStep(thread) || {state:'mode_changed',guide:'模式已再次切换，调用 meeting_next() 获取当前状态。'};
    modes.run(row.id,'wake');
    retireGoal(row.id,Date.now()+5000);
    changed();
    return goalStep(thread) || result;
  }
  if(acceptedControl){modes.run(row.id,'next');changed();}
  if(result.state==='leave_requested')return leaveInstruction(row,result);
  if (result.state==='event')return claim({...row,mode:'next'},result.eventId,signal);
  return {...result,room:row.id,bindingId:row.id,afterHandling:'调用 meeting_next() 继续等待，直到退会或切换模式。'};

}

async function waitForDelivery(row, eventId, callerSignal) {
  const id=registerOperation(row.id,'next',15000);
  const cancel=new AbortController();
  const signal=callerSignal ? AbortSignal.any([callerSignal,cancel.signal]) : cancel.signal;
  const checkBinding=()=>{ if (!binding(row.id)) cancel.abort(); };
  events.on('changed',checkBinding);
  checkBinding();
  const renewal=setInterval(()=>{
    db.prepare('UPDATE binding_operations SET expires=? WHERE id=?').run(Date.now()+15000,id);
  },5000);
  try {
    let result, failure;
    try {
      const response=await request(row,'next?preview=true',{eventId:eventId ?? '00000000-0000-0000-0000-000000000000'},signal);
      result=JSON.parse((await response.text()).trim());
    } catch(error) {
      failure=error;
    }
    callerSignal?.throwIfAborted();
    // An in-flight delivery or a broken stream can precede the panel's leave receipt.
    while(binding(row.id)){
      const leave=db.prepare("SELECT MAX(expires) AS deadline FROM binding_operations WHERE binding=? AND kind='leave' AND expires>?").get(row.id,Date.now());
      if(!leave.deadline)break;
      const deadline=AbortSignal.timeout(Math.max(0,leave.deadline-Date.now()));
      const signal=callerSignal ? AbortSignal.any([callerSignal,deadline]) : deadline;
      try { await once(events,'changed',{signal}); }
      catch(error){ if(!deadline.aborted || callerSignal?.aborted)throw error; }
    }
    if(binding(row.id)){
      if(failure)throw failure;
      return result;
    }
    const closing=goalStep(row.thread,row.id);
    if(closing)db.prepare("UPDATE participation_goals SET notify_at=? WHERE token=? AND phase='closing'").run(Number.MAX_SAFE_INTEGER,closing.token);
    return {...closing,state:'left',bindingId:row.id,guide:closing
      ? '本场已退会。'+closing.guide+' 完成后结束本轮。'
      : '本场已退会，结束本轮。'};
  } finally {
    clearInterval(renewal);
    events.off('changed',checkBinding);
    finishOperation(id);
  }
}

export async function runSceneTool(thread, operation, args, signal) {
  const row = binding(args.room);
  if (!row?.room || row.thread !== thread) throw Error('当前聊天没有此会议绑定');
  if (operation.startsWith('chat_')) {
    const {room, ...input} = args;
    return request(row,'chat-call',{name:operation,input},signal);
  }
  if (operation === 'scene_tools') return request(row,'scene-tools',{},signal);
  const {sceneGeneration, name, input} = args;
  return request(row,'scene-call',{sceneGeneration, name, input},signal);
}

export async function act(thread, operation, args, signal) {
  if(operation==='goal_status')return goalStep(thread) || {state:'ready',guide:'调用 meeting_next() 检查本聊天的会议状态。'};
  if(operation==='goal_ack')return acknowledgeGoal(thread,args);
  if (operation === 'next') {
    if (Object.keys(args).length) throw Error('meeting_next 不接受参数');
    return nextForChat(thread,signal);
  }
  const row = binding(operation === 'rename_self' ? args.room : args.bindingId);
  if (!row?.room || row.thread !== thread) throw Error('当前聊天没有此会议绑定');
  if (operation === 'rename_self') {
    return request(row,'rename-self',{displayName:args.displayName},signal);
  }
  if (operation === 'leave') {
    const id=registerOperation(row.id,'leave',35000);
    try {
      try { await request(row,'leave'); } catch (error) { if (error.status !== 410) throw error; }
      removeBinding(row);
    } finally {finishOperation(id);}
    return goalStep(thread) || {state:'left',guide:'已退会，结束本轮。'};
  }
  throw Error('未知参会操作');
}

async function listen(row, controller) {
  const response = await request(row,'events',{},controller.signal);
  const input = Readable.fromWeb(response.body);
  const lines = createInterface({input, crlfDelay:Infinity});
  try {
    for await (const line of lines) {
      if (!line.trim()) continue;
      const event = JSON.parse(line);

      const current = binding(row.id);
      if (current?.owner !== owner || controller.signal.aborted) return;
      if (event.state === 'mode') {
        if(db.prepare('SELECT mode FROM binding_modes WHERE binding=?').get(row.id)?.mode!==event.mode){
          db.prepare('INSERT OR REPLACE INTO binding_modes VALUES(?,?)').run(row.id,event.mode);
          changed();
        }
        continue;
      }
      if (event.state === 'control') {
        if (event.purpose === 'wake') {
          const response = await fetch(row.site + '/api/agent/plugin-control', {method:'POST', redirect:'error',
            headers:{'Content-Type':'application/json'}, signal:AbortSignal.any([controller.signal,AbortSignal.timeout(30000)]),
            body:JSON.stringify({room:row.room,mode:'wake',acknowledged:event.eventId})});
          if (!response.ok) throw Error('切换确认失败');
          const status=await response.json();
          if(status.mode==='wake'){
            db.prepare('INSERT OR REPLACE INTO binding_modes VALUES(?,?)').run(row.id,'wake');
            db.prepare("DELETE FROM notices WHERE binding=? AND kind='next'").run(row.id);
            retireGoal(row.id,Date.now()+5000);
            changed();
          }
        } else if (event.purpose === 'next' && current.accepted !== event.eventId) {
          db.prepare('INSERT OR IGNORE INTO notices VALUES(?,?,?)').run(row.id,event.eventId,'next');
          beginGoal(row);
          const prompt=host.goals === false ? '圆桌已请求持续参会。请调用 meeting_next。' : '圆桌已请求持续参会。请先调用 meeting_goal_status，按指引检查并创建本聊天的参会目标，再调用 meeting_next。';
          await host.deliver(row.thread,prompt,controller.signal);
          db.prepare('UPDATE bindings SET accepted=? WHERE id=? AND owner=?').run(event.eventId,row.id,owner);
        }
        continue;
      }
      if (!event.eventId || !event.guide) throw Error('投递缺少事件标识或指引');
      if (!received.get(row.id,event.eventId)) {
        const saved=db.prepare("INSERT OR IGNORE INTO notices VALUES(?,?,'wake')").run(row.id,event.eventId);
        if (current.accepted !== event.eventId || saved.changes) {
          await host.deliver(row.thread,wakePrompt,controller.signal);
          db.prepare('UPDATE bindings SET accepted=? WHERE id=? AND owner=?').run(event.eventId,row.id,owner);
        }
      }
      await request(row,'accepted',{eventId:event.eventId});
    }
  } finally {
    lines.close();
    input.destroy();
  }
}

function scheduleAt(at){
  if(stopped || host.listen===false || at>=scheduledAt)return;
  clearTimeout(scheduleTimer);
  scheduledAt=at;
  scheduleTimer=setTimeout(()=>{scheduledAt=Infinity;schedule();},Math.max(0,at-Date.now()));
}
function renewOwned(){
  if(stopped || !workers.size){renewalTimer=undefined;return;}
  db.prepare('UPDATE bindings SET lease=? WHERE owner=?').run(Date.now()+45000,owner);
  renewalTimer=setTimeout(renewOwned,5000);
}
function schedule() {
  if(stopped || host.listen === false)return;
  db.prepare('DELETE FROM binding_operations WHERE expires<=?').run(Date.now());
  for(const goal of db.prepare("SELECT token,thread,binding FROM participation_goals WHERE phase='closing' AND notify_at<=?").all(Date.now())){
    const closing=goalStep(goal.thread,goal.binding);
    if(closing?.token!==goal.token)continue;
    const claim=db.prepare(`UPDATE participation_goals SET notify_at=? WHERE token=? AND phase='closing' AND notify_at<=?
      AND (EXISTS (SELECT 1 FROM bindings WHERE id=participation_goals.binding)
        OR NOT EXISTS (SELECT 1 FROM binding_operations WHERE binding=participation_goals.binding AND kind='next' AND expires>?))`)
      .run(Date.now()+45000,goal.token,Date.now(),Date.now());
    if(claim.changes)scheduleAt(Date.now()+45000);
    if(claim.changes)host.deliver(goal.thread,'圆桌参会已变更，请调用 meeting_goal_status，按当前指引处理本聊天的目标。')
      .then(()=>db.prepare('UPDATE participation_goals SET notify_at=? WHERE token=?').run(Number.MAX_SAFE_INTEGER,goal.token))
      .catch(()=>console.error('圆桌目标收尾通知投递失败，将重试'));
  }
  const rows=db.prepare('SELECT * FROM bindings WHERE room IS NOT NULL').all();
  const assigned=new Set(rows.filter(row=>row.owner===owner).map(row=>row.id));
  for(const [id,worker] of workers)if(!assigned.has(id))worker.abort();
  for (const row of rows) {
    const now = Date.now();
    if(workers.has(row.id) && row.owner===owner)continue;
    const claim = db.prepare('UPDATE bindings SET owner=?,lease=? WHERE id=? AND (owner=? OR lease<? OR owner IS NULL)')
      .run(owner,now+45000,row.id,owner,now);
    if (!claim.changes) {workers.get(row.id)?.abort(); scheduleAt(row.lease+1); continue;}
    if (workers.has(row.id)) continue;
    const controller = new AbortController();
    workers.set(row.id,controller);
    listen(row,controller).catch(error=>{
      if (error.status===410 && binding(row.id)?.owner===owner) removeBinding(row);
      else if (!controller.signal.aborted) console.error('圆桌事件订阅暂时不可用，将重新连接');
    }).finally(()=>{
      controller.abort();
      workers.delete(row.id);
      if(stopped && !workers.size)db.close();
      else scheduleAt(Date.now()+5000);
    });
  }
  if(workers.size && !renewalTimer)renewalTimer=setTimeout(renewOwned,5000);
  const closing=db.prepare("SELECT MIN(notify_at) AS due FROM participation_goals WHERE phase='closing' AND notify_at>? AND notify_at<?").get(Date.now(),Number.MAX_SAFE_INTEGER);
  if(closing.due)scheduleAt(closing.due);
  const op=db.prepare("SELECT MIN(expires) AS due FROM binding_operations").get();
  if(op.due)scheduleAt(op.due);
}

schedule();
export function shutdown(){
  if(stopped)return;
  stopped=true;
  clearTimeout(scheduleTimer);
  clearTimeout(renewalTimer);
  watcher.close();
  for(const pending of panelWaits.values())pending.abort();
  events.emit('changed');
  for(const controller of workers.values()) controller.abort();
  if(db.prepare('UPDATE bindings SET owner=NULL,lease=0 WHERE owner=?').run(owner).changes)writeFileSync(marker,randomUUID());
  if(!workers.size)db.close();
}

const workspace=panelWorkspace(db,{attend,reserveAdmission,act,overview,defaultMode,admissionResult,createRequests:host.createRequests,stableChatId:host.stableChatId,canStartConversation:host.canStartConversation});

export async function workspaceAction(thread,op,data={},signal){
  const key=(data.draftId || thread)+'/'+data.watchId;
  if(op==='stop_wait'){
    panelWaits.get(key)?.abort();
    return {};
  }
  if(op==='wait_state'){
    const controller=new AbortController();
    panelWaits.get(key)?.abort();
    panelWaits.set(key,controller);
    try{
      const value=revision();
      if(value!==data.version)return {version:value};
      await once(events,'changed',{signal:signal?AbortSignal.any([controller.signal,signal]):controller.signal});
      return {version:revision()};
    }finally{if(panelWaits.get(key)===controller)panelWaits.delete(key);}
  }
  const version=revision();
  let result;
  try{result=await workspace(thread,op,data)}
  catch(error){
    if(host.createRequests && op==='confirm_join')changed();
    throw error;
  }
  if(op==='confirm_join' || op==='cancel_join')changed();
  return op==='overview'?{...result,changeVersion:version}:result;
}
