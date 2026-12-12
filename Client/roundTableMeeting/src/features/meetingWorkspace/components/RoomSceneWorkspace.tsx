import { FeedbackNotice } from '@/shared/FeedbackNotice'
import { SceneLoadingIndicator } from './SceneLoadingIndicator'
import { accessSceneStorage } from './sceneLocalStore'
import { useAppearance } from '@/app/theme/appearance'
import { showFeedback } from '@/shared/feedback'
import { displayDesktopNotice, notificationPreference } from '../api/desktopNotification'
import { useAuthentication } from '@/features/authentication'
import { sceneBrowserCapabilities } from './sceneBrowserCapabilities'
import { buildAgentInvitePrompt } from '../invitePrompts'
import { usePromptLanguage } from '../usePromptLanguage'
import { copyText } from '@/shared/utils/copyText'
import { HubConnectionBuilder } from '@microsoft/signalr'
import { matchPath, useBlocker, useNavigate } from 'react-router-dom'
import { createPortal } from 'react-dom'
import { useEffect, useLayoutEffect, useRef, useState, type RefObject } from 'react'
import { createSceneDocument, type SceneContext, type SceneConnectionState } from '@roundtable/scene-sdk'
import { Modal, Select } from 'antd'
import { MeetingNicknameDialog } from './MeetingNicknameDialog'
import { getMeetingInvitation } from '../api/getMeetingInvitation'
import { getMeetingDetails } from '../api/getMeetingDetails'
import type { MeetingDetails } from '../types/meetingWorkspace'

type Status = { id: string | null; generation: string; scenes: { id: string; name: string }[] }
const documentSource = createSceneDocument()

async function request(url: string, options?: RequestInit) {
  const response = await fetch(url, { credentials: 'same-origin', cache: 'no-store', ...options })
  if (!response.ok) throw Error((await response.json().catch(() => null))?.detail ?? `场景请求失败 (${response.status})`)
  return response
}

const sessionValues = new Map<string, string>()

function SceneFrame({ base, id, generation, context, frameRef, onLeaveMeeting }: { onLeaveMeeting: () => void; frameRef: RefObject<HTMLIFrameElement | null>; base: string; id: string; generation: string; context: SceneContext }) {
  const { palette, mode, colors } = useAppearance()
  const [visible, setVisible] = useState(false)
  const navigate = useNavigate()
  const { state: account } = useAuthentication()
  const { language } = usePromptLanguage()
  const [modal, modalContext] = Modal.useModal()
  const [editing, setEditing] = useState<{name:string; meetingName:string}>()
  const [source, setSource] = useState('')
  const [percent, setPercent] = useState<number>()
  const [error, setError] = useState('')
  const storagePrefix = account.status === 'authenticated'
    ? 'roundtable.scene.' + JSON.stringify([account.user.userId, id]) + ':' : undefined
  const storageChannel = useRef<BroadcastChannel | null>(null)
  useEffect(() => {
    if (!storagePrefix) return
    const channel = new BroadcastChannel(storagePrefix)
    storageChannel.current = channel
    channel.onmessage = event => {
      if (typeof event.data === 'string') port.current?.postMessage({kind: 'localStoreChanged', key: event.data})
    }
    return () => { storageChannel.current = null; channel.close() }
  }, [storagePrefix])
  const switchGuard = useRef(false)
  const blocker = useBlocker(({ currentLocation, nextLocation }) => {
    const target = matchPath('/meetings/:id', nextLocation.pathname)?.params.id
    return switchGuard.current && Boolean(target && target !== context.meetingId && currentLocation.pathname !== nextLocation.pathname)
  })
  useEffect(() => {
    if (blocker.state !== 'blocked') return
    if (!port.current || !switchGuard.current) { blocker.proceed(); return }
    const reply = new MessageChannel()
    let dialog: ReturnType<typeof modal.confirm> | undefined
    let active = true
    reply.port1.onmessage = async ({ data }) => {
      if (!active) return
      if (typeof data === 'string' && data.trim()) {
        dialog = modal.confirm({
          title: '切换房间？', content: data, okText: '切换房间', cancelText: '留在当前房间',
          autoFocusButton: 'cancel', closable: true,
        })
        const confirmed = await dialog
        if (!active) return
        if (!confirmed) { blocker.reset(); return }
      }
      blocker.proceed()
    }
    const targetRoomId = matchPath('/meetings/:id', blocker.location.pathname)?.params.id
    port.current.postMessage({ kind: 'beforeRoomSwitch', targetRoomId }, [reply.port2])
    return () => { active = false; reply.port1.close(); dialog?.destroy() }
  }, [blocker, modal])
  const cancelTransfers = useRef<() => void>(() => {})
  const capabilities = useRef<ReturnType<typeof sceneBrowserCapabilities> | null>(null)
  const connectionState = useRef<SceneConnectionState>('connecting')
  const reconnect = useRef<() => Promise<void>>(async () => { throw Error('连接尚未就绪') })
  const port = useRef<MessagePort | null>(null)
  useEffect(() => {
    port.current?.postMessage({ kind: 'appearance', appearance: { palette, mode, colors } })
  }, [palette, mode, colors])
  useEffect(() => {
    const abort = new AbortController()
    void request(`${base}/${id}/client`, { signal: abort.signal, cache: 'no-cache' }).then(async response => {
      const total = Number(response.headers.get('X-Scene-Script-Bytes'))
      if (!response.body || !Number.isSafeInteger(total) || total <= 0) return response.text()
      const reader = response.body.getReader()
      const decoder = new TextDecoder()
      const parts: string[] = []
      let received = 0
      setPercent(0)
      try {
        while (true) {
          const { value, done } = await reader.read()
          if (done) break
          received += value.byteLength
          parts.push(decoder.decode(value, { stream: true }))
          setPercent(Math.min(100, Math.floor(received / total * 100)))
        }
        parts.push(decoder.decode())
        return parts.join('')
      } finally { reader.releaseLock() }
    }).then(script => { if (!abort.signal.aborted) setSource(script) })
      .catch(e => { if (!abort.signal.aborted) setError(String(e)) })
    const click = (event: Event) => {
      const { meetingId, target } = (event as CustomEvent).detail
      if (meetingId === context.meetingId) port.current?.postMessage({ kind: 'header', target })
    }
    window.addEventListener('roundtable:room-header-click', click)
    return () => { abort.abort(); window.removeEventListener('roundtable:room-header-click', click); cancelTransfers.current(); capabilities.current?.dispose(); port.current?.close() }
  }, [base, id, context.meetingId])
  useEffect(() => {
    const query = new URLSearchParams({ room: context.meetingId, generation })
    const hub = new HubConnectionBuilder().withUrl('/hubs/scene-events?' + query).withAutomaticReconnect().build()
    let closed = false
    let retry: ReturnType<typeof setTimeout>
    function publish(state: SceneConnectionState) {
      if (closed) return
      connectionState.current = state
      port.current?.postMessage({ kind: 'connectionState', state })
    }
    function schedule() {
      if (closed) return
      publish('disconnected')
      clearTimeout(retry)
      retry = setTimeout(() => void start().catch(() => {}), 2000)
    }
    const resync = () => { if (!closed) port.current?.postMessage({ kind: 'activitySync' }) }
    let starting: Promise<void> | undefined
    function membersChanged() {
      if (closed) return
      port.current?.postMessage({ kind: 'membersChanged' })
      window.dispatchEvent(new CustomEvent('roundtable:room-members-changed', { detail: context.meetingId }))
    }
    function ready() {
      publish('connected')
      membersChanged()
      resync()
    }
    function start(): Promise<void> {
      if (starting) return starting
      if (closed || hub.state !== 'Disconnected') return Promise.resolve()
      clearTimeout(retry)
      publish('connecting')
      starting = hub.start().catch(reason => { schedule(); throw reason })
        .finally(() => { starting = undefined })
      return starting
    }
    reconnect.current = start
    hub.onreconnecting(() => publish('reconnecting'))
    hub.on('sceneReady', ready)
    hub.on('membersChanged', membersChanged)
    hub.on('agentActivity', activity => port.current?.postMessage({kind:'agentActivity',activity}))
    hub.on('sceneEvent', event => port.current?.postMessage({ kind: 'sceneEvent', event }))
    hub.onclose(schedule)
    queueMicrotask(() => void start().catch(() => {}))
    return () => { closed = true; clearTimeout(retry); void hub.stop() }
  }, [context.meetingId, generation])
  if (error) return <FeedbackNotice type="error" title={error} />
  const loading = !visible && <SceneLoadingIndicator label={source ? '正在打开场景' : '正在下载场景'} percent={source ? undefined : percent} />
  if (!source) return loading
  return <>{loading}{modalContext}{editing && <MeetingNicknameDialog meetingId={context.meetingId} {...editing} onClose={() => setEditing(undefined)} onSaved={() => setEditing(undefined)} />}<iframe ref={frameRef} className={visible ? 'scene-frame is-visible' : 'scene-frame'} title="当前房间场景" sandbox="allow-scripts allow-downloads" srcDoc={documentSource}
    style={{ border: 0, width: '100%', flex: 1, minHeight: 280, backgroundColor: colors.surface, colorScheme: mode }}
    onLoad={event => {
      switchGuard.current = false
      cancelTransfers.current()
      port.current?.close()
      capabilities.current?.dispose()
      const channel = new MessageChannel()
      const browser = sceneBrowserCapabilities(() => channel.port1.postMessage({kind:'recordingInterrupted'}))
      capabilities.current = browser
      const transfers = new Map<string, AbortController>()
      cancelTransfers.current = () => {
        for (const transfer of transfers.values()) transfer.abort()
        transfers.clear()
      }
      port.current = channel.port1
      channel.port1.onmessage = async ({ data }) => {
        if (data?.kind === 'sceneVisible') { setVisible(true); return }
        if (data?.kind === 'readAsset') {
          try {
            if (typeof data.name !== 'string' || !/^[\w-][\w.-]*$/.test(data.name)) throw Error('无效的场景资源名。')
            const response = await request(`${base}/${id}/assets/${encodeURIComponent(data.name)}`, { cache: 'default' })
            channel.port1.postMessage({ id: data.id, value: await response.blob() })
          } catch (error) { channel.port1.postMessage({ id: data.id, error: String(error) }) }
          return
        }
        if (data?.kind === 'openExternal') {
          try {
            if (typeof data.input !== 'string') throw Error('无效的链接地址。')
            const url = new URL(data.input)
            if (url.protocol !== 'https:' && url.protocol !== 'http:') throw Error('仅允许打开 HTTP(S) 链接。')
            if (!navigator.userActivation.isActive) throw Error('请点击链接以打开新标签页。')
            window.open(url.href, '_blank', 'noopener,noreferrer')
            channel.port1.postMessage({ id: data.id })
          } catch (error) { channel.port1.postMessage({ id: data.id, error: String(error) }) }
          return
        }
        if (data?.kind === 'roomSwitchGuard') {
          switchGuard.current = data.enabled === true
          return
        }
        if (data?.kind === 'sessionStore') {
          try {
            if (!storagePrefix || typeof data.input?.key !== 'string') throw Error('临时存储键无效。')
            const key = storagePrefix + data.input.key
            let value: string | null | undefined
            if (data.name === 'getItem') value = sessionValues.get(key) ?? null
            else if (data.name === 'setItem' && typeof data.input.value === 'string') sessionValues.set(key, data.input.value)
            else if (data.name === 'removeItem') sessionValues.delete(key)
            else throw Error('临时存储操作无效。')
            channel.port1.postMessage({id: data.id, value})
          } catch (error) { channel.port1.postMessage({id: data.id, error: String(error)}) }
          return
        }
        if (data?.kind === 'localStore') {
          try {
            if (!storagePrefix || typeof data.input?.key !== 'string') throw Error('本地存储键无效。')
            const key = storagePrefix + data.input.key
            const broadcast = storageChannel.current
            const result = await accessSceneStorage(key, data.name, data.input)
            if (result.changed) {
              channel.port1.postMessage({kind: 'localStoreChanged', key: data.input.key})
              if (broadcast === storageChannel.current) broadcast?.postMessage(data.input.key)
            }
            channel.port1.postMessage({id: data.id, value: result.value})
          } catch (error) { channel.port1.postMessage({id:data.id, error:String(error)}) }
          return
        }
        if (data?.kind === 'reconnect') {
          try {
            await reconnect.current()
            channel.port1.postMessage({ id: data.id })
          } catch (error) { channel.port1.postMessage({ id: data.id, error: String(error) }) }
          return
        }
        if (data?.kind === 'activities') {
          try {
            const value = await request(base + '/' + generation + '/activities').then(r => r.json())
            channel.port1.postMessage({ id: data.id, value })
          } catch (error) { channel.port1.postMessage({ id: data.id, error: String(error) }) }
          return
        }
        if (data?.kind === 'feedback') {
          try {
            const input = data.input
            let value
            if (data.name === 'system') {
              if (typeof input?.eventId !== 'string' || !input.eventId.trim() ||
                  typeof input.title !== 'string' || !input.title.trim() ||
                  (input.body !== undefined && typeof input.body !== 'string')) throw Error('系统通知需要事件标识和标题。')
              value = account.status === 'authenticated' && await displayDesktopNotice(account.user.userId, {
                id: input.eventId, room: context.meetingId, extensionId: id, title: input.title, body: input.body ?? '',
              }, path => { void navigate(path) })
            } else if (data.name === 'notify') {
              showFeedback('notify', input)
            } else if (data.name === 'toast') {
              showFeedback('toast', {title: input?.text, type: input?.type})
            } else throw Error('提示类型无效。')
            channel.port1.postMessage({id: data.id, value})
          } catch (error) { channel.port1.postMessage({id: data.id, error: String(error)}) }
          return
        }
        if (data?.kind === 'notifications') {
          try {
            if (account.status !== 'authenticated' || !['enabled','setEnabled'].includes(data.name)) throw Error('通知设置不可用。')
            if (data.name === 'setEnabled' && typeof data.input !== 'boolean') throw Error('无效的通知设置。')
            const value = notificationPreference(account.user.userId, id, data.name === 'setEnabled' ? data.input : undefined)
            channel.port1.postMessage({id:data.id, value})
          } catch(error) { channel.port1.postMessage({id:data.id, error:String(error)}) }
          return
        }
        if (['permissions', 'recording'].includes(data?.kind)) {
          try {
            const value = await browser.invoke(data.kind, data.name)
            channel.port1.postMessage({ id: data.id, value })
          } catch (error) { channel.port1.postMessage({ id: data.id, error: String(error) }) }
          return
        }
        if (data?.kind === 'room') {
          try {
            const room = context.meetingId
            let result
            if (data.name === 'chatNotificationPreference') {
              if (account.status !== 'authenticated' || (data.input?.enabled !== undefined && typeof data.input.enabled !== 'boolean'))
                throw Error('无效的提及通知设置。')
              result = notificationPreference(account.user.userId, 'room-chat', data.input?.enabled)
            } else if (data.name === 'members') {
              const [details, online] = await Promise.all([getMeetingDetails(room), request(base + '/online').then(r => r.json() as Promise<{ members: string[]; plugins: string[] }>)])
              result = { members: details.participants.map(m => ({
                participantId: m.participantId, displayName: m.displayName, type: m.type, isCreator: m.isCreator, membershipState: m.membershipState ?? 'joined', online: m.membershipState !== 'left' && online.members.includes(m.participantId),
                inviterDisplayName: m.inviterDisplayName, pluginOnline: m.membershipState !== 'left' && online.plugins.includes(m.participantId), pluginMode: m.pluginMode, pluginSeenAt: m.pluginSeenAt, agentRequest: m.agentRequest,
                avatarUrl: m.avatarUrl, avatarColorSlot: m.avatarColorSlot,
                canLeaveSelf: m.isCurrentUser && details.canLeave === true,
                canRenameSelf: m.membershipState !== 'left' && m.isCurrentUser && m.type === 'human',
                switchTo: m.membershipState !== 'left' && m.canManageAgent && !m.agentRequest && online.plugins.includes(m.participantId)
                  ? (m.pluginMode === 'wake' ? 'next' : m.pluginMode === 'next' ? 'wake' : undefined) : undefined,
                canReplace: m.membershipState !== 'left' && m.type === 'agent' && m.canManageAgent && !online.members.includes(m.participantId),
                canLeave: m.membershipState !== 'left' && online.members.includes(m.participantId) && m.type === 'agent' && m.canManageAgent && !m.agentRequest,
                canRemove: m.membershipState !== 'left' && (details.currentParticipant?.isCreator || m.canManageAgent) && !m.isCreator && !m.isCurrentUser,
              })) }
            } else if (data.name === 'replace') {
              const seat = encodeURIComponent(data.input.participantId)
              const response = await request(base + '/members/' + seat + '/replacement', { method: 'POST' })
              const {ticket} = await response.json()
              const details = await getMeetingInvitation(room)
              const prompt = buildAgentInvitePrompt(new URL('mcp',details.publicSiteUrl ?? location.origin).href,ticket,language)
              modal.info({ title: '顶替离线 Agent', content: <textarea aria-label="顶替提示词" readOnly value={prompt} style={{width:'100%'}} rows={5}/>,
                okText: '复制顶替提示词', onOk: () => copyText(prompt) })
            } else if (data.name === 'leaveSelf') {
              const details = await getMeetingDetails(room)
              if (!details.canLeave || port.current !== channel.port1 || !frameRef.current) throw Error('当前无法退出会议。')
              onLeaveMeeting()
            } else if (data.name === 'renameSelf') {
              const details = await getMeetingDetails(room)
              if (!details.currentParticipant) throw Error('当前成员不存在。')
              setEditing({ name: details.currentParticipant.displayName, meetingName: details.name })
            } else if (data.name === 'wake' || data.name === 'next') {
              const member = (await getMeetingDetails(room)).participants.find(m => m.participantId === data.input?.participantId && m.canManageAgent)
              if (!member) throw Error('无权管理该 Agent。')
              await request('/api/meetings/' + room + '/participants/' + member.participantId + '/control/' + data.name, { method: 'POST' })
            } else if (data.name === 'leave' || data.name === 'remove') {
              const member = (await getMeetingDetails(room)).participants.find(m => m.participantId === data.input?.participantId)
              if (!member) throw Error('成员列表已变化，请重试。')
              const remove = data.name === 'remove'
              if (await modal.confirm({ title: remove ? '确定移除 ' + member.displayName + '？' : '要求 ' + member.displayName + ' 离开房间？',
                okText: '确认', cancelText: '取消', okButtonProps: { danger: remove } })) {
                await request('/api/meetings/' + room + '/participants/' + member.participantId + (remove ? '/remove' : '/control/leave'), {
                  method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify({ operationId: crypto.randomUUID() }),
                })
              }
            } else throw Error('未知成员操作。')
            channel.port1.postMessage({ id: data.id, value: result })
          } catch (e) { channel.port1.postMessage({ id: data.id, error: String(e) }) }
          return
        }
        if (data?.kind === 'cancelBinary') {
          transfers.get(data.id)?.abort()
          return
        }
        if (data?.kind === 'binary') {
          const transfer = new AbortController()
          transfers.set(data.id, transfer)
          try {
            if (typeof data.name !== 'string' || !/^[a-zA-Z0-9_-]+$/.test(data.name)) throw Error('无效的操作名。')
            const { body, parameters, range } = data.input
            const query = new URLSearchParams(parameters)
            const binaryUrl = data.name.startsWith('chat_') ? `/api/rooms/${context.meetingId}/chat/binary/${data.name.slice(5)}`
              : `${base}/${id}/${generation}/binary/${data.name}`
            const response = await request(`${binaryUrl}?${query}`, {
              method: body instanceof Blob ? 'POST' : 'GET', body, signal: transfer.signal,
              headers: range ? { Range: range } : undefined,
            })
            channel.port1.postMessage({ id: data.id, value: { status: response.status,
              body: response.body, contentType: response.headers.get('Content-Type') ?? 'application/octet-stream',
              contentRange: response.headers.get('Content-Range') } }, response.body ? [response.body] : [])
          } catch (e) { channel.port1.postMessage({ id: data.id, error: String(e) }) }
          finally { transfers.delete(data.id) }
          return
        }
        if (data?.kind !== 'action' || typeof data.name !== 'string' || !/^[a-zA-Z0-9_-]+$/.test(data.name)) return
        try {
          const actionUrl = data.name.startsWith('chat_') ? `/api/rooms/${context.meetingId}/chat/${data.name.slice(5)}`
            : `${base}/${id}/${generation}/${data.name}`
          const response = await request(actionUrl, {
            method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify(data.input),
          })
          channel.port1.postMessage({ id: data.id, value: await response.json() })
        } catch (e) { channel.port1.postMessage({ id: data.id, error: String(e) }) }
      }
      event.currentTarget.contentWindow?.postMessage({ module: source, context, state: connectionState.current, appearance: { palette, mode, colors } }, '*', [channel.port2])
    }} /></>
}

export function RoomSceneWorkspace({ meeting, selectorSlot, onLeaveMeeting }: { onLeaveMeeting: () => void; meeting: MeetingDetails; selectorSlot: HTMLElement | null }) {
  const base = `/api/rooms/${meeting.meetingId}/scene`
  const [status, setStatus] = useState<Status>()
  const [error, setError] = useState('')
  const [saving, setSaving] = useState(false)
  const version = useRef(0)
  const frameRef = useRef<HTMLIFrameElement>(null)
  const [displayed, setDisplayed] = useState<Pick<Status, 'id' | 'generation'>>()
  const nextId = status?.id
  const nextGeneration = status?.generation
  useLayoutEffect(() => {
    if (nextId === undefined || nextGeneration === undefined ||
        (displayed?.id === nextId && displayed.generation === nextGeneration)) return
    const next = { id: nextId, generation: nextGeneration }
    const frame = frameRef.current
    if (!frame?.classList.contains('is-visible') || window.matchMedia('(prefers-reduced-motion: reduce)').matches) {
      setDisplayed(next)
      return
    }
    frame.inert = true
    const fade = frame.animate([{ opacity: getComputedStyle(frame).opacity }, { opacity: 0 }],
      { duration: 150, easing: 'ease-in', fill: 'forwards' })
    let current = true
    fade.finished.then(() => { if (current) setDisplayed(next) }, () => {})
    return () => { current = false; fade.cancel(); frame.inert = false }
  }, [nextId, nextGeneration, displayed])
  useEffect(() => {
    const abort = new AbortController()
    const refresh = async () => {
      const seq = ++version.current
      try {
        const next = await (await request(base, { signal: abort.signal })).json()
        if (!abort.signal.aborted && seq === version.current) { setStatus(next); setError('') }
      } catch (e) { if (!abort.signal.aborted && seq === version.current) setError(String(e)) }
    }
    const changed = (event: Event) => {
      if ((event as CustomEvent<string>).detail === meeting.meetingId) void refresh()
    }
    window.addEventListener('roundtable:room-scene-changed', changed)
    window.addEventListener('roundtable:directory-connected', refresh)
    void refresh()
    return () => {
      abort.abort()
      window.removeEventListener('roundtable:room-scene-changed', changed)
      window.removeEventListener('roundtable:directory-connected', refresh)
    }
  }, [base, meeting.meetingId])
  const select = async (id: string) => {
    setSaving(true)
    try {
      await request(base, { method: 'PUT', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify({ id }) })
      window.dispatchEvent(new CustomEvent('roundtable:room-scene-changed', {detail: meeting.meetingId}))
    } catch (e) { setError(String(e)) }
    finally { setSaving(false) }
  }
  const context: SceneContext = {
    meetingId: meeting.meetingId, participantId: meeting.currentParticipant?.participantId ?? '',
    members: meeting.participants.map(({participantId,displayName,type,isCreator,membershipState,avatarUrl,avatarColorSlot}) => ({participantId,displayName,type,isCreator,membershipState: membershipState ?? 'joined',avatarUrl,avatarColorSlot})),
  }
  const sceneName = status?.scenes.find(scene => scene.id === status.id)?.name
  return <>
    {!meeting.currentParticipant?.isCreator && sceneName && selectorSlot &&
      createPortal(<span className="workspace-scene-name">{sceneName}</span>, selectorSlot)}
    {meeting.currentParticipant?.isCreator && status && selectorSlot && createPortal(<Select aria-label="切换场景" value={status.id ?? undefined} placeholder={status.scenes.length ? '选择场景' : '暂无场景'} disabled={saving || !status.scenes.length}
      className="workspace-scene-selector" classNames={{ popup: { root: 'workspace-scene-options' } }}
      styles={{ content: { opacity: 1 } }}
      onChange={select} options={status.scenes.map(s => ({ value: s.id, label: s.name }))} />, selectorSlot)}
    {error && <FeedbackNotice type="error" title={error} />}
    {!error && !status && !displayed && <SceneLoadingIndicator label="正在获取场景" />}
    {displayed?.id && <SceneFrame key={displayed.generation + JSON.stringify(context)} frameRef={frameRef} onLeaveMeeting={onLeaveMeeting} base={base} id={displayed.id} generation={displayed.generation} context={context} />}
  </>
}
