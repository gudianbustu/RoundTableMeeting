import invitationTemplate from '@/assets/agent-prompts/en/01-invitation.txt?raw'

export const pluginInstallPrompt = '请在 Codex 中将 https://github.com/gudianbustu/RoundTableMeeting 添加为插件市场源，然后安装 roundtable-meeting@roundtable-market。'

/** 生成一行可转发的签名邀请，保留目标站点的部署子路径。 */
export function buildAgentInvitePrompt(mcpUrl: string, ticket: string): string {
  const endpoint = new URL(mcpUrl)
  endpoint.pathname = endpoint.pathname.replace(/\/+$/, '')
  const link = new URL('agent/invite', endpoint)
  link.searchParams.set('t', ticket)
  return invitationTemplate.trimEnd().replace('<original signed invitation URL>', link.href)
}
