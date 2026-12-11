import { AvatarImage } from '../../../../../../../Client/roundtable-scene-ui/AvatarImage'
import { MessageBody } from './MessageBody'
import { useState } from 'react'
import { Button, Popover, Tag, Typography } from 'antd'
import { ExclamationCircleFilled, LoadingOutlined } from '@ant-design/icons'
import type { ChatAttachment, FailedSubmission, MessageAuthor, SendState } from '../types/realtimeChat'

/** 展示尚待确认或发送失败的消息及附件，按真实消息排版并在最右侧展示发送状态。 */
export function PendingMessage({ submission, status, attachments, readOnly, author, grouped = false, onRetry }: { submission: FailedSubmission; status: SendState; attachments: ChatAttachment[]; readOnly: boolean; author?: MessageAuthor; grouped?: boolean; onRetry: () => Promise<void> }) {
  const [open, setOpen] = useState(false)
  const [busy, setBusy] = useState(false)
  const [lastStatus, setLastStatus] = useState(status)
  if (lastStatus !== status) {
    setLastStatus(status)
    setOpen(false)
  }
  const pending = status === 'pending_confirmation'
  const error = pending ? '暂时无法确认这条消息是否发送成功，请先核对结果。'
    : submission.errorCode === 'message_send_rate_limited' && submission.retryAfterSeconds ? `发送过于频繁，请在 ${submission.retryAfterSeconds} 秒后重试。`
    : submission.errorCode === 'recipient_unavailable' ? '对方当前不能接收私聊，可能已退出会议。'
    : submission.errorCode === 'reply_scope_mismatch' ? '回复对象与交流范围不一致，请取消回复后重新选择。'
    : submission.errorCode === 'membership_left' ? '已退出会议，不能发送新消息。'
    : submission.errorCode === 'local_attachment_missing' ? '本地文件不可用，请重新选择后发送。'
    : submission.uploadFailed ? '附件上传未完成，消息尚未发送。可重试，已上传成功的附件不会重复上传。'
    : submission.errorCode === 'submission_not_saved' ? '这条消息尚未发送成功，可以重试。'
    : '消息发送被拒绝，请检查内容后重试。'
  const [sentAt] = useState(() => new Date())
  const displayName = author?.displayName ?? '我'
  const retry = async () => { if (busy) return; setBusy(true); try { await onRetry() } finally { setBusy(false) } }
  const statusNode = status === 'sending'
    ? <span role="status" aria-label={submission.uploadProgress ?? "发送中"}><LoadingOutlined spin /></span>
    : <Popover trigger="click" open={open} onOpenChange={setOpen} content={<div className="pending-message-details"><p>{error}</p><Button size="small" loading={busy} onClick={() => void retry()}>{pending || readOnly ? '核对发送结果' : '重试发送'}</Button></div>}>
      <Button type="text" danger={!pending} aria-label={pending ? '发送结果待确认' : '发送失败，查看原因或重试'} icon={pending ? undefined : <ExclamationCircleFilled />} size="small">{pending ? '待确认' : null}</Button>
    </Popover>
  return <article className={'message-item message-pending' + (grouped ? ' message-grouped' : '')} data-submission-id={submission.clientSubmissionId} aria-label="待发送消息">
    {grouped
      ? <span className="chat-author-gutter pending-message-status">{statusNode}</span>
      : <span className="chat-author-avatar" aria-hidden="true"><AvatarImage src={author?.avatarUrl} colorSlot={author?.avatarColorSlot} fallback={Array.from(displayName.trim())[0]} /></span>}
    <div className="chat-message-column">
      {submission.uploadProgress && <div role="status">{submission.uploadProgress}</div>}
      {!grouped && <header className="message-meta">
        <Typography.Text strong className="message-author">{displayName}</Typography.Text>
        {author?.participantId && <span className="message-own-mark">我</span>}
        <time className="message-time" dateTime={sentAt.toISOString()}>{sentAt.toLocaleTimeString('zh-CN', { hour: '2-digit', minute: '2-digit', hour12: false })}</time>
        <span className="pending-message-status">{statusNode}</span>
        {submission.visibility === 'private' && <Tag color="purple">私聊</Tag>}
      </header>}
      <div className="pending-message-body">
        {submission.content && <MessageBody diagrams content={submission.content} mentions={submission.candidates} />}
        {(submission.attachmentIds ?? []).map(id => <div className="pending-message-file" key={id}>{attachments.find(file => file.attachmentId === id)?.name ?? '附件'}</div>)}
      </div>
    </div>
  </article>
}
