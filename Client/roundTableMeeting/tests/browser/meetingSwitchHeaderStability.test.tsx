import { fireEvent, screen } from '@testing-library/react'
import { beforeEach, describe, expect, it, vi } from 'vitest'
import type { MeetingListItem } from '@/features/meetingWorkspace/types/meetingWorkspace'
import {
  detailsDto,
  mockImageUrls,
  mockStateRef,
  participants,
  renderWorkspace,
  waitForFirstMessage,
} from './workspaceHarness'

const meetingA: MeetingListItem = {
  meetingId: '00000000-0000-4000-8000-000000000001',
  name: '前端动效评审会',
  myDisplayName: 'alice',
  isCreator: true,
}

const meetingB: MeetingListItem = {
  meetingId: '00000000-0000-4000-8000-000000000002',
  name: '后端架构同步会',
  myDisplayName: 'alice',
  isCreator: true,
}

const meetingC: MeetingListItem = {
  meetingId: '00000000-0000-4000-8000-000000000003',
  name: '测试验收例会',
  myDisplayName: 'alice',
  isCreator: false,
}

const threeMeetings = [meetingA, meetingB, meetingC]

const activeDetailsMap: Record<string, typeof detailsDto> = {
  [meetingA.meetingId]: {
    ...detailsDto,
    meetingId: meetingA.meetingId,
    name: meetingA.name,
    participants: participants.slice(0, 4),
    permissions: { canLeave: true, canSend: true, canDelete: true, canInvite: true },
  },
  [meetingB.meetingId]: {
    ...detailsDto,
    meetingId: meetingB.meetingId,
    name: meetingB.name,
    participants: participants.slice(0, 3),
    permissions: { canLeave: true, canSend: true, canDelete: true, canInvite: true },
  },
  [meetingC.meetingId]: {
    ...detailsDto,
    meetingId: meetingC.meetingId,
    name: meetingC.name,
    currentParticipant: { ...participants[0], isCreator: false },
    participants: participants.slice(0, 2),
    permissions: { canLeave: true, canSend: true, canDelete: false, canInvite: false },
  },
}

const pause = (ms: number) => new Promise(resolve => window.setTimeout(resolve, ms))

let detailsDelayMs = 0

vi.mock('@/api/client/apiClient', () => ({
  getApiClient: () => ({
    api: {
      meetings: {
        get: (request?: { queryParameters?: { view?: string } }) =>
          request?.queryParameters?.view === 'history' ? Promise.resolve([]) : mockStateRef.state.meetings.list(),
        byMeetingId: (meetingId: string) => ({
          get: async () => {
            if (detailsDelayMs > 0) await pause(detailsDelayMs)
            return activeDetailsMap[meetingId] ?? mockStateRef.state.meetings.details()
          },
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
    callbacks: { onState?: (state: string) => void }
    constructor(callbacks: { onState?: (state: string) => void }) {
      this.callbacks = callbacks
    }
    async start(meetingId: string) {
      const target = activeDetailsMap[meetingId]
      this.callbacks.onState?.('connected')
      return {
        onlineParticipantIds: (target?.participants ?? participants).map(p => p.participantId),
        highWatermarkSequence: 5,
        agentActivities: [],
      }
    }
    async stop() {}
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

beforeEach(() => {
  localStorage.removeItem('rtm-right-panel-width-v1')
  localStorage.removeItem('rtm-reader-panel-width-v1')
  detailsDelayMs = 0
  mockStateRef.apply({})
})

describe('切换会议时的顶栏稳定性', () => {
  it('在会议间切换时，顶栏名称直接从列表上屏且不出现空白闪烁，右侧工具区原地更新数据', async () => {
    await renderWorkspace({
      meetings: threeMeetings,
      details: activeDetailsMap[meetingA.meetingId],
      initialEntry: `/meetings/${meetingA.meetingId}`,
    })
    await waitForFirstMessage()
    expect(document.querySelector('.workspace-topbar-title')?.textContent).toBe(meetingA.name)

    // 模拟真实网络耗时，观察切换会议期间顶栏是否会消失变空
    detailsDelayMs = 220

    const topbarSlot = document.getElementById('workspace-topbar-content')
    expect(topbarSlot).not.toBeNull()

    let headerDisappearCount = 0
    let hadHeader = Boolean(topbarSlot!.querySelector('.workspace-topic-header'))
    const observer = new MutationObserver(() => {
      const hasHeader = Boolean(topbarSlot!.querySelector('.workspace-topic-header'))
      if (!hasHeader && hadHeader) headerDisappearCount += 1
      hadHeader = hasHeader
    })
    observer.observe(topbarSlot!, { childList: true, subtree: true })

    try {
      // 1. 首次切到会议 B（尚无详情缓存）：标题应在同一帧直接变为会议 B，顶栏和右侧按钮壳子保持挂载
      fireEvent.click(screen.getByRole('button', { name: meetingB.name }))
      expect(document.querySelector('.workspace-topbar-title')?.textContent).toBe(meetingB.name)
      expect(document.querySelector('.workspace-members-toggle')).not.toBeNull()
      expect(screen.getByRole('button', { name: '邀请入会' })).toBeTruthy()
      await vi.waitFor(() => {
        expect(document.querySelector('.workspace-members-toggle')?.textContent).toContain('3/3 在线')
      }, { timeout: 3000 })

      // 2. 切到非创建者的会议 C
      fireEvent.click(screen.getByRole('button', { name: meetingC.name }))
      expect(document.querySelector('.workspace-topbar-title')?.textContent).toBe(meetingC.name)
      expect(document.querySelector('.workspace-members-toggle')).not.toBeNull()
      await vi.waitFor(() => {
        expect(document.querySelector('.workspace-members-toggle')?.textContent).toContain('2/2 在线')
      }, { timeout: 3000 })

      // 3. 切回已缓存的会议 A：标题、成员数、在线状态与邀请按钮立即就位（无需等待网络返回）
      fireEvent.click(screen.getByRole('button', { name: meetingA.name }))
      expect(document.querySelector('.workspace-topbar-title')?.textContent).toBe(meetingA.name)
      expect(document.querySelector('.workspace-members-toggle')?.textContent).toContain('4/4 在线')
      expect(screen.getByRole('button', { name: '邀请入会' })).toBeTruthy()
      await pause(300)
    } finally {
      observer.disconnect()
    }

    expect(headerDisappearCount).toBe(0)
  }, 15000)
})
