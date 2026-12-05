import { host } from './host.mjs';
let runtime;
let active=false;
export async function activate(ctx) {
  active=true;
  // Returning from activate lets Desktop present its sessions.write consent dialog.
  void ctx.grants.request().then(async ({granted})=>{
    if (!active || !granted?.some(item=>['sessions.write','sessions.fullAccess'].includes(item))) return;
    host.deliver=async (sessionId,prompt,signal)=>{
      signal?.throwIfAborted();
      const result=await ctx.sessions.sendToSession({sessionId,prompt});
      if (result?.admission !== 'accepted') {
        const reason = result?.reason ?? '宿主未确认投递';
        ctx.log.warn('圆桌原会话投递未获接纳：' + reason);
        throw Error(reason);
      }
    };
    host.listen=true;
    runtime=await import('./participation.mjs');
    if (!active) runtime.shutdown();
  }).catch(error=>ctx.log.error('圆桌后台订阅启动失败：'+error.message));
}
export function deactivate() {
  active=false;
  host.listen=false;
  runtime?.shutdown();
}
