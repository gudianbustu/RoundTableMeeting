import { host, listChats } from './host.mjs';
import { workspaceAction, shutdown } from '../participation.mjs';

let initialized = false;

function json(value) {
  return JSON.parse(JSON.stringify(value));
}

async function startJoin(thread, {requestId,rolePrompt}) {
  if (typeof requestId !== 'string' || !/^[a-f0-9-]{36}$/i.test(requestId)) throw Error('入会请求无效');
  let prompt='请调用圆桌插件 meeting_confirm_join，requestId=' + requestId + '。成功后按 guide 参会。';
  if(rolePrompt)prompt+='\n\n入会成功后，请在本场会议中使用以下身份设定：\n'+rolePrompt;
  await host.deliver(thread,prompt);
  return {};
}

export default function activate(orca) {
  if (initialized) return;
  initialized = true;
  const focusedThread = async () => {
    const chats = await listChats();
    if (chats.length === 1) return chats[0].sessionId;
    if (chats.length > 1) throw Error('请先在面板顶部选择要绑定的聊天');
    throw Error('没有可绑定的聊天');
  };
  const run = async (name, input = {}) => {
    if (name === 'workspace.readContext') return json(await orca.host.call('workspace.readContext', {}));
    const thread = input?.threadId ?? await focusedThread();
    if (typeof thread !== 'string' || !thread) throw Error('请先选择要绑定的聊天');
    if (name === 'start_join') return startJoin(thread, input);
    return json(await workspaceAction(thread, name === 'state' ? 'overview' : name, input ?? {}));
  };
  const names = ['state','wait_state','stop_wait','set_default_mode','set_mode','save_site','select_site','remove_site','register','login','logout',
    'avatars','avatar_preview','select_profile','move_profile','remove_profile','save_profile','preview_code',
    'join_account_by_code','move_meeting','meetings','scenes','create','join','leave'];
  for (const name of names) orca.panels.handle(name, input => run(name, input ?? {}));
  // 面板的聊天选择器数据源：CLI `orca agent list` 的 Orca 会话 ID。agents.list 代理已删除，不再注册。
  orca.panels.handle('chats.list', async () => json(await listChats()));
  orca.panels.handle('workspace.readContext', input => run('workspace.readContext', input ?? {}));
  orca.panels.handle('start_join', input => run('start_join', input ?? {}));
}

process.once('SIGTERM', () => { shutdown(); process.exitCode = 0; });
