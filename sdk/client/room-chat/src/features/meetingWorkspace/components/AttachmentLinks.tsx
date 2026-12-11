import { AttachmentContent } from './AttachmentContent'
import { useState } from 'react'
import { Button, Modal } from 'antd'
import { DownloadOutlined } from '@ant-design/icons'
import { attachmentUrl } from '../api/messageResources'
import type { ChatAttachment } from '../types/realtimeChat'
import AttachmentPreview from './AttachmentPreview'
import AttachmentCard, { attachmentPreviewKind } from './AttachmentCard'

/** 将消息中的附件渲染为可打开的卡片，并协调外部查看器、Markdown 阅读或内联预览。 */
export function AttachmentLinks({ meetingId, attachments, onOpenViewer, onOpenMarkdownFile, compact = false }: { compact?: boolean; meetingId: string; attachments: ChatAttachment[]; onOpenViewer?: (id: string) => void; onOpenMarkdownFile?: (file: ChatAttachment) => void }) {
  const [preview, setPreview] = useState<ChatAttachment>()
  const renderCard = (file: ChatAttachment) => <AttachmentContent key={file.attachmentId} file={file}>{() => <AttachmentCard compact={compact} meetingId={meetingId} file={file} onPreview={() => {
    const kind = attachmentPreviewKind(file)
    if (onOpenMarkdownFile && /\.md$/i.test(file.name)) { onOpenMarkdownFile(file); return }
    if (onOpenViewer && (kind === 'image' || (kind === 'text' && /\.md$/i.test(file.name)))) onOpenViewer(file.attachmentId)
    else setPreview(file)
  }} />}</AttachmentContent>
  const images = compact ? attachments.filter(file => attachmentPreviewKind(file) === 'image') : []
  const files = compact ? attachments.filter(file => attachmentPreviewKind(file) !== 'image') : attachments
  return <div className="message-attachments">
    {images.length > 0 && <div className="chat-image-group">{images.map(renderCard)}</div>}
    {files.map(renderCard)}
    <Modal open={!!preview} title={preview?.name} footer={preview ? <Button icon={<DownloadOutlined />} href={attachmentUrl(meetingId, preview.attachmentId)} download={preview.name}>下载</Button> : null} destroyOnHidden onCancel={() => setPreview(undefined)} width="min(900px, 92vw)">
      {preview && <AttachmentPreview key={preview.attachmentId} file={preview} url={attachmentUrl(meetingId, preview.attachmentId, true)} />}
    </Modal>
  </div>
}
