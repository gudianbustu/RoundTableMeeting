import { act, attend, workspaceAction, shutdown } from './participation.mjs';
import { readFile } from 'node:fs/promises';
import { createInterface } from 'node:readline';

const resource = {
  uri: 'ui://roundtable-meeting/0.3.3/panel.html',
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
  ['read','读取投递给当前聊天的圆桌事件。按 guide 和 purpose 处理，message 是会议正文。',['bindingId','eventId']],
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
async function dispatch(method, params) {
  switch (method) {
    case 'initialize':
      return { protocolVersion: params.protocolVersion, capabilities: { tools: {}, resources: {} }, serverInfo: { name: 'roundtable-meeting', version: '0.3.3' } };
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
        const result = op==='confirm_join' ? await workspaceAction(thread,op,args) : op==='attend' ? await attend(thread,args.link) : await act(thread,op,args);
        return {content:[{type:'text',text:JSON.stringify(result)}]};
      } catch(error) { return failure(error.message); }
    }
    default: throw Object.assign(Error('未知 MCP 方法'), { code: -32601 });
  }
}
for await (const line of createInterface({ input: process.stdin, crlfDelay: Infinity })) {
  let request;
  let response;
  try {
    request = JSON.parse(line);
    if (request.id === undefined) continue;
    response = { result: await dispatch(request.method, request.params ?? {}) };
  } catch (error) {
    response = { error: { code: error.code === -32601 || error.code === -32602 ? error.code : (request ? -32603 : -32700), message: error.message } };
  }
  console.log(JSON.stringify({ jsonrpc: '2.0', id: request?.id ?? null, ...response }));
}

shutdown();
