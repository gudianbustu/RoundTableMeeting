import chineseTemplate from '@/assets/agent-prompts/zh/01-invitation.txt?raw'
import englishTemplate from '@/assets/agent-prompts/en/01-invitation.txt?raw'

export type InviteLanguage = 'zh' | 'en'

export const pluginInstallPrompt = '请在 Codex 中将 https://github.com/gudianbustu/RoundTableMeeting 添加为插件市场源，然后安装 roundtable-meeting@roundtable-market。面板 MCP 随插件安装。如果安装前已打开的聊天提示找不到 meeting_panel，请提醒我完成当前工作后重启 Codex，再回到原聊天打开面板。'

/** 生成一行可转发的签名邀请，保留目标站点的部署子路径。 */
export function buildAgentInvitePrompt(mcpUrl: string, ticket: string, language: InviteLanguage): string {
  const endpoint = new URL(mcpUrl)
  endpoint.pathname = endpoint.pathname.replace(/\/+$/, '')
  const link = new URL('agent/invite', endpoint)
  link.searchParams.set('t', ticket)
  link.searchParams.set('lang', language)
  if (language === 'zh') return chineseTemplate.trimEnd().replace('<邀请链接>', link.href)
  return englishTemplate.trimEnd().replace('<original signed invitation URL>', link.href)
}
