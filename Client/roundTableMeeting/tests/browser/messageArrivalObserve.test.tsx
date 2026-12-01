import { screen } from '@testing-library/react'
import { beforeEach, describe, expect, it, vi } from 'vitest'
import type { ChatMessage } from '@/features/meetingWorkspace/types/realtimeChat'
import {
  authorOf,
  detailsDto,
  makeMessage,
  mockImageUrls,
  mockStateRef,
  participants,
  renderWorkspace,
} from './workspaceHarness'

// 保存当前活跃连接的实时推送回调，供测试用例逐条推入新消息
const liveConnectionRef: { onMessage?: (message: ChatMessage) => void; nextSequence: number } = {
  onMessage: undefined,
  nextSequence: 1,
}

vi.mock('@/api/client/apiClient', () => ({
  getApiClient: () => ({
    api: {
      meetings: {
        get: () => mockStateRef.state.meetings.list(),
        byMeetingId: () => ({
          get: () => mockStateRef.state.meetings.details(),
          messages: { get: (request: Record<string, unknown>) => mockStateRef.state.meetings.messages(request) },
          attachments: { get: () => mockStateRef.state.meetings.attachments() },
          invitation: { post: () => mockStateRef.state.meetings.invitation() },
          discussionMode: { put: () => Promise.resolve() },
        }),
      },
      system: {
        capabilities: { get: () => mockStateRef.state.meetings.capabilities() },
      },
    },
  }),
}))

vi.mock('@/features/meetingWorkspace/api/meetingChatConnection', () => ({
  MeetingChatConnection: class {
    callbacks: { onState?: (state: string) => void; onMessage?: (message: ChatMessage) => void }
    constructor(callbacks: { onState?: (state: string) => void; onMessage?: (message: ChatMessage) => void }) {
      this.callbacks = callbacks
      liveConnectionRef.onMessage = callbacks.onMessage
    }
    async start() {
      const result = await mockStateRef.state.connection.start()
      this.callbacks.onState?.('connected')
      return result
    }
    async stop() {
      if (liveConnectionRef.onMessage === this.callbacks.onMessage) {
        liveConnectionRef.onMessage = undefined
      }
    }
  },
}))

vi.mock('@/features/meetingWorkspace/api/accountActivityConnection', () => ({
  subscribeAccountActivity: () => () => {},
}))

vi.mock('@/features/meetingWorkspace/api/sendMessage', () => ({
  sendMessage: (_meetingId: string, content: string) => {
    const sequence = liveConnectionRef.nextSequence++
    const message: ChatMessage = {
      ...makeMessage(sequence, authorOf(participants[0]), content),
      visibility: 'public',
      createdAt: new Date(),
    }
    return Promise.resolve({ replayed: false, message })
  },
}))

vi.mock('@/features/meetingWorkspace/api/listMessages', () => ({
  RealtimeChatApiError: class extends Error {
    code: string
    constructor(code: string) { super(code); this.code = code }
  },
  mapMessage: (value: unknown) => value,
  mapAttachment: (value: unknown) => value,
  listMessages: vi.fn(async () => mockStateRef.state.messagesPage),
}))

vi.mock('@/features/meetingWorkspace/api/messageResources', async importOriginal => {
  const actual = await importOriginal<typeof import('@/features/meetingWorkspace/api/messageResources')>()
  return {
    ...actual,
    attachmentUrl: (meetingId: string, attachmentId: string, preview = false) =>
      mockImageUrls[attachmentId] ?? actual.attachmentUrl(meetingId, attachmentId, preview),
  }
})

const pause = (ms: number) => new Promise(resolve => window.setTimeout(resolve, ms))

/** 生成超过折叠阈值（420px）的超大 Markdown 消息，用于观察折叠块入场与展开交互。 */
function makeLongMarkdown(title: string, paragraphCount = 16) {
  const paragraphs = Array.from({ length: paragraphCount }, (_, index) =>
    `${index + 1}. **第 ${index + 1} 项进展**：验证满屏状态下超大消息入场时的合成器位移动效是否平稳，以及折叠遮罩与「展开全部」按钮是否同步就位。`,
  )
  return [
    `## ${title}`,
    '',
    '以下为较长的结构化会议纪要，默认会被折叠以控制单条消息高度：',
    '',
    ...paragraphs,
    '',
    '```ts',
    'track.animate([{ transform: `translateY(${deltaY}px)` }, { transform: "translateY(0px)" }], { duration: 220 })',
    '```',
  ].join('\n\n')
}

/** 构造一条实时公屏推送消息并立即送入当前连接。 */
function pushLiveMessage(author: ReturnType<typeof authorOf>, content: string, createdAt: Date) {
  const sequence = liveConnectionRef.nextSequence++
  const message: ChatMessage = {
    ...makeMessage(sequence, author, content),
    meetingId: detailsDto.meetingId,
    visibility: 'public',
    createdAt,
  }
  liveConnectionRef.onMessage?.(message)
  return message
}

beforeEach(() => {
  localStorage.removeItem('rtm-right-panel-width-v1')
  localStorage.removeItem('rtm-reader-panel-width-v1')
  liveConnectionRef.onMessage = undefined
  liveConnectionRef.nextSequence = 1
  mockStateRef.apply({})
})

describe('消息上屏动效人眼观测', () => {
  it('从空会议到未满屏、跨越满屏临界点再到满屏持续上屏（含单行与超大可展开消息）', async () => {
    await renderWorkspace({
      messages: [],
      subscription: { highWatermarkSequence: 0 },
    })

    // 0. 初始为空会议
    expect(await screen.findByText('还没有消息', undefined, { timeout: 5000 })).toBeTruthy()
    const scroller = document.querySelector<HTMLElement>('.message-timeline-scroll')
    expect(scroller).not.toBeNull()

    const alice = authorOf(participants[0])
    const bob = authorOf(participants[1])
    const carol = authorOf(participants[2])
    const assistant = authorOf(participants[3], 'agent')
    const baseTime = new Date(2026, 0, 1, 10, 0, 0).getTime()
    const at = (offsetSeconds: number) => new Date(baseTime + offsetSeconds * 1000)

    const stepIntervalMs = 520

    // 1. 未满屏阶段：单行短消息与同人连续合并消息，由下往上贴底顶入且不触发滚动
    const preFullBatch = [
      { author: bob, content: '会议开始，先发几条短消息观察空屏到未满屏的贴底顶入效果。', time: at(0) },
      { author: alice, content: '收到，这条紧接在下面平滑顶上来。', time: at(15) },
      { author: alice, content: '同人 5 分钟内连发（合并行），也保持一致的入场节奏。', time: at(30) },
      { author: assistant, content: '纪要助手已上线，接下来会穿插一条需要展开的超大纪要。', time: at(45) },
    ]
    for (const item of preFullBatch) {
      pushLiveMessage(item.author, item.content, item.time)
      await pause(stepIntervalMs)
    }

    expect(scroller!.scrollHeight <= scroller!.clientHeight).toBe(true)
    expect(scroller!.scrollTop).toBe(0)

    // 2. 跨越满屏临界点：推入超大可折叠消息与后续短消息，观察过渡到满屏的衔接
    const crossingBatch = [
      { author: assistant, content: makeLongMarkdown('第一份长篇阶段纪要（触发满屏）', 18), time: at(70) },
      { author: carol, content: '超大消息进来后刚好撑满屏幕，看这一条接力上屏是否流畅。', time: at(90) },
      { author: bob, content: '这是一条两行左右的中等长度消息，用来检查满屏后不同高度行上屏时的位移节奏与滚动贴底效果。', time: at(110) },
    ]
    for (const item of crossingBatch) {
      pushLiveMessage(item.author, item.content, item.time)
      await pause(stepIntervalMs)
    }

    expect(scroller!.scrollHeight > scroller!.clientHeight).toBe(true)
    expect(scroller!.scrollHeight - scroller!.scrollTop - scroller!.clientHeight).toBeLessThanOrEqual(2)

    // 3. 满屏持续上屏：单行、合并短行、第二条超大可展开消息交替到达
    const fullScreenBatch = [
      { author: bob, content: '满屏后的同人连续单行消息，验证无抖动、无重排卡顿。', time: at(125) },
      { author: alice, content: '满屏单行消息 #9：继续观察底部进入的顺滑度。', time: at(140) },
      { author: assistant, content: makeLongMarkdown('第二份长篇架构复盘（满屏状态超大消息）', 20), time: at(165) },
      { author: carol, content: '满屏单行消息 #11：超大消息之后紧跟短行。', time: at(185) },
      { author: carol, content: '满屏合并单行 #12：再次确认连续顶入节奏。', time: at(200) },
      { author: bob, content: '满屏中等消息 #13：测试跑完后页面会保留，可继续在输入框手动发消息或点「展开全部」观察。', time: at(220) },
      { author: alice, content: '观测剧本播放完毕（共 14 条消息）。', time: at(240) },
    ]
    for (const item of fullScreenBatch) {
      pushLiveMessage(item.author, item.content, item.time)
      await pause(stepIntervalMs)
    }

    // 等待最后一条入场动画稳定结束
    await pause(300)

    const totalCount = preFullBatch.length + crossingBatch.length + fullScreenBatch.length
    expect(document.querySelectorAll('.message-item[data-message-id]')).toHaveLength(totalCount)
    expect(scroller!.scrollHeight > scroller!.clientHeight).toBe(true)
    expect(scroller!.scrollHeight - scroller!.scrollTop - scroller!.clientHeight).toBeLessThanOrEqual(2)
    expect(screen.getAllByRole('button', { name: '展开全部' }).length).toBeGreaterThanOrEqual(2)
  }, 20000)
})
