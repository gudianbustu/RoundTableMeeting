import { afterEach, expect, it, vi } from 'vitest'
import { bindSceneBridge } from './sceneBridge'

const cleanups: Array<() => void> = []
afterEach(() => {
  for (const close of cleanups.splice(0)) close()
  vi.restoreAllMocks()
  vi.unstubAllGlobals()
})

function openBridge(guard = vi.fn()) {
  const { port1: host, port2: frame } = new MessageChannel()
  const visible = vi.fn()
  const dispose = bindSceneBridge(host, {
    base: '/api/rooms/r/scene', room: 'r', scene: 'demo', generation: 'g', sceneVersion: '1.0.0',
    broadcast: () => null, navigate: vi.fn(), reconnect: async () => {}, visible, guard,
    roomAction: async () => 'ready',
  })
  cleanups.push(() => { dispose(); frame.close() })
  const send = (data: object) => frame.postMessage(data)
  let next = 0
  const call = (kind: string, name: string) => new Promise<unknown>((resolve, reject) => {
    const id = String(++next)
    frame.onmessage = ({ data }) => {
      if (data.id !== id) return
      frame.onmessage = null
      if (data.error) reject(Error(data.error))
      else resolve(data.value)
    }
    send({ id, kind, name, input: {} })
  })
  return { host, frame, visible, guard, send, call, dispose }
}

function mockMedia() {
  const tracks = [{ stop: vi.fn() }, { stop: vi.fn() }]
  const stream = { active: true, getTracks: () => tracks }
  const getUserMedia = vi.fn().mockResolvedValue(stream)
  const stopRecorder = vi.fn()
  vi.stubGlobal('navigator', { mediaDevices: { getUserMedia } })
  vi.stubGlobal('MediaRecorder', class {
    state = 'inactive'
    start() { this.state = 'recording' }
    stop() { this.state = 'inactive'; stopRecorder() }
  })
  return { tracks, stream, getUserMedia, stopRecorder }
}

it.each(['sceneFailed', 'sceneDisposed', 'close'])('releases the current bridge on %s without waiting for another message', async kind => {
  const { tracks, stopRecorder } = mockMedia()
  const { host, frame, visible, guard, send, call, dispose } = openBridge()
  const remove = vi.spyOn(host, 'removeEventListener')
  send({ kind: 'roomSwitchGuard', enabled: true })
  expect(await call('permissions', 'microphone')).toBe('granted')
  await call('recording', 'start')
  expect(guard).toHaveBeenLastCalledWith(true)
  const fetch = vi.fn((_url: string, _init?: RequestInit) => new Promise<Response>(() => {}))
  vi.stubGlobal('fetch', fetch)
  send({ kind: 'binary', id: 'pending', name: 'read', input: {} })
  await vi.waitFor(() => expect(fetch).toHaveBeenCalledOnce())
  if (kind === 'close') frame.close()
  else send({ kind, phase: 'mount' })
  await vi.waitFor(() => expect(stopRecorder).toHaveBeenCalledOnce())
  expect(visible).toHaveBeenCalledTimes(kind === 'sceneFailed' ? 1 : 0)
  expect(guard).toHaveBeenLastCalledWith(false)
  expect(host.onmessage).toBeNull()
  expect(remove).toHaveBeenCalledWith('close', expect.any(Function))
  expect(fetch.mock.calls[0][1]?.signal?.aborted).toBe(true)
  dispose()
  expect(stopRecorder).toHaveBeenCalledOnce()
  for (const track of tracks) expect(track.stop).toHaveBeenCalledOnce()
})

it('keeps a binary response abortable after handing its body to the frame', async () => {
  const { call, send, visible } = openBridge()
  let signal: AbortSignal | null | undefined
  vi.stubGlobal('fetch', vi.fn((_url: string, init?: RequestInit) => {
    signal = init?.signal
    return new Response(new ReadableStream())
  }))
  const response = await call('binary', 'read') as { body: ReadableStream }
  expect(signal?.aborted).toBe(false)
  send({ kind: 'sceneVisible' })
  send({ kind: 'sceneFailed', phase: 'mount' })
  await vi.waitFor(() => expect(signal?.aborted).toBe(true))
  expect(visible).toHaveBeenCalledOnce()
  await response.body.cancel()
})

it('reclaims a late microphone grant without releasing the replacement bridge', async () => {
  const { getUserMedia, stream, tracks } = mockMedia()
  let grant!: (value: typeof stream) => void
  getUserMedia.mockReturnValueOnce(new Promise(resolve => { grant = resolve }))
  const old = openBridge()
  old.send({ kind: 'permissions', name: 'microphone', id: 'pending' })
  old.send({ kind: 'sceneFailed', phase: 'mount' })
  await vi.waitFor(() => expect(old.visible).toHaveBeenCalledOnce())
  const fresh = openBridge(old.guard)
  fresh.send({ kind: 'roomSwitchGuard', enabled: true })
  expect(await fresh.call('room', 'members')).toBe('ready')
  old.dispose()
  old.frame.close()
  grant(stream)
  await vi.waitFor(() => expect(tracks[0].stop).toHaveBeenCalledOnce())
  expect(old.guard).toHaveBeenLastCalledWith(true)
  expect(await fresh.call('room', 'members')).toBe('ready')
  expect(fresh.visible).not.toHaveBeenCalled()
})

it('keeps a visible scene alive when its guard is removed, and disposes only once on unmount', async () => {
  const { tracks, stopRecorder } = mockMedia()
  const { host, frame, visible, guard, send, call, dispose } = openBridge()
  send({ kind: 'sceneVisible' })
  send({ kind: 'sceneMounted' })
  send({ kind: 'roomSwitchGuard', enabled: true })
  await call('permissions', 'microphone')
  await call('recording', 'start')
  send({ kind: 'roomSwitchGuard', enabled: false })
  send({ kind: 'sceneFailed', id: 'not-a-lifecycle-event' })
  expect(await call('room', 'members')).toBe('ready')
  expect(visible).toHaveBeenCalledOnce()
  expect(guard).toHaveBeenLastCalledWith(false)
  expect(stopRecorder).not.toHaveBeenCalled()
  const close = vi.spyOn(host, 'close')
  dispose()
  dispose()
  frame.close()
  expect(host.onmessage).toBeNull()
  expect(close).toHaveBeenCalledOnce()
  expect(stopRecorder).toHaveBeenCalledOnce()
  for (const track of tracks) expect(track.stop).toHaveBeenCalledOnce()
})
