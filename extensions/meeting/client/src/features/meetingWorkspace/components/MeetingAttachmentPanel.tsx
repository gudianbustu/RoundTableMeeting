import { FeedbackNotice } from '@/FeedbackNotice'
import './MeetingAttachmentPanel.css'
import { AttachmentContent } from './AttachmentContent'
import { useCallback, useEffect, useRef, useState } from 'react'
import { Button, Modal, Spin, Tabs, Tooltip, Typography } from 'antd'
import { AimOutlined, DownloadOutlined } from '@ant-design/icons'
import { attachmentUrl, listAttachments, onAttachmentsAdded } from '../api/messageResources'
import type { MessagePageRequest } from '../api/listMessages'
import type { ChatAttachment } from '../types/realtimeChat'
import { AttachmentViewer } from './AttachmentViewer'
import AttachmentPreview from './AttachmentPreview'
import { attachmentPreviewKind } from './AttachmentCard'
import { decodePreview, isTextAttachment } from './TextAttachmentPreview'
import { sizeLabel } from './attachmentSize'
import { AttachmentLinks } from './AttachmentLinks'

function fileExtension(name: string) {
  const match = /\.([a-zA-Z0-9]{1,5})$/.exec(name.trim())
  return match ? match[1].toLowerCase() : 'file'
}

function fileBadgeTone(ext: string) {
  if (ext === 'pdf') return 'tone-red'
  if (['md', 'doc', 'docx', 'txt'].includes(ext)) return 'tone-blue'
  if (['json', 'ts', 'tsx', 'js', 'py', 'cs', 'yaml', 'yml'].includes(ext)) return 'tone-teal'
  if (['zip', 'rar', '7z', 'tar', 'gz'].includes(ext)) return 'tone-amber'
  return 'tone-slate'
}

function formatShortTime(date: Date) {
  return date.toLocaleString('zh-CN', { month: 'numeric', day: 'numeric', hour: '2-digit', minute: '2-digit', hour12: false })
}

function summarizeTextPreview(raw: string) {
  const lines = raw
    .split(/\r?\n/)
    .map(line => line.trim().replace(/^#{1,6}\s+/, '').replace(/^[-*+]\s+/, ''))
    .filter(Boolean)
  return lines.slice(0, 4).join(' · ')
}

function CompactFileSnippet({ url, size }: { url: string; size: number }) {
  const host = useRef<HTMLSpanElement>(null)
  const [visible, setVisible] = useState(() => !('IntersectionObserver' in window))
  const [snippet, setSnippet] = useState<string>()
  useEffect(() => {
    if (!host.current) return
    if (!('IntersectionObserver' in window)) return
    const observer = new IntersectionObserver(([entry]) => {
      if (entry.isIntersecting) { setVisible(true); observer.disconnect() }
    }, { rootMargin: '120px' })
    observer.observe(host.current)
    return () => observer.disconnect()
  }, [])
  useEffect(() => {
    if (!visible) return
    const controller = new AbortController()
    void (async () => {
      const limit = 4096
      const headers = size === 0 || url.startsWith('data:') ? undefined : { Range: `bytes=0-${limit - 1}` }
      const response = await fetch(url, { signal: controller.signal, credentials: 'same-origin', headers })
      if (!response.ok || response.status === 204 || !response.body) return
      const reader = response.body.getReader(); const bytes = new Uint8Array(limit); let length = 0
      try {
        while (length < limit) {
          const { done, value } = await reader.read(); if (done) break
          const part = value.subarray(0, limit - length); bytes.set(part, length); length += part.length
        }
      } finally { await reader.cancel() }
      if (!controller.signal.aborted) {
        const text = summarizeTextPreview(decodePreview(bytes.subarray(0, length), 'auto', size > limit).text)
        if (text) setSnippet(text)
      }
    })().catch(() => { /* silently omit snippet when unavailable */ })
    return () => controller.abort()
  }, [visible, url, size])
  return <span ref={host} className={snippet ? 'meeting-file-snippet' : 'meeting-file-snippet-probe'}>{snippet}</span>
}

/** 分页展示当前会话的文件或图片，并支持预览附件和定位到来源消息。 */
export function MeetingAttachmentPanel({ meetingId, scope, peerParticipantId, onLocate, onClose, onOpenMarkdownFile, kind }: {
  meetingId: string; scope: 'public' | 'private'; peerParticipantId?: string; onLocate: (id: string) => Promise<void>; onClose?: () => void; onOpenMarkdownFile?: (entry: { file: ChatAttachment; author?: string; createdAt?: Date }) => void; kind?: 'files' | 'images'
}) {
  const [previewId, setPreviewId] = useState<string>()
  const [modalPreview, setModalPreview] = useState<ChatAttachment>()
  const [items, setItems] = useState<Awaited<ReturnType<typeof listAttachments>>['items']>([])
  const [before, setBefore] = useState<number>()
  const [busy, setBusy] = useState(true)
  const [error, setError] = useState('')
  const controller = useRef<AbortController | undefined>(undefined)
  const load = useCallback(async (cursor?: number) => {
    controller.current?.abort(); const current = new AbortController(); controller.current = current
    const request: MessagePageRequest = { scope, peerParticipantId, limit: 50, beforeSequence: cursor }
    return listAttachments(meetingId, request, current.signal).then(page => {
      if (!current.signal.aborted) { setItems(previous => cursor !== undefined ? [...previous, ...page.items] : page.items); setBefore(page.nextBeforeSequence) }
    }).catch(() => { if (!current.signal.aborted) setError('附件列表加载失败。') })
      .finally(() => { if (!current.signal.aborted) setBusy(false) })
  }, [meetingId, scope, peerParticipantId])
  const conversation = JSON.stringify([meetingId, scope, peerParticipantId])
  const [previousConversation, setPreviousConversation] = useState(conversation)
  if (previousConversation !== conversation) {
    setPreviousConversation(conversation)
    setPreviewId(undefined); setModalPreview(undefined); setItems([]); setBefore(undefined)
    setBusy(true); setError('')
  }
  useEffect(() => {
    void load()
    const unsubscribe = onAttachmentsAdded(() => void load())
    return () => { unsubscribe(); controller.current?.abort() }
  }, [load])
  const reload = (cursor?: number) => { setBusy(true); setError(''); void load(cursor) }
  const openFilePreview = (item: { attachment: ChatAttachment; author: string; createdAt: Date }) => {
    const file = item.attachment
    if (onOpenMarkdownFile && /\.md$/i.test(file.name)) {
      onOpenMarkdownFile({ file, author: item.author, createdAt: item.createdAt })
      return
    }
    const previewKind = attachmentPreviewKind(file)
    if (previewKind === 'image' || (previewKind === 'text' && /\.md$/i.test(file.name))) setPreviewId(file.attachmentId)
    else setModalPreview(file)
  }
  const renderList = (tabKey: 'files' | 'images', label: string) => {
    const filtered = items.filter(item => (attachmentPreviewKind(item.attachment) === 'image') === (tabKey === 'images'))
    if (!busy && !error && !filtered.length) {
      return <Typography.Text type="secondary" className="meeting-attachment-empty">
        {before !== undefined ? `当前已加载内容中暂无${label}，可继续加载更早附件。` : `此交流范围还没有${label}`}
      </Typography.Text>
    }
    if (kind === 'images' && tabKey === 'images') {
      return <div className="meeting-image-grid">
        {filtered.map(item => <AttachmentContent key={item.attachment.attachmentId} file={item.attachment}>{() => <div className="meeting-image-tile">
          <button type="button" className="meeting-image-tile-preview" aria-label={`预览 ${item.attachment.name}`} title={`${item.attachment.name} · ${item.author}`}
            onClick={() => setPreviewId(item.attachment.attachmentId)}>
            <img src={attachmentUrl(meetingId, item.attachment.attachmentId, true)} alt={item.attachment.name} loading="lazy" />
          </button>
          <Tooltip placement="topRight" title="跳转原消息">
            <Button type="text" size="small" className="meeting-image-tile-locate" aria-label={`定位 ${item.attachment.name} 所在消息`}
              icon={<AimOutlined />} onClick={() => { void onLocate(item.messageId).then(() => onClose?.()).catch(() => setError('原消息暂时无法定位，请重试。')) }} />
          </Tooltip>
        </div>}</AttachmentContent>)}
      </div>
    }
    if (kind === 'files' && tabKey === 'files') {
      return <div className="meeting-file-list">
        {filtered.map(item => {
          const ext = fileExtension(item.attachment.name)
          const hasTextSnippet = attachmentPreviewKind(item.attachment) === 'text' || isTextAttachment(item.attachment.name)
          return <AttachmentContent key={item.attachment.attachmentId} file={item.attachment}>{() => <article className="meeting-file-row">
            <button type="button" className="meeting-file-main" onClick={() => openFilePreview(item)}>
              <span className={`meeting-file-badge ${fileBadgeTone(ext)}`} aria-hidden="true">{ext}</span>
              <span className="meeting-file-info">
                <span className="meeting-file-name" title={item.attachment.name}>{item.attachment.name}</span>
                {hasTextSnippet && <CompactFileSnippet url={attachmentUrl(meetingId, item.attachment.attachmentId, true)} size={item.attachment.sizeBytes} />}
                <span className="meeting-file-sub">{sizeLabel(item.attachment.sizeBytes)} · {item.author} · {formatShortTime(item.createdAt)}</span>
              </span>
            </button>
            <div className="meeting-file-actions">
              <Tooltip placement="topRight" title="下载">
                <Button type="text" size="small" aria-label={`下载 ${item.attachment.name}`} icon={<DownloadOutlined />}
                  href={attachmentUrl(meetingId, item.attachment.attachmentId)} download={item.attachment.name} />
              </Tooltip>
              <Tooltip placement="topRight" title="跳转原消息">
                <Button type="text" size="small" aria-label={`定位 ${item.attachment.name} 所在消息`} icon={<AimOutlined />}
                  onClick={() => { void onLocate(item.messageId).then(() => onClose?.()).catch(() => setError('原消息暂时无法定位，请重试。')) }} />
              </Tooltip>
            </div>
          </article>}</AttachmentContent>
        })}
      </div>
    }
    return <>{filtered.map(item => <article className="meeting-attachment-row" key={item.attachment.attachmentId}>
      <AttachmentLinks compact meetingId={meetingId} attachments={[item.attachment]} onOpenViewer={setPreviewId} />
      <div className="meeting-attachment-meta">
        <Typography.Text type="secondary">{item.author} · {item.createdAt.toLocaleString()}</Typography.Text>
        <Button type="link" size="small" onClick={() => { void onLocate(item.messageId).then(() => onClose?.()).catch(() => setError('原消息暂时无法定位，请重试。')) }}>跳转原消息</Button>
      </div>
    </article>)}</>
  }
  return <div className="meeting-attachment-panel">
    {error && <FeedbackNotice type="error" title={error} action={<Button size="small" onClick={() => reload()}>重试</Button>} />}
    {kind ? renderList(kind, kind === 'images' ? '图片' : '文件') : <Tabs size="small" defaultActiveKey="files" destroyOnHidden items={[
      { key: 'files', label: '文件', children: renderList('files', '文件') },
      { key: 'images', label: '图片', children: renderList('images', '图片') },
    ]} />}
    {busy && <div className="meeting-attachment-loading"><Spin size="small" /></div>}
    {before !== undefined && <Button size="small" block loading={busy} onClick={() => reload(before)}>加载更早附件</Button>}
    {previewId && <AttachmentViewer key={previewId} initialId={previewId} meetingId={meetingId} scope={scope} peerParticipantId={peerParticipantId}
      beforeSequence={before} entries={items.map(item => ({ file: item.attachment, author: item.author, sequence: item.sequence }))}
      onAdded={() => onClose?.()} onClose={() => setPreviewId(undefined)} />}
    <Modal open={!!modalPreview} title={modalPreview?.name} footer={modalPreview ? <Button icon={<DownloadOutlined />} href={attachmentUrl(meetingId, modalPreview.attachmentId)} download={modalPreview.name}>下载</Button> : null} destroyOnHidden onCancel={() => setModalPreview(undefined)} width="min(900px, 92vw)">
      {modalPreview && <AttachmentPreview key={modalPreview.attachmentId} file={modalPreview} url={attachmentUrl(meetingId, modalPreview.attachmentId, true)} />}
    </Modal>
  </div>
}
