import { feedback } from '@/feedbackTestTools'
import { act, fireEvent, screen, waitFor } from '@testing-library/react'
import { afterEach, expect, it, vi } from 'vitest'
import type { SceneClient, SceneConnectionState, SceneAgentActivity } from '@roundtable/scene-sdk'
import { createRoot } from 'react-dom/client'
import { RoomPublicChat } from '../../../index'

vi.mock('../components/MeetingDocumentReader', () => ({MeetingDocumentReader: () => null}))

function deferred<T>() {
  let resolve!: (value: T) => void
  const promise = new Promise<T>(done => { resolve = done })
  return {promise, resolve}
}

const cleanup: (() => void)[] = []
afterEach(async () => {
  await act(async () => { for (const stop of cleanup.splice(0)) stop() })
  document.body.replaceChildren()
})

function row(content: string, visibility = 'public') {
  return {id: crypto.randomUUID(), sequence: 1, content, visibility, authorKind: 'agent',
    authorParticipantId: 'bob', authorDisplayName: 'Bob', attachments: [], createdAt: new Date().toISOString()}
}

async function workspace(handler?: (name: string, input: any) => unknown, drafts = new Map<string, string>(), meeting = true) {
  let members = [{participantId:'me', displayName:'Alice', type:'human', membershipState:'joined', online:true},
    {participantId:'bob', displayName:'Bob', type:'agent', membershipState:'joined', online:true}]
  const page = {items: [], hasMore: false}
  const action = vi.fn(async (name: string, input: any) => (await handler?.(name, input)) ?? (name === "chat_attachmentLimits" ? {maxFileBytes:1024} : page))
  let connection!: (state: SceneConnectionState) => void
  let event!: (event: {name: string}) => void
  let activity!: (items: SceneAgentActivity[]) => void
  let rosterChanged!: () => void
  let guard!: () => string | undefined
  const unsubscribe = vi.fn()
  const noop = () => () => {}
  const binary = vi.fn(async () => ({status:200, body:new TextEncoder().encode(JSON.stringify({attachmentId:'uploaded'}))}))
  const reconnect = vi.fn(async () => connection('connected'))
  const sessionStore = {
    getItem: async (key: string) => drafts.get(key) ?? null,
    setItem: async (key: string, value: string) => { drafts.set(key, value) },
    removeItem: async (key: string) => { drafts.delete(key) },
  }
  const client = {
    feedback, sessionStore, context:{meetingId:'room', participantId:'me', members}, appearance:{mode:'dark', colors:{}},
    action, binary, reconnect, room: async () => ({members}), onAppearanceChanged:noop, onHeaderClick:noop,
    onBeforeRoomSwitch: (f: typeof guard) => { guard = f; return unsubscribe },
    recording:{onInterrupted:noop}, onEvent:(f: typeof event) => { event=f; return unsubscribe },
    onMembersChanged:(f: () => void) => { rosterChanged = f; return unsubscribe },
    onAgentActivity:(f: typeof activity) => { activity=f; return unsubscribe },
    localStore:{getItem:async () => null, compareExchange:async () => true, subscribe:noop},
    onConnectionStateChanged:(f: typeof connection) => {connection=f; f('connected'); return unsubscribe},
  } as unknown as SceneClient
  const host = document.body.appendChild(document.createElement('section'))
  let unmount!: () => void
  await act(async () => { const root = createRoot(host); root.render(<RoomPublicChat client={client} meeting={meeting}/>); unmount = () => root.unmount() })
  const stop = () => { unmount(); host.remove() }
  cleanup.push(stop)
  return {action, binary, reconnect, host, unsubscribe, guard:() => guard(),
    renameMember:(id: string, name: string) => {
      members = members.map(member => member.participantId === id ? {...member, displayName:name} : member)
      rosterChanged()
    },
    notify:() => event({name:'message.appended'}), connection:(s: SceneConnectionState) => connection(s),
    activity:(items: SceneAgentActivity[]) => activity(items),
    close:async () => { cleanup.splice(cleanup.indexOf(stop),1); await act(async () => stop()) }}
}

it('uses the full sidebar for messages and reserves the reading handle for meetings', async () => {
  const sidebar = await workspace(undefined, undefined, false)
  expect(sidebar.host.querySelector('.message-timeline > .message-timeline-scroll')).toBeInTheDocument()
  expect(sidebar.host.querySelector('.reading-resizer')).toBeNull()
  await sidebar.close()
  const meeting = await workspace()
  expect(meeting.host.querySelector('.reading-pane .reading-resizer')).toBeInTheDocument()
})

function draft(content: string, scope = '发到公开讨论…') {
  fireEvent.change(screen.getByPlaceholderText(scope), {target:{value:content}})
}
function send() { fireEvent.click(screen.getByRole('button', {name:'发送', exact:true})) }

it('reconnects through the SDK, preserves the draft, and discards late history after unmount', async () => {
  const late = deferred<unknown>()
  let pending = false
  const w = await workspace(name => { if (pending && name === 'chat_historyPage') return late.promise })
  draft('留在当前会话')
  await act(async () => w.connection('disconnected' as SceneConnectionState))
  fireEvent.click(screen.getByRole('button', {name:"重新连接"}))
  expect(w.reconnect).toHaveBeenCalledTimes(1)
  expect(screen.getByPlaceholderText('发到公开讨论…')).toHaveValue('留在当前会话')
  pending = true
  act(() => w.notify())
  await w.close()
  await workspace()
  await act(async () => late.resolve({items:[row('旧房间消息')], hasMore:false}))
  expect(w.unsubscribe).toHaveBeenCalled()
  expect(screen.queryByText('旧房间消息')).toBeNull()
})

it('updates the author of an already visible message after the room roster changes', async () => {
  const message = row('改名前已发送')
  const w = await workspace(name => name === 'chat_historyPage' ? {items:[message], hasMore:false} : undefined)
  await screen.findByText('改名前已发送')
  expect(screen.getByText('Bob')).toBeVisible()
  await act(async () => w.renameMember('bob', '新昵称'))
  expect(screen.getByText('新昵称')).toBeVisible()
  expect(screen.queryByText('Bob')).toBeNull()
  expect(screen.getAllByText('改名前已发送')).toHaveLength(1)
})

it('keeps separate drafts and timeline history for public and private conversations', async () => {
  const privateRow = {...row('私聊内容','private'), recipient:'me'}
  await workspace((name, input) => {
    if (name === 'chat_historyIndex') return {items:[privateRow], hasMore:false}
    if (name === 'chat_historyPage' && input.peer) return {items:[privateRow], hasMore:false}
  })
  draft('公开草稿')
  fireEvent.click(screen.getByRole('tab', {name:/Bob/}))
  await screen.findByText('私聊内容')
  draft('私人草稿', '发给Bob…')
  fireEvent.click(screen.getByRole('tab', {name:/公开/}))
  expect(screen.getByPlaceholderText('发到公开讨论…')).toHaveValue('公开草稿')
  expect(screen.queryByText('私聊内容')).toBeNull()
  fireEvent.click(screen.getByRole('tab', {name:/Bob/}))
  expect(screen.getByPlaceholderText('发给Bob…')).toHaveValue('私人草稿')
})

it('shows a pending row and reconciles a lost send receipt without a second submission', async () => {
  const confirm = deferred<unknown>()
  const saved = row('已保存')
  const w = await workspace(name => {
    if (name === 'chat_send') throw Error('lost receipt')
    if (name === 'chat_submissionResult') return confirm.promise
  })
  draft('已保存')
  send()
  await waitFor(() => expect(w.action).toHaveBeenCalledWith('chat_submissionResult',expect.anything()))
  expect(screen.getByLabelText('待发送消息')).toBeInTheDocument()
  await act(async () => confirm.resolve({message:saved}))
  expect(screen.queryByLabelText('待发送消息')).toBeNull()
  expect(screen.getAllByText('已保存')).toHaveLength(1)
  expect(w.action.mock.calls.filter(([name]) => name === 'chat_send')).toHaveLength(1)
})

it('keeps an unknown receipt pending until confirmation and reuses the original id on retry', async () => {
  let attempts = 0
  let checks = 0
  const w = await workspace(name => {
    if (name === 'chat_send') {
      if (++attempts === 1) throw Error('network')
      return row('重试内容')
    }
    if (name === 'chat_submissionResult') {
      if (++checks === 1) throw Error('unavailable')
      return {}
    }
  })
  draft('重试内容')
  send()
  fireEvent.click(await screen.findByRole('button', {name:'发送结果待确认'}))
  fireEvent.click(await screen.findByRole('button', {name:'核对发送结果'}))
  expect(attempts).toBe(1)
  await screen.findByRole('button', {name:'发送失败，查看原因或重试'})
  send()
  await waitFor(() => expect(screen.queryByLabelText('待发送消息')).toBeNull())
  const calls = w.action.mock.calls.filter(([name]) => name === 'chat_send')
  expect(calls).toHaveLength(2)
  expect(calls[1][1].submissionId).toBeTruthy()
  expect(calls[1][1].submissionId).toBe(calls[0][1].submissionId)
})

it('submits only complete attachments and reuses successful uploads on a deliberate retry', async () => {
  const w = await workspace(name => name === 'chat_send' ? row('文件已发送') : undefined)
  const uploaded = (attachmentId: string) => ({status:200, body:new TextEncoder().encode(JSON.stringify({attachmentId}))})
  w.binary.mockResolvedValueOnce(uploaded('first')).mockRejectedValueOnce(Error('upload failed')).mockResolvedValueOnce(uploaded('second'))
  const files = ['first.txt','second.txt'].map(name => new File(['data'],name))
  fireEvent.change(screen.getByLabelText('选择附件'), {target:{files}})
  expect(w.binary).not.toHaveBeenCalled()
  draft('文件已发送')
  send()
  const retry = await screen.findByRole('button', {name:'发送失败，查看原因或重试'})
  expect(w.action.mock.calls.filter(([name]) => name === 'chat_send')).toHaveLength(0)
  fireEvent.click(retry)
  fireEvent.click(await screen.findByRole('button', {name:'重试发送'}))
  await waitFor(() => expect(w.action.mock.calls.filter(([name]) => name === 'chat_send')).toHaveLength(1))
  expect(w.binary).toHaveBeenCalledTimes(3)
  expect(w.guard()).toBeUndefined()
})

it('warns before leaving an active upload and aborts it on unmount without submitting', async () => {
  const w = await workspace()
  let signal: AbortSignal | undefined
  w.binary.mockImplementationOnce((...args: unknown[]) => new Promise((_, reject) => {
    signal = (args[1] as {signal:AbortSignal}).signal
    signal.addEventListener('abort', () => reject(signal!.reason), {once:true})
  }))
  fireEvent.change(screen.getByLabelText('选择附件'), {target:{files:[new File(['data'],'draft.txt')]}})
  send()
  await waitFor(() => expect(signal).toBeDefined())
  expect(w.guard()).toContain('取消上传')
  expect(signal!.aborted).toBe(false)
  await w.close()
  expect(signal!.aborted).toBe(true)
  expect(w.action.mock.calls.some(([name]) => name === 'chat_send')).toBe(false)
})

it('renders processing in the intended conversation and clears it when the SDK reports completion', async () => {
  const w = await workspace()
  const task = {member:'bob', eventId:'task', state:'processing', version:1, recipients:null}
  await act(async () => w.activity([{...task, recipients:['other']}]))
  expect(w.host.querySelector('.agent-activity-bar')).toBeNull()
  await act(async () => w.activity([task]))
  await waitFor(() => expect(w.host.querySelector('.agent-activity-bar')).toBeInTheDocument())
  await act(async () => w.activity([{...task, state:'completed', version:2}]))
  expect(w.host.querySelector('.agent-activity-bar')).toBeNull()
})

it('retains attachments after cancelling an upload by switching conversations', async () => {
  const privateRow = {...row('私聊入口', 'private'), recipient:'me'}
  const w = await workspace(name => {
    if (name === 'chat_historyIndex') return {items:[privateRow], hasMore:false}
    if (name === 'chat_send') return row('附件消息')
  })
  let signal: AbortSignal | undefined
  w.binary.mockImplementationOnce((...args: unknown[]) => new Promise((_, reject) => {
    signal = (args[1] as {signal:AbortSignal}).signal
    signal.addEventListener('abort', () => reject(signal!.reason), {once:true})
  }))
  fireEvent.change(screen.getByLabelText('选择附件'), {target:{files:[new File(['data'],'retained.txt')]}})
  draft('附件消息')
  send()
  await waitFor(() => expect(signal).toBeDefined())
  fireEvent.click(screen.getByRole('tab', {name:/Bob/}))
  expect(signal!.aborted).toBe(true)
  fireEvent.click(screen.getByRole('tab', {name:/公开/}))
  expect(screen.getByPlaceholderText('发到公开讨论…')).toHaveValue('附件消息')
  fireEvent.click(await screen.findByRole('button', {name:'发送失败，查看原因或重试'}))
  fireEvent.click(await screen.findByRole('button', {name:'重试发送'}))
  await waitFor(() => expect(w.action.mock.calls.filter(([name]) => name === 'chat_send')).toHaveLength(1))
  expect(w.binary).toHaveBeenCalledTimes(2)
})

it('reconciles an attachment already sent while its original conversation is hidden', async () => {
  const privateRow = {...row('私聊入口', 'private'), recipient:'me'}
  const confirm = deferred<unknown>()
  const w = await workspace(name => {
    if (name === 'chat_historyIndex') return {items:[privateRow], hasMore:false}
    if (name === 'chat_send') throw Error('receipt lost')
    if (name === 'chat_submissionResult') return confirm.promise
  })
  fireEvent.change(screen.getByLabelText('选择附件'), {target:{files:[new File(['data'],'sent.txt')]}})
  draft('带附件的公开消息')
  send()
  await waitFor(() => expect(w.action).toHaveBeenCalledWith('chat_submissionResult', expect.anything()))
  fireEvent.click(screen.getByRole('tab', {name:/Bob/}))
  expect(w.guard()).toBeUndefined()
  draft('保留私聊草稿', '发给Bob…')
  await act(async () => confirm.resolve({message:row('带附件的公开消息')}))
  expect(screen.getByPlaceholderText('发给Bob…')).toHaveValue('保留私聊草稿')
  fireEvent.click(screen.getByRole('tab', {name:/公开/}))
  expect(screen.getByPlaceholderText('发到公开讨论…')).toHaveValue('')
  expect(screen.queryByLabelText('待发送消息')).toBeNull()
  expect(w.binary).toHaveBeenCalledTimes(1)
  expect(w.action.mock.calls.filter(([name]) => name === 'chat_send')).toHaveLength(1)
})

it('restores a scoped text draft after remount and removes it when cleared', async () => {
  const page = new Map<string, string>()
  const first = await workspace(undefined, page)
  draft('未发送的公开草稿')
  await first.close()
  const restored = await workspace(undefined, page)
  expect(screen.getByPlaceholderText('发到公开讨论…')).toHaveValue('未发送的公开草稿')
  draft('')
  await restored.close()
  await workspace(undefined, page)
  expect(screen.getByPlaceholderText('发到公开讨论…')).toHaveValue('')
})

it('restores the selected private conversation and its text after remount', async () => {
  const page = new Map<string, string>()
  const privateRow = {...row('来自 Bob','private'), recipient:'me'}
  const history = (name: string) => name === 'chat_historyIndex' ? {items:[privateRow], hasMore:false} : undefined
  const first = await workspace(history, page)
  fireEvent.click(screen.getByRole('tab', {name:/Bob/}))
  draft('待发送的私聊', '发给Bob…')
  await first.close()
  await workspace(history, page)
  expect(screen.getByRole('tab', {name:/Bob/})).toHaveAttribute('aria-selected', 'true')
  expect(screen.getByPlaceholderText('发给Bob…')).toHaveValue('待发送的私聊')
})
