import { PublicAction, type PublicMessageAction } from './publicMessageAction'
export type { PublicMessageAction } from './publicMessageAction'
import { SceneCatalogs, type A2uiCatalogs } from './features/meetingWorkspace/components/A2uiCatalog'
export type { A2uiCatalogs, A2uiCatalog, A2uiReference } from './features/meetingWorkspace/components/A2uiCatalog'
import { meetingTheme } from '../../../../Client/roundtable-scene-ui/meetingTheme'
import { FeedbackNotice } from '@/FeedbackNotice'
import './workspace-base.css'
import { MeetingSidePanel } from '../../../../Client/roundtable-scene-ui/MeetingSidePanel'
import { useImperativeHandle, type Ref, type ReactNode, useSyncExternalStore, useLayoutEffect, useCallback } from 'react'
import { PendingMessage } from './features/meetingWorkspace/components/PendingMessage'
import type { ChatScrollPosition, FailedSubmission } from './features/meetingWorkspace/types/realtimeChat'
import { MeetingDocumentReader, type ReaderTarget } from './features/meetingWorkspace/components/MeetingDocumentReader'
import { useConversationUnread } from './features/meetingWorkspace/chat/useConversationUnread'
import { ChatConnectionStatus } from './features/meetingWorkspace/components/ChatConnectionStatus'
import type { SceneConnectionState } from '@roundtable/scene-sdk'
import { CloseOutlined, FolderOpenOutlined, PictureOutlined, SettingOutlined } from '@ant-design/icons'
import { replyMentionName } from './features/meetingWorkspace/chat/mentionCandidates'
import { AgentActivityBar } from './features/meetingWorkspace/components/AgentActivityBar'
import type { SceneAgentActivity } from '@roundtable/scene-sdk'
import type { AgentActivity } from './features/meetingWorkspace/types/realtimeChat'
import { DiscussionModeControl } from './features/meetingWorkspace/components/DiscussionModeControl'
import { MentionNotificationSettings } from './features/meetingWorkspace/components/MentionNotificationSettings'
import { MeetingClient } from './sceneClient'
import { useEffect, useEffectEvent, useMemo, useRef, useState } from 'react'
import { ChatUI } from './ChatUI'
import { Button, Tag, ConfigProvider, Tabs } from 'antd'
import { RoomMembers } from '../../../../Client/roundtable-scene-ui/RoomMembers'
import type { MessageComposerHandle } from './features/meetingWorkspace/components/MessageComposer'
import type { RoomMember, SceneClient } from '@roundtable/scene-sdk'
import { MeetingAttachmentPanel } from './features/meetingWorkspace/components/MeetingAttachmentPanel'
import { AnnotationDraftContext } from './features/meetingWorkspace/components/AnnotationDraftContext'
import { AttachmentUpload, type AttachmentUploadHandle } from './features/meetingWorkspace/components/AttachmentUpload'
import { DraftAttachments } from './features/meetingWorkspace/components/DraftAttachments'
import type { ChatAttachment } from './features/meetingWorkspace/types/realtimeChat'
import { bindMessageLookup, rememberMetadata, type MessageMetadata, clearResources, rememberAttachment, rememberMessage } from './features/meetingWorkspace/api/messageResources'
import type { ChatMessage, SendState } from './features/meetingWorkspace/types/realtimeChat'
import { createUuid } from './shared/utils/createUuid'
import './scene.css'

type WireMessage = { mentions?: ChatMessage['mentions']; originalTextAttachmentId?: string; attachments?: ChatAttachment[]; id: string; sequence: number; content: string; createdAt: string; authorDisplayName: string;
  visibility: 'public' | 'private'; recipient?: string; authorKind: ChatMessage['author']['kind']; authorParticipantId?: string; replyToMessageId?: string }

type ReplyDraft = {messageId: string; author: string; preview: string}
type ConversationSession = {peer?: string; tabs?: string[]; quotes?: Record<string, ReplyDraft | undefined>; positions?: Record<string, ChatScrollPosition>}

export type ChatPanelTab = {
  label: string
  icon?: ReactNode
  content: ReactNode
  openTab?: Ref<() => void>
}

function PublicDiscussion({client, initial, sessionKey, meeting, panelTab}: {panelTab?: ChatPanelTab; meeting: boolean; client: SceneClient; initial: ConversationSession; sessionKey: string}) {
  const [panel, setPanel] = useState<'info' | 'members' | 'files' | 'images' | 'scene'>()
  const [reader, setReader] = useState<ReaderTarget>()
  useImperativeHandle(panelTab?.openTab, () => () => {
    setReader(undefined)
    setPanel('scene')
  }, [])
  const panelOpen = Boolean(reader || panel)
  const [lastPanel, setLastPanel] = useState<{ reader?: ReaderTarget; panel?: typeof panel }>()
  if (panelOpen && (lastPanel?.reader !== reader || lastPanel?.panel !== panel)) {
    setLastPanel({ reader, panel })
  }
  const shownReader = reader ?? lastPanel?.reader
  const shownTab = panel ?? lastPanel?.panel
  const panelClosed = () => { if (!panelOpen) setLastPanel(undefined) }
  const [expanded, setExpanded] = useState(false)
  const openMessage = (message: ChatMessage, expand: boolean) => {
    setReader({kind: 'message', message})
    setExpanded(expand)
  }
  const openMarkdown = (entry: {file: ChatAttachment; author?: string; createdAt?: Date}) => {
    setReader({kind: 'markdownFile', ...entry})
    setExpanded(false)
  }
  const [readingWidth, setReadingWidth] = useState<number>()
  const [roster, setRoster] = useState<RoomMember[]>(client.context.members)
  const composer = useRef<MessageComposerHandle>(null)
  useEffect(() => client.onHeaderClick(target => {
    if (!meeting) return
    setReader(undefined)
    const tab = target === 'title' ? 'info' : 'members'
    setPanel(current => current === tab ? undefined : tab)
  }), [client])
  useEffect(() => {
    let active = true
    let revision = 0
    async function refresh() {
      const requested = ++revision
      try {
        const result = await client.room('members')
        if (active && revision === requested) setRoster(result.members)
      } catch (error) {
        if (active && revision === requested) reportError(String(error))
      }
    }
    const unsubscribe = client.onMembersChanged(refresh)
    void refresh()
    return () => { active = false; unsubscribe() }
  }, [client])
  const [messages, setMessages] = useState<ChatMessage[]>([])
  const [peer, setPeer] = useState(meeting ? initial.peer : undefined)
  const [drafts, setDrafts] = useState<Record<string,string>>({})
  const [tabs, setTabs] = useState<string[]>(initial.tabs ?? [])
  const draftKey = peer ?? 'public'
  const upload = useRef<AttachmentUploadHandle>(null)
  const [fileDrafts, setFileDrafts] = useState<Record<string,ChatAttachment[]>>({})
  const files = fileDrafts[draftKey] ?? []
  const setFiles = (value: ChatAttachment[]) => setFileDrafts(old => ({...old, [draftKey]:value}))
  const [quotes, setQuotes] = useState<Record<string, ReplyDraft | undefined>>(initial.quotes ?? {})
  const quote = quotes[draftKey]
  const setQuote = (message?: ChatMessage) => setQuotes(old => ({...old, [draftKey]: message && {
    messageId: message.messageId, author: message.author.displayName, preview: message.content.slice(0, 120),
  }}))
  const scrollPositions = useRef(new Map(Object.entries(initial.positions ?? {})))
  const saveConversation = useEffectEvent(() => {
    const state: ConversationSession = {peer, tabs, quotes, positions: Object.fromEntries(scrollPositions.current)}
    void client.sessionStore.setItem(sessionKey, JSON.stringify(state)).catch(reason => reportError(String(reason)))
  })
  useEffect(() => { saveConversation() }, [client, sessionKey, peer, tabs, quotes])
  const draft = drafts[draftKey] ?? ''
  const storedDraftKey = JSON.stringify(['draft', client.context.meetingId, client.context.participantId, draftKey])
  useEffect(() => {
    let active = true
    void client.sessionStore.getItem(storedDraftKey).then(value => {
      if (active && value !== null) setDrafts(old => Object.hasOwn(old, draftKey) ? old : {...old, [draftKey]:value})
    }).catch(reason => { if (active) reportError(String(reason)) })
    return () => { active = false }
  }, [client, storedDraftKey, draftKey])
  const setDraft = (value: string) => {
    setDrafts(old => ({...old, [draftKey]:value}))
    const saved = value ? client.sessionStore.setItem(storedDraftKey, value) : client.sessionStore.removeItem(storedDraftKey)
    void saved.catch(reason => reportError(String(reason)))
  }
  const selectPeer = (id?:string) => {
    setReader(undefined)
    if (!meeting && id) return
    if (id) setTabs(old => old.includes(id) ? old : [...old,id])
    setPeer(id)
  }
  const [attempts, setAttempts] = useState<Record<string, {submission: FailedSubmission; status: SendState} | undefined>>({})
  const attempt = attempts[draftKey]
  const status = attempt?.status ?? 'idle'
  const updateAttempt = (submission: FailedSubmission, status: SendState) =>
    setAttempts(previous => ({...previous, [draftKey]: {submission, status}}))
  const reportError = useCallback((title: string) => {
    void client.feedback.toast({type: 'error', text: title}).catch(console.error)
  }, [client])
  const [connection, setConnection] = useState<SceneConnectionState>('connecting')
  const [historyError, setHistoryError] = useState('')
  const reloadHistory = useRef<() => void>(() => {})
  const [loading, setLoading] = useState(true)
  const uploaded = useRef(new WeakMap<ChatAttachment, string>())
  const busy = useRef(false)
  const activeUpload = useRef<AbortController | undefined>(undefined)
  const roomSwitchWarning = useEffectEvent(() => {
    saveConversation()
    if (activeUpload.current && !activeUpload.current.signal.aborted)
      return '有附件正在上传。切换房间会取消上传，这条消息不会发送。'
    const unsent = Object.entries(fileDrafts).some(([scope, attachments]) => {
      const attempt = attempts[scope]
      if (attempt?.status === 'sending' || attempt?.status === 'pending_confirmation')
        return attachments.some(file => !attempt.submission.localAttachments?.includes(file))
      return attachments.length > 0
    })
    if (unsent) return '切换房间会移除待发送附件，文字草稿会保留。'
  })
  useEffect(() => client.onBeforeRoomSwitch(() => roomSwitchWarning()), [client])
  useLayoutEffect(() => () => activeUpload.current?.abort(), [draftKey])
  const {meetingId, participantId} = client.context
  const members = roster
  const timelineMessages = useMemo(() => {
    const byId = new Map(roster.map(member => [member.participantId, member]))
    return messages.filter(message => peer
      ? message.visibility === 'private' && (message.author.participantId === peer || message.recipient?.participantId === peer)
      : message.visibility !== 'private').map(message => {
      const author = message.author.participantId && byId.get(message.author.participantId)
      const recipient = message.recipient && byId.get(message.recipient.participantId)
      return {
        ...message,
        author: author ? { ...message.author, displayName: author.displayName, avatarUrl: author.avatarUrl, avatarColorSlot: author.avatarColorSlot } : message.author,
        recipient: recipient && message.recipient ? { ...message.recipient, displayName: recipient.displayName } : message.recipient,
      }
    })
  }, [messages, peer, roster])

  const [directory, setDirectory] = useState<MessageMetadata[]>([])
  const [hasEarlier, setHasEarlier] = useState(false)
  const [focus, setFocus] = useState({id:'', revision:0})
  const loadEarlier = useRef<() => Promise<boolean>>(async () => false)
  const loadedIds = useRef(new Set<string>())
  const indexCursor = useRef<string | undefined>(undefined)
  const [initialSequence, setInitialSequence] = useState<number>()
  const latestIndexedSequence = useRef(0)
  const unread = useConversationUnread(client, meeting ? directory : messages, draftKey, initialSequence, reportError)
  const updateUnreadPosition = unread.positionChanged
  const lastDisplayedId = timelineMessages.at(-1)?.messageId
  useEffect(() => {
    if (loading || !unread.bottom || !lastDisplayedId) return
    const markRead = () => {
      if (document.hidden || scrollPositions.current.get(draftKey)?.atBottom === false) return
      void client.action('markConversationRead', {messageId: lastDisplayedId})
        .catch(reason => reportError(String(reason)))
    }
    markRead()
    document.addEventListener('visibilitychange', markRead)
    return () => document.removeEventListener('visibilitychange', markRead)
  }, [client, draftKey, lastDisplayedId, loading, reportError, unread.bottom])
  const rememberPosition = useCallback((position: ChatScrollPosition) => {
    scrollPositions.current.set(draftKey, position)
    updateUnreadPosition(position)
  }, [draftKey, updateUnreadPosition])
  const tabLabel = (key: string, label: string) => {
    const count = unread.count(key)
    return <>{label}{count > 0 && <span className="conversation-unread" aria-label={count + ' 条未读'}> {count}</span>}</>
  }
  const [activity, setActivity] = useState<SceneAgentActivity[]>([])
  useEffect(() => client.onAgentActivity(setActivity, reason => reportError(reason.message)), [client])
  const processing: Record<string,AgentActivity> = {}
  const participants = members.filter(m => m.membershipState === 'joined').map(member => ({...member, isCurrentUser: member.participantId === participantId}))
  const mentions = useMemo(() => new Map(members
    .filter(m => m.membershipState === 'joined' && m.participantId !== participantId)
    .map(m => [m.participantId, () => composer.current?.mention(m.displayName, m.participantId)] as const)),
  [members, participantId])
  const peerName = members.find(member => member.participantId === peer)?.displayName ?? '对方'
  const peerLeft = !!peer && !participants.some(m => m.participantId === peer)
  const memberActivity: Record<string,AgentActivity> = {}
  const rank = (a: SceneAgentActivity) => a.transfer ? 3 : a.state === 'working' ? 2 : a.state === 'processing' ? 1 : 0
  for (const a of [...activity].sort((left,right) => rank(left) - rank(right))) {
    const privateChat = a.scope === 'private'
    if (privateChat ? !a.recipients?.includes(participantId) || !a.recipients.includes(a.member) : a.recipients != null) continue
    if (!participants.some(m => m.participantId === a.member && m.online)) continue
    if (a.state !== 'working' && a.state !== 'processing' && a.state !== 'awaiting_wakeup' && a.state !== 'standby') continue
    const display: AgentActivity = {
      meetingId, participantId:a.member, activeTaskId:a.eventId ?? undefined, state:a.state,
      activityText:a.text || (a.state === 'processing' ? privateChat ? '正在处理私聊消息…' : '正在处理公开消息…' : undefined),
      scope:a.scope, peerParticipantId:privateChat ? participantId : undefined,
      expiresAt:a.expiresAt ? new Date(a.expiresAt) : undefined, revision:a.version, changedAt:new Date()
    }
    memberActivity[a.member] = display
    if (peer ? privateChat && a.member === peer : !privateChat) processing[a.member] = display
  }

  function metadata(row: Omit<WireMessage,'content'>): MessageMetadata {
      const author = members.find(m => m.participantId === row.authorParticipantId)
      return { messageId: row.id, meetingId, sequence: row.sequence,
        createdAt: new Date(row.createdAt), author: { participantId: row.authorParticipantId, displayName: author?.displayName ?? row.authorDisplayName,
          avatarUrl: author?.avatarUrl, avatarColorSlot: author?.avatarColorSlot,
          kind: row.authorKind }, attachments: row.attachments, originalTextAttachmentId: row.originalTextAttachmentId, mentions: row.mentions ?? [], visibility: row.visibility,
        recipient: row.recipient ? { participantId: row.recipient, displayName: members.find(m => m.participantId === row.recipient)?.displayName ?? '' } : undefined }
  }
  function convert(row: WireMessage): ChatMessage {
    return {...metadata(row), content:row.content, replyToMessageId:row.replyToMessageId}
  }
  function receive(rows: WireMessage[]) {
    const converted = rows.map(convert)
    for (const message of converted) {
      rememberMessage(message)
      loadedIds.current.add(message.messageId)
    }
    setMessages(previous => {
      const merged = new Map(previous.map(message => [message.messageId, message]))
      for (const message of converted) merged.set(message.messageId, message)
      return [...merged.values()].sort((a,b) => a.sequence - b.sequence)
    })
  }

  useEffect(() => {
    bindMessageLookup(async id => convert(await client.action<WireMessage>('historyMessage',{id})))
    return clearResources
  }, [client])

  useEffect(() => {
    type Page = {items: WireMessage[]; hasMore: boolean}
    let active = true
    const anchor = scrollPositions.current.get(draftKey)?.messageId
    let oldest: string | undefined
    let newest: string | undefined
    let earlier = false
    let running = false
    let again = false
    let previous: Promise<boolean> | undefined
    setMessages([])
    loadedIds.current.clear()
    setLoading(true)
    setHasEarlier(false)
    async function older() {
      if (!active || !earlier || !oldest) return false
      const page = await client.action<Page>('historyPage',{peer,before:oldest})
      if (!active) return false
      receive(page.items)
      oldest = page.items[0]?.id
      earlier = page.hasMore
      setHasEarlier(earlier)
      return page.items.length > 0
    }
    loadEarlier.current = () => previous ??= older().finally(() => { previous = undefined })
    async function refresh() {
      if (running) { again = true; return }
      running = true
      try {
        do {
          again = false
          let more: boolean
          do {
            const page: Page = await client.action<Page>('historyPage',{peer,after:newest})
            if (!active) return
            more = !!newest && page.hasMore
            if (!newest) { oldest = page.items[0]?.id; earlier = page.hasMore; setHasEarlier(earlier) }
            receive(page.items)
            if (!meeting) setInitialSequence(previous => previous ?? page.items.at(-1)?.sequence ?? 0)
            newest = page.items.at(-1)?.id ?? newest
          } while (more)
          while (anchor && !loadedIds.current.has(anchor) && earlier) {
            if (!await older()) break
          }
          if (meeting) do {
            const page = await client.action<{items: Omit<WireMessage,'content'>[]; hasMore:boolean}>('historyIndex',{after:indexCursor.current})
            if (!active) return
            const rows = page.items.map(metadata)
            rows.forEach(rememberMetadata)
            if (rows.length) {
              setDirectory(old => [...old, ...rows])
              const peers = rows.filter(m => m.visibility === 'private').map(m => m.author.participantId === participantId
                ? m.recipient?.participantId : m.author.participantId).filter((id): id is string => !!id)
              if (peers.length) setTabs(old => [...new Set([...old,...peers])])
              latestIndexedSequence.current = Math.max(latestIndexedSequence.current, ...rows.map(row => row.sequence))
              indexCursor.current = rows.at(-1)?.messageId
            }
            more = page.hasMore
          } while (more)
          const through = latestIndexedSequence.current
          setInitialSequence(previous => previous ?? through)
          setHistoryError('')
        } while (active && again)
      } catch (reason) { if (active) setHistoryError(String(reason)) }
      finally { running = false; if (active) setLoading(false) }
    }
    reloadHistory.current = refresh
    const unsubscribe = client.onEvent(event => { if (event.name === 'message.appended') void refresh() })
    const unsubscribeState = client.onConnectionStateChanged(state => {
      setConnection(state)
      if (state === 'connected') void refresh()
    })
    return () => { active = false; unsubscribeState(); unsubscribe() }
  }, [client, peer])

  function matchesDraft(submission: FailedSubmission) {
    return submission.content === draft.normalize('NFC').trim() && submission.replyToMessageId === quote?.messageId &&
      files.length === submission.localAttachments?.length &&
      files.every((file, index) => file.attachmentId === submission.localAttachments?.[index].attachmentId)
  }
  function finishSubmission(submission: FailedSubmission, message: WireMessage) {
    receive([message])
    setAttempts(previous => ({...previous, [draftKey]:undefined}))
    if (matchesDraft(submission)) {
      setQuote()
      setDraft('')
      setFiles([])
    }
  }
  async function confirmSubmission(submission: FailedSubmission) {
    try {
      const result = await client.action<{message?: WireMessage}>('submissionResult', {submissionId:submission.clientSubmissionId})
      if (result.message) {
        finishSubmission(submission, result.message)
      } else updateAttempt({...submission,errorCode:'submission_not_saved'}, 'failed')
    } catch (reason) {
      reportError(String(reason))
      updateAttempt(submission, 'pending_confirmation')
    }
  }
  async function send(retry?: FailedSubmission, candidates: FailedSubmission['candidates'] = []) {
    if (peerLeft || busy.current) return
    const submission: FailedSubmission = retry ?? (attempt && matchesDraft(attempt.submission) ? attempt.submission : {
      clientSubmissionId:createUuid(), content:draft.normalize('NFC').trim(), candidates, localAttachments:files,
      attachmentIds:files.map(file => file.attachmentId), recipientParticipantId:peer,
      replyToMessageId:quote?.messageId, visibility:peer ? 'private' : 'public'
    })
    if (!submission.content && !submission.localAttachments?.length) return
    busy.current = true
    updateAttempt(submission, 'sending')
    const transfer = new AbortController()
    activeUpload.current = transfer
    let uploading = true
    try {
      const ids: string[] = []
      for (const file of submission.localAttachments ?? []) {
        const savedId = uploaded.current.get(file)
        if (savedId) { ids.push(savedId); continue }
        if (!file.localPreviewFile) throw new Error('附件草稿已失效，请重新选择。')
        const response = await client.binary('upload', {body:file.localPreviewFile, signal:transfer.signal,
          parameters:{name:file.name, uploadRequestId:file.attachmentId}})
        if (response.status !== 200) throw new Error('附件上传失败：' + file.name)
        const saved: ChatAttachment = await new Response(response.body).json()
        rememberAttachment(meetingId, saved.attachmentId, file.localPreviewFile)
        uploaded.current.set(file, saved.attachmentId)
        ids.push(saved.attachmentId)
      }
      transfer.signal.throwIfAborted()
      activeUpload.current = undefined
      uploading = false
      const message = await client.action<WireMessage>('send', {content:submission.content, recipient:submission.recipientParticipantId,
        submissionId:submission.clientSubmissionId, candidates:submission.candidates, attachmentIds:ids, replyToMessageId:submission.replyToMessageId})
      finishSubmission(submission, message)
    } catch (reason) {
      if (!transfer.signal.aborted) reportError(String(reason))
      if (uploading) updateAttempt({...submission, uploadFailed:true}, 'failed')
      else await confirmSubmission(submission)
    }
    finally { activeUpload.current = undefined; busy.current = false }
  }

  async function locate(id: string) {
    const previous = loadEarlier.current
    while (!loadedIds.current.has(id)) {
      if (!await previous() || previous !== loadEarlier.current) throw new Error('找不到当前会话的消息。')
    }
    setFocus(old => ({id, revision:old.revision + 1}))
  }
  return <AnnotationDraftContext.Provider value={file => upload.current?.addFiles([file]) ?? false}><section className="scoped-chat"><ChatUI privateChat={!!peer} readingWidth={readingWidth} conversationKey={draftKey}
      header={<>
<ChatConnectionStatus connection={connection} history={loading ? 'loading' : 'caughtUp'}
      error={connection === 'connected' ? historyError : undefined}
      onRetry={() => { if (connection === 'connected') reloadHistory.current(); else void client.reconnect().catch(reason => setHistoryError(String(reason))) }}/>
    {tabs.length > 0 && <Tabs className="conversation-tabs" aria-label="会话" type="editable-card" hideAdd activeKey={peer ?? 'public'}
      onChange={id => selectPeer(id === 'public' ? undefined : id)}
      onEdit={(id, action) => { if (action === 'remove') {setTabs(old => old.filter(item => item !== id)); if (peer === id) setPeer(undefined)} }}
      items={[{key:'public',label:tabLabel('public','公开讨论'),closable:false}, ...tabs.map(id => ({key:id,label:<span className="private-tab-name">{tabLabel(id,members.find(m => m.participantId === id)?.displayName ?? '已离场成员')}</span>}))]}/>}
    {peer && <div className="composer-context-toolbar"><span>私聊 · 仅你与{peerName}可见</span></div>}
      </>}
      activity={<>
<div aria-live="polite" className="chat-message-notifications">
      {(meeting ? ['public', ...members.filter(member => member.participantId !== participantId).map(member => member.participantId)] : [])
        .filter(key => key !== draftKey && unread.count(key) > 0)
        .map(key => <Button key={key} size="small" onClick={() => selectPeer(key === 'public' ? undefined : key)}>
          {tabLabel(key, key === 'public' ? '公开讨论有新消息' :
            (members.find(m => m.participantId === key)?.displayName ?? '参与者') + '发来新私聊')}
        </Button>)}
    </div>
    <AgentActivityBar participants={participants} agentActivities={processing} peerId={peer}/>
      </>}
      timeline={{
        onWidthChange: meeting ? setReadingWidth : undefined,
        pendingMessage: attempt && <PendingMessage key={attempt.submission.clientSubmissionId}
      submission={attempt.submission} attachments={attempt.submission.localAttachments ?? []} status={attempt.status}
      readOnly={peerLeft} author={{...members.find(member => member.participantId === participantId), kind:'human',
        displayName:members.find(member => member.participantId === participantId)?.displayName ?? '我'}}
      onRetry={() => status === 'pending_confirmation' || peerLeft ? confirmSubmission(attempt.submission) : send(attempt.submission)}/>,
        onReadInPanel: message => openMessage(message, false),
        onReadExpanded: message => openMessage(message, true),
        onReadMarkdownFile: openMarkdown,
        scrollPosition: scrollPositions.current.get(draftKey),
        onScrollPositionChanged: rememberPosition,
        onPrivateChat: meeting ? selectPeer : undefined,
        mentionAuthor: peer ? undefined : id => mentions.get(id),
        messages: timelineMessages,
        hasEarlierMessages: hasEarlier,
        focusMessageId: focus.id,
        focusRevision: focus.revision,
        loading: loading,
        canReply: !peerLeft && !busy.current,
        onLocate: locate,
        onReply: message => {
        setQuote(message)
        const name = message.author.kind === 'system' ? undefined : replyMentionName(message.author.participantId,draft,participants,!peer)
        if (name) composer.current?.mention(name)
        else composer.current?.focus?.()
      },
        onLoadEarlier: () => { void loadEarlier.current().catch(reason => reportError(String(reason))) },
        newMessageCount: unread.count(draftKey),
        onNewMessageClick: () => {},
        currentParticipantId: participantId
      }} composer={{
        publicChat: meeting && !peer,
        hasAttachments: files.length > 0,
        onCancelReply: quote ? () => setQuote() : undefined,
        attachments: <>{quote && <div className="message-reply-context">
        <Tag>回复 {quote.author}</Tag><span>{quote.preview || '附件消息'}</span>
        <Button type="text" size="small" aria-label="取消回复" title="取消回复" icon={<CloseOutlined/>}
          disabled={status === 'sending'} onClick={() => setQuote()}/>
      </div>}<DraftAttachments attachments={files} disabled={status === 'sending'} onChange={setFiles}/></>,
        tools: <AttachmentUpload iconOnly uploadRef={upload} attachments={files} disabled={peerLeft || status === 'sending'} onChange={setFiles}/>,
        onFiles: selected => upload.current?.addFiles(selected),
        composerRef: composer,
        disabled: peerLeft,
        placeholder: peerLeft ? "对方已离场" : peer ? `发给${peerName}…` : "发到公开讨论…",
        value: draft,
        send: status,
        participants: participants,
        onChange: setDraft,
        onSend: candidates => send(undefined, candidates)
      }}/>{(meeting || !!shownReader) && <MeetingSidePanel store={client.localStore} extraTabs={[
      ...(panelTab ? [{id:'scene' as const,label:panelTab.label,icon:panelTab.icon}] : []),
      {id:'files',label:'文件',icon:<FolderOpenOutlined/>},
      {id:'images',label:'图片',icon:<PictureOutlined/>},
      {id:'info',label:'设置',icon:<SettingOutlined/>},
    ]} open={panelOpen} onClosed={panelClosed} reader={!!shownReader} tab={shownTab}
    online={participants.filter(m => m.online).length} total={participants.length} onTab={setPanel}
    onClose={() => {setReader(undefined); setPanel(undefined)}}>
    {shownReader ? <MeetingDocumentReader client={client} target={shownReader} expanded={expanded}
      onExpand={setExpanded} onBack={() => {setReader(undefined); setPanel(panel ?? 'members')}}
      onClose={() => {setReader(undefined); setPanel(undefined)}}/>
    : shownTab === 'scene' ? panelTab?.content
    : shownTab === 'info' ? <div className="meeting-settings">
      <section><h3>会议设置</h3><DiscussionModeControl/></section>
      <section><h3>个人设置</h3><MentionNotificationSettings/></section>
    </div>
    : shownTab === 'files' || shownTab === 'images' ? <MeetingAttachmentPanel key={draftKey} kind={shownTab}
      meetingId={meetingId} scope={peer ? 'private' : 'public'} onOpenMarkdownFile={openMarkdown}
      peerParticipantId={peer} onLocate={locate} onClose={() => setPanel(undefined)}/>
    : <RoomMembers client={client} members={roster} refresh={async () => setRoster((await client.room('members')).members)} onError={reportError}
        agentActivities={memberActivity} onPrivateChat={m => selectPeer(m.participantId)} onMention={m => composer.current?.mention(m.displayName, m.participantId)}/>}</MeetingSidePanel>}</section></AnnotationDraftContext.Provider>
}

export function RoomPublicChat({client: scene, meeting = false, catalogs, publicMessageAction, panelTab}: {
  client: SceneClient; meeting?: boolean; catalogs?: A2uiCatalogs; publicMessageAction?: PublicMessageAction; panelTab?: ChatPanelTab
}) {
  const client = useMemo<SceneClient>(() => ({
    ...scene,
    get appearance() { return scene.appearance },
    notifications: {
      enabled: () => scene.room('chatNotificationPreference'),
      setEnabled: enabled => scene.room('chatNotificationPreference', {enabled}),
    },
    action: (name, input) => scene.action(name === 'discussion' || name === 'setDiscussion' ? name : 'chat_' + name, input),
    binary: (name, options) => scene.binary('chat_' + name, options),
  }), [scene])
  const sessionKey = JSON.stringify(['conversations', client.context.meetingId, client.context.participantId])
  const [initial, setInitial] = useState<ConversationSession>()
  const [loadError, setLoadError] = useState('')
  useEffect(() => {
    let active = true
    void client.sessionStore.getItem(sessionKey).then(saved => {
      if (active) setInitial(saved ? JSON.parse(saved) : {})
    }).catch(reason => { if (active) { setLoadError(String(reason)); setInitial({}) } })
    return () => { active = false }
  }, [client, sessionKey])
  const appearance = useSyncExternalStore(client.onAppearanceChanged, () => client.appearance)
  useLayoutEffect(() => {
    const root = document.documentElement
    root.style.colorScheme = appearance.mode
    root.dataset.appearanceMode = appearance.mode
    for (const [name, value] of Object.entries(appearance.colors)) root.style.setProperty('--rt-' + name, value)
  }, [appearance])
  const catalogMap = useMemo(() => catalogs ?? new Map(), [catalogs])
  return <ConfigProvider theme={meetingTheme(appearance)}><PublicAction.Provider value={publicMessageAction}><SceneCatalogs.Provider value={catalogMap}><MeetingClient.Provider value={client}>{loadError && <FeedbackNotice type="error" title={loadError}/>}{initial && <PublicDiscussion panelTab={panelTab} meeting={meeting} client={client} initial={initial} sessionKey={sessionKey}/>}</MeetingClient.Provider></SceneCatalogs.Provider></PublicAction.Provider></ConfigProvider>
}
