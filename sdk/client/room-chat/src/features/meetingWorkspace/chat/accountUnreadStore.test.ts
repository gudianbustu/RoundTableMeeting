import { act, cleanup, renderHook, waitFor } from '@testing-library/react'
import { afterEach, expect, it, vi } from 'vitest'
import type { SceneClient, SceneLocalStore } from '@roundtable/scene-sdk'
import type { ChatMessage } from '../types/realtimeChat'
import { useConversationUnread } from './useConversationUnread'

afterEach(() => { cleanup(); vi.restoreAllMocks() })

function fixture() {
  const values = new Map<string, string>()
  const listeners = new Set<(key: string | null) => void>()
  const store: SceneLocalStore = {
    getItem: async key => values.get(key) ?? null,
    setItem: async (key, value) => { values.set(key, value); listeners.forEach(listener => listener(key)) },
    removeItem: async key => { values.delete(key); listeners.forEach(listener => listener(key)) },
    subscribe: listener => { listeners.add(listener); return () => { listeners.delete(listener) } },
    compareExchange: async (key, expected, value) => {
      if ((values.get(key) ?? null) !== expected) return false
      await store.setItem(key, value)
      return true
    },
  }
  const client = {context: {meetingId: 'room', participantId: 'me'}, localStore: store} as SceneClient
  const error = vi.fn()
  const mount = (rows: ReturnType<typeof message>[], baseline = 4) => renderHook(
    ({rows, scope}) => useConversationUnread(client, rows, scope, baseline, error),
    {initialProps: {rows, scope: 'public'}})
  return {store, mount, error}
}

function message(sequence: number, visibility = 'public', author = 'peer') {
  return {sequence, visibility, author: {kind: 'human', participantId: author}} as Omit<ChatMessage, 'content'>
}

it('starts at the current device baseline and counts each conversation independently on index replay', async () => {
  const {mount, store} = fixture()
  const rows = [message(4), message(5), message(6, 'private'), message(7, 'public', 'me')]
  const hook = mount(rows)
  await waitFor(() => expect(hook.result.current.count('public')).toBe(1))
  hook.rerender({rows: [...rows], scope: 'public'})
  expect(hook.result.current.count('peer')).toBe(1)
  vi.spyOn(document, 'hasFocus').mockReturnValue(true)
  act(() => { window.dispatchEvent(new Event('focus')) })
  await waitFor(() => expect(hook.result.current.count('public')).toBe(0))
  expect(hook.result.current.count('peer')).toBe(1)
  expect(await store.getItem('read/room/me/public')).toBe('5')
})

it('keeps the first baseline and never overwrites a newer cursor when a concurrent writer wins', async () => {
  const {mount, store} = fixture()
  await store.setItem('read/room/me/baseline', '2')
  vi.spyOn(document, 'hasFocus').mockReturnValue(true)
  const exchange = store.compareExchange
  const race = vi.spyOn(store, 'compareExchange').mockImplementation(async (key, expected, value) => {
    if (key.endsWith('/public')) await store.setItem(key, '12')
    return exchange(key, expected, value)
  })
  mount([message(11)])
  await waitFor(() => expect(race).toHaveBeenCalledWith('read/room/me/public', null, '11'))
  expect(await store.getItem('read/room/me/public')).toBe('12')
  expect(await store.getItem('read/room/me/baseline')).toBe('2')
})

it('reports a failed read and recovers on the next storage notification', async () => {
  const {mount, store, error} = fixture()
  const get = store.getItem
  vi.spyOn(store, 'getItem').mockImplementation(async key => {
    if (key.endsWith('/public')) throw Error('storage offline')
    return get(key)
  })
  const hook = mount([message(6)])
  await waitFor(() => expect(error).toHaveBeenCalledWith(expect.stringContaining('storage offline')))
  vi.mocked(store.getItem).mockImplementation(get)
  await act(() => store.setItem('read/room/me/public', '5'))
  await waitFor(() => expect(hook.result.current.count('public')).toBe(1))
})
