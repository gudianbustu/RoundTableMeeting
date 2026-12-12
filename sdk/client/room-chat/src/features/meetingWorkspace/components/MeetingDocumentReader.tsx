import { FeedbackNotice } from '@/FeedbackNotice'
import { useEffect, useRef, useState, type KeyboardEvent, type PointerEvent } from 'react'
import { Button, Modal, Spin } from 'antd'
import { ArrowLeftOutlined, CloseOutlined, DownloadOutlined, ExpandOutlined, FullscreenExitOutlined, FullscreenOutlined } from '@ant-design/icons'
import type { SceneClient } from '@roundtable/scene-sdk'
import { loadAttachment } from '../api/messageResources'
import type { ChatAttachment, ChatMessage } from '../types/realtimeChat'
import { MessageBody } from './MessageBody'
import TextAttachmentPreview from './TextAttachmentPreview'

const READER_MODAL_MIN_WIDTH = 560
const READER_MODAL_AUTO_MAX_WIDTH = 1680
const readerModalWidthKey = 'rtm-reader-modal-width-v1'
function computeReaderModalBounds(viewportWidth: number) {
  const margin = viewportWidth <= 640 ? 16 : 48
  const max = Math.max(320, viewportWidth - margin)
  const min = Math.min(READER_MODAL_MIN_WIDTH, max)
  const preferred = Math.round(viewportWidth * 0.8)
  const fallback = Math.min(max, Math.max(min, Math.min(READER_MODAL_AUTO_MAX_WIDTH, preferred)))
  return { min, max, fallback }
}

export type ReaderTarget = {kind: 'message'; message: ChatMessage}
  | {kind: 'markdownFile'; file: ChatAttachment; author?: string; createdAt?: Date}

export function MeetingDocumentReader({ client, target, expanded, onExpand, onClose, onBack }: {
  client: SceneClient; target: ReaderTarget; expanded: boolean; onExpand: (value: boolean) => void
  onClose: () => void; onBack: () => void
}) {
  const [fullscreen, setFullscreen] = useState(false)
  const [viewportWidth, setViewportWidth] = useState(() => typeof window !== 'undefined' ? window.innerWidth : 1280)
  useEffect(() => {
    if (typeof window === 'undefined') return
    const sync = () => setViewportWidth(window.innerWidth)
    window.addEventListener('resize', sync)
    return () => window.removeEventListener('resize', sync)
  }, [])
  const readerModalBounds = computeReaderModalBounds(viewportWidth)
  const [readerModalCustomWidth, setReaderModalCustomWidth] = useState<number>()
  const widthEdited = useRef(false)
  useEffect(() => {
    let active = true
    void client.localStore.getItem(readerModalWidthKey).then(raw => {
      const width = Number(raw)
      if (active && !widthEdited.current && Number.isSafeInteger(width) && width >= READER_MODAL_MIN_WIDTH)
        setReaderModalCustomWidth(width)
    }).catch(() => {})
    return () => { active = false }
  }, [client])
  const [resizingReaderModal, setResizingReaderModal] = useState(false)
  const modalDrag = useRef<{ pointer: number; edge: 'left' | 'right'; startX: number; startWidth: number; lastWidth?: number } | undefined>(undefined)
  const clampReaderModalWidth = (value: number) => Math.max(readerModalBounds.min, Math.min(readerModalBounds.max, Math.round(value)))
  const activeReaderModalWidth = readerModalCustomWidth !== undefined ? clampReaderModalWidth(readerModalCustomWidth) : readerModalBounds.fallback
  const saveReaderModalWidth = (value: number) => {
    const next = clampReaderModalWidth(value)
    setReaderModalCustomWidth(next)
    widthEdited.current = true
    void client.localStore.setItem(readerModalWidthKey, String(next)).catch(() => {})
  }
  const resetReaderModalWidth = () => {
    setReaderModalCustomWidth(undefined)
    widthEdited.current = true
    void client.localStore.removeItem(readerModalWidthKey).catch(() => {})
  }
  const startModalResize = (edge: 'left' | 'right', event: PointerEvent<HTMLDivElement>) => {
    if (!event.isPrimary || event.button !== 0 || fullscreen) return
    event.currentTarget.setPointerCapture(event.pointerId)
    modalDrag.current = { pointer: event.pointerId, edge, startX: event.clientX, startWidth: activeReaderModalWidth }
    setResizingReaderModal(true)
  }
  const moveModalResize = (event: PointerEvent<HTMLDivElement>) => {
    const active = modalDrag.current
    if (active?.pointer !== event.pointerId) return
    const delta = active.edge === 'right' ? (event.clientX - active.startX) * 2 : (active.startX - event.clientX) * 2
    active.lastWidth = clampReaderModalWidth(active.startWidth + delta)
    setReaderModalCustomWidth(active.lastWidth)
  }
  const finishModalResize = () => {
    if (modalDrag.current?.lastWidth !== undefined) saveReaderModalWidth(modalDrag.current.lastWidth)
    modalDrag.current = undefined
    setResizingReaderModal(false)
  }
  const keydownModalResize = (event: KeyboardEvent<HTMLDivElement>) => {
    const map: Record<string, number> = {
      ArrowLeft: activeReaderModalWidth - 32,
      ArrowRight: activeReaderModalWidth + 32,
      Home: readerModalBounds.min,
      End: readerModalBounds.max,
    }
    if (!Object.hasOwn(map, event.key)) return
    event.preventDefault()
    saveReaderModalWidth(map[event.key])
  }
  const [resource, setResource] = useState<{id: string; url?: string; error?: string}>()
  const id = target.kind === 'markdownFile' ? target.file.attachmentId : undefined
  useEffect(() => {
    if (!id) return
    let active = true
    void loadAttachment(client, id).then(url => {
      if (active) setResource({id, url})
    }, reason => { if (active) setResource({id, error: String(reason)}) })
    return () => { active = false }
  }, [client, id])
  const loaded = resource?.id === id ? resource : undefined
  const title = target.kind === 'message' ? target.message.author.displayName : target.file.name
  const date = target.kind === 'message' ? target.message.createdAt : target.createdAt
  const content = target.kind === 'message'
    ? <MessageBody diagrams cards messageId={target.message.messageId} content={target.message.content} mentions={target.message.mentions}/>
    : loaded?.url ? <TextAttachmentPreview markdown url={loaded.url} sizeBytes={target.file.sizeBytes}/>
    : loaded?.error ? <FeedbackNotice type="error" title={loaded.error}/> : <Spin/>
  const document = <article><header><strong>{title}</strong>{date && <time dateTime={date.toISOString()}>
    {target.kind === 'markdownFile' && target.author && target.author + ' · '}{date.toLocaleString('zh-CN')}
  </time>}</header>{content}</article>
  const download = loaded?.url && target.kind === 'markdownFile' &&
    <Button type="text" aria-label={'下载 ' + title} href={loaded.url} download={title} icon={<DownloadOutlined/>}/>
  const collapse = () => { setFullscreen(false); onExpand(false) }
  return <aside className="meeting-document-reader" aria-label="文档阅读">
    <header><Button type="text" aria-label="返回侧边栏" icon={<ArrowLeftOutlined/>} onClick={onBack}/>
      <strong>文档阅读</strong><Button type="text" aria-label="放大阅读" icon={<ExpandOutlined/>} onClick={() => onExpand(true)}/>
      {download}<Button type="text" aria-label="关闭右侧面板" icon={<CloseOutlined/>} onClick={onClose}/></header>
    {expanded ? <p>文档已在宽屏弹窗中打开</p> : document}
    <Modal open={expanded} onCancel={collapse} footer={null} centered destroyOnHidden closable={false}
      width={fullscreen ? '100vw' : activeReaderModalWidth} className={'meeting-document-modal' + (resizingReaderModal ? ' is-resizing' : '') + (fullscreen ? ' is-fullscreen' : '')}
      title={<header><strong>{title}</strong>{download}<Button type="text" aria-label={fullscreen ? '退出全屏' : '全屏阅读'}
        icon={fullscreen ? <FullscreenExitOutlined/> : <FullscreenOutlined/>} onClick={() => setFullscreen(!fullscreen)}/>
        <Button type="text" aria-label="退出放大阅读" icon={<CloseOutlined/>} onClick={collapse}/></header>}>
        {!fullscreen && viewportWidth > 640 && <>
          <div className="meeting-document-modal-resizer is-left" role="separator" aria-orientation="vertical" aria-label="调整阅读弹窗宽度"
            aria-valuemin={readerModalBounds.min} aria-valuemax={readerModalBounds.max} aria-valuenow={activeReaderModalWidth} tabIndex={0}
            title="拖动调整弹窗宽度，双击恢复默认"
            onPointerDown={event => startModalResize('left', event)} onPointerMove={moveModalResize} onPointerUp={finishModalResize}
            onPointerCancel={finishModalResize} onLostPointerCapture={finishModalResize} onKeyDown={keydownModalResize}
            onDoubleClick={resetReaderModalWidth} />
          <div className="meeting-document-modal-resizer is-right" aria-hidden="true"
            title="拖动调整弹窗宽度，双击恢复默认"
            onPointerDown={event => startModalResize('right', event)} onPointerMove={moveModalResize} onPointerUp={finishModalResize}
            onPointerCancel={finishModalResize} onLostPointerCapture={finishModalResize}
            onDoubleClick={resetReaderModalWidth} />
        </>}
      {expanded && document}
    </Modal>
  </aside>
}
