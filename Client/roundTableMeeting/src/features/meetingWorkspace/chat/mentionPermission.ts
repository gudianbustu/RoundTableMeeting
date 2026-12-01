import { useSyncExternalStore } from 'react'

export type MentionPermission = NotificationPermission | 'unsupported'
/** 检查安全上下文、通知接口和浏览器锁支持，返回可用于桌面提醒的权限状态。 */
export function mentionPermission(): MentionPermission {
  return window.isSecureContext && 'Notification' in window && navigator.locks
    ? Notification.permission : 'unsupported'
}

const changed = 'rt-mention-notification-permission'
/** 权限仍待选择时向用户请求桌面通知授权，并通知页面重新读取权限。 */
export async function requestMentionPermission() {
  if (mentionPermission() !== 'default') return
  try { await Notification.requestPermission() } finally { window.dispatchEvent(new Event(changed)) }
}

function subscribe(update: () => void) {
  const stop = new AbortController()
  window.addEventListener(changed, update, { signal: stop.signal })
  window.addEventListener('focus', update, { signal: stop.signal })
  document.addEventListener('visibilitychange', update, { signal: stop.signal })
  void navigator.permissions?.query({ name: 'notifications' }).then(status => {
    if (!stop.signal.aborted) {
      status.addEventListener('change', update, { signal: stop.signal })
      update()
    }
  }).catch(() => {})
  return () => stop.abort()
}

/** 订阅浏览器授权和页面可见性变化，使设置界面反映最新的通知权限。 */
export function useMentionPermission() {
  return useSyncExternalStore(subscribe, mentionPermission)
}

const preferenceChanged = 'rt-mention-preference-change'
const fallback = new Map<string, boolean>()
const preferenceKey = (account: string) => 'rtm-mention-enabled:' + account

/** 读取指定账号的提醒开关；尚未保存偏好时采用浏览器授权状态，未指定账号时关闭。 */
export function mentionPreference(account?: string): boolean {
  if (!account) return false
  const key = preferenceKey(account)
  if (fallback.has(key)) return fallback.get(key)!
  try {
    const value = localStorage.getItem(key)
    if (value === 'on' || value === 'off') return value === 'on'
  } catch { /* Storage may be inaccessible in this tab. */ }
  return mentionPermission() === 'granted'
}

/** 按账号保存提醒开关并通知当前标签页；本地存储不可写时使用内存保存。 */
export function setMentionPreference(account: string, enabled: boolean) {
  const key = preferenceKey(account)
  try {
    localStorage.setItem(key, enabled ? 'on' : 'off')
    fallback.delete(key)
  } catch { fallback.set(key, enabled) }
  window.dispatchEvent(new Event(preferenceChanged))
}

function subscribePreference(update: () => void) {
  window.addEventListener(preferenceChanged, update)
  window.addEventListener('storage', update)
  return () => {
    window.removeEventListener(preferenceChanged, update)
    window.removeEventListener('storage', update)
  }
}

/** 订阅账号提醒偏好，响应当前页面的设置操作和其他标签页的存储变更。 */
export function useMentionPreference(account?: string) {
  return useSyncExternalStore(subscribePreference, () => mentionPreference(account))
}
