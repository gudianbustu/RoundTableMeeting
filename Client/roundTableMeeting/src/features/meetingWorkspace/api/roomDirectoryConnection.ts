import { HubConnectionBuilder, LogLevel } from '@microsoft/signalr'
import { createUuid } from '@/shared/utils/createUuid'

type Notice = { type: 'UpdateMeetingInfo' | 'SetMeetingAvailability'; eventId: string; meetingId: string; name?: string; description?: string; availability?: 'deleting' | 'deleted'; deliveryGeneration: string; isReplay: boolean }
import type { ReminderEvent } from './sceneReminder'
import type { DesktopNotice } from './desktopNotification'
export function connectRoomDirectory(onNotification?: (notice: DesktopNotice) => void, onReminder?: (event: ReminderEvent) => void) {
  const subscriptionId = createUuid()
  let generations: (string | null)[] = [null]
  let lastApplied: string | undefined
  const hub = new HubConnectionBuilder().withUrl(new URL('/hubs/room-directory', window.location.href).href, { withCredentials: true })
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
      }
    } catch {
      if (!stopped) await hub.stop()
    }
  }
  const schedule = () => {
    if (!stopped && !retry) retry = setTimeout(() => { retry = undefined; start() }, 5000)
  }
  const start = () => { if (!stopped) void hub.start().then(ready, schedule) }
  hub.on('roomSceneChanged', (room: string) => { if (!stopped) window.dispatchEvent(new CustomEvent('roundtable:room-scene-changed', {detail: room})) })
  hub.on('memberTasksChanged', () => { if (!stopped) window.dispatchEvent(new Event('roundtable:member-tasks-changed')) })
  hub.on('sceneReminder', event => { if (!stopped) onReminder?.(event) })
  hub.on('desktopNotification', notice => { if (!stopped) onNotification?.(notice) })
  hub.on('meetingRemoved', (id: string) => { if (!stopped) window.dispatchEvent(new CustomEvent('roundtable:availability', { detail: id })) })
  hub.on('accountEvent', async (value: Notice) => {
    if (stopped || !value?.eventId || !value.meetingId || value.deliveryGeneration !== hub.connectionId) return
    if (lastApplied !== value.eventId) {
      if (value.type === 'SetMeetingAvailability' && (value.availability === 'deleting' || value.availability === 'deleted'))
        window.dispatchEvent(new CustomEvent('roundtable:availability', { detail: value.meetingId }))
      else if (value.type === 'UpdateMeetingInfo')
        window.dispatchEvent(new CustomEvent('roundtable:meeting-info', { detail: value }))
      else return
      lastApplied = value.eventId
    }
    await hub.invoke('AcknowledgeAccount', subscriptionId, value.deliveryGeneration, value.eventId)
  })
  hub.onreconnected(ready)
  hub.onclose(schedule)
  // 等当前订阅周期结束后再协商，让同步撤销的订阅跳过启动。
  queueMicrotask(start)
  return () => { stopped = true; clearTimeout(retry); void hub.stop().catch(() => {}) }
}
