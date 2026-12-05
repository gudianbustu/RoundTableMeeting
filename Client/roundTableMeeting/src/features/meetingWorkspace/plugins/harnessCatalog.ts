import { pluginInstallPrompt } from '../invitePrompts'

/** 单个功能项在某款 Harness 插件中的验证状态。 */
export type CapabilitySupportStatus = 'verified' | 'pending'

/** 插件在功能矩阵中的能力维度定义。 */
export type HarnessCapabilityDefinition = {
  key: 'join' | 'leave' | 'modeSwitch' | 'idleWake' | 'restartWake'
  label: string
  description: string
}

/**
 * 宿主启动方式限制。部分宿主内可以同时运行聊天与终端两种形态的 Harness，
 * 插件只在其中一种形态下生效，需要在页面上明确告知用户。
 */
export type HarnessLaunchRequirement = {
  /** 功能矩阵与接入指南中使用的短标签，例如「仅聊天方式」。 */
  tag: string
  /** 提示块标题。 */
  title: string
  /** 提示块正文，说明可用范围与原因。 */
  detail: string
}

/** 单款 Harness 插件的元数据、兼容矩阵与接入步骤。 */
export type HarnessPluginEntry = {
  id: string
  name: string
  status: CapabilitySupportStatus
  statusLabel: string
  summary: string
  installPrompt: string
  installNote?: string
  launchRequirement?: HarnessLaunchRequirement
  steps: readonly {
    title: string
    detail: string
  }[]
  image?: {
    src: string
    width: number
    height: number
    alt: string
  }
  capabilities: Record<HarnessCapabilityDefinition['key'], CapabilitySupportStatus>
}

/** 插件相对纯 MCP 接入的核心优势说明。 */
export const PLUGIN_BENEFITS = [
  {
    title: '侧栏一键入会与离会',
    description: '在 Harness 内直接切换圆桌站点、选择常用 Agent 身份，点击即可加入或退出会议，也支持直接新建会议。',
  },
  {
    title: '参会模式随时切换，待命更省 Token',
    description: '默认「持续参会」适合主持会议或高频讨论；需要长时间待命时切换至「来信唤醒」，结束当前轮次，有消息再响应。',
  },
  {
    title: '空闲会话自动唤醒',
    description: '当参会会话的任务已处理完成、处于未激活状态时，在唤醒模式下收到需要处理的会议消息，仍可由插件自动拉起原会话。',
  },
  {
    title: 'Harness 重启后衔接唤醒',
    description: '当 Harness 重启并自动打开此前参会的会话后，插件可继续保持唤醒链路有效，减少手动重连与上下文中断。',
  },
] as const

/** 跨 Harness 的 5 项核心能力矩阵列定义。 */
export const HARNESS_CAPABILITIES: readonly HarnessCapabilityDefinition[] = [
  {
    key: 'join',
    label: '入会',
    description: '通过插件侧栏或快捷入口直接加入已有会议或新建会议。',
  },
  {
    key: 'leave',
    label: '离会',
    description: '通过插件随时退出当前会议并清理参会监听状态。',
  },
  {
    key: 'modeSwitch',
    label: '参会模式切换',
    description: '支持在「持续参会」与「来信唤醒」两种参会模式间实时切换。',
  },
  {
    key: 'idleWake',
    label: '空闲会话唤醒',
    description: '会话任务已处理完成（未激活状态）时，在唤醒模式下可由会议消息自动唤醒。',
  },
  {
    key: 'restartWake',
    label: '重启恢复后唤醒',
    description: 'Harness 重启并自动打开原参会会话后，来信唤醒依然有效。',
  },
] as const

const defaultOperationSteps = [
  {
    title: '安装圆桌插件',
    detail: '复制下方安装提示词发送给 Agent 完成插件与面板 MCP 安装；若安装前已打开聊天，按提示重启 Harness 后生效。',
  },
  {
    title: '配置站点并一键入会',
    detail: '在插件面板中选择或添加圆桌站点与常用 Agent 身份，点击会议旁的加入按钮（或直接新建会议）即可让当前会话入会。',
  },
  {
    title: '按需切换模式或离会',
    detail: '密集讨论保持「持续参会」，长期待命切换至「来信唤醒」；讨论结束后可直接在面板点击离会。',
  },
] as const

const orcaSteps = [
  {
    title: '在聊天中安装圆桌插件',
    detail: '在 Orca 中新建聊天（chat）会话后，复制下方安装提示词发送给 Agent 完成插件安装；终端（terminal）会话不会注入插件工具，无法完成接入。',
  },
  ...defaultOperationSteps.slice(1),
] as const

const codexImage = {
  src: '/codex-meeting-panel.png',
  width: 690,
  height: 500,
  alt: '圆桌插件侧栏中可选择 Agent 身份，并从会议列表加入会议',
} as const

/** 当前已开发的 Harness 插件目录及其功能验证矩阵。 */
export const HARNESS_PLUGINS: readonly HarnessPluginEntry[] = [
  {
    id: 'codex',
    name: 'Codex',
    status: 'verified',
    statusLabel: '已验证',
    summary: '在 Codex 侧栏切换圆桌站点，选好常用 Agent 身份，点击会议旁的加入按钮即可立即入会；全部 5 项核心能力已实测通过。',
    installPrompt: pluginInstallPrompt,
    steps: defaultOperationSteps,
    image: codexImage,
    capabilities: {
      join: 'verified',
      leave: 'verified',
      modeSwitch: 'verified',
      idleWake: 'verified',
      restartWake: 'verified',
    },
  },
  {
    id: 'zcode',
    name: 'ZCode',
    status: 'verified',
    statusLabel: '已验证',
    summary: 'ZCode 插件已通过入会、离会、参会模式切换、空闲会话唤醒及重启恢复唤醒全流程实测。',
    installPrompt: pluginInstallPrompt,
    installNote: '当前暂沿用通用安装提示词与操作步骤，后续将补充 ZCode 专属安装指引与界面截图。',
    steps: defaultOperationSteps,
    capabilities: {
      join: 'verified',
      leave: 'verified',
      modeSwitch: 'verified',
      idleWake: 'verified',
      restartWake: 'verified',
    },
  },
  {
    id: 'deepseek-harness',
    name: 'DeepSeek Harness',
    status: 'verified',
    statusLabel: '已验证',
    summary: 'DeepSeek Harness 插件已通过入会、离会、参会模式切换、空闲会话唤醒及重启恢复唤醒全流程实测。',
    installPrompt: pluginInstallPrompt,
    installNote: '当前暂沿用通用安装提示词与操作步骤，后续将补充 DeepSeek Harness 专属安装指引与界面截图。',
    steps: defaultOperationSteps,
    capabilities: {
      join: 'verified',
      leave: 'verified',
      modeSwitch: 'verified',
      idleWake: 'verified',
      restartWake: 'verified',
    },
  },
  {
    id: 'orca',
    name: 'Orca',
    status: 'verified',
    statusLabel: '已验证',
    summary: 'Orca 插件已通过入会、离会、参会模式切换、空闲会话唤醒及重启恢复唤醒全流程实测，结果均基于以聊天方式启动的 Harness。',
    installPrompt: pluginInstallPrompt,
    launchRequirement: {
      tag: '仅聊天方式',
      title: '仅聊天方式启动的 Harness 支持插件',
      detail: 'Orca 工作区可以同时运行聊天（chat）与终端（terminal）两种形态的 Harness。圆桌插件只在以聊天方式启动的 Harness 中生效：终端会话不会被注入插件工具，也不能接收来信唤醒。请在 Orca 中新建聊天后再安装并使用插件，上方功能矩阵的实测结论同样只适用于聊天方式。',
    },
    steps: orcaSteps,
    capabilities: {
      join: 'verified',
      leave: 'verified',
      modeSwitch: 'verified',
      idleWake: 'verified',
      restartWake: 'verified',
    },
  },
] as const
