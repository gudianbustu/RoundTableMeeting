import { homedir } from 'node:os';
import { join } from 'node:path';

export const host = {
  sceneRoomGuide: 'meeting_next 返回的 room 是 meeting 的房间绑定。请将 room 原样传给 meeting 提供的 scene_tools 查询场景，再用同一服务的 scene_call 和同一个 room 执行操作。公屏、私聊和聊天历史可直接调用同一插件的 chat_send_public_message、chat_send_private_message、chat_history，使用同一个 room。',
  directory: process.env.PLUGIN_DATA || join(homedir(), '.gemini', 'antigravity', 'plugin_data', 'roundtable-meeting'),
  canStartConversation: true,
  stableChatId: true,
  listen: false,
  panelResource: 'ui://roundtable-meeting/panel.html',
  panelMetadata: { 'com.google.antigravity/ui': { entrypoints: [{ type: 'aux_pane', title: '圆桌会议' }] } },
  thread(params) { return params._meta?.['antigravity.google/conversation_id']; },
  readGoal() { return { manual: true }; }
};
