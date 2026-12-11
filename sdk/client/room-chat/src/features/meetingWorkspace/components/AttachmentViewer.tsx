import { AttachmentContent } from './AttachmentContent'
import { AnnotationDraftContext } from './AnnotationDraftContext'
import { ImageAnnotationEditor } from './ImageAnnotationEditor'
import { useContext, useEffect, useRef, useState } from 'react'
import { Modal } from 'antd'
import { attachmentUrl, listAttachments } from '../api/messageResources'
import type { ChatAttachment } from '../types/realtimeChat'
import AttachmentPreview from './AttachmentPreview'
import { attachmentPreviewKind } from './AttachmentCard'

type ViewerEntry = { file: ChatAttachment; author: string; sequence: number }
type ViewerProps = {
  entries: ViewerEntry[]; initialId: string; meetingId: string; scope: 'public' | 'private'
  peerParticipantId?: string; beforeSequence?: number; onAdded?: () => void; onClose: () => void
}

/** 在指定会议和会话范围内浏览附件，支持加载更早记录及将图片标注结果加入草稿。 */
export function AttachmentViewer({ initialId, entries, scope, meetingId, peerParticipantId, beforeSequence, onAdded, onClose }: ViewerProps) {
  const addDraft = useContext(AnnotationDraftContext)
  const [editing, setEditing] = useState(false)
  const [open, setOpen] = useState(true)
  const [selectedId, setSelectedId] = useState(initialId)
  const [older, setOlder] = useState<ViewerEntry[]>([])
  const [before, setBefore] = useState(beforeSequence)
  const [loading, setLoading] = useState(false)
  const [failed, setFailed] = useState(false)
  const request = useRef<AbortController | undefined>(undefined)
  const combined = [...new Map([...older, ...entries].map(item => [item.file.attachmentId, item])).values()].sort((a, b) => a.sequence - b.sequence)
  const current = combined.find(entry => entry.file.attachmentId === selectedId)
  const images = combined.filter(({ file }) => attachmentPreviewKind(file) === 'image')
  const index = images.findIndex(({ file }) => file.attachmentId === selectedId)
  const strip = useRef<HTMLDivElement>(null)
  useEffect(() => () => request.current?.abort(), [])
  useEffect(() => {
    const item = strip.current?.querySelector<HTMLButtonElement>('[aria-current="true"]')
    if (item && strip.current) strip.current.scrollLeft = item.offsetLeft - (strip.current.clientWidth - item.offsetWidth) / 2
  }, [selectedId])
  if (!current) return null
  const { file, author } = current
  const gallery = index >= 0
  const loadPrevious = async () => {
    if (before === undefined || request.current || (scope === 'private' && !peerParticipantId)) return
    const controller = new AbortController()
    request.current = controller
    setLoading(true); setFailed(false)
    try {
      let cursor: number | undefined = before
      while (cursor !== undefined) {
        const page = await listAttachments(meetingId, { scope, peerParticipantId, beforeSequence: cursor, limit: 50 }, controller.signal)
        if (controller.signal.aborted) return
        const next = page.nextBeforeSequence
        if (next !== undefined && next >= cursor) throw new Error('invalid_attachment_cursor')
        const found = page.items.filter(item => attachmentPreviewKind(item.attachment) === 'image')
          .map(item => ({ file: item.attachment, author: item.author, sequence: item.sequence })).sort((a, b) => a.sequence - b.sequence)
        setBefore(next)
        if (found.length) {
          setOlder(previous => [...found, ...previous])
          setSelectedId(found[found.length - 1].file.attachmentId)
          break
        }
        cursor = next
      }
    } catch { if (!controller.signal.aborted) setFailed(true) }
    finally { if (!controller.signal.aborted) setLoading(false); request.current = undefined }
  }
  const move = (offset: number) => {
    if (loading) return
    const next = images[index + offset]
    if (next) setSelectedId(next.file.attachmentId)
    else if (offset < 0) void loadPrevious()
  }
  const source = author + ' · ' + (scope === 'private' ? '私聊' : '公屏')
  const url = (item: ChatAttachment) => attachmentUrl(meetingId, item.attachmentId, true)
  // Keep the dialog mounted through its exit so Ant Design can restore focus to the opener.
  const close = () => setOpen(false)
  return <AttachmentContent key={file.attachmentId} file={file}>{() => editing && gallery && addDraft ? <ImageAnnotationEditor name={file.name} url={url(file)}
    onCancel={() => setEditing(false)} onAdd={newFile => {
      if (!addDraft(newFile)) return false
      onAdded?.(); onClose()
      return true
    }} /> : <Modal open={open} centered={!gallery} closable={false} footer={null} onCancel={close} afterClose={onClose}
    className={gallery ? 'conversation-gallery' : 'conversation-reader'} width={gallery ? '100%' : 'min(1080px, calc(100% - 18px))'}
    modalRender={modal => <div onKeyDown={event => {
      if (!gallery) return
      if (event.key === 'ArrowLeft') { event.preventDefault(); move(-1) }
      if (event.key === 'ArrowRight') { event.preventDefault(); move(1) }
    }}>{modal}</div>}
    title={<div className="attachment-viewer-heading"><div><strong>{file.name}</strong><small>{source}</small></div>
      {gallery && addDraft && <button type="button" onClick={() => setEditing(true)}>批注</button>}
      <a href={attachmentUrl(meetingId, file.attachmentId)} download={file.name}>下载</a>
      <button type="button" aria-label="关闭预览" onClick={close}>×</button></div>}>
    <div className="attachment-viewer-center">
      <AttachmentPreview key={selectedId} file={file} url={url(file)} />
      {gallery && <>
        <button className="gallery-step gallery-prev" aria-label="上一张图片" disabled={loading || (index === 0 && before === undefined)} onClick={() => move(-1)}>‹</button>
        <button className="gallery-step gallery-next" aria-label="下一张图片" disabled={loading || index === images.length - 1} onClick={() => move(1)}>›</button>
        <div className="gallery-position" aria-live="polite">{failed ? <button onClick={() => void loadPrevious()}>加载失败，重试</button> : loading ? '正在加载更早图片…' : <>{before !== undefined && '已加载 '}{index + 1} / {images.length}</>}</div>
        <div ref={strip} className="gallery-strip">{images.map(({ file: item }) => <button key={item.attachmentId}
          aria-label={`查看 ${item.name}`} aria-current={item.attachmentId === selectedId} disabled={loading} onClick={() => setSelectedId(item.attachmentId)}>
          <AttachmentContent file={item}>{src => <img src={src} loading="lazy" alt="" />}</AttachmentContent>
        </button>)}</div>
      </>}
    </div>
  </Modal>}</AttachmentContent>
}
