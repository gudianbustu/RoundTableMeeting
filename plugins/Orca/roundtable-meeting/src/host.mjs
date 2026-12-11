import { homedir } from 'node:os';
import { join } from 'node:path';
import { execFile } from 'node:child_process';
import { existsSync } from 'node:fs';
import { promisify } from 'node:util';

const execute = promisify(execFile);
let cliExecutable;
export function resolveCli() {
  if (!cliExecutable) {
    if (process.env.ORCA_CLI_COMMAND && existsSync(process.env.ORCA_CLI_COMMAND)) cliExecutable = process.env.ORCA_CLI_COMMAND;
    else if (process.execPath) {
      cliExecutable = join(process.execPath, '..', 'resources', 'bin', process.platform === 'win32' ? 'orca.exe' : 'orca');
      if (!existsSync(cliExecutable)) throw Error('未找到 Orca 命令行工具');
    } else throw Error('未找到 Orca 命令行工具');
  }
  return cliExecutable;
}

async function deliver(thread, prompt, signal) {
  if (typeof thread !== 'string' || !thread) throw Error('当前聊天 ID 缺失');
  const environment = { ...process.env };
  delete environment.ELECTRON_RUN_AS_NODE;
  try {
    const { stdout } = await execute(resolveCli(),
      ['agent', 'send', '--id', thread, '--text', prompt, '--json'],
      { windowsHide: true, timeout: 60000, signal, env: environment });
    // CLI 的 --json 输出是多行缩进 JSON，必须整体解析；按行取末行只会得到 "}"。
    const payload = JSON.parse(stdout);
    const result = payload.result ?? payload;
    if (result?.status !== 'accepted' || !result?.receipt?.requestId) {
      throw Error('圆桌唤醒未投递成功');
    }
    return result;
  } catch (error) {
    const output = [error.stdout, error.stderr].filter(Boolean).join('\n');
    if (output.includes('"agent_unknown"') || output.includes("'agent_unknown'")) {
      throw Error('聊天不存在或已关闭，请重新打开后绑定');
    }
    if (error.killed) throw Error('圆桌唤醒超时，请确认聊天仍开启');
    if (error.code === 'ENOENT') throw Error('未找到 Orca 命令行工具');
    if (error instanceof SyntaxError) throw Error('圆桌唤醒回执格式异常，请确认聊天是否已收到消息');
    if (signal?.aborted) throw Error('圆桌唤醒已取消');
    throw error;
  }
}

// 列出可被 agent send 投递的聊天。数据源是 CLI `orca agent list`：它的 orcaSessionId 才是 Orca 会话 ID，
// 与 MCP 进程拿到的 ORCA_AGENT_SESSION_ID 一致，所以面板和聊天内写入的是同一个绑定 thread。
// 宿主的 agents.list 给的是 agent 自身会话 ID（ses_…），CLI 拒绝投递，不能用。
// 只回传面板需要的字段；lastAssistantMessage 是聊天内容，不出 worker。
// 结果按最近活动降序（无 updatedAt 的排在最后），面板直接按此顺序渲染。
export async function listChats() {
  const environment = { ...process.env };
  delete environment.ELECTRON_RUN_AS_NODE;
  try {
    const { stdout } = await execute(resolveCli(), ['agent', 'list', '--json'],
      { windowsHide: true, timeout: 20000, env: environment });
    // CLI 输出多行缩进的 JSON，必须整体解析（不能像 deliver 那样只取最后一行）。
    const payload = JSON.parse(stdout);
    if (payload?.ok !== true) throw Error('读取聊天列表失败');
    const chats = (payload.result?.agents ?? []).filter(agent => agent?.kind === 'chat');
    const stamp = agent => typeof agent.updatedAt === 'number' && Number.isFinite(agent.updatedAt) ? agent.updatedAt : -Infinity;
    // Array.prototype.sort 是稳定的：updatedAt 相同的保持 CLI 原顺序。
    chats.sort((a, b) => stamp(b) - stamp(a));
    return chats.map(agent => ({ sessionId: agent.orcaSessionId, agent: agent.agent, state: agent.state,
      title: agent.title, repo: agent.repo, workspace: agent.workspace }))
      .filter(agent => typeof agent.sessionId === 'string' && agent.sessionId);
  } catch (error) {
    if (error.killed) throw Error('读取聊天列表超时，请点击刷新重试');
    if (error.code === 'ENOENT') throw Error('未找到 Orca 命令行工具');
    if (error instanceof SyntaxError) throw Error('聊天列表格式异常，请点击刷新重试');
    throw error;
  }
}

export const host = {
  sceneRoomGuide: 'meeting_next 返回的 room 是 roundtable-meeting 的房间绑定。请将 room 原样传给 roundtable-meeting 提供的 scene_tools 查询场景，再用同一服务的 scene_call 和同一个 room 执行操作。公屏、私聊和聊天历史可直接调用同一插件的 chat_send_public_message、chat_send_private_message、chat_history，使用同一个 room。',
  goals: false,
  directory: join(process.env.ORCA_USER_DATA_PATH || join(process.env.APPDATA || join(homedir(), 'AppData', 'Roaming'), 'orca'),
    'plugins-data', 'roundtable-meeting'),
  deliver,
  readGoal() { return null; },
  listen: true
};
