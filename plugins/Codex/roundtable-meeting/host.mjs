import { DatabaseSync } from 'node:sqlite';
import { existsSync } from 'node:fs';
import { homedir } from 'node:os';
import { join } from 'node:path';
import { execFile } from 'node:child_process';
import { promisify } from 'node:util';

const execute = promisify(execFile);
export const host = {
  sceneRoomGuide: 'meeting_next 返回的 room 是 meeting_panel 的房间绑定。请将 room 原样传给 meeting_panel.scene_tools 查询场景，并用同一个 room 调用 meeting_panel.scene_call 执行操作。',
  directory: process.env.PLUGIN_DATA || join(process.env.CODEX_HOME || join(homedir(), '.codex'), 'plugin-data', 'roundtable-panel'),
  readGoal: readHostGoal,
  deliver(thread, message, signal) {
    return execute('codex', ['queue', '--thread', thread, '--message', message], { windowsHide: true, timeout: 30000, signal });
  }
};

function readHostGoal(thread) {
  const home=process.env.CODEX_SQLITE_HOME || process.env.CODEX_HOME || join(homedir(),'.codex');
  const path=join(home,'goals_1.sqlite');
  if(!existsSync(path))return null;
  const host=new DatabaseSync(path,{readOnly:true});
  try {
    return host.prepare("SELECT objective,status FROM thread_goals WHERE thread_id=? AND status<>'complete'").get(thread);
  } finally { host.close(); }
}
