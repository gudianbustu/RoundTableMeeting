import { fireEvent, screen } from '@testing-library/react'
import { beforeEach, describe, expect, it, vi } from 'vitest'
import type { Participant } from '@/features/meetingWorkspace/types/meetingWorkspace'
import {
  detailsDto,
  meetingList,
  mockImageUrls,
  mockStateRef,
  participants,
  renderWorkspace,
  waitForFirstMessage,
} from './workspaceHarness'

// 保存当前活跃连接的成员变动回调，用于模拟多个 Agent 依次退出时后端广播的 membershipLeft 事件
const liveConnectionRef: {
  onMembershipLeft?: (participantId?: string) => void
  onMembershipChanged?: () => void
  onPresence?: (participantId: string, state: 'online' | 'offline') => void
} = {
  onMembershipLeft: undefined,
  onMembershipChanged: undefined,
  onPresence: undefined,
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
    callbacks: {
      onState?: (state: string) => void
      onMembershipLeft?: (participantId?: string) => void
      onMembershipChanged?: () => void
      onPresence?: (participantId: string, state: 'online' | 'offline') => void
    }
    constructor(callbacks: {
      onState?: (state: string) => void
      onMembershipLeft?: (participantId?: string) => void
      onMembershipChanged?: () => void
      onPresence?: (participantId: string, state: 'online' | 'offline') => void
    }) {
      this.callbacks = callbacks
      liveConnectionRef.onMembershipLeft = callbacks.onMembershipLeft
      liveConnectionRef.onMembershipChanged = callbacks.onMembershipChanged
      liveConnectionRef.onPresence = callbacks.onPresence
    }
    async start() {
      const result = await mockStateRef.state.connection.start()
      this.callbacks.onState?.('connected')
      return result
    }
    async stop() {
      if (liveConnectionRef.onMembershipLeft === this.callbacks.onMembershipLeft) {
        liveConnectionRef.onMembershipLeft = undefined
      }
      if (liveConnectionRef.onMembershipChanged === this.callbacks.onMembershipChanged) {
        liveConnectionRef.onMembershipChanged = undefined
      }
      if (liveConnectionRef.onPresence === this.callbacks.onPresence) {
        liveConnectionRef.onPresence = undefined
      }
    }
  },
}))

vi.mock('@/features/meetingWorkspace/api/accountActivityConnection', () => ({
  subscribeAccountActivity: () => () => {},
}))

vi.mock('@/features/meetingWorkspace/api/sendMessage', () => ({
  sendMessage: () => mockStateRef.state.send(),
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

const agentParticipants: Participant[] = [
  { participantId: '00000000-0000-4000-8000-000000000011', displayName: '纪要Agent', type: 'agent', isCurrentUser: false, isCreator: false, membershipState: 'joined' },
  { participantId: '00000000-0000-4000-8000-000000000012', displayName: '架构Agent', type: 'agent', isCurrentUser: false, isCreator: false, membershipState: 'joined' },
  { participantId: '00000000-0000-4000-8000-000000000013', displayName: '测试Agent', type: 'agent', isCurrentUser: false, isCreator: false, membershipState: 'joined' },
  { participantId: '00000000-0000-4000-8000-000000000014', displayName: '审查Agent', type: 'agent', isCurrentUser: false, isCreator: false, membershipState: 'joined' },
]

beforeEach(() => {
  localStorage.removeItem('rtm-right-panel-width-v1')
  localStorage.removeItem('rtm-reader-panel-width-v1')
  liveConnectionRef.onMembershipLeft = undefined
  liveConnectionRef.onMembershipChanged = undefined
  liveConnectionRef.onPresence = undefined
  mockStateRef.apply({})
})

describe('Agent 逐个退出时的左侧会议列表稳定性', () => {
  it('多个 Agent 依次下线退出时，左侧会议列表不应闪烁骨架屏或重复重加载', async () => {
    let activeParticipants: Participant[] = [participants[0], ...agentParticipants]
    await renderWorkspace({
      details: {
        ...detailsDto,
        participants: activeParticipants,
      },
      subscription: {
        onlineParticipantIds: activeParticipants.map(item => item.participantId),
      },
    })
    await waitForFirstMessage()

    // 打开右侧成员栏，便于同时观察左侧会议列表稳定性与右侧成员列表的实时更新
    fireEvent.click(screen.getByRole('button', { name: /查看 \d+ 位成员/ }))
    expect(await screen.findByText('纪要Agent', undefined, { timeout: 5000 })).toBeTruthy()

    // 初始化完成后再挂载统计与延迟，贴近真实网络耗时，便于人眼与断言观察骨架屏闪烁
    let listRequestsAfterInit = 0
    let detailsRequestsAfterInit = 0
    mockStateRef.state.meetings.list.mockImplementation(async () => {
      listRequestsAfterInit += 1
      await pause(180)
      return meetingList
    })
    mockStateRef.state.meetings.details.mockImplementation(async () => {
      detailsRequestsAfterInit += 1
      return {
        ...detailsDto,
        participants: activeParticipants,
      }
    })

    const nav = document.querySelector<HTMLElement>('.meeting-navigation')
    expect(nav).not.toBeNull()

    let skeletonFlashCount = 0
    let wasShowingSkeleton = Boolean(nav!.querySelector('.ant-skeleton'))
    const observer = new MutationObserver(() => {
      const showingSkeleton = Boolean(nav!.querySelector('.ant-skeleton'))
      if (showingSkeleton && !wasShowingSkeleton) skeletonFlashCount += 1
      wasShowingSkeleton = showingSkeleton
    })
    observer.observe(nav!, { childList: true, subtree: true })

    try {
      // 模拟会议结束时 4 个 Agent 一个接一个退出，后端每次向群组广播下线与 membershipLeft（携带退出的 participantId）
      for (const agent of agentParticipants) {
        activeParticipants = activeParticipants.map(item =>
          item.participantId === agent.participantId ? { ...item, membershipState: 'left' } : item,
        )
        liveConnectionRef.onPresence?.(agent.participantId, 'offline')
        liveConnectionRef.onMembershipLeft?.(agent.participantId)
        await pause(420)
      }
      // 其他成员变动事件同样只应刷新当前会议详情
      liveConnectionRef.onMembershipChanged?.()
      await pause(200)

      // 期望：其他成员（Agent）退出只应静默刷新当前会议成员详情，不应让左侧会议列表闪成骨架屏或重拉列表
      expect(skeletonFlashCount).toBe(0)
      expect(listRequestsAfterInit).toBe(0)
      expect(detailsRequestsAfterInit).toBeGreaterThanOrEqual(agentParticipants.length)

      // 若是当前用户自己被移出/退出，应静默刷新左侧会议列表，且依然不闪烁骨架屏
      liveConnectionRef.onMembershipLeft?.(participants[0].participantId)
      await pause(260)
      expect(listRequestsAfterInit).toBeGreaterThan(0)
      expect(skeletonFlashCount).toBe(0)
    } finally {
      observer.disconnect()
    }
  }, 15000)
})
