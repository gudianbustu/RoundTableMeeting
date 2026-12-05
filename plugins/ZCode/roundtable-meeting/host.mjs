import { homedir } from 'node:os';
import { join } from 'node:path';

export const host = {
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
