import { useEffect } from 'react'
import type { ChatMessage } from '../types/realtimeChat'
import { AttachmentViewer } from './AttachmentViewer'

function sameConversation(a: ChatMessage, b: ChatMessage) {
  if (a.meetingId !== b.meetingId || (a.visibility ?? 'public') !== (b.visibility ?? 'public')) return false
  if (a.visibility !== 'private') return true
  if (!a.author.participantId || !a.recipient || !b.author.participantId || !b.recipient) return a.messageId === b.messageId
  return (a.author.participantId === b.author.participantId && a.recipient?.participantId === b.recipient?.participantId)
    || (a.author.participantId === b.recipient?.participantId && a.recipient?.participantId === b.author.participantId)
}

/** 从选中附件所在消息推断公聊或私聊范围，只将同一会话的附件交给查看器。 */
export function ConversationAttachmentViewer({ messages, selectedId, onSelect, currentParticipantId, hasEarlierMessages }: {
  messages: ChatMessage[]; selectedId: string; onSelect: (id?: string) => void
  currentParticipantId?: string; hasEarlierMessages?: boolean
}) {
  const source = messages.find(message => message.attachments?.some(file => file.attachmentId === selectedId))
  useEffect(() => { if (!source) onSelect(undefined) }, [source, onSelect])
  if (!source) return null
  const scope = source.visibility ?? 'public'
  const peer = source.author.participantId === currentParticipantId ? source.recipient?.participantId : source.author.participantId
  const visible = messages.filter(message => sameConversation(source, message))
  const entries = visible.flatMap(message => (message.attachments ?? []).map(file => ({ file, author: message.author.displayName, sequence: message.sequence })))
  return <AttachmentViewer key={selectedId} initialId={selectedId} entries={entries} meetingId={source.meetingId}
    scope={scope} peerParticipantId={scope === 'private' ? peer : undefined}
    beforeSequence={hasEarlierMessages && (scope === 'public' || currentParticipantId && peer) ? Math.min(...visible.map(item => item.sequence)) : undefined}
    onClose={() => onSelect(undefined)} />
}
