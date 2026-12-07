import chineseTemplate from '@/assets/agent-prompts/zh/01-invitation.txt?raw'
import englishTemplate from '@/assets/agent-prompts/en/01-invitation.txt?raw'

export type InviteLanguage = 'zh' | 'en'

const repository = 'https://github.com/gudianbustu/RoundTableMeeting'
const desktopBuild = {
  zh: `从 ${repository} 获取源码，在仓库根目录运行 node plugins/build-desktop.mjs。`,
  en: `Get the source from ${repository} and run node plugins/build-desktop.mjs at the repository root.`,
}

const installSteps = {
  Codex: {
    zh: '运行 codex plugin marketplace add gudianbustu/RoundTableMeeting，再运行 codex plugin add roundtable-meeting@roundtable-market。若原聊天找不到 meeting_panel，请提醒我完成当前工作后重启 Codex 并重新打开面板。',
    en: 'Run codex plugin marketplace add gudianbustu/RoundTableMeeting, then codex plugin add roundtable-meeting@roundtable-market. If the original chat cannot find meeting_panel, remind me to restart Codex after my current work and reopen the panel.',
  },
  ZCode: {
    zh: '将 .local/desktop-plugins/ZCode 添加为本地插件市场，安装并启用 roundtable-meeting@roundtable-desktop。',
    en: 'Add .local/desktop-plugins/ZCode as a local marketplace, then install and enable roundtable-meeting@roundtable-desktop.',
  },
  'DeepSeek Harness': {
    zh: '在桌面插件管理中加载本地目录 .local/desktop-plugins/DSH/roundtable-meeting 并启用插件。',
    en: 'Load .local/desktop-plugins/DSH/roundtable-meeting as a local directory in the desktop plugin manager and enable the plugin.',
  },
  Orca: {
    zh: '在仓库根目录运行 orca plugin validate .local/desktop-plugins/Orca/roundtable-meeting，验证通过后运行 orca plugin install .local/desktop-plugins/Orca/roundtable-meeting。在 Settings → MCP servers → From plugins 启用 roundtable-meeting，保留构建目录并新建聊天（chat）使用插件。',
    en: 'From the repository root run orca plugin validate .local/desktop-plugins/Orca/roundtable-meeting. If validation succeeds, run orca plugin install .local/desktop-plugins/Orca/roundtable-meeting. Enable roundtable-meeting under Settings → MCP servers → From plugins, keep the build directory and open a new chat-mode session.',
  },
}

export type PluginHost = keyof typeof installSteps

export function buildPluginInstallPrompt(host: PluginHost, language: InviteLanguage): string {
  const intro = language === 'zh' ? `请为我在 ${host} 安装圆桌会议插件。` : `Install the RoundTable Meeting plugin for ${host}. `
  const build = host === 'Codex' ? '' : desktopBuild[language] + ' '
  return intro + build + installSteps[host][language]
}

export function genericPluginInstallPrompt(language: InviteLanguage): string {
  const intro = language === 'zh'
    ? '请识别当前桌面宿主，只执行对应的一项来安装圆桌会议插件。若没有匹配项，请告诉我。'
    : 'Identify the current desktop host and follow only its instructions to install the RoundTable Meeting plugin. Tell me if none match.'
  const build = language === 'zh'
    ? `若宿主为 ZCode、DeepSeek Harness（DSH）或 Orca，先${desktopBuild.zh}`
    : `For ZCode, DeepSeek Harness (DSH) or Orca, first complete this build step: ${desktopBuild.en}`
  return [intro, build, ...Object.entries(installSteps).map(([host, steps]) =>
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
