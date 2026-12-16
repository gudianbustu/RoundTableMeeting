import { meetingTools, sceneTools, chatTools } from '../tools.mjs';
import { host } from '../src/host.mjs';
import { act, attend, workspaceAction, shutdown, runSceneTool } from '../participation.mjs';
import { createInterface } from 'node:readline';

const thread = () => {
  const id = process.env.ORCA_AGENT_SESSION_ID;
  if (typeof id !== 'string' || !id.trim() || id !== id.trim()) throw Object.assign(Error('Orca 未提供当前聊天 ID，请在新聊天中使用 meeting_* 工具'), { code: -32602 });
  return id;
};

function failure(message) {
  return { isError: true, content: [{ type: 'text', text: message }] };
}
async function dispatch(method, params, signal) {
  switch (method) {
    case 'initialize':
      return { protocolVersion: params.protocolVersion, capabilities: { tools: {} },
        serverInfo: { name: 'roundtable-meeting', version: '0.1.6' } };
    case 'ping': return {};
    case 'tools/list': return { tools: [...meetingTools,...sceneTools,...chatTools] };
    case 'tools/call': {
      const id = thread();
      const args = params.arguments ?? {};
      try {
        if ([...sceneTools,...chatTools].some(tool => tool.name === params.name)) {
          const result = await runSceneTool(id,params.name,args,signal);
          return {content:[{type:'text',text:JSON.stringify(result)}]};
        }
        if (params.name === 'meeting_confirm_join' && Object.keys(args).some(key => key !== 'requestId')) return failure('仅接受本次面板请求的 requestId');
        if (!meetingTools.some(tool => tool.name === params.name)) return failure('未知工具');
        const op=params.name.slice('meeting_'.length);
        const result = op==='confirm_join' ? await workspaceAction(id,op,args) : op==='attend' ? await attend(id,args.link) : await act(id,op,args,signal);
        return {content:[{type:'text',text:JSON.stringify(result)}]};
      } catch(error) { return failure(error.message); }
    }
    default: throw Object.assign(Error('未知 MCP 方法'), { code: -32601 });
  }
}
const waits = new Map();
async function handle(line, signal) {
  let request;
  let response;
  try {
    request = JSON.parse(line);
    if (request.id === undefined) return;
    response = { result: await dispatch(request.method, request.params ?? {}, signal) };
  } catch (error) {
    response = { error: { code: error.code === -32601 || error.code === -32602 ? error.code : (request ? -32603 : -32700), message: error.message } };
  }
  console.log(JSON.stringify({ jsonrpc: '2.0', id: request?.id ?? null, ...response }));
}

for await (const line of createInterface({input:process.stdin,crlfDelay:Infinity})) {
  let req;
  try { req = JSON.parse(line); } catch { await handle(line); continue; }
  if (req.method === 'notifications/cancelled') waits.get(req.params?.requestId)?.abort();
  if (req.method === 'tools/call' && req.params?.name === 'meeting_next') {
    const controller = new AbortController();
    waits.set(req.id,controller);
    void handle(line,controller.signal).finally(()=>waits.delete(req.id));
  } else await handle(line);
}
for (const controller of waits.values()) controller.abort();
shutdown();
