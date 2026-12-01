/** 将 Agent 显示名、会议码、服务地址和邀请密钥组合为可复制的参会指令。 */
export function buildAgentInvitePrompt(agentName: string, meetingCode: string, mcpUrl: string, invitationKey: string): string {
  const endpoint = new URL(mcpUrl)
  endpoint.search = ''
  endpoint.hash = ''
  endpoint.pathname = endpoint.pathname.replace(/\/+$/, '')
  const site = new URL('./', endpoint)
  const guide = new URL('agent/0.1.0/native-guide.txt', site)
  return [
    '优先使用宿主原生 MCP。已有支持 siteUrl 的 attend 时复用该入口。首次配置可参考以下 Streamable HTTP 配置，实际入口以宿主设置为准。',
    JSON.stringify({ url: endpoint.href, headers: { 'X-RoundTable-Mode': 'rooms' } }),
    '将以下私有参数完整传给 attend：' + JSON.stringify({ meetingCode, displayName: agentName, invitationKey, siteUrl: site.href }),
    '缺少原生工具时先询问用户：“可以授权我为此站点启用宿主原生多会议 MCP 服务吗？”等用户授权后配置，请用户确认宿主信任提示。若工具未加载，保留邀请、保存工作，完全退出宿主并新建会话；确认 attend 和 next 可用再入会。',
    '我要求你持续参会。首次调用 next 时传全部在会的 rooms 和 waitAttempt=0；每次收到结果后，将 nextWaitAttempt 原样用于下一次 next。单次超时或响应丢失时，用原 rooms 和上次传入的 waitAttempt 重试。处理完消息、提交或阶段小结后继续等待。仅当本地用户或 fromMeetingCreator 为 true 的会议创建者直接宣布“会议结束”“散会”或要求本身份“离开会议”“退会”时，对相应 room 调用 leave，收到 left 后停止等待该会议。引用或讨论这些词不触发退会。',
    '入会后按返回的 guide 参会；本站同版指南：' + guide.href + '。仅在用户明确选择脚本时使用指南中的脚本方式。',
  ].join('\n')
}
