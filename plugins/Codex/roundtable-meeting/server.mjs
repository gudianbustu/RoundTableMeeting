import { meetingTools, sceneTools, chatTools } from './tools.mjs';
import { host } from './host.mjs';
import { act, attend, workspaceAction, shutdown, runSceneTool } from './participation.mjs';
import { readFile } from 'node:fs/promises';
import { createInterface } from 'node:readline';

const resource = {
  uri: host.panelResource ?? 'ui://roundtable-meeting/0.3.20/panel.html',
  name: '圆桌会议',
  mimeType: 'text/html;profile=mcp-app'
};
const panel = {
  name: 'panel', title: '圆桌会议', description: '打开当前聊天的圆桌面板',
  inputSchema: { type: 'object', additionalProperties: false },
  annotations: { readOnlyHint: true },
  _meta: { ui: { resourceUri: resource.uri }, ...(host.panelMetadata ?? { 'openai/ui': { entrypoints: [{ type: 'thread' }] } }) }
};
const workspace = {
  name: 'workspace', description: '读取面板状态或执行用户选择的站点、身份和会议操作',
  inputSchema: { type:'object', properties:{op:{type:'string'},data:{type:'object'}}, required:['op'], additionalProperties:false },
  _meta: { ui: { visibility: ['app'] } }
};
function failure(message) {
  return { isError: true, content: [{ type: 'text', text: message }] };
}
async function dispatch(method, params, signal) {
  switch (method) {
    case 'initialize':
      return { protocolVersion: params.protocolVersion, capabilities: { tools: {}, resources: {} }, serverInfo: { name: 'roundtable-meeting', version: '0.3.20' } };
    case 'ping': return {};
    case 'tools/list': return { tools: [...(host.panelResource && !host.panelMetadata ? [workspace] : [panel,workspace]), ...meetingTools, ...sceneTools, ...chatTools] };
    case 'resources/list': return { resources: [resource] };
    case 'resources/templates/list': return { resourceTemplates: [] };
    case 'resources/read':
      if (params.uri !== resource.uri) throw Object.assign(Error('未知面板资源'), { code: -32602 });
      return { contents: [{ ...resource, text: await readFile(new URL('./panel.html', import.meta.url), 'utf8') }] };
    case 'tools/call': {
      if ((!host.panelResource || host.panelMetadata) && params.name === 'panel') {
        const id=params._meta?.threadId;
        if(!host.thread && typeof id==='string' && /^[0-9a-f]{8}-(?:[0-9a-f]{4}-){3}[0-9a-f]{12}$/i.test(id)){
          const {meeting,site}=await workspaceAction(id,'overview');
          if(meeting)return {content:[],_meta:{roundtablePanel:{meeting,site,sites:[]}}};
        }
        return {content:[]};
      }
      let thread = host.thread ? host.thread(params) : params._meta?.threadId;
      if (!thread && host.canStartConversation && params.name === 'workspace' && params.arguments?.op !== 'confirm_join') {
        const id = params.arguments?.data?.draftId;
        if (typeof id === 'string' && /^[0-9a-f]{8}-(?:[0-9a-f]{4}-){3}[0-9a-f]{12}$/i.test(id)) thread = 'panel-draft:' + id;
      }
      if (typeof thread !== 'string' || !thread || (!host.thread && !/^[0-9a-f]{8}-(?:[0-9a-f]{4}-){3}[0-9a-f]{12}$/i.test(thread))) return failure('宿主未提供当前聊天 ID');
      const args = params.arguments ?? {};
      try {
        if (params.name === 'workspace') {
          if(args.op==='confirm_join')return failure('请从当前聊天确认入会');
          const view = await workspaceAction(thread,args.op,args.data,signal);
          if (host.canStartConversation && thread.startsWith('panel-draft:') && args.op === 'join') view.newConversation = true;
          return { content: [], _meta: { workspace:view } };
        }
        if (chatTools.some(tool => tool.name === params.name) || sceneTools.some(tool => tool.name === params.name)) {
          const result = await runSceneTool(thread,params.name,args,signal);
          return {content:[{type:'text',text:JSON.stringify(result)}]};
        }
        if (!meetingTools.some(tool => tool.name === params.name)) return failure('未知工具');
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
  if (req.method === 'tools/call' && (req.params?.name === 'meeting_next' || req.params?.name === 'workspace' && req.params.arguments?.op === 'wait_state')) {
    const controller = new AbortController();
    waits.set(req.id,controller);
    void handle(line,controller.signal).finally(()=>waits.delete(req.id));
  } else await handle(line);
}
for (const controller of waits.values()) controller.abort();
shutdown();
