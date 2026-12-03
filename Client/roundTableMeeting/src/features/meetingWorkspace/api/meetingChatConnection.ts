import { HubConnectionBuilder, HubConnectionState, LogLevel, type HubConnection } from '@microsoft/signalr'
import type { AgentActivity, AgentActivityState, ChatMessage, ConnectionState, PresenceState } from '../types/realtimeChat'
import { mapMessage } from './listMessages'
import { createUuid } from '@/shared/utils/createUuid'
export type ChatConnectionCallbacks = { onState: (state: ConnectionState) => void; onMessage: (message: ChatMessage) => void; onPresence: (participantId: string, state: PresenceState) => void; onAgentActivity: (activity: AgentActivity) => void; onDeleted: () => void; onMembershipChanged?: () => void | boolean | Promise<boolean>; onMembershipLeft?: (participantId?: string) => void; onInformationChanged?: () => void; onParticipantRenamed?: () => void; onResubscribed?: (subscription: Subscription) => void }
export type Subscription = { onlineParticipantIds: string[]; highWatermarkSequence: number; agentActivities: AgentActivity[] }
const guidPattern = /^[0-9a-f]{8}-[0-9a-f]{4}-[1-8][0-9a-f]{3}-[89ab][0-9a-f]{3}-[0-9a-f]{12}$/i
const isGuid = (value: unknown): value is string => typeof value === 'string' && guidPattern.test(value)

const validActivityStates = new Set<AgentActivityState>([
  'standby',
  'awaiting_wakeup',
  'processing',
  'working',
  'offline',
  'waiting',
  'blocked',
  'disconnected',
])

/** 校验活动事件所属会议、参与者和时间，将未识别的状态映射为 unknown。 */
export function mapAgentActivity(value: any): AgentActivity {
  const changedAt = new Date(value?.changedAt)
  const state: AgentActivityState = validActivityStates.has(value?.state) ? value.state : 'unknown'
  if (!isGuid(value?.meetingId) || !isGuid(value?.participantId) || Number.isNaN(changedAt.getTime())) throw new Error('invalid_agent_activity')
  if (!Number.isSafeInteger(value.revision) || value.revision < 0) throw new Error('invalid_agent_activity_revision')
  const nextRetryAt = value.nextRetryAt == null ? undefined : new Date(value.nextRetryAt)
  if (nextRetryAt && Number.isNaN(nextRetryAt.getTime())) throw new Error('invalid_agent_activity_retry_time')
  const expiresAt = value?.expiresAt == null ? undefined : new Date(value.expiresAt)
  if (expiresAt && Number.isNaN(expiresAt.getTime())) throw new Error('invalid_agent_activity_expires_at')
  const scope = value?.scope === 'public' || value?.scope === 'private' ? value.scope : undefined
  const activityText = typeof value?.activityText === 'string' ? value.activityText.trim() || undefined : undefined
  return {
    meetingId: value.meetingId, participantId: value.participantId, state,
    activeTaskId: isGuid(value?.activeTaskId) ? value.activeTaskId : undefined,
    failureCode: typeof value?.failureCode === 'string' ? value.failureCode : undefined, changedAt,
    revision: value.revision, reason: typeof value.reason === 'string' ? value.reason : undefined,
    retryExhausted: typeof value.retryExhausted === 'boolean' ? value.retryExhausted : undefined,
    nextRetryAt, connectionDisposition: typeof value.connectionDisposition === 'string' ? value.connectionDisposition : undefined,
    scope,
    peerParticipantId: isGuid(value?.peerParticipantId) ? value.peerParticipantId : undefined,
    activityText,
    expiresAt,
  }
}

type WebMessageDelivery = {
  eventId: string
  type: string
  meetingId: string
  deliveryGeneration?: string
  visibleSequence?: number
  payload: unknown
}

/** 核对派生事件与消息的会议、可见范围和个人序号，再应用到聊天时间线。 */
export function mapDeliveredMessage(event: WebMessageDelivery): ChatMessage {
  const visibility = event.type === 'AppendPublicMessage' ? 'public'
    : event.type === 'AppendPrivateMessage' ? 'private' : undefined
  if (!visibility || !isGuid(event.eventId)) {
    throw new Error('invalid_message_delivery')
  }
  const message = mapMessage(event.payload)
  if (message.visibility !== visibility || message.meetingId !== event.meetingId || message.sequence !== event.visibleSequence) {
    throw new Error('invalid_message_delivery')
  }
  return message
}

/** 将当前会议的授权指令交给对应的界面处理器。失败时调用方重新取得订阅水位。 */
export function dispatchMeetingEvent(event: WebMessageDelivery, callbacks: ChatConnectionCallbacks) {
  if (!isGuid(event.eventId)) throw new Error('invalid_meeting_delivery')
  switch (event.type) {
    case 'AppendPublicMessage':
    case 'AppendPrivateMessage':
      callbacks.onMessage(mapDeliveredMessage(event))
      return
    case 'UpdateParticipant':
    case 'ShowRequestPending':
    case 'CloseParticipation': {
      const participantId = (event.payload as { participantId?: unknown } | null)?.participantId
      if (!isGuid(participantId)) throw new Error('invalid_participant_delivery')
      if (event.type === 'CloseParticipation') callbacks.onMembershipLeft?.(participantId)
      else return callbacks.onMembershipChanged?.()
      return
    }
    default:
      throw new Error('unknown_meeting_delivery')
  }
}

function mapSubscription(value: any): Subscription {
  if (!Array.isArray(value?.agentActivities) || !Array.isArray(value?.onlineParticipantIds) || !Number.isSafeInteger(Number(value?.highWatermarkSequence))) throw new Error('invalid_chat_subscription')
  return { onlineParticipantIds: value.onlineParticipantIds.filter(isGuid), highWatermarkSequence: Number(value.highWatermarkSequence), agentActivities: value.agentActivities.map(mapAgentActivity) }
}
/** 管理会议聊天的 SignalR 连接和会议订阅，通过回调将实时事件交给工作区。 */
export class MeetingChatConnection {
  private readonly subscriptionId = createUuid()
  private registrationGenerations: (string | null)[] = [null]
  private readonly connection: HubConnection
  private readonly callbacks: ChatConnectionCallbacks
  private meetingId?: string
  private startPromise?: Promise<void>
  private repairingDelivery = false
  private stopRequested = false
  constructor(callbacks: ChatConnectionCallbacks) {
    this.callbacks = callbacks
    this.connection = new HubConnectionBuilder().withUrl('/hubs/meeting-chat', { withCredentials: true }).withAutomaticReconnect([0, 1000, 3000, 10000]).configureLogging(LogLevel.Warning).build()
    this.connection.onreconnecting(() => callbacks.onState('reconnecting')); this.connection.onreconnected(async () => { if (!this.meetingId) return; try { const subscription = await this.subscribe(this.meetingId); callbacks.onResubscribed?.(subscription); callbacks.onState('connected') } catch (error) { if ((error as { message?: string }).message?.includes('meeting_not_found')) { callbacks.onState('rejected'); callbacks.onDeleted() } else callbacks.onState('disconnected') } }); this.connection.onclose(() => callbacks.onState('disconnected'))
    this.connection.on('membershipChanged', () => callbacks.onMembershipChanged?.())
    this.connection.on('meetingInformationChanged', () => callbacks.onInformationChanged?.())
    this.connection.on('participantRenamed', () => callbacks.onParticipantRenamed?.())
    this.connection.on('meetingEvent', async (event: WebMessageDelivery) => {
      const meetingId = this.meetingId
      if (this.stopRequested || !meetingId || event?.meetingId !== meetingId) return
      try {
        const applied = await dispatchMeetingEvent(event, callbacks)
        if (applied !== false && event.deliveryGeneration) {
          await this.connection.invoke('AcknowledgeEvent', this.subscriptionId, event.deliveryGeneration, event.eventId)
        }
      } catch {
        if (this.repairingDelivery) return
        this.repairingDelivery = true
        try {
          const snapshot = await this.subscribe(meetingId)
          if (!this.stopRequested && this.meetingId === meetingId) callbacks.onResubscribed?.(snapshot)
        } catch {
          if (!this.stopRequested && this.meetingId === meetingId) callbacks.onState('disconnected')
        } finally {
          this.repairingDelivery = false
        }
      }
    })
    this.connection.on('participantPresenceChanged', (event: any) => callbacks.onPresence(event.participantId, event.state === 'online' ? 'online' : 'offline')); this.connection.on('agentActivityChangedV1', (value: any) => callbacks.onAgentActivity(mapAgentActivity(value))); this.connection.on('meetingDeleted', callbacks.onDeleted); this.connection.on('meetingDeleting', callbacks.onDeleted)
  }
  private async subscribe(meetingId: string): Promise<Subscription> {
    const generation = this.connection.connectionId
    // 请求可能已经登记成功，但响应随断线丢失。重连时依次核对本页尝试过的代次。
    const candidates = [...this.registrationGenerations]
    if (!candidates.includes(generation)) this.registrationGenerations.unshift(generation)
    for (const [index, previous] of candidates.entries()) {
      try {
        const result = await this.connection.invoke<Subscription>('SubscribeMeeting', meetingId, this.subscriptionId, previous)
        if (this.connection.connectionId === generation) this.registrationGenerations = [generation]
        return mapSubscription(result)
      } catch (error) {
        if (!(error instanceof Error) || !error.message.includes('invalid_subscription') || index === candidates.length - 1) throw error
      }
    }
    throw new Error('invalid_subscription')
  }
  async start(meetingId: string): Promise<Subscription> {
    this.meetingId = meetingId
    this.stopRequested = false
    this.callbacks.onState('connecting')
    const pending = this.connection.start()
    this.startPromise = pending
    try {
      await pending
      if (this.stopRequested) throw new DOMException('Connection start cancelled', 'AbortError')
      const result = await this.subscribe(meetingId)
      if (this.stopRequested) throw new DOMException('Connection subscription cancelled', 'AbortError')
      this.callbacks.onState('connected')
      return result
    } finally {
      if (this.startPromise === pending) this.startPromise = undefined
    }
  }
  async stop(): Promise<void> {
    this.stopRequested = true
    await this.startPromise?.catch(() => undefined)
    if (this.connection.state !== HubConnectionState.Disconnected) await this.connection.stop()
  }
}
