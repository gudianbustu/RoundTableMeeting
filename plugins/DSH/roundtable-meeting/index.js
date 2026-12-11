import { connect, host } from './host.mjs';
import { meetingTools, sceneTools, chatTools } from './tools.mjs';
export const name = 'roundtable-meeting';
export const inject = ['agents','tools','webServer'];
const route = '/roundtable-meeting/panel';

export async function apply(ctx) {
  connect(ctx);
  const { workspaceAction, attend, act, runSceneTool, shutdown } = await import('./participation.mjs');
  ctx.effect(() => shutdown);
  for (const tool of [...meetingTools, ...sceneTools, ...chatTools]) {
    ctx.tools.register({
      name: tool.name, description:tool.description, parameters:tool.inputSchema.properties,
      output:{schema:{type:'object',additionalProperties:true},render:(_,value)=>[{type:'text',text:JSON.stringify(value)}]},
      async execute(args, exec) {
        const thread = exec.agent?.id;
        if (!thread) throw Error('当前工具调用缺少会话');
        if (sceneTools.includes(tool) || chatTools.includes(tool)) return runSceneTool(thread, tool.name, args, exec.signal);
        const op = tool.name.slice('meeting_'.length);
        if (op === 'confirm_join') return workspaceAction(thread,op,args);
        if (op === 'attend') return attend(thread,args.link);
        return act(thread,op,args,exec.signal);
      }
    });
  }
  ctx.effect(() => ctx.webServer.register({kind:'exact',path:route,async handler(req,res) {
    const origin = new URL(ctx.webServer.getOrigin());
    const admission = ctx.get('connection')?.admit(req);
    if (req.method !== 'POST' || req.headers.host !== origin.host || (req.headers.origin && req.headers.origin !== origin.origin) || admission?.rejection) {
      res.writeHead(403).end(); return;
    }
    try {
      let raw='';
      for await(const chunk of req) {
        raw+=chunk;
        if(raw.length>65536) throw Error('请求过大');
      }
      const {sessionId,op,data={}}=JSON.parse(raw);
      if(typeof sessionId !== 'string' || !sessionId || op==='confirm_join') throw Error('面板请求无效');
      let result;
      if(op === 'start_join') {
        if(typeof data.requestId !== 'string' || !/^[a-f0-9-]{36}$/i.test(data.requestId)) throw Error('入会请求无效');
        let prompt='请调用圆桌插件 meeting_confirm_join，requestId='+data.requestId+'。成功后按 guide 参会。';
        if(data.rolePrompt)prompt+='\n\n入会成功后，请在本场会议中使用以下身份设定：\n'+data.rolePrompt;
        await host.deliver(sessionId,prompt);
        result={};
      } else {
        const abort=new AbortController();
        res.once('close',()=>abort.abort());
        result=await workspaceAction(sessionId,op==='state'?'overview':op,data,abort.signal);
      }
      res.writeHead(200,{'Content-Type':'application/json'}).end(JSON.stringify(result));
    } catch(error) {
      res.writeHead(400,{'Content-Type':'application/json'}).end(JSON.stringify({error:error.message}));
    }
  }}), 'roundtable panel');
}
