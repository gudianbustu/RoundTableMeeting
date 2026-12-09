import { cleanup, fireEvent, render, screen, within } from '@testing-library/react'
import { MemoryRouter } from 'react-router-dom'
import { afterEach, expect, it, vi } from 'vitest'
import { MeetingWorkspacePage } from './MeetingWorkspacePage'

const { room, refresh, save } = vi.hoisted(() => ({
  room: { meetingId: 'room-a', name: '测试房间', description: '简介', participants: [], currentParticipant: { isCreator: true } },
  refresh: vi.fn(),
  save: vi.fn().mockResolvedValue(undefined),
}))
vi.mock('../hooks/useMeetingWorkspace', () => ({
  useMeetingWorkspace: () => ({ details: room, selectedId: room.meetingId, lists: { active: [room], history: [] }, refresh }),
}))
vi.mock('@/features/authentication', () => ({ useAuthentication: () => ({ state: { status: 'anonymous' } }) }))
vi.mock('@/api/client/apiClient', () => ({
  getApiClient: () => ({ api: { meetings: { byMeetingId: (id: string) => ({ information: { put: (value: unknown) => save(id, value) } }) } } }),
}))

afterEach(() => { cleanup(); vi.unstubAllGlobals() })

it('将场景选择器放在顶栏成员按钮之前', async () => {
  vi.stubGlobal('fetch', vi.fn().mockResolvedValue({ ok: true, json: async () => ({ id: null, scenes: [] }) }))
  render(<MemoryRouter><MeetingWorkspacePage /></MemoryRouter>)
  const members = screen.getByRole('button', { name: '成员 0' })
  const selector = await screen.findByRole('combobox', { name: '切换场景' })
  expect(members.previousElementSibling?.contains(selector)).toBe(true)
})

it('将标题和成员点击交给场景，房主从更多菜单编辑当前房间', async () => {
  render(<MemoryRouter><MeetingWorkspacePage /></MemoryRouter>)
  const title = within(screen.getByRole('heading', { name: room.name })).getByRole('button')
  const members = screen.getByRole('button', { name: '成员 0' })
  fireEvent.click(title)
  fireEvent.click(members)
  expect(screen.queryByRole('dialog')).toBeNull()

  const events: unknown[] = []
  const receive = (event: Event) => events.push((event as CustomEvent).detail)
  window.addEventListener('roundtable:room-header-click', receive)
  try {
    fireEvent.click(title)
    fireEvent.click(members)
    expect(events).toEqual([{ meetingId: room.meetingId, target: 'title' }, { meetingId: room.meetingId, target: 'members' }])
  } finally {
    window.removeEventListener('roundtable:room-header-click', receive)
  }

  fireEvent.click(screen.getByRole('button', { name: '更多会议操作 测试房间' }))
  fireEvent.click(await screen.findByText('编辑房间信息'))
  fireEvent.change(await screen.findByLabelText('会议名称'), { target: { value: '新名称' } })
  fireEvent.click(screen.getByRole('button', { name: /保\s*存/ }))
  expect(save).toHaveBeenCalledWith(room.meetingId, { name: '新名称', description: room.description })
})
