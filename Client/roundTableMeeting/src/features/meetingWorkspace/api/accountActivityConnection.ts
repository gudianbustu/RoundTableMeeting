import { HubConnectionBuilder, LogLevel } from '@microsoft/signalr'
import { createUuid } from '@/shared/utils/createUuid'

type Notice = { type: 'ShowHumanMention' | 'RefreshAccountUnread' | 'UpdateMeetingInfo' | 'SetMeetingAvailability'; eventId: string; meetingId: string; messageId?: string; visibleSequence?: number; name?: string; description?: string; availability?: 'deleting' | 'deleted'; deliveryGeneration: string; isReplay: boolean }
type Listener = { connected?: () => void; humanMentioned?: (value: Notice) => void; meetingActivityChanged?: (value: Notice) => void | Promise<void> }
function connect() {
  const listeners = new Set<Listener>()
  const subscriptionId = createUuid()
  let generations: (string | null)[] = [null]
  let lastApplied: string | undefined
  const hub = new HubConnectionBuilder().withUrl(new URL('/hubs/mention-notifications', window.location.href).href, { withCredentials: true })
    .withAutomaticReconnect().configureLogging(LogLevel.Warning).build()
  let stopped = false, retry: ReturnType<typeof setTimeout> | undefined
  const ready = async () => {
    if (stopped) return
    try {
      const current = hub.connectionId
      const candidates = [...generations]
      if (!generations.includes(current)) generations.unshift(current)
      for (const [index, previous] of candidates.entries()) {
        try {
          await hub.invoke('SubscribeAccount', subscriptionId, previous)
          if (hub.connectionId === current) generations = [current]
          break
        } catch (error) {
          if (!(error instanceof Error) || !error.message.includes('invalid_subscription') || index === candidates.length - 1) throw error
        }
      }
      if (!stopped) {
        window.dispatchEvent(new Event('roundtable:directory-connected'))
        listeners.forEach(listener => listener.connected?.())
      }
    } catch {
      if (!stopped) await hub.stop()
    }
  }
  const schedule = () => {
    if (!stopped && !retry) retry = setTimeout(() => { retry = undefined; start() }, 5000)
  }
  const start = () => { if (!stopped) void hub.start().then(ready, schedule) }
  hub.on('meetingRemoved', (id: string) => { if (!stopped) window.dispatchEvent(new CustomEvent('roundtable:availability', { detail: id })) })
  hub.on('accountEvent', async (value: Notice) => {
    if (stopped || !value?.eventId || !value.meetingId || value.deliveryGeneration !== hub.connectionId) return
    if (lastApplied !== value.eventId) {
      if (value.type === 'SetMeetingAvailability' && (value.availability === 'deleting' || value.availability === 'deleted'))
        window.dispatchEvent(new CustomEvent('roundtable:availability', { detail: value.meetingId }))
      else if (value.type === 'UpdateMeetingInfo')
        window.dispatchEvent(new CustomEvent('roundtable:meeting-info', { detail: value }))
      else if (!value.messageId) return
      else if (value.type === 'RefreshAccountUnread') {
        try { await Promise.all([...listeners].map(listener => listener.meetingActivityChanged?.(value))) }
        catch { return }
      }
      else if (value.type === 'ShowHumanMention') listeners.forEach(listener => listener.humanMentioned?.(value))
      else return
      lastApplied = value.eventId
    }
    await hub.invoke('AcknowledgeAccount', subscriptionId, value.deliveryGeneration, value.eventId)
  })
  hub.onreconnected(ready)
  hub.onclose(schedule)
  // 等当前订阅周期结束后再协商，让同步撤销的订阅跳过启动。
  queueMicrotask(start)
  return { listeners, stop() { stopped = true; clearTimeout(retry); void hub.stop().catch(() => {}) } }
}
const connections = new Map<string, ReturnType<typeof connect>>()
/** 为同一账号的多个监听者复用实时连接；调用返回的清理函数移除监听，最后一个监听者退出时断开连接。 */
export function subscribeAccountActivity(account: string, listener: Listener) {
  const connection = connections.get(account) ?? connect()
  connections.set(account, connection)
  connection.listeners.add(listener)
  return () => {
    connection.listeners.delete(listener)
    if (!connection.listeners.size) { connections.delete(account); connection.stop() }
  }
}
