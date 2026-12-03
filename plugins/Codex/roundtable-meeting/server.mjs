import { readFile } from 'node:fs/promises';
import { createInterface } from 'node:readline';

const resource = {
  uri: 'ui://roundtable-meeting/0.3.0/panel.html',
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
  inputSchema: { type: 'object', properties: { op: { const: 'overview', type: 'string' }, data: { type: 'object', additionalProperties: false } }, required: ['op'], additionalProperties: false },
  annotations: { readOnlyHint: true }, _meta: { ui: { visibility: ['app'] } }
};
function failure(message) {
  return { isError: true, content: [{ type: 'text', text: message }] };
}
async function dispatch(method, params) {
  switch (method) {
    case 'initialize':
      return { protocolVersion: params.protocolVersion, capabilities: { tools: {}, resources: {} }, serverInfo: { name: 'roundtable-meeting', version: '0.3.0' } };
    case 'ping': return {};
    case 'tools/list': return { tools: [panel, workspace] };
    case 'resources/list': return { resources: [resource] };
    case 'resources/templates/list': return { resourceTemplates: [] };
    case 'resources/read':
      if (params.uri !== resource.uri) throw Object.assign(Error('未知面板资源'), { code: -32602 });
      return { contents: [{ ...resource, text: await readFile(new URL('./panel.html', import.meta.url), 'utf8') }] };
    case 'tools/call': {
      if (params.name === 'panel') return { content: [] };
      if (params.name !== 'workspace' || params.arguments?.op !== 'overview') return failure('未知面板操作');
      const thread = params._meta?.threadId;
      if (typeof thread !== 'string' || !thread.trim()) return failure('宿主未提供当前聊天 ID');
      return { content: [], _meta: { workspace: { readOnly: true, thread, readAt: new Date().toISOString() } } };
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
