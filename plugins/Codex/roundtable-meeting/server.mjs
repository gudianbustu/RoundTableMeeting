import { act, attend, workspaceAction, shutdown } from './participation.mjs';
import { readFile } from 'node:fs/promises';
import { createInterface } from 'node:readline';

const resource = {
  uri: 'ui://roundtable-meeting/0.3.8/panel.html',
  name: '圆桌会议',
  mimeType: 'text/html;profile=mcp-app'
};
const panel = {
  name: 'panel', title: '圆桌会议', description: '打开当前聊天的圆桌面板',
  inputSchema: { type: 'object', additionalProperties: false },
  annotations: { readOnlyHint: true },
  _meta: { ui: { resourceUri: resource.uri }, 'openai/ui': { entrypoints: [{ type: 'thread' }] } }
};
const workspace = {
  name: 'workspace', description: '读取当前聊天的面板状态',
  inputSchema: { type:'object', properties:{op:{type:'string'},data:{type:'object'}}, required:['op'], additionalProperties:false },
  _meta: { ui: { visibility: ['app'] } }
};
const definitions = [
  ['confirm_join','确认用户刚在面板点击的入会请求，将服务端参会身份绑定到本聊天。',['requestId']],
  ['attend','使用完整邀请链接为当前聊天入会，随后由插件后台接收来信。',['link']],
  ['goal_status','查询当前聊天待处理的圆桌目标指引。',[]],
  ['goal_ack','读回宿主目标后回报本聊天的处理结果。outcome 为 owned、preserved 或 closed。',['token','outcome']],
  ['next','无参领取当前聊天的圆桌待办。按 guide 和 afterHandling 处理。来信唤醒无待办立即返回，持续参会最多等待30分钟。',[]],
  ['reply','回复当前聊天的会议待办。',['bindingId','messageId','content']],
  ['skip','跳过当前聊天的会议待办。',['bindingId','messageId']],
  ['leave','退出当前聊天的指定会议。',['bindingId']]
];
const meetingTools = definitions.map(([op,description,required])=>({
  name:'meeting_'+op,description,inputSchema:{type:'object',required,additionalProperties:false,
    properties:Object.fromEntries(required.map(key=>[key,{type:'string'}]))}
}));
function failure(message) {
  return { isError: true, content: [{ type: 'text', text: message }] };
}
async function dispatch(method, params, signal) {
  switch (method) {
    case 'initialize':
      return { protocolVersion: params.protocolVersion, capabilities: { tools: {}, resources: {} }, serverInfo: { name: 'roundtable-meeting', version: '0.3.8' } };
    case 'ping': return {};
    case 'tools/list': return { tools: [panel, workspace, ...meetingTools] };
    case 'resources/list': return { resources: [resource] };
    case 'resources/templates/list': return { resourceTemplates: [] };
    case 'resources/read':
      if (params.uri !== resource.uri) throw Object.assign(Error('未知面板资源'), { code: -32602 });
      return { contents: [{ ...resource, text: await readFile(new URL('./panel.html', import.meta.url), 'utf8') }] };
    case 'tools/call': {
      if (params.name === 'panel') return { content: [] };
      const thread = params._meta?.threadId;
      if (typeof thread !== 'string' || !/^[0-9a-f]{8}-(?:[0-9a-f]{4}-){3}[0-9a-f]{12}$/i.test(thread)) return failure('宿主未提供当前聊天 ID');
      const args = params.arguments ?? {};
      try {
        if (params.name === 'workspace') {
          if(args.op==='confirm_join')return failure('请从当前聊天确认入会');
          const view = await workspaceAction(thread,args.op,args.data);
          return { content: [], _meta: { workspace:view } };
        }
        if (!meetingTools.some(tool=>tool.name===params.name)) return failure('未知插件工具');
        const op=params.name.slice('meeting_'.length);
        const result = op==='confirm_join' ? await workspaceAction(thread,op,args) : op==='attend' ? await attend(thread,args.link) : await act(thread,op,args,signal);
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
