import { afterEach, expect, it, vi } from 'vitest'
import { displayDesktopNotice, notificationPreference } from './desktopNotification'

afterEach(() => { vi.restoreAllMocks(); vi.unstubAllGlobals() })
it('scopes opt-in to account and extension, displays a repeated event once, and opens its room', async () => {
  const popups: {onclick?: () => void}[] = []
  vi.stubGlobal('Notification',class {
    onclick?: () => void
    static permission = 'granted'
    constructor() { popups.push(this) }
    close() {}
  })
  vi.spyOn(window,'focus').mockImplementation(() => {})
  const stored = new Map<string,string>()
  vi.stubGlobal('localStorage', { getItem: (key:string) => stored.get(key) ?? null,
    setItem: (key:string,value:string) => stored.set(key,value) })
  const open = vi.fn()
  const notice = {id:'event-1', room:crypto.randomUUID(), extensionId:'meeting', title:'有人提及你',body:'会议提醒'}
  notificationPreference('alice','meeting',true)
  await displayDesktopNotice('bob',notice,open)
  await displayDesktopNotice('alice',{...notice,extensionId:'other'},open)
  expect(popups).toHaveLength(0)
  const path = location.pathname
  history.replaceState(null, '', '/meetings/' + notice.room)
  try {
    const focus = vi.spyOn(document, 'hasFocus').mockReturnValue(true)
    expect(await displayDesktopNotice('alice',notice,open)).toBe(false)
    focus.mockReturnValue(false)
    expect(await displayDesktopNotice('alice',notice,open)).toBe(true)
    expect(await displayDesktopNotice('alice',notice,open)).toBe(false)
  } finally {
    history.replaceState(null, '', path)
  }
  expect(popups).toHaveLength(1)
  popups[0].onclick?.()
  expect(open).toHaveBeenCalledWith('/meetings/' + notice.room)
})
