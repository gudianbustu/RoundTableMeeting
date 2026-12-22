import { readFileSync } from 'node:fs'
import { McpServer } from '@modelcontextprotocol/sdk/server/mcp.js'
import { StdioServerTransport } from '@modelcontextprotocol/sdk/server/stdio.js'
import { DevSession } from './session.js'

const destructive = new Set([
  'dev_build', 'dev_start', 'dev_reset', 'dev_stop', 'dev_reload', 'dev_create_room',
  'dev_leave', 'dev_remove_member', 'dev_switch_scene', 'dev_call', 'dev_replay',
])

export async function startDeveloperMcp(session: DevSession) {
  const { name, version } = JSON.parse(readFileSync(new URL('../package.json', import.meta.url), 'utf8'))
  const server = new McpServer({ name, version }, {
    instructions: '圆桌插件开发工具仅操作本地工作区。先用 dev_diagnose 和 dev_get_guide 检查环境。构建和调试会运行当前用户权限下的代码，请只操作可信工程。成员和场景操作先读取 dev_snapshot，使用当前房间和代次。不要分享工作台与预览链接。作者在本地 CLI 打包，市场无需签名。',
  })
  for (const [name, tool] of Object.entries(session.tools)) {
    server.registerTool(name, {
      description: tool.description, inputSchema: tool.schema,
      annotations: { readOnlyHint: tool.readOnly, destructiveHint: destructive.has(name) },
    }, async args => {
      try {
        const result = await session.execute(name, args)
        return { content: [{ type: 'text' as const, text: JSON.stringify(result ?? null) }] }
      } catch (error) {
        const text = error instanceof Error ? error.message : '开发工具执行失败。'
        return { isError: true, content: [{ type: 'text' as const, text }] }
      }
    })
  }
  const transport = new StdioServerTransport()
  await server.connect(transport)
  return server
}
