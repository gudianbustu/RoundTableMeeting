import chineseTemplate from '@/assets/agent-prompts/zh/01-invitation.txt?raw'
import englishTemplate from '@/assets/agent-prompts/en/01-invitation.txt?raw'

export type InviteLanguage = 'zh' | 'en'

const orcaCommands = `npm install --prefix ./roundtable-orca --ignore-scripts https://raw.githubusercontent.com/gudianbustu/RoundTableMeeting/master/plugins/packages/roundtable-orca-0.1.4.tgz
node ./roundtable-orca/node_modules/roundtable-orca/configure.mjs
orca plugin validate ./roundtable-orca/node_modules/roundtable-orca
orca plugin install ./roundtable-orca/node_modules/roundtable-orca`

const installSteps = {
  Codex: {
    zh: '运行 codex plugin marketplace add gudianbustu/RoundTableMeeting，再运行 codex plugin add roundtable-meeting@roundtable-market。若原聊天找不到 meeting_panel，请提醒我完成当前工作后重启 Codex 并重新打开面板。',
    en: 'Run codex plugin marketplace add gudianbustu/RoundTableMeeting, then codex plugin add roundtable-meeting@roundtable-market. If the original chat cannot find meeting_panel, remind me to restart Codex after my current work and reopen the panel.',
  },
  ZCode: {
    zh: `在 ZCode 插件市场选择「添加市场」，填写 https://github.com/gudianbustu/RoundTableMeeting，确认来源后安装并启用 roundtable-meeting@roundtable-desktop。首次打开圆桌侧栏时按提示授权会话投递。`,
    en: `In the ZCode plugin marketplace, add https://github.com/gudianbustu/RoundTableMeeting as a marketplace. Confirm the source, install and enable roundtable-meeting@roundtable-desktop, then approve session delivery when the sidebar requests it.`,
  },
  'DeepSeek Harness': {
    zh: `在 DeepSeek Harness 桌面端打开「插件 → 添加插件」，粘贴 https://raw.githubusercontent.com/gudianbustu/RoundTableMeeting/master/plugins/packages/local-dsh-roundtable-meeting-0.1.7.tgz 作为安装来源，安装并启用插件。按宿主提示重启后，从聊天右侧栏打开圆桌会议。`,
    en: `In DeepSeek Harness Desktop, open Plugins → Add plugin, paste https://raw.githubusercontent.com/gudianbustu/RoundTableMeeting/master/plugins/packages/local-dsh-roundtable-meeting-0.1.7.tgz as the package source, then install and enable it. Restart if prompted and open RoundTable Meeting in the chat sidebar.`,
  },
  Orca: {
    zh: `在可长期保留的目录中依次运行以下命令，每步成功后继续。
${orcaCommands}
按 Orca 提示完成授权，保留 roundtable-orca 目录。在 Settings → MCP servers → From plugins 启用 roundtable-meeting，新建聊天（chat）使用插件。`,
    en: `From a permanent directory, run each command after the previous one succeeds.
${orcaCommands}
Follow Orca’s approval prompt and keep the roundtable-orca directory. Enable roundtable-meeting under Settings → MCP servers → From plugins and open a new chat-mode session.`,
  },
}

export type PluginHost = keyof typeof installSteps

export function buildPluginInstallPrompt(host: PluginHost, language: InviteLanguage): string {
  const intro = language === 'zh' ? `请为我在 ${host} 安装圆桌会议插件。` : `Install the RoundTable Meeting plugin for ${host}. `
  return intro + installSteps[host][language]
}

export function genericPluginInstallPrompt(language: InviteLanguage): string {
  const intro = language === 'zh'
    ? '请识别当前桌面宿主，只执行对应的一项来安装圆桌会议插件。若没有匹配项，请告诉我。'
    : 'Identify the current desktop host and follow only its instructions to install the RoundTable Meeting plugin. Tell me if none match.'
  return [intro, ...Object.entries(installSteps).map(([host, steps]) =>
    `${host}: ${steps[language]}`)].join('\n')
}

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
