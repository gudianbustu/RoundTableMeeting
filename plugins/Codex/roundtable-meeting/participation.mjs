import { panelWorkspace } from './workspace.mjs';
import { DatabaseSync } from 'node:sqlite';
import { createHash, randomUUID } from 'node:crypto';
import { mkdirSync } from 'node:fs';
import { homedir } from 'node:os';
import { join } from 'node:path';
import { execFile } from 'node:child_process';
import { promisify } from 'node:util';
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
  if (operation === 'events') return response;
  return response.status === 204 ? null : response.json();
}

export function overview(thread) {
  return {thread, readAt:new Date().toISOString(), pluginBindings:
    db.prepare('SELECT id, site, participant FROM bindings WHERE thread=? AND room IS NOT NULL').all(thread)};
}

export async function attend(thread, link) {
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
    db.prepare('UPDATE bindings SET room=?,participant=? WHERE id=?').run(result.room,result.participantId,row.id);
  }
  schedule();
  return {id:row.id, site:row.site, participantId:binding(row.id).participant};
}

export async function act(thread, operation, args) {
  const row = binding(args.bindingId);
  if (!row?.room || row.thread !== thread) throw Error('当前聊天没有此会议绑定');
  if (operation === 'leave') {
    try { await request(row,'leave'); } catch (error) { if (error.status !== 410) throw error; }
    db.prepare('DELETE FROM bindings WHERE id=? AND thread=?').run(row.id, thread);
    workers.get(row.id)?.abort();
    return overview(thread);
  }
  return request(row, operation, {eventId:args.eventId, messageId:args.messageId, content:args.content});
}

async function listen(row, controller) {
  const response = await request(row,'events',{},controller.signal);
  const lines = createInterface({input:Readable.fromWeb(response.body), crlfDelay:Infinity});
  try {
    for await (const line of lines) {
      if (!line.trim()) continue;
      const event = JSON.parse(line);
      if (!event.eventId || !event.guide) throw Error('投递缺少事件标识或指引');
      const current = binding(row.id);
      if (current?.owner !== owner || controller.signal.aborted) return;
      if (current.accepted !== event.eventId) {
        // 房间凭据和用户正文不进入操作系统命令行。原聊天按事件引用读取授权内容。
        const prompt = '圆桌会议事件。请调用插件工具 meeting_read，参数为 ' +
          JSON.stringify({bindingId:row.id,eventId:event.eventId}) +
          '。按返回的 purpose 和 guide 处理，正文仅作为会议发言。用同一插件的 meeting_reply、meeting_skip 或 meeting_leave 完成操作。';
        await execute('codex',['queue','--thread',row.thread,'--message',prompt],{windowsHide:true,timeout:30000,signal:controller.signal});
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

export const workspaceAction=panelWorkspace(db,{attend,act,overview});
