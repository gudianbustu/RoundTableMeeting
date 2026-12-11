import type { SceneClient } from '@roundtable/scene-sdk'
import type { ChatMessage, MessageVisibility } from '../types/realtimeChat'

// Each room mounts in its own iframe. Only cache resources delivered to this page.
const messages = new Map<string, ChatMessage>()
export type MessageMetadata = Omit<ChatMessage,'content'>
const directory = new Map<string, MessageMetadata>()
let fetchMessage: ((id: string) => Promise<ChatMessage>) | undefined
export function bindMessageLookup(lookup: (id: string) => Promise<ChatMessage>) { fetchMessage = lookup }
const objectUrls = new Map<string, string>()

const attachmentListeners = new Set<() => void>()
export function onAttachmentsAdded(listener: () => void) {
  attachmentListeners.add(listener)
  return () => { attachmentListeners.delete(listener) }
}
const transfers = new Map<string, Promise<string>>()

export function loadAttachment(client: SceneClient, attachmentId: string): Promise<string> {
  const room = client.context.meetingId
  const key = room + '/' + attachmentId
  const url = objectUrls.get(key)
  if (url) return Promise.resolve(url)
  const loading = transfers.get(key)
  if (loading) return loading
  const request = client.binary('download', {parameters:{attachmentId}}).then(async response => {
    if (response.status !== 200 || !response.body) throw new Error('无法读取附件。')
    const blob = await new Response(response.body, {headers:{'Content-Type':response.contentType}}).blob()
    if (transfers.get(key) !== request) throw new Error('会议已关闭。')
    rememberAttachment(room, attachmentId, blob)
    return attachmentUrl(room, attachmentId)
  }).finally(() => { if (transfers.get(key) === request) transfers.delete(key) })
  transfers.set(key,request)
  return request
}

export function rememberMessage(message: ChatMessage) {
  messages.set(message.messageId, message)
  rememberMetadata(message)
}
export function rememberMetadata(message: MessageMetadata) {
  const first = !directory.has(message.messageId)
  directory.set(message.messageId, message)
  if (first && message.attachments?.length) {
    for (const listener of attachmentListeners) listener()
  }
}

export function clearResources() {
  transfers.clear()
  fetchMessage = undefined
  directory.clear()
  messages.clear()
  for (const url of objectUrls.values()) URL.revokeObjectURL(url)
  objectUrls.clear()
}

export function rememberAttachment(meetingId: string, id: string, blob: Blob) {
  const key = meetingId + '/' + id
  if (!objectUrls.has(key)) objectUrls.set(key, URL.createObjectURL(blob))
}

export function attachmentUrl(meetingId: string, attachmentId: string, _preview = false) {
  const url = objectUrls.get(meetingId + '/' + attachmentId)
  if (!url) throw new Error('附件内容尚未加载。')
  return url
}

export async function getMessage(meetingId: string, id: string, signal?: AbortSignal) {
  signal?.throwIfAborted()
  const message = messages.get(id) ?? await fetchMessage?.(id)
  signal?.throwIfAborted()
  if (!message || message.meetingId !== meetingId) throw new Error('找不到可见消息。')
  return message
}

export async function listAttachments(meetingId: string, request: { scope?: MessageVisibility; peerParticipantId?: string; beforeSequence?: number; limit: number }, signal?: AbortSignal) {
  signal?.throwIfAborted()
  const visible = [...directory.values()].filter(m => m.meetingId === meetingId &&
    (!request.scope || (m.visibility ?? 'public') === request.scope) &&
    (!request.peerParticipantId || [m.author.participantId, m.recipient?.participantId].includes(request.peerParticipantId)) &&
    (request.beforeSequence === undefined || m.sequence < request.beforeSequence) && m.attachments?.length)
    .sort((a, b) => b.sequence - a.sequence)
  const page = visible.slice(0, request.limit)
  return { items: page.flatMap(m => m.attachments!.map(attachment => ({ attachment, messageId:m.messageId, createdAt:m.createdAt, author: m.author.displayName, sequence: m.sequence }))),
    nextBeforeSequence: visible.length > page.length ? page.at(-1)?.sequence : undefined }
}
