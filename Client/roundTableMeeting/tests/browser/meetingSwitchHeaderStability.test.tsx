import { act, fireEvent, within } from '@testing-library/react'
import { expect, it, vi } from 'vitest'
import type { MeetingListItem } from '@/features/meetingWorkspace/types/meetingWorkspace'
import { details, detailsDto, expectOnline, members, participants, renderWorkspace } from './workspaceHarness'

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

it('切换会议时顶栏持续显示，标题立即更新，邀请权限和在线人数跟随当前房间', async () => {
  await renderWorkspace(threeMeetings, activeDetailsMap)
  const slot = document.getElementById('workspace-topbar-content')!
  const header = slot.querySelector('.workspace-topic-header')!
  const nav = within(document.querySelector<HTMLElement>('.meeting-navigation')!)
  const invite = () => within(slot).queryByRole('button', { name: '邀请入会' }) as HTMLButtonElement | null
  expect(invite()?.disabled).toBe(false)
  const removed: Node[] = []
  const observer = new MutationObserver(records => {
    for (const record of records) {
      for (const node of Array.from(record.removedNodes)) if (node.contains(header)) removed.push(node)
    }
  })
  observer.observe(document.body, { childList: true, subtree: true })
  try {
    for (const [meeting, count] of [[meetingB, 3], [meetingC, 2], [meetingA, 4]] as const) {
      let release!: () => void
      details.mockReturnValueOnce(new Promise(resolve => {
        release = () => resolve(activeDetailsMap[meeting.meetingId])
      }))
      members.mockClear()
      fireEvent.click(nav.getByRole('button', { name: meeting.name }))
      expect(details).toHaveBeenLastCalledWith(meeting.meetingId)
      expect(header.isConnected).toBe(true)
      expect(header.querySelector('.workspace-topbar-title')?.textContent).toBe(meeting.name)
      expect(header.querySelector('.workspace-members-toggle')).not.toBeNull()
      if (meeting.isCreator) expect(invite()?.disabled).toBe(meeting !== meetingA)
      else expect(invite()).toBeNull()

      // 返回 A 时，缓存详情可直接发起授权名单查询，无需等待详情重取。
      if (meeting === meetingA) await vi.waitFor(() => expectOnline(count))
      await act(async () => release())
      await vi.waitFor(() => {
        expectOnline(count)
        expect(members).toHaveBeenLastCalledWith(meeting.meetingId)
        expect(document.querySelector('.scene-frame.is-visible')).not.toBeNull()
      }, { timeout: 3000 })
      if (meeting.isCreator) expect(invite()?.disabled).toBe(false)
      else expect(invite()).toBeNull()
      expect(header.querySelector('.workspace-topbar-title')?.textContent).toBe(meeting.name)
      expect(removed).toEqual([])
    }
  } finally {
    observer.disconnect()
  }
}, 15000)
