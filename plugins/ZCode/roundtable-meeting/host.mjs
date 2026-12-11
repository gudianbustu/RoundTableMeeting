import { homedir } from 'node:os';
import { join } from 'node:path';

export const host = {
  sceneRoomGuide: 'meeting_next 返回的 room 是 roundtable_panel 的房间绑定。请将 room 原样传给 roundtable_panel 提供的 scene_tools 查询场景，再用同一服务的 scene_call 和同一个 room 执行操作。公屏、私聊和聊天历史可直接调用同一插件的 chat_send_public_message、chat_send_private_message、chat_history，使用同一个 room。',
  stableChatId:true,
  directory:join(process.env.ZCODE_HOME || join(homedir(),'.zcode'), 'plugin-workspace','roundtable-meeting'),
  listen:false,
  panelResource:'ui://roundtable-meeting/panel.html',
  thread(params) {
    const context=params._meta?.['com.zcode/request-context'] ?? params._meta;
    return context?.session_id ?? context?.remote_session_id;
  },
  readGoal() { return {manual:true}; }
};
