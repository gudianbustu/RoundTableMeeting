import { act, cleanup, renderHook, waitFor } from '@testing-library/react'
import { afterEach, expect, it, vi } from 'vitest'
import { useMeetingWorkspace } from './useMeetingWorkspace'

const mocks = vi.hoisted(() => ({ list: vi.fn(), details: vi.fn(), join: vi.fn(), preview: vi.fn(), navigate: vi.fn(), location: { pathname: '/meetings/current', state: null } }))
vi.mock('react-router-dom', () => ({ useParams: () => ({ meetingId: mocks.location.pathname.split('/').at(-1) }), useNavigate: () => mocks.navigate, useLocation: () => mocks.location }))
vi.mock('../api/getMeetingDetails', () => ({ getMeetingDetails: mocks.details }))
vi.mock('../api/joinMeeting', () => ({ joinMeeting: mocks.join }))
vi.mock('../api/previewJoinMeeting', () => ({ previewJoinMeeting: mocks.preview }))
vi.mock('../api/listMeetings', () => ({ listMeetings: (...args: unknown[]) => mocks.list(...args) ?? Promise.resolve([]) }))

afterEach(() => { cleanup(); vi.resetAllMocks(); mocks.location.pathname = '/meetings/current' })

it.each([false, true])('reloads the current meeting session after joining, alreadyJoined=%s', async alreadyJoined => {
  const meeting = { meetingId: 'current', name: 'Meeting', canManageInvitation: false, participants: [] }
  mocks.details.mockResolvedValueOnce(meeting)
  mocks.join.mockResolvedValue(meeting)
  mocks.preview.mockResolvedValue({ meetingId: 'current', alreadyJoined })
  const view = renderHook(() => useMeetingWorkspace())
  await waitFor(() => expect(view.result.current.details).toEqual(meeting))
  await act(async () => { await view.result.current.previewCode('code') })
  let complete!: (value: typeof meeting) => void
  mocks.details.mockImplementationOnce(() => new Promise(resolve => { complete = resolve }))
  let joining!: Promise<void>
  await act(async () => { joining = view.result.current.join('code', 'Bob') })
  await waitFor(() => expect(mocks.details).toHaveBeenCalledTimes(2))
  expect(view.result.current.detailLoading).toBe(true)
  expect(view.result.current.details).toBeUndefined()
  await act(async () => { complete(meeting); await joining })
  expect(view.result.current.detailLoading).toBe(false)
  expect(view.result.current.details).toEqual(meeting)
  expect(mocks.navigate).not.toHaveBeenCalled()
})

it('clears initial loading when a realtime refresh supersedes the first details request', async () => {
  const meeting = { meetingId: 'current', name: 'Meeting', canManageInvitation: false, participants: [] }
  mocks.details.mockImplementationOnce(() => new Promise(() => {})).mockResolvedValueOnce(meeting)
  const view = renderHook(() => useMeetingWorkspace())
  await waitFor(() => expect(view.result.current.detailLoading).toBe(true))
  await act(async () => { await view.result.current.refreshDetails() })
  await waitFor(() => expect(view.result.current.details).toEqual(meeting))
  expect(view.result.current.detailLoading).toBe(false)
})

it('discards an older join preview even when its request resolves after the next code', async () => {
  mocks.details.mockResolvedValue({ meetingId: 'current', participants: [] })
  let completeOld!: (value: object) => void
  mocks.preview.mockImplementationOnce(() => new Promise(resolve => { completeOld = resolve }))
  mocks.preview.mockResolvedValueOnce({ meetingId: 'new', meetingName: '新会议' })
  const view = renderHook(() => useMeetingWorkspace())
  let oldRequest!: Promise<void>
  await act(async () => { oldRequest = view.result.current.previewCode('old') })
  await act(async () => { await view.result.current.previewCode('new') })
  await act(async () => { completeOld({ meetingId: 'old' }); await oldRequest })
  expect(view.result.current.preview?.meetingId).toBe('new')
  expect(view.result.current.previewLoading).toBe(false)
})

it('discards a preview when navigation closes the dialog', async () => {
  mocks.details.mockResolvedValue({ meetingId: 'current', participants: [] })
  let complete!: (value: object) => void
  mocks.preview.mockImplementationOnce(() => new Promise(resolve => { complete = resolve }))
  const view = renderHook(() => useMeetingWorkspace())
  let pending!: Promise<void>
  await act(async () => { pending = view.result.current.previewCode('old') })
  mocks.location.pathname = '/meetings/other'
  view.rerender()
  await act(async () => { complete({ meetingId: 'old' }); await pending })
  expect(view.result.current.preview).toBeUndefined()
  expect(view.result.current.previewLoading).toBe(false)
})

it('keeps join preview errors separate from background errors', async () => {
  const background = { code: 'server_error', message: '刷新失败' }
  mocks.details.mockRejectedValue(background)
  mocks.preview.mockRejectedValue({ code: 'meeting_not_found', message: '未找到' })
  const view = renderHook(() => useMeetingWorkspace())
  await waitFor(() => expect(view.result.current.error).toEqual(background))
  await act(async () => { await view.result.current.previewCode('unknown') })
  expect(view.result.current.joinError?.code).toBe('meeting_not_found')
  act(() => view.result.current.clearJoin())
  expect(view.result.current.joinError).toBeUndefined()
  expect(view.result.current.error).toEqual(background)
})

it('finishes initial loading on list failure and clears its error after retry', async () => {
  mocks.list.mockRejectedValueOnce({ code: 'server_error', message: '列表加载失败' })
  mocks.details.mockResolvedValue({ meetingId: 'current', participants: [] })
  const view = renderHook(() => useMeetingWorkspace())
  await waitFor(() => expect(view.result.current.listReady).toBe(true))
  expect(view.result.current.listError?.code).toBe('server_error')
  expect(view.result.current.lists).toEqual({ active: [], history: [] })
  act(() => view.result.current.refresh())
  await waitFor(() => expect(view.result.current.listError).toBeUndefined())
})

it('refreshes the directory and only the latest room on reconnect', async () => {
  mocks.details.mockImplementation(async meetingId => ({ meetingId, participants: [] }))
  const view = renderHook(() => useMeetingWorkspace())
  await waitFor(() => expect(view.result.current.details?.meetingId).toBe('current'))
  mocks.list.mockClear()
  mocks.location.pathname = '/meetings/other'
  view.rerender()
  await waitFor(() => expect(view.result.current.details?.meetingId).toBe('other'))
  expect(mocks.list).not.toHaveBeenCalled()

  mocks.details.mockClear()
  await act(async () => { window.dispatchEvent(new Event('roundtable:directory-connected')) })
  expect(mocks.list.mock.calls.map(([, view]) => view).sort()).toEqual(['active', 'history'])
  expect(mocks.details.mock.calls.map(([id]) => id)).toEqual(['other'])
})

it('applies meeting information to the active list and open details without waiting for a reload', async () => {
  const meeting = { meetingId: 'current', name: '原名', description: '原介绍', participants: [], canDelete: false }
  mocks.details.mockResolvedValue(meeting)
  mocks.list.mockResolvedValueOnce([{ meetingId: 'current', name: '原名', taskCount: 2 }])
  const view = renderHook(() => useMeetingWorkspace())
  await waitFor(() => expect(view.result.current.details).toEqual(meeting))

  const detail = { meetingId: 'current', name: '新名', description: '新介绍' }
  act(() => { window.dispatchEvent(new CustomEvent('roundtable:meeting-info', { detail })) })

  expect(view.result.current.lists.active).toEqual([{ meetingId: 'current', name: '新名', taskCount: 2 }])
  expect(view.result.current.details).toEqual({ ...meeting, ...detail })
  expect(view.result.current.detailLoading).toBe(false)
  expect(mocks.details).toHaveBeenCalledTimes(1)
})

it('updates cached history without replacing another open meeting', async () => {
  const left = { meetingId: 'current', name: '原名', description: '原介绍', membershipState: 'left', participants: [] }
  const other = { meetingId: 'other', name: '另一场', participants: [] }
  mocks.details.mockResolvedValueOnce(left).mockResolvedValueOnce(other)
  mocks.list.mockResolvedValueOnce([other]).mockResolvedValueOnce([left])
  const view = renderHook(() => useMeetingWorkspace())
  await waitFor(() => expect(view.result.current.details).toEqual(left))
  mocks.location.pathname = '/meetings/other'
  view.rerender()
  await waitFor(() => expect(view.result.current.details).toEqual(other))

  const detail = { meetingId: 'current', name: '新名', description: null }
  act(() => { window.dispatchEvent(new CustomEvent('roundtable:meeting-info', { detail })) })
  expect(view.result.current.details).toEqual(other)
  expect(view.result.current.lists.active).toEqual([other])
  expect(view.result.current.lists.history[0].name).toBe('新名')

  mocks.details.mockImplementationOnce(() => new Promise(() => {}))
  mocks.location.pathname = '/meetings/current'
  view.rerender()
  expect(view.result.current.details).toEqual({ ...left, name: '新名', description: undefined })
})

it('does not let earlier directory and detail responses undo a live rename', async () => {
  const old = { meetingId: 'current', name: '原名', participants: [] }
  const updated = { ...old, name: '新名' }
  let finish!: (value: typeof old) => void
  const pending = new Promise<typeof old>(resolve => { finish = resolve })
  mocks.details.mockReturnValueOnce(pending).mockResolvedValue(updated)
  mocks.list.mockReturnValueOnce(pending.then(meeting => [meeting])).mockResolvedValueOnce([])
    .mockResolvedValueOnce([updated]).mockResolvedValueOnce([])
  const view = renderHook(() => useMeetingWorkspace())

  await act(async () => {
    window.dispatchEvent(new CustomEvent('roundtable:meeting-info', { detail: { meetingId: 'current', name: '新名' } }))
    finish(old)
  })

  expect(view.result.current.details).toEqual(updated)
  expect(view.result.current.lists.active).toEqual([updated])
  expect(view.result.current.detailLoading).toBe(false)
  expect(view.result.current.listReady).toBe(true)
})
