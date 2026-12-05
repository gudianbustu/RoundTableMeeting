import { act, renderHook } from '@testing-library/react'
import { afterEach, expect, it, vi } from 'vitest'
import { useMeetingOrder } from './useMeetingOrder'

const meetings = ['a', 'b', 'c'].map(meetingId => ({ meetingId, name: meetingId, myDisplayName: '', isCreator: false }))
afterEach(() => vi.unstubAllGlobals())

it('moves relative to the target and reloads the account directory', async () => {
  const fetch = vi.fn().mockResolvedValue({ ok: true })
  vi.stubGlobal('fetch', fetch)
  const reload = vi.fn()
  const { result } = renderHook(() => useMeetingOrder(meetings, reload))
  await act(() => result.current.move('c', 'a'))
  expect(fetch).toHaveBeenCalledWith('/api/meetings/c/order', expect.objectContaining({body: JSON.stringify({targetId:'a',after:false})}))
  expect(reload).toHaveBeenCalledOnce()
})
