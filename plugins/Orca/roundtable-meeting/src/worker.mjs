import { host, listChats } from './host.mjs';
import { workspaceAction, shutdown } from '../participation.mjs';

let initialized = false;

function json(value) {
  return JSON.parse(JSON.stringify(value));
}

export default function activate(orca) {
  if (initialized) return;
  initialized = true;
  const run = async (name, input) => {
    // Empty thread selects only the workspace preferences. No panel operation
    // takes a trusted MCP thread from its caller.
    const result = await workspaceAction('', name === 'state' ? 'overview' : name, input);
    return ['leave','set_mode'].includes(name) ? {} : json(result);
  };
  const names = ['state','wait_state','stop_wait','set_default_mode','set_mode','save_site','select_site','remove_site','register','login','logout',
    'avatars','avatar_preview','select_profile','move_profile','remove_profile','save_profile','preview_code',
    'join_account_by_code','move_meeting','meetings','scenes','create','join','leave','start_join','join_status','cancel_join','recover_join','resolve_binding'];
  for (const name of names) orca.panels.handle(name, input => run(name, input ?? {}));
  // 面板的聊天选择器数据源：CLI `orca agent list` 的 Orca 会话 ID。agents.list 代理已删除，不再注册。
  orca.panels.handle('chats.list', async () => json(await listChats()));
}

process.once('SIGTERM', () => { shutdown(); process.exitCode = 0; });
