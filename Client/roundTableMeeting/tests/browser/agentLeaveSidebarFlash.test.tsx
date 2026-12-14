import { act, screen, within } from '@testing-library/react'
import { expect, it, vi } from 'vitest'
import type { MeetingListItem, Participant } from '@/features/meetingWorkspace/types/meetingWorkspace'
import { detailsDto, emit, expectOnline, list, meetingList, members, participants, renderWorkspace } from './workspaceHarness'

const agentParticipants: Participant[] = [
  { participantId: '00000000-0000-4000-8000-000000000011', displayName: '纪要Agent', type: 'agent', isCurrentUser: false, isCreator: false, membershipState: 'joined' },
  { participantId: '00000000-0000-4000-8000-000000000012', displayName: '架构Agent', type: 'agent', isCurrentUser: false, isCreator: false, membershipState: 'joined' },
  { participantId: '00000000-0000-4000-8000-000000000013', displayName: '测试Agent', type: 'agent', isCurrentUser: false, isCreator: false, membershipState: 'joined' },
  { participantId: '00000000-0000-4000-8000-000000000014', displayName: '审查Agent', type: 'agent', isCurrentUser: false, isCreator: false, membershipState: 'joined' },
]

it('多个 Agent 依次下线退出及本人被移出时，侧栏不闪烁且只在本人离开时刷新', async () => {
  const [current, other] = meetingList
  const id = current.meetingId
  const roster = [participants[0], ...agentParticipants]
  await renderWorkspace(meetingList, { [id]: { ...detailsDto, participants: roster } })
  const nav = document.querySelector<HTMLElement>('.meeting-navigation')!
  const remaining = within(nav).getByRole('button', { name: other.name })
  expect(nav.querySelector('.ant-skeleton')).toBeNull()
  list.mockClear()
  const flashes: Node[] = []
  const observer = new MutationObserver(records => {
    for (const record of records) {
      for (const node of Array.from(record.addedNodes)) {
        if (node instanceof Element && (node.matches('.ant-skeleton') || node.querySelector('.ant-skeleton'))) flashes.push(node)
      }
      for (const node of Array.from(record.removedNodes)) {
        if (node.contains(remaining)) flashes.push(node)
      }
    }
  })
  observer.observe(document.body, { childList: true, subtree: true })
  try {
    let active = roster.map(member => ({ ...member, online: true }))
    members.mockImplementation(() => active)
    const change = async (online: number, total: number) => {
      members.mockClear()
      emit(id, 'membersChanged')
      await vi.waitFor(() => expectOnline(online, total))
      expect(members.mock.calls).toEqual([[id]])
      expect(list).not.toHaveBeenCalled()
    }
    for (const agent of agentParticipants) {
      active = active.map(member =>
        member.participantId === agent.participantId ? { ...member, online: false } : member)
      await change(active.length - 1, active.length)
      active = active.filter(member => member.participantId !== agent.participantId)
      await change(active.length, active.length)
    }
    active = [...active, { ...participants[1], online: true }]
    await change(2, 2)

    // 保持刷新请求未完成，检查返回首页期间仍展示已有列表。
    const requests: Array<{
      view: 'active' | 'history'
      signal: AbortSignal
      resolve: (rows: MeetingListItem[]) => void
    }> = []
    list.mockImplementation((view, signal) => new Promise(resolve => {
      requests.push({ view, signal, resolve })
    }))
    // 先模拟尚未返回的待办刷新，验证被移出后旧结果无法覆盖新目录。
    await act(async () => emit('directory', 'memberTasksChanged'))
    const stale = requests.splice(0)
    expect(stale.map(request => request.view).sort()).toEqual(['active', 'history'])
    list.mockClear()
    await act(async () => emit('directory', 'meetingRemoved', id))
    expect(screen.getByText('选择一个房间')).toBeTruthy()
    expect(remaining.isConnected).toBe(true)
    expect(within(nav).getByRole('button', { name: current.name })).toBeTruthy()

    expect(requests.map(request => request.view).sort()).toEqual(['active', 'history'])
    for (const request of requests) expect(request.signal.aborted).toBe(false)
    for (const request of stale) expect(request.signal.aborted).toBe(true)
    await act(async () => {
      for (const request of requests) request.resolve(request.view === 'active' ? meetingList.slice(1) : [])
    })
    const checkList = () => {
      expect(within(nav).queryByText(current.name)).toBeNull()
      expect(within(nav).getByRole('button', { name: other.name })).toBe(remaining)
      expect(list).toHaveBeenCalledTimes(2)
      expect(flashes).toEqual([])
    }
    checkList()
    await act(async () => {
      for (const request of stale) request.resolve([current])
    })
    checkList()
  } finally {
    observer.disconnect()
  }
}, 15000)
