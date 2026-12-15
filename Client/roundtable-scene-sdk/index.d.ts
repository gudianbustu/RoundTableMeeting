export interface SceneMember { participantId: string; displayName: string; type: 'agent' | 'human'; isCreator: boolean; membershipState: 'joined' | 'left'; avatarUrl?: string; avatarColorSlot?: number }
export interface SceneContext { meetingId: string; participantId: string; members: SceneMember[] }
export type HeaderTarget = 'title' | 'members'
export interface RoomMember extends SceneMember { inviterDisplayName?: string; pluginOnline: boolean; pluginMode?: string; pluginSeenAt?: Date; agentRequest?: string; online: boolean; canLeaveSelf: boolean; canRenameSelf: boolean; switchTo?: 'wake' | 'next'; canReplace: boolean; canLeave: boolean; canRemove: boolean }
export interface RoomRoster { members: RoomMember[] }
export interface SceneWebEvent { id: string; name: string; payload: unknown }
export type ScenePermissionState = 'granted' | 'denied' | 'default' | 'unavailable'
export interface SceneAgentActivity {
  member: string
  generation: string
  eventId: string | null
  activityId: string | null
  state: string
  version: number
  scope: 'public' | 'private'
  recipients: string[] | null
  text: string | null
  expiresAt: string | null
  transfer: boolean
}
export type SceneConnectionState = 'connecting' | 'connected' | 'reconnecting' | 'disconnected'
export interface SceneLocalStore {
  /** Atomically replaces a matching value. A null expectation matches an absent key. */
  compareExchange(key: string, expected: string | null, value: string): Promise<boolean>
  getItem(key: string): Promise<string | null>
  setItem(key: string, value: string): Promise<void>
  removeItem(key: string): Promise<void>
  /** key 为 null 时，浏览器已清除整个存储。 */
  subscribe(listener: (key: string | null) => void): () => void
}
/** 宿主当前生效的外观，包含系统偏好解析后的明暗模式。 */
export interface SceneAppearance {
  readonly palette: string
  readonly mode: 'light' | 'dark'
  readonly colors: Readonly<Record<'page' | 'surface' | 'subtle' | 'primary' | 'hover' | 'accent' |
    'text' | 'secondary' | 'muted' | 'border' | 'success' | 'warning' | 'danger', string>>
}
/** 清单 reminder.entry 模块应导出此签名的 getNotification 函数。 */
export type SceneReminderRule<T = unknown> = (
  event: { id: string; roomId: string; type: string; data: T },
  page: { activeRoomId: string | null; visible: boolean; focused: boolean },
) => { title: string; body?: string } | null | Promise<{ title: string; body?: string } | null>

export interface SceneFeedback {
  title: string
  description?: string
  type?: 'info' | 'success' | 'warning' | 'error'
}

export interface SceneClient {
  feedback: {
    system(input: { eventId: string; title: string; body?: string }): Promise<boolean>
    notify(input: SceneFeedback): Promise<void>
    toast(input: { text: string; type?: SceneFeedback['type'] }): Promise<void>
  }
  readonly appearance: SceneAppearance
  onAppearanceChanged(listener: (appearance: SceneAppearance) => void): () => void
  /** Host page memory, isolated by account and extension. Cleared on page reload. */
  sessionStore: Pick<SceneLocalStore, 'getItem' | 'setItem' | 'removeItem'>
  localStore: SceneLocalStore
  onConnectionStateChanged(listener: (state: SceneConnectionState) => void): () => void
  reconnect(): Promise<void>
  onMembersChanged(listener: () => void): () => void
  onAgentActivity(listener: (activities: SceneAgentActivity[]) => void, onError?: (error: Error) => void): () => void
  permissions: { request(name: 'microphone' | 'notifications'): Promise<ScenePermissionState> }
  openExternal(url: string): Promise<void>
  recording: { onInterrupted(listener: () => void): () => void; start(): Promise<void>; stop(): Promise<Blob>; cancel(): Promise<void> }
  notifications: { enabled(): Promise<boolean>; setEnabled(value: boolean): Promise<boolean> }
  room(name: 'chatNotificationPreference', input?: {enabled?: boolean}): Promise<boolean>
  room(name: 'members'): Promise<RoomRoster>
  room(name: 'renameSelf' | 'leaveSelf'): Promise<void>
  room(name: 'wake' | 'next' | 'leave' | 'remove' | 'replace', input: { participantId: string }): Promise<void>
  context: SceneContext
  /** Read a packaged file from this scene's client/assets directory. */
  readAsset(name: string): Promise<Blob>
  binary(name: string, options?: { parameters?: Record<string,string>; body?: Blob; range?: string; signal?: AbortSignal }): Promise<{ body: ReadableStream<Uint8Array> | null; status: number; contentType: string; contentRange: string | null }>
  action<T>(name: string, input?: unknown): Promise<T>
  onEvent(listener: (event: SceneWebEvent) => void): () => void
  onBeforeRoomSwitch(listener: (targetRoomId: string) => string | void): () => void
  onHeaderClick(listener: (target: HeaderTarget) => void): () => void
}
export interface SceneModule { mount(root: HTMLElement, client: SceneClient): void | (() => void) }
export function avatarBackgroundColor(slot: number): string | undefined
export function connectScene(port: MessagePort, context: SceneContext, state: SceneConnectionState | undefined, appearance: SceneAppearance): SceneClient
export function createSceneDocument(): string
