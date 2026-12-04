import { panelWorkspace } from './workspace.mjs';
import { DatabaseSync } from 'node:sqlite';
import { createHash, randomUUID } from 'node:crypto';
import { mkdirSync } from 'node:fs';
import { homedir } from 'node:os';
import { join } from 'node:path';
import { execFile } from 'node:child_process';
import { promisify } from 'node:util';
import { setTimeout as delay } from 'node:timers/promises';
import { Readable } from 'node:stream';
import { createInterface } from 'node:readline';

const execute = promisify(execFile);
const directory = process.env.PLUGIN_DATA || join(process.env.CODEX_HOME || join(homedir(), '.codex'), 'plugin-data', 'roundtable-panel');
mkdirSync(directory, { recursive: true, mode: 0o700 });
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
const wakePrompt = '圆桌有来信，请调用 meeting_next';
const owner = randomUUID();
const workers = new Map();
const binding = id => db.prepare('SELECT * FROM bindings WHERE id=?').get(id);

async function request(row, operation, data = {}, signal = AbortSignal.timeout(30000)) {
  const response = await fetch(row.site + '/api/agent/plugin/' + operation, {
    method: 'POST', headers: {'Content-Type':'application/json'}, redirect:'error', signal,
    body: JSON.stringify({...data, ...(row.room ? {room:row.room} : {})})
  });
  if (!response.ok) {
    const error = new Error('圆桌请求失败（' + response.status + '）');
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

export async function attend(thread, link, mode = defaultMode()) {
  const url = new URL(link);
  if (!['https:', 'http:'].includes(url.protocol) || url.username || url.password ||
      !url.pathname.endsWith('/agent/invite') || !url.searchParams.get('t')) throw Error('请输入完整的圆桌邀请链接');
  const site = new URL('../', url).href.replace(/\/$/, '');
  const invitation = createHash('sha256').update(url.searchParams.get('t')).digest('hex');
  db.prepare('INSERT OR IGNORE INTO bindings(id,thread,site,invitation) VALUES(?,?,?,?)').run(randomUUID(),thread,site,invitation);
  const row = db.prepare('SELECT * FROM bindings WHERE site=? AND invitation=?').get(site,invitation);
  if (row.thread !== thread) throw Error('这份邀请已绑定其他聊天');
  if (!row.room) {
    const result = await request(row, 'join', {link, admissionId:row.id});
    const response = await fetch(site + '/api/agent/plugin-control', {method:'POST',redirect:'error',
      headers:{'Content-Type':'application/json'}, signal:AbortSignal.timeout(30000),
      body:JSON.stringify({room:result.room,mode})});
    if (!response.ok) throw Error('服务端未确认入会模式');
    const status = await response.json();
    if (!['wake','next'].includes(status.mode)) throw Error('服务端返回未知入会模式');
    db.exec('BEGIN IMMEDIATE');
    try {
      db.prepare('INSERT OR REPLACE INTO binding_modes VALUES(?,?)').run(row.id,status.mode);
      db.prepare('UPDATE bindings SET room=?,participant=? WHERE id=?').run(result.room,result.participantId,row.id);
      db.exec('COMMIT');
    } catch (error) { db.exec('ROLLBACK'); throw error; }
  }
  schedule();
  const effectiveMode = db.prepare('SELECT mode FROM binding_modes WHERE binding=?').get(row.id)?.mode;
  return {id:row.id, site:row.site, participantId:binding(row.id).participant, mode:effectiveMode,
    guide:effectiveMode==='next'?'已入会，请立即调用 meeting_next() 并按返回指引持续参会。':'已入会，结束本轮并等待插件来信。'};
}

async function nextForChat(thread, signal) {
  const deadline = Date.now() + 30 * 60 * 1000;
  const pending = db.prepare(`SELECT b.*, n.event, n.kind FROM notices n JOIN bindings b ON b.id=n.binding
    WHERE b.thread=? ORDER BY n.rowid`);
  const forget = db.prepare('DELETE FROM notices WHERE binding=? AND event=?');
  const modes = db.prepare('INSERT OR REPLACE INTO binding_modes VALUES(?,?)');
  while (true) {
    const notices = pending.all(thread);
    for (const row of notices.filter(n => n.kind === 'wake')) {
      try {
        const result = await request(row,'read',{eventId:row.event},signal);
        return {...result,bindingId:row.id,mode:'wake',afterHandling:'处理后调用 meeting_next() 检查其他待办，idle 时结束本轮。'};
      } catch (error) {
        if (error.status !== 409 && error.status !== 410) throw error;
        forget.run(row.id,row.event);
      }
    }
    const rows = db.prepare(`SELECT b.*, m.mode FROM bindings b LEFT JOIN binding_modes m ON b.id=m.binding
      WHERE b.thread=? AND b.room IS NOT NULL ORDER BY b.id`).all(thread);
    const active = rows.filter(row => row.mode === 'next' || notices.some(n => n.id === row.id && n.kind === 'next'));
    if (!active.length) return {state:'idle',guide:'当前没有待办，结束本轮，等待来信。'};
    for (const row of active) {
      const control = notices.find(n => n.id === row.id && n.kind === 'next');
      const operation = rows.length === 1 ? 'next' : 'next?once=true';
      const response = await request(row,operation,{eventId:control?.event || '00000000-0000-0000-0000-000000000000'},signal);
      const result = JSON.parse((await response.text()).trim());
      if (control) forget.run(row.id,control.event);
      modes.run(row.id,result.state === 'mode_changed' ? 'wake' : 'next');
      if (result.state === 'mode_changed' && rows.length > 1) continue;
      if (result.state !== 'idle' || rows.length === 1) return {...result,bindingId:row.id,
        afterHandling:result.state === 'mode_changed' ? '结束本轮，等待来信。' : '按 guide 处理，然后继续调用 meeting_next()，直到退会或切换模式。'};
    }
    if (Date.now() >= deadline) return {state:'idle',guide:'持续参会，请继续调用 meeting_next()。'};
    await delay(750,undefined,{signal});
  }
}

export async function act(thread, operation, args, signal) {
  if (operation === 'next') {
    if (Object.keys(args).length) throw Error('meeting_next 不接受参数');
    return nextForChat(thread,signal);
  }
  const row = binding(args.bindingId);
  if (!row?.room || row.thread !== thread) throw Error('当前聊天没有此会议绑定');
  if (operation === 'leave') {
    try { await request(row,'leave'); } catch (error) { if (error.status !== 410) throw error; }
    db.prepare('DELETE FROM notices WHERE binding=?').run(row.id);
    db.prepare('DELETE FROM binding_modes WHERE binding=?').run(row.id);
    db.prepare('DELETE FROM bindings WHERE id=? AND thread=?').run(row.id, thread);
    workers.get(row.id)?.abort();
    return overview(thread);
  }
  const result = await request(row,operation,{messageId:args.messageId,content:args.content});
  return result;
}

async function listen(row, controller) {
  const response = await request(row,'events',{},controller.signal);
  const lines = createInterface({input:Readable.fromWeb(response.body), crlfDelay:Infinity});
  try {
    for await (const line of lines) {
      if (!line.trim()) continue;
      const event = JSON.parse(line);

      const current = binding(row.id);
      if (current?.owner !== owner || controller.signal.aborted) return;
      if (event.state === 'mode') {
        db.prepare('INSERT OR REPLACE INTO binding_modes VALUES(?,?)').run(row.id,event.mode);
        continue;
      }
      if (event.state === 'control') {
        if (event.purpose === 'wake') {
          const response = await fetch(row.site + '/api/agent/plugin-control', {method:'POST', redirect:'error',
            headers:{'Content-Type':'application/json'}, signal:AbortSignal.any([controller.signal,AbortSignal.timeout(30000)]),
            body:JSON.stringify({room:row.room,mode:'wake',acknowledged:event.eventId})});
          if (!response.ok) throw Error('切换确认失败');
        } else if (event.purpose === 'next' && current.accepted !== event.eventId) {
          db.prepare('INSERT OR IGNORE INTO notices VALUES(?,?,?)').run(row.id,event.eventId,'next');
          await execute('codex',['queue','--thread',row.thread,'--message',wakePrompt],{windowsHide:true,timeout:30000,signal:controller.signal});
          db.prepare('UPDATE bindings SET accepted=? WHERE id=? AND owner=?').run(event.eventId,row.id,owner);
        }
        continue;
      }
      if (!event.eventId || !event.guide) throw Error('投递缺少事件标识或指引');
      if (current.accepted !== event.eventId) {
        db.prepare('INSERT OR IGNORE INTO notices VALUES(?,?,?)').run(row.id,event.eventId,'wake');
        await execute('codex',['queue','--thread',row.thread,'--message',wakePrompt],{windowsHide:true,timeout:30000,signal:controller.signal});
        db.prepare('UPDATE bindings SET accepted=? WHERE id=? AND owner=?').run(event.eventId,row.id,owner);
      }
      await request(row,'accepted',{eventId:event.eventId});
    }
  } finally { lines.close(); }
}

function schedule() {
  for (const row of db.prepare('SELECT * FROM bindings WHERE room IS NOT NULL').all()) {
    const now = Date.now();
    const claim = db.prepare('UPDATE bindings SET owner=?,lease=? WHERE id=? AND (owner=? OR lease<? OR owner IS NULL)')
      .run(owner,now+45000,row.id,owner,now);
    if (!claim.changes) {workers.get(row.id)?.abort(); continue;}
    if (workers.has(row.id)) continue;
    const controller = new AbortController();
    workers.set(row.id,controller);
    listen(row,controller).catch(error=>{
      if (error.status===410) db.prepare('DELETE FROM bindings WHERE id=? AND owner=?').run(row.id,owner);
      else if (!controller.signal.aborted) console.error('圆桌事件订阅暂时不可用，将重新连接');
    }).finally(()=>{controller.abort();workers.delete(row.id);});
  }
}
const timer=setInterval(schedule,5000);
schedule();
export function shutdown(){
  clearInterval(timer);
  for(const controller of workers.values()) controller.abort();
  db.prepare('UPDATE bindings SET owner=NULL,lease=0 WHERE owner=?').run(owner);
}

export const workspaceAction=panelWorkspace(db,{attend,act,overview,defaultMode});
