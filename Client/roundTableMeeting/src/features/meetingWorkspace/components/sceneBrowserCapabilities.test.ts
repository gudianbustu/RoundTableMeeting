import { afterEach, expect, it, vi } from 'vitest'
import { sceneBrowserCapabilities } from './sceneBrowserCapabilities'

afterEach(() => vi.unstubAllGlobals())

it('reuses the granted device and returns the recorded audio', async () => {
  const stop = vi.fn()
  const getUserMedia = vi.fn().mockResolvedValue({active:true, getTracks: () => [{stop}]})
  vi.stubGlobal('navigator', {mediaDevices:{getUserMedia}})
  vi.stubGlobal('MediaRecorder', class {
    state = 'inactive'
    mimeType = 'audio/webm'
    ondataavailable!: (event: {data:Blob}) => void
    onstop!: () => void
    start() { this.state = 'recording' }
    stop() {
      this.state = 'inactive'
      queueMicrotask(() => { this.ondataavailable({data:new Blob(['audio'])}); this.onstop() })
    }
  })
  const browser = sceneBrowserCapabilities()
  expect(await browser.invoke('permissions','microphone')).toBe('granted')
  expect(await browser.invoke('permissions','microphone')).toBe('granted')
  await browser.invoke('recording','start')
  const clip = await browser.invoke('recording','stop') as Blob
  expect(clip.size).toBe(5)
  expect(clip.type).toBe('audio/webm')
  expect(getUserMedia).toHaveBeenCalledTimes(1)
  expect(stop).toHaveBeenCalledTimes(1)
})

it('releases a late grant when the scene closes', async () => {
  let grant!: (stream: object) => void
  const stop = vi.fn()
  vi.stubGlobal('MediaRecorder', class {})
  vi.stubGlobal('navigator', {mediaDevices:{getUserMedia:() => new Promise(resolve => { grant = resolve })}})
  const browser = sceneBrowserCapabilities()
  const permission = browser.invoke('permissions','microphone')
  browser.dispose()
  grant({getTracks:() => [{stop}]})
  expect(await permission).toBe('unavailable')
  expect(stop).toHaveBeenCalledOnce()
})

it.each(['granted','default','denied'] as const)('propagates notification decision %s', async decision => {
  const shown = vi.fn()
  vi.stubGlobal('isSecureContext',true)
  vi.stubGlobal('Notification',class {
    static permission: NotificationPermission = 'default'
    static async requestPermission() { this.permission = decision; return decision }
    constructor(title:string, options: object) { shown(title,options) }
  })
  const browser = sceneBrowserCapabilities()
  expect(await browser.invoke('permissions','notifications')).toBe(decision)
  const show = browser.invoke('notifications','show',{title:'会议提及',body:'测试'})
  if (decision === 'granted') {
    await show
    expect(shown).toHaveBeenCalledWith('会议提及',{body:'测试'})
  } else { await expect(show).rejects.toThrow(); expect(shown).not.toHaveBeenCalled() }
})
