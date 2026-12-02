import { cleanup, fireEvent, render, screen } from '@testing-library/react'
import { afterEach, expect, it, vi } from 'vitest'
import { ParticipantList } from './ParticipantList'
const agent = { participantId: 'worker', displayName: 'Worker', type: 'agent' as const, isCurrentUser: false, isCreator: false }
afterEach(cleanup)
it('uses presence for online grouping without exposing retired task activity', () => {
  const onPrivateChat = vi.fn()
  render(<ParticipantList participants={[agent]} presence={{ worker: 'online' }} onPrivateChat={onPrivateChat} agentActivities={{ worker: { meetingId: 'meeting', participantId: 'worker', state: 'blocked', reason: 'retry_exhausted', revision: 1, changedAt: new Date() } }} />)
  expect(screen.getByText('在线 · 1')).toBeInTheDocument()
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
