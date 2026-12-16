import { attendDirect, createRequests } from './requests.mjs';
import { homedir } from 'node:os';
import { basename, dirname, isAbsolute, join } from 'node:path';
import { execFile } from 'node:child_process';
import { accessSync, constants, statSync } from 'node:fs';
import { promisify } from 'node:util';

const execute = promisify(execFile);
export function resolveCli() {
  const configured=process.env.ORCA_CLI_COMMAND;
  const desktop=process.versions.electron || /^orca(?:\.exe)?$/i.test(basename(process.execPath));
  const resources=process.resourcesPath || join(dirname(process.execPath),'resources');
  const file=configured ?? (desktop ? join(resources,'bin',process.platform==='win32'?'orca.exe':'orca') : '');
  try {
    if(isAbsolute(file) && statSync(file).isFile()){
      accessSync(file,constants.X_OK);
      return file;
    }
  } catch {}
  throw Object.assign(Error('未找到可用的 Orca 命令行工具，请核对宿主路径'),{unsent:true});
}

function sendFailure(error) {
  let detail;
  for(const stream of [error.stdout,error.stderr]){
    try { detail=JSON.parse(stream)?.error; } catch {}
    if(detail)break;
  }
  const unsent=error.unsent || ['EACCES','ENOENT','EPERM'].includes(error.code) ||
    ['agent_unknown','invalid_argument','incompatible_runtime'].includes(detail?.code);
  const requestId=detail?.data?.orchestrationRequestId;
  const receipt=typeof requestId==='string' && /^[\da-f]{8}(?:-[\da-f]{4}){3}-[\da-f]{12}$/i.test(requestId)
    ? requestId : undefined;
  return Object.assign(Error(unsent?'未送达，请检查聊天和 Orca 命令行工具':'未能确认投递结果，请先检查原聊天'),{unsent,receipt});
}

async function deliver(thread, prompt, signal, retryRequest) {
  if(typeof thread!=='string' || !thread)throw Error('当前聊天 ID 缺失');
  const environment={...process.env};
  delete environment.ELECTRON_RUN_AS_NODE;
  const args=['agent','send','--environment','local','--id',thread,'--text',prompt,'--json'];
  if(retryRequest)args.push('--retry-request',retryRequest);
  try {
    const {stdout}=await execute(resolveCli(),args,{windowsHide:true,timeout:60000,signal,env:environment});
    const payload=JSON.parse(stdout);
    const result=payload.result ?? payload;
    if(result.status!=='accepted' || !result.receipt?.requestId ||
       (result.receipt.orcaSessionId && result.receipt.orcaSessionId!==thread) ||
       (retryRequest && result.receipt.requestId!==retryRequest))
      throw Object.assign(Error(),{stdout});
    return result;
  } catch(error) {
    if(signal?.aborted)throw Error('圆桌唤醒已取消');
    throw sendFailure(error);
  }
}

const label = value => typeof value === 'string' ? value.trim() : '';
const titleOf=value=>/^(unknown|未知|未命名|untitled|\(untitled\))$/i.test(label(value)) ? '' : label(value);
const activeAt = value => Number.isFinite(value) ? value : null;

async function listing(args) {
  const env = { ...process.env };
  delete env.ELECTRON_RUN_AS_NODE;
  try {
    const { stdout } = await execute(resolveCli(), [...args, '--environment','local','--json'],
      { windowsHide: true, timeout: 20000, maxBuffer: Infinity, env });
    const payload = JSON.parse(stdout);
    if (payload?.ok && payload.result) return payload.result;
  } catch (error) {
    if (error.unsent) throw error;
    if (error.killed) throw Error('聊天列表读取超时，请刷新');
    if (error.code === 'ENOENT') throw Error('未找到 Orca 命令行工具');
  }
  // execFile errors include stdout, stderr and command arguments.
  throw Error('无法读取 Orca 列表，请检查本机权限后刷新');
}

async function candidates() {
  const { agents, truncated } = await listing(['agent','list']);
  if (!Array.isArray(agents)) throw Error('聊天列表格式异常，请刷新');
  const chats = new Map();
  for (const agent of agents) {
    const id = agent?.orcaSessionId;
    if (agent?.kind !== 'chat' || agent.closed || !label(id) || id !== id.trim()) continue;
    chats.set(id, chats.has(id) ? null : {
      sessionId:id, agent:label(agent.agent), state:label(agent.state),
      repo:label(agent.repo), workspace:label(agent.workspace), updatedAt:activeAt(agent.updatedAt),
      title:agent.repo ? titleOf(agent.title) : ''
    });
  }
  return { chats, truncated };
}

export async function requireChat(thread) {
  if (!(await candidates()).chats.get(thread)) throw Error('聊天已关闭、不可投递或 ID 有歧义，请刷新后重新选择');
}

export async function listChats() {
  const { chats, truncated } = await candidates();
  const items = [...chats.values()].filter(Boolean);
  const warnings = [];
  if (truncated) warnings.push('Orca 返回了部分聊天');
  if (items.length !== chats.size) warnings.push('重复的会话 ID 已排除');
  if (items.length) {
    const matches = new Map();
    let complete=true;
    try {
      const { bots } = await listing(['bot','list']);
      const local = bots.filter(bot => !bot.server && label(bot.id));
      const results = await Promise.allSettled(local.map(async bot => {
        const { chats: rows } = await listing(['bot','chats','--bot',bot.id]);
        for (const row of rows) {
          if (row.closed || !chats.has(row.id)) continue;
          matches.set(row.id, matches.has(row.id) ? null : {
            bot:label(bot.name) || bot.id, title:titleOf(row.title), activity:activeAt(row.lastActivityAt)
          });
        }
      }));
      complete=results.every(r=>r.status==='fulfilled');
      if(!complete)warnings.push('部分 Bot 标题不可用，请检查权限');
    } catch { complete=false;warnings.push('无法读取本机 Bot 标题，请检查权限'); }
    for (const item of items) {
      const match = matches.get(item.sessionId);
      if (match) {
        item.bot = match.bot;
        item.title = match.title;
        item.updatedAt = match.activity ?? item.updatedAt;
      } else if (match === null || !complete) {
        item.title='';
        if(match===null)warnings.push('标题归属有歧义，已隐藏');
      }
    }
  }
  return { items, warning:[...new Set(warnings)].join('。') };
}

export const host = {
  stableChatId: true,
  attendDirect,
  createRequests: options => createRequests({ ...options, requireChat, deliver }),
  sceneRoomGuide: 'meeting_next 返回的 room 是 roundtable-meeting 的房间绑定。请将 room 原样传给 roundtable-meeting 提供的 scene_tools 查询场景，再用同一服务的 scene_call 和同一个 room 执行操作。公屏、私聊和聊天历史可直接调用同一插件的 chat_send_public_message、chat_send_private_message、chat_history，使用同一个 room。',
  goals: false,
  directory: join(process.env.ORCA_USER_DATA_PATH || join(process.env.APPDATA || join(homedir(), 'AppData', 'Roaming'), 'orca'),
    'plugins-data', 'roundtable-meeting'),
  deliver,
  readGoal() { return null; },
  listen: true
};
