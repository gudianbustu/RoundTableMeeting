import { AvatarImage } from '../../../../../../../Client/roundtable-scene-ui/AvatarImage'
import { ReadingPane } from './ReadingPane'
import './WorkspaceMessages.css'
import { RobotOutlined, InfoCircleOutlined, DownOutlined, UpOutlined, ReadOutlined, ExpandOutlined } from '@ant-design/icons'
import { MessageBody } from './MessageBody'
import type { ReactNode } from 'react'
import { PublicAction } from '@/publicMessageAction'
import { memo, useContext, useMemo, useCallback, useEffect, useLayoutEffect, useRef, useState } from 'react'
import { copyText } from '@/shared/utils/copyText'
import { useMeetingClient } from '@/sceneClient'
import { useMessageHold } from './useMessageHold'
import { createPortal } from 'react-dom'
import { Button, Empty, Tag, Typography } from 'antd'
import type { ChatAttachment, ChatMessage, ChatScrollPosition } from '../types/realtimeChat'
import { getMessage } from '../api/messageResources'
import { OriginalMessageText } from './OriginalMessageText'
import { ConversationAttachmentViewer } from './ConversationAttachmentViewer'
import { AttachmentLinks } from './AttachmentLinks'

function ReplyQuote({ meetingId, id, loaded, onLocate }: {
  meetingId: string; id: string; loaded?: ChatMessage; onLocate?: (id: string) => Promise<void>
}) {
  const [fetched, setFetched] = useState<ChatMessage>()
  const [unavailable, setUnavailable] = useState(false)
  useEffect(() => {
    if (loaded) return
    const controller = new AbortController()
    getMessage(meetingId, id, controller.signal).then(original => {
      if (!controller.signal.aborted) setFetched(original)
    }).catch(() => { if (!controller.signal.aborted) setUnavailable(true) })
    return () => controller.abort()
  }, [meetingId, id, loaded])
  const original = loaded ?? fetched
  const excerpt = original?.content.trim() || original?.attachments?.map(file => file.name).join('、') || ''
  const preview = excerpt.match(/^.{1,96}/su)?.[0] ?? ''
  const label = original ? `回复 ${original.author.displayName} · ${preview || '原消息'}${preview.length < excerpt.length ? '…' : ''}` : unavailable ? '引用的原消息暂不可用' : '正在读取引用…'
  return <button type="button" className="message-quote" title={original ? '定位到原消息' : undefined}
    disabled={!original || !onLocate} onClick={() => { void onLocate?.(id).catch(() => setUnavailable(true)) }}>
    {unavailable && original ? '暂时无法定位 · ' : ''}{label}
  </button>
}

function captureVisibleAnchor(element: HTMLElement): ChatScrollPosition {
  const top = element.getBoundingClientRect().top
  const rows = element.querySelectorAll<HTMLElement>('[data-message-id]')
  let low = 0
  let high = rows.length
  while (low < high) {
    const middle = Math.floor((low + high) / 2)
    if (rows[middle].getBoundingClientRect().bottom <= top) low = middle + 1
    else high = middle
  }
  const first = rows[low]
  return { atBottom: false, messageId: first?.dataset.messageId, offset: first ? first.getBoundingClientRect().top - top : 0 }
}

const GROUP_WINDOW_MS = 5 * 60 * 1000
const ARRIVAL_DURATION_MS = 220
const ARRIVAL_EASING = 'cubic-bezier(0.22, 1, 0.36, 1)'

function measureOuterHeight(row: HTMLElement) {
  const style = getComputedStyle(row)
  return row.offsetHeight + (parseFloat(style.marginTop) || 0) + (parseFloat(style.marginBottom) || 0)
}

function getCurrentTranslateY(element: HTMLElement) {
  const transform = getComputedStyle(element).transform
  if (!transform || transform === 'none') return 0
  if (typeof DOMMatrixReadOnly !== 'undefined') return new DOMMatrixReadOnly(transform).m42
  const match = transform.match(/matrix\([^,]+,[^,]+,[^,]+,[^,]+,[^,]+,\s*([^)]+)\)/)
  return match ? parseFloat(match[1]) || 0 : 0
}

/** 判断当前消息是否应与前一条消息合并展示（同一作者且在 5 分钟时间窗内）。 */
export function isGroupedWithPrevious(previous: ChatMessage | undefined, current: ChatMessage) {
  if (!previous || current.replyToMessageId) return false
  if ((previous.visibility ?? 'public') !== (current.visibility ?? 'public')) return false
  if (previous.author.kind !== current.author.kind) return false
  const sameAuthor = previous.author.participantId && current.author.participantId
    ? previous.author.participantId === current.author.participantId
    : previous.author.displayName === current.author.displayName
  if (!sameAuthor) return false
  const delta = current.createdAt.getTime() - previous.createdAt.getTime()
  return delta >= 0 && delta <= GROUP_WINDOW_MS
}

type Props = { mentionAuthor?: (id: string) => (() => void) | undefined; onWidthChange?: (width: number) => void; onLocate?: (id: string) => Promise<void>; pendingMessage?: ReactNode; messages: ChatMessage[]; hasEarlierMessages: boolean; loading: boolean; onLoadEarlier: () => void; newMessageCount: number; onNewMessageClick: () => void; onReply?: (message: ChatMessage) => void; onPrivateChat?: (id: string) => void; onReadInPanel?: (message: ChatMessage) => void; onReadExpanded?: (message: ChatMessage) => void; onReadMarkdownFile?: (entry: { file: ChatAttachment; author?: string; createdAt?: Date }) => void; currentParticipantId?: string; focusMessageId?: string; focusRevision?: number; canReply?: boolean; scrollPosition?: ChatScrollPosition; onScrollPositionChanged?: (position: ChatScrollPosition) => void }
/** 显示有序消息和待发送记录，协调加载更早消息、定位目标消息及打开附件预览。 */
export function MessageTimeline({ mentionAuthor, onWidthChange, onLocate, pendingMessage, messages, hasEarlierMessages, loading, onLoadEarlier, newMessageCount, onNewMessageClick, onReply, onPrivateChat, onReadInPanel, onReadExpanded, onReadMarkdownFile, currentParticipantId, focusMessageId, focusRevision, canReply = true, scrollPosition, onScrollPositionChanged }: Props) {
  const [previewId, setPreviewId] = useState<string>()
  const arrivalTracking = useRef<{ settled: boolean; maxSequence: number; seenIds: Set<string>; hadPending: boolean; pendingStartedAt: number; pendingHeight: number; trackAnim?: Animation }>({
    settled: false, maxSequence: 0, seenIds: new Set(), hadPending: false, pendingStartedAt: 0, pendingHeight: 0,
  })
  const originals = useMemo(() => new Map(messages.map(message => [message.messageId, message])), [messages])
  const scrollRef = useRef<HTMLDivElement>(null)
  const processedFocus = useRef<string | undefined>(undefined)
  const itemsRef = useRef<HTMLDivElement>(null)
  const trackRef = useRef<HTMLDivElement>(null)
  const position = useRef<ChatScrollPosition>(scrollPosition ?? { atBottom: true })
  const restoredTop = useRef<number | undefined>(undefined)
  const jumpTarget = useRef<number | undefined>(undefined)
  const jumpDeadline = useRef<number | undefined>(undefined)
  const cancelArrivalAnimation = useCallback(() => {
    const tracker = arrivalTracking.current
    if (tracker.trackAnim) {
      tracker.trackAnim.cancel()
      tracker.trackAnim = undefined
    }
    if (itemsRef.current) itemsRef.current.style.overflowY = ''
  }, [])
  useEffect(() => () => {
    window.clearTimeout(jumpDeadline.current)
    cancelArrivalAnimation()
  }, [cancelArrivalAnimation])
  const [atBottom, setAtBottom] = useState(scrollPosition?.atBottom ?? true)
  useEffect(() => {
    if (atBottom && newMessageCount > 0) onNewMessageClick()
  }, [atBottom, newMessageCount, onNewMessageClick])
  const capture = useCallback(() => {
    const element = scrollRef.current; if (!element) return
    // A scroll event from restore() may arrive after content has grown.
    // Keep the saved intent until the viewport actually moves independently.
    if (jumpTarget.current === undefined && restoredTop.current === element.scrollTop) return
    restoredTop.current = undefined
    if (jumpTarget.current !== undefined) {
      if (element.scrollTop + 2 < Math.min(jumpTarget.current, element.scrollHeight - element.clientHeight)) return
      jumpTarget.current = undefined
      element.scrollTop = element.scrollHeight
    }
    const bottom = element.scrollHeight - element.scrollTop - element.clientHeight <= 2
    if (bottom) {
      position.current = { atBottom: true }
    } else {
      cancelArrivalAnimation()
      position.current = captureVisibleAnchor(element)
    }
    setAtBottom(bottom); onScrollPositionChanged?.(position.current)
  }, [cancelArrivalAnimation, onScrollPositionChanged])
  const restore = useCallback(() => {
    const element = scrollRef.current; if (!element) return
    if (jumpTarget.current !== undefined) return
    if (position.current.atBottom) element.scrollTop = element.scrollHeight
    else if (position.current.messageId) {
      const row = Array.from(element.querySelectorAll<HTMLElement>('[data-message-id]')).find(item => item.dataset.messageId === position.current.messageId)
      if (row) element.scrollTop += row.getBoundingClientRect().top - element.getBoundingClientRect().top - (position.current.offset ?? 0)
    }
    restoredTop.current = element.scrollTop
  }, [])
  useLayoutEffect(restore, [messages, pendingMessage, restore])
  useLayoutEffect(() => {
    const tracker = arrivalTracking.current
    const hasPending = Boolean(pendingMessage)
    const pendingJustAppeared = hasPending && !tracker.hadPending
    const replacedPending = !hasPending && tracker.hadPending
    tracker.hadPending = hasPending

    if (!tracker.settled) {
      if (messages.length === 0 && loading) return
      tracker.settled = true
      for (const message of messages) {
        tracker.seenIds.add(message.messageId)
        if (message.sequence > tracker.maxSequence) tracker.maxSequence = message.sequence
      }
      return
    }
    const added: string[] = []
    for (const message of messages) {
      if (tracker.seenIds.has(message.messageId)) continue
      tracker.seenIds.add(message.messageId)
      if (message.sequence > tracker.maxSequence) {
        added.push(message.messageId)
        tracker.maxSequence = message.sequence
      }
    }
    if (!pendingJustAppeared && added.length === 0) {
      if (replacedPending) tracker.pendingHeight = 0
      return
    }
    const items = itemsRef.current
    const track = trackRef.current
    if (!items || !track) return
    const reducedMotion = window.matchMedia?.('(prefers-reduced-motion: reduce)').matches
    if (reducedMotion || !position.current.atBottom) {
      if (replacedPending) tracker.pendingHeight = 0
      return
    }

    const startTrackSlide = (startOffset: number, duration: number) => {
      if (typeof track.animate !== 'function' || startOffset <= 0.5 || duration <= 16) return
      if (tracker.trackAnim) {
        tracker.trackAnim.cancel()
        tracker.trackAnim = undefined
      }
      items.style.overflowY = 'clip'
      const anim = track.animate(
        [{ transform: `translateY(${startOffset}px)` }, { transform: 'translateY(0px)' }],
        { duration, easing: ARRIVAL_EASING },
      )
      tracker.trackAnim = anim
      const cleanup = () => {
        if (tracker.trackAnim !== anim) return
        tracker.trackAnim = undefined
        items.style.overflowY = ''
      }
      anim.onfinish = cleanup
      anim.oncancel = cleanup
    }

    const fadeInRow = (row: HTMLElement | null, startOpacity: number, duration: number) => {
      if (!row || typeof row.animate !== 'function' || duration <= 16) return
      row.animate([{ opacity: startOpacity }, { opacity: 1 }], { duration, easing: ARRIVAL_EASING })
    }

    if (pendingJustAppeared) {
      const pendingRow = track.querySelector<HTMLElement>('.message-pending')
      if (pendingRow) {
        const delta = measureOuterHeight(pendingRow)
        const currentOffset = getCurrentTranslateY(track)
        tracker.pendingStartedAt = performance.now()
        tracker.pendingHeight = delta
        startTrackSlide(currentOffset + delta, ARRIVAL_DURATION_MS)
        fadeInRow(pendingRow, 0, ARRIVAL_DURATION_MS)
      }
    }
    if (added.length > 0) {
      const addedRows = added
        .map(id => track.querySelector<HTMLElement>(`[data-message-id="${CSS.escape(id)}"]`))
        .filter((row): row is HTMLElement => row !== null)
      const addedHeight = addedRows.reduce((sum, row) => sum + measureOuterHeight(row), 0)
      const currentOffset = getCurrentTranslateY(track)
      if (replacedPending) {
        const elapsed = performance.now() - tracker.pendingStartedAt
        const remaining = ARRIVAL_DURATION_MS - elapsed
        const heightDiff = addedHeight - tracker.pendingHeight
        tracker.pendingHeight = 0
        const nextOffset = Math.max(0, currentOffset + heightDiff)
        if (nextOffset > 0.5) startTrackSlide(nextOffset, Math.max(80, remaining))
        if (remaining > 16) {
          const startOpacity = Math.min(0.95, Math.max(0, elapsed / ARRIVAL_DURATION_MS))
          for (const row of addedRows) fadeInRow(row, startOpacity, remaining)
        }
      } else {
        startTrackSlide(currentOffset + addedHeight, ARRIVAL_DURATION_MS)
        for (const row of addedRows) fadeInRow(row, 0, ARRIVAL_DURATION_MS)
      }
    }
  }, [messages, pendingMessage, loading])
  useLayoutEffect(() => {
    if (!focusMessageId || processedFocus.current === `${focusMessageId}:${focusRevision}`) return
    const element = scrollRef.current
    const row = Array.from(element?.querySelectorAll<HTMLElement>('[data-message-id]') ?? []).find(item => item.dataset.messageId === focusMessageId)
    if (element && row) {
      jumpTarget.current = undefined
      processedFocus.current = `${focusMessageId}:${focusRevision}`
      position.current = { atBottom: false, messageId: focusMessageId, offset: 0 }; restore(); setAtBottom(false)
      row.focus({ preventScroll: true }); onScrollPositionChanged?.(position.current)
    }
  }, [focusMessageId, focusRevision, messages, restore, onScrollPositionChanged])
  useLayoutEffect(() => {
    const element = scrollRef.current; if (!element) return
    element.addEventListener('scroll', capture, { passive: true })
    const observer = typeof ResizeObserver === 'undefined' ? undefined : new ResizeObserver(restore)
    observer?.observe(element); if (itemsRef.current) observer?.observe(itemsRef.current)
    return () => { element.removeEventListener('scroll', capture); observer?.disconnect() }
  }, [capture, restore])
  const anchorBeforeExpand = useCallback(() => {
    const element = scrollRef.current
    if (!element || !position.current.atBottom) return
    position.current = captureVisibleAnchor(element)
    restoredTop.current = element.scrollTop
    setAtBottom(false)
    onScrollPositionChanged?.(position.current)
  }, [onScrollPositionChanged])
  const interruptJump = () => {
    const element = scrollRef.current
    if (jumpTarget.current === undefined || !element) return
    jumpTarget.current = undefined
    element.scrollTo({ top: element.scrollTop, behavior: 'instant' })
    capture()
  }
  const jumpToLatest = () => {
    const element = scrollRef.current
    if (!element) return
    restoredTop.current = undefined
    const target = element.scrollHeight - element.clientHeight
    const smooth = !window.matchMedia('(prefers-reduced-motion: reduce)').matches
    jumpTarget.current = smooth ? target : undefined
    window.clearTimeout(jumpDeadline.current)
    element.scrollTo({ top: target, behavior: smooth ? 'smooth' : 'instant' })
    if (!smooth) { capture(); return }
    // A layout change can cancel a native animation without a final scroll event.
    jumpDeadline.current = window.setTimeout(() => {
      if (jumpTarget.current === undefined || scrollRef.current !== element) return
      jumpTarget.current = undefined
      element.scrollTo({ top: element.scrollHeight - element.clientHeight, behavior: 'instant' })
      capture()
    }, 1200)
  }
  return <section className="message-timeline">
    {hasEarlierMessages && <div className="message-timeline-toolbar">
      <Button type="text" size="small" loading={loading} onClick={() => { capture(); onLoadEarlier() }}>加载更早消息</Button>
    </div>}
    <ReadingPane onWidthChange={onWidthChange}><div ref={scrollRef} className="message-timeline-scroll" tabIndex={0}
      onWheelCapture={interruptJump} onPointerDownCapture={interruptJump} onKeyDownCapture={interruptJump} role="log" aria-label="会议消息"><div ref={itemsRef} className="message-timeline-items">
      {messages.length === 0 && !pendingMessage
        ? <Empty image={Empty.PRESENTED_IMAGE_SIMPLE} description="还没有消息" />
        : <div ref={trackRef} className="message-timeline-track">
            {messages.map((message, index) => <MessageRow key={message.messageId} message={message}
              mention={canReply && message.visibility !== 'private' && message.author.kind !== 'system' && message.author.participantId && message.author.participantId !== currentParticipantId
                ? mentionAuthor?.(message.author.participantId) : undefined}
              grouped={isGroupedWithPrevious(messages[index - 1], message)}
              quoted={message.replyToMessageId ? originals.get(message.replyToMessageId) : undefined}
              currentParticipantId={currentParticipantId} onReply={canReply ? onReply : undefined}
              onPrivateChat={onPrivateChat} onReadInPanel={onReadInPanel} onReadExpanded={onReadExpanded} onReadMarkdownFile={onReadMarkdownFile} onLocate={onLocate} onPreview={setPreviewId} onBeforeExpand={anchorBeforeExpand} />)}
            {pendingMessage}
          </div>}
    </div></div></ReadingPane>
    {!atBottom && <Button className="timeline-jump-latest" shape="round" size="small" onClick={jumpToLatest}>
      <span aria-hidden="true">↓</span> 最新消息
      {newMessageCount > 0 && <span className="timeline-new-count">{newMessageCount > 999 ? '999+' : newMessageCount}</span>}
    </Button>}
    {previewId && <ConversationAttachmentViewer selectedId={previewId} messages={messages} currentParticipantId={currentParticipantId} hasEarlierMessages={hasEarlierMessages} onSelect={setPreviewId} />}
  </section>
}

const COLLAPSE_THRESHOLD_PX = 420

const MessageRow = memo(function MessageRow({ mention, message, grouped, quoted, currentParticipantId, onReply, onPrivateChat, onReadInPanel, onReadExpanded, onReadMarkdownFile, onLocate, onPreview, onBeforeExpand }:
  Pick<Props, 'currentParticipantId' | 'onReply' | 'onPrivateChat' | 'onReadInPanel' | 'onReadExpanded' | 'onReadMarkdownFile' | 'onLocate'> & {
    mention?: () => void; message: ChatMessage; grouped: boolean; quoted?: ChatMessage; onPreview: (id: string) => void; onBeforeExpand?: () => void
  }) {
  const bodyHostRef = useRef<HTMLDivElement>(null)
  const [collapsible, setCollapsible] = useState(false)
  const [expanded, setExpanded] = useState(false)
  useLayoutEffect(() => {
    const host = bodyHostRef.current
    if (!host || !message.content) { setCollapsible(false); return }
    const measure = () => {
      const fullHeight = host.scrollHeight
      setCollapsible(fullHeight > COLLAPSE_THRESHOLD_PX + 24)
    }
    measure()
    if (typeof ResizeObserver === 'undefined') return
    const observer = new ResizeObserver(measure)
    observer.observe(host)
    return () => observer.disconnect()
  }, [message.content])
  const original = message.originalTextAttachmentId
    ? message.attachments?.find(file => file.attachmentId === message.originalTextAttachmentId) : undefined
  const attachments = original ? message.attachments?.filter(file => file !== original) : message.attachments
  const isCollapsed = collapsible && !expanded
  const [anchor, setAnchor] = useState<ActionPoint>()
  const hold = useMessageHold(setAnchor, mention)
  const copyOriginal = useRef<(() => void) | null>(null)
  const avatar = <AvatarImage src={message.author.avatarUrl} colorSlot={message.author.avatarColorSlot} fallback={message.author.kind === 'agent' ? <RobotOutlined /> : message.author.kind === 'system' ? <InfoCircleOutlined /> : Array.from(message.author.displayName.trim())[0]} />
  return <article {...hold} data-message-id={message.messageId} tabIndex={0}
    className={'message-item message-' + message.author.kind
      + (currentParticipantId && message.author.participantId === currentParticipantId ? ' message-own' : '')
      + (grouped ? ' message-grouped' : '')}>
    {grouped
      ? <span className="chat-author-gutter">
          <time className="message-time message-grouped-time" dateTime={message.createdAt.toISOString()} title={message.createdAt.toLocaleString()}>
            {message.createdAt.toLocaleTimeString('zh-CN', { hour: '2-digit', minute: '2-digit', hour12: false })}
          </time>
        </span>
      : mention
        ? <button type="button" className="chat-author-avatar" aria-label={'@' + message.author.displayName}
            onClick={event => {
              const pointer = (event.nativeEvent as PointerEvent).pointerType
              if (!event.detail || pointer === 'mouse' || (!pointer && matchMedia('(hover: hover)').matches)) mention()
            }}>{avatar}</button>
        : <span className="chat-author-avatar" aria-hidden="true">{avatar}</span>}
    <div className="chat-message-column">
      {!grouped && <header className="message-meta">
        <Typography.Text strong className="message-author">{message.author.displayName}</Typography.Text>
        {message.author.kind !== 'human' && <Tag className="message-kind">{message.author.kind === 'agent' ? 'AI' : '系统'}</Tag>}
        {currentParticipantId && message.author.participantId === currentParticipantId && <span className="message-own-mark">我</span>}
        <time className="message-time" dateTime={message.createdAt.toISOString()} title={message.createdAt.toLocaleString()}>{message.createdAt.toLocaleTimeString('zh-CN', { hour: '2-digit', minute: '2-digit', hour12: false })}</time>
        {message.visibility === 'private' && <Tag color="purple">私聊</Tag>}
      </header>}
      <MessageActions anchor={anchor} close={() => setAnchor(undefined)}
        copyOriginal={original ? () => copyOriginal.current?.() : undefined} message={message} onReply={onReply}
        onPrivateChat={message.author.participantId !== currentParticipantId ? onPrivateChat : undefined}
        onReadInPanel={collapsible ? onReadInPanel : undefined} />
      {message.replyToMessageId && <ReplyQuote key={message.meetingId + message.replyToMessageId} meetingId={message.meetingId} id={message.replyToMessageId} loaded={quoted} onLocate={onLocate} />}
      {message.content && <div className={isCollapsed ? 'message-body-collapsible is-collapsed' : 'message-body-collapsible'}>
        <div ref={bodyHostRef} className="message-body-viewport">
          <MessageBody diagrams cards messageId={message.messageId} content={message.content} mentions={message.mentions} />
        </div>
        {collapsible && <div className="message-collapse-bar">
          <button type="button" className="message-collapse-toggle" onClick={() => { if (!expanded) onBeforeExpand?.(); setExpanded(open => !open) }}>
            {expanded ? <><UpOutlined aria-hidden="true" /><span>收起</span></> : <><DownOutlined aria-hidden="true" /><span>展开全部</span></>}
          </button>
          {onReadInPanel && <button type="button" className="message-collapse-toggle" onClick={() => onReadInPanel(message)}>
            <ReadOutlined aria-hidden="true" /><span>在右侧栏阅读</span>
          </button>}
          {onReadExpanded && <button type="button" className="message-collapse-toggle" onClick={() => onReadExpanded(message)}>
            <ExpandOutlined aria-hidden="true" /><span>放大阅读</span>
          </button>}
        </div>}
      </div>}
      {original && <OriginalMessageText copyRef={copyOriginal} key={original.attachmentId} meetingId={message.meetingId} source={original} />}
      {!!attachments?.length && <AttachmentLinks compact meetingId={message.meetingId} attachments={attachments} onOpenViewer={onPreview}
        onOpenMarkdownFile={onReadMarkdownFile ? file => onReadMarkdownFile({ file, author: message.author.displayName, createdAt: message.createdAt }) : undefined} />}
    </div>
  </article>
})

type ActionPoint = { x: number; y: number }

function TouchActions({ anchor, close, children }: { anchor: ActionPoint; close: () => void; children: ReactNode }) {
  const ref = useRef<HTMLDivElement>(null)
  useLayoutEffect(() => {
    const bar = ref.current!
    const gap = 8
    const { width, height } = bar.getBoundingClientRect()
    const left = Math.min(anchor.x - width / 2, window.innerWidth - width - gap)
    const above = anchor.y - height - gap
    const top = above >= gap ? above : Math.min(anchor.y + gap, window.innerHeight - height - gap)
    bar.style.left = Math.max(gap, left) + 'px'
    bar.style.top = Math.max(gap, top) + 'px'

    const outside = (event: Event) => {
      if (!bar.contains(event.target as Node)) close()
    }
    const escape = (event: KeyboardEvent) => { if (event.key === 'Escape') close() }
    document.addEventListener('pointerdown', outside, true)
    document.addEventListener('scroll', outside, true)
    document.addEventListener('keydown', escape)
    window.addEventListener('resize', close)
    return () => {
      document.removeEventListener('pointerdown', outside, true)
      document.removeEventListener('scroll', outside, true)
      document.removeEventListener('keydown', escape)
      window.removeEventListener('resize', close)
    }
  }, [anchor, close])
  return createPortal(<div ref={ref} className="message-touch-actions" role="group" aria-label="消息操作">
    {children}
  </div>, document.body)
}

function MessageActions({ anchor, close, copyOriginal, message, onReply, onPrivateChat, onReadInPanel }: Pick<Props, 'onReply' | 'onPrivateChat' | 'onReadInPanel'> & {
  message: ChatMessage; anchor?: ActionPoint; close: () => void; copyOriginal?: () => void
}) {
  const client = useMeetingClient()
  async function copy() {
    if (copyOriginal) return copyOriginal()
    try {
      await copyText(message.content)
    } catch {
      void client.feedback.toast({ type: 'error', text: '复制失败，请检查剪贴板权限。' })
      return
    }
    void client.feedback.toast({ type: 'success', text: '已复制消息' })
  }
  const authorId = message.author.participantId
  const action = useContext(PublicAction)
  const items = [
    ...(message.content || copyOriginal ? [{ key: 'copy', label: '复制消息', onClick: copy }] : []),
    ...(action && message.visibility === 'public' && message.content ? [{
      key:'scene', label:action.label, onClick:()=>action.run({messageId:message.messageId,content:message.content})
    }] : []),
    ...(onReply ? [{ key: 'reply', label: '回复', onClick: () => onReply(message) }] : []),
    ...(authorId && onPrivateChat ? [{ key: 'private', label: '私聊', onClick: () => onPrivateChat(authorId) }] : []),
    ...(onReadInPanel ? [{ key: 'read', label: '侧栏阅读', onClick: () => onReadInPanel(message) }] : []),
  ]
  if (!items.length) return null
  if (anchor) return <TouchActions anchor={anchor} close={close}>
    {items.map(item => <Button type="text" key={item.key}
      onClick={() => { close(); item.onClick() }}>{item.label}</Button>)}
  </TouchActions>
  return <span className="message-inline-actions" role="group" aria-label={message.author.displayName + '的快捷操作'}>
    {items.map(item => <Button key={item.key} size="small" type="text" onClick={item.onClick}>{item.label}</Button>)}
  </span>
}
