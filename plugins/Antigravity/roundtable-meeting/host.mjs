import { homedir } from 'node:os';
import { join } from 'node:path';

export const host = {
  directory: process.env.PLUGIN_DATA || join(homedir(), '.gemini', 'antigravity', 'plugin_data', 'roundtable-meeting'),
  canStartConversation: true,
  stableChatId: true,
  listen: false,
  panelResource: 'ui://roundtable-meeting/panel.html',
  panelMetadata: { 'com.google.antigravity/ui': { entrypoints: [{ type: 'aux_pane', title: '圆桌会议' }] } },
  thread(params) { return params._meta?.['antigravity.google/conversation_id']; },
  readGoal() { return { manual: true }; }
};
