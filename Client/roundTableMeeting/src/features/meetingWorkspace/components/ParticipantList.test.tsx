import { cleanup, fireEvent, render, screen } from '@testing-library/react'
import { afterEach, expect, it, vi } from 'vitest'
import { ParticipantList } from './ParticipantList'
const agent = { participantId: 'worker', displayName: 'Worker', type: 'agent' as const, isCurrentUser: false, isCreator: false }
afterEach(cleanup)
it('uses presence for online grouping without exposing retired task activity', () => {
  const onPrivateChat = vi.fn()
  render(<ParticipantList participants={[agent]} presence={{ worker: 'online' }} onPrivateChat={onPrivateChat} agentActivities={{ worker: { meetingId: 'meeting', participantId: 'worker', state: 'blocked', reason: 'retry_exhausted', revision: 1, changedAt: new Date() } }} />)
  expect(screen.getByText('在线 · 1')).toBeInTheDocument()
  expect(screen.getByText('正在待命')).toBeInTheDocument()
  expect(screen.queryByText('任务失败，等待重试')).not.toBeInTheDocument()
  fireEvent.click(screen.getByRole('button', { name: '私聊 Worker' }))
  expect(onPrivateChat).toHaveBeenCalledWith(agent)
})
it('collapses offline members until requested and preserves mention actions', () => {
  const onMention = vi.fn()
  render(<ParticipantList participants={[agent]} onMention={onMention} />)
  expect(screen.queryByText('Worker')).not.toBeInTheDocument()
  fireEvent.click(screen.getByText('离线 · 1'))
  fireEvent.click(screen.getByRole('button', { name: '提及 Worker' }))
  expect(onMention).toHaveBeenCalledWith(agent)
})

it('omits departed members even with a stale online presence', () => {
  render(<ParticipantList participants={[{ ...agent, membershipState: 'left' }]} presence={{ worker: 'online' }} />)
  expect(screen.queryByText('Worker')).not.toBeInTheDocument()
  expect(screen.getByText('暂无参与者')).toBeInTheDocument()
})

it('renders all five Agent activity states across normal and compact modes and keeps offline agents collapsed', () => {
  const participants = [
    { participantId: 'me', displayName: 'Me', type: 'human' as const, isCurrentUser: true, isCreator: true },
    { participantId: 'a1', displayName: 'Agent Standby', type: 'agent' as const, isCurrentUser: false, isCreator: false },
    { participantId: 'a2', displayName: 'Agent Wakeup', type: 'agent' as const, isCurrentUser: false, isCreator: false },
    { participantId: 'a3', displayName: 'Agent Proc', type: 'agent' as const, isCurrentUser: false, isCreator: false },
    { participantId: 'a4', displayName: 'Agent Work', type: 'agent' as const, isCurrentUser: false, isCreator: false },
    { participantId: 'a5', displayName: 'Agent DefaultWork', type: 'agent' as const, isCurrentUser: false, isCreator: false },
    { participantId: 'a6', displayName: 'Agent Offline', type: 'agent' as const, isCurrentUser: false, isCreator: false },
  ]
  const now = new Date()
  render(<ParticipantList
    compact
    participants={participants}
    presence={{ me: 'online', a1: 'online', a2: 'online', a3: 'online', a4: 'online', a5: 'online', a6: 'offline' }}
    agentActivities={{
      a1: { meetingId: 'm', participantId: 'a1', state: 'standby', revision: 1, changedAt: now },
      a2: { meetingId: 'm', participantId: 'a2', state: 'awaiting_wakeup', revision: 2, changedAt: now },
      a3: { meetingId: 'm', participantId: 'a3', state: 'processing', revision: 3, changedAt: now },
      a4: { meetingId: 'm', participantId: 'a4', state: 'working', activityText: '正在核对接口字段', revision: 4, changedAt: now },
      a5: { meetingId: 'm', participantId: 'a5', state: 'working', revision: 5, changedAt: now },
      a6: { meetingId: 'm', participantId: 'a6', state: 'offline', revision: 6, changedAt: now },
    }}
  />)
  expect(screen.getByText('在线 · 6')).toBeInTheDocument()
  expect(screen.getByText('正在待命')).toBeInTheDocument()
  expect(screen.getByText('等待唤醒')).toBeInTheDocument()
  expect(screen.getByText('正在处理…')).toBeInTheDocument()
  expect(screen.getByText('正在核对接口字段')).toBeInTheDocument()
  expect(screen.getByText('正在处理长任务…')).toBeInTheDocument()
  expect(screen.queryByText('人类参与者')).not.toBeInTheDocument()
  expect(screen.queryByText('Agent Offline')).not.toBeInTheDocument()
  expect(screen.getByText('离线 · 1')).toBeInTheDocument()
})

it('shows full long activityText in a Tooltip and hides third-party private activity', async () => {
  const longText = '正在对比多个版本的设计文档并逐条核对协议字段定义'
  const participants = [
    { participantId: 'me', displayName: 'Me', type: 'human' as const, isCurrentUser: true, isCreator: false },
    { participantId: 'a1', displayName: 'Alpha', type: 'agent' as const, isCurrentUser: false, isCreator: false },
    { participantId: 'a2', displayName: 'Beta', type: 'agent' as const, isCurrentUser: false, isCreator: false },
  ]
  const now = new Date()
  render(<ParticipantList
    participants={participants}
    presence={{ me: 'online', a1: 'online', a2: 'online' }}
    agentActivities={{
      a1: { meetingId: 'm', participantId: 'a1', state: 'working', scope: 'public', activityText: longText, revision: 1, changedAt: now },
      a2: { meetingId: 'm', participantId: 'a2', state: 'working', scope: 'private', peerParticipantId: 'someone-else', activityText: '私密任务', revision: 2, changedAt: now },
    }}
  />)
  expect(screen.queryByText('私密任务')).not.toBeInTheDocument()
  expect(screen.getByText('正在待命')).toBeInTheDocument()
  const truncated = screen.getByText(longText)
  fireEvent.mouseEnter(truncated)
  expect(await screen.findByRole('tooltip')).toHaveTextContent(longText)
})

it('shows the inviter in compact rows and reserves controls for authorized viewers', () => {
  const onAgentAction = vi.fn()
  const { rerender } = render(<ParticipantList compact participants={[agent]} presence={{ worker: 'online' }} onAgentAction={onAgentAction} />)
  expect(screen.getByText('邀请人未记录')).toBeInTheDocument()
  expect(screen.queryByRole('button', {name: '要求 Worker 退会'})).not.toBeInTheDocument()
  rerender(<ParticipantList compact participants={[{ ...agent, inviterDisplayName: '小林', canManageAgent: true, pluginMode: 'wake', pluginSeenAt: new Date() }]} presence={{ worker: 'online' }} onAgentAction={onAgentAction} />)
  expect(screen.getByText('小林邀请')).toBeInTheDocument()
  expect(screen.getByText('来信唤醒')).toBeInTheDocument()
  fireEvent.click(screen.getByRole('button', {name: /切换为持续参会/}))
  expect(onAgentAction).toHaveBeenLastCalledWith(expect.objectContaining({participantId: 'worker'}), 'next')
  fireEvent.click(screen.getByRole('button', {name: '要求 Worker 退会'}))
  expect(screen.getByText('要求「Worker」退出会议？')).toBeInTheDocument()
  expect(onAgentAction).toHaveBeenCalledTimes(1)
  fireEvent.click(screen.getByRole('button', {name: /取\s*消/}))
  expect(onAgentAction).toHaveBeenCalledTimes(1)
  fireEvent.click(screen.getByRole('button', {name: '要求 Worker 退会'}))
  fireEvent.click(screen.getByRole('button', {name: '确认要求退会'}))
  expect(onAgentAction).toHaveBeenCalledTimes(2)
  expect(onAgentAction).toHaveBeenLastCalledWith(expect.objectContaining({participantId: 'worker'}), 'leave')
})
