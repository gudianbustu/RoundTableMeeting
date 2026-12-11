import { act, cleanup, fireEvent, render, screen } from '@testing-library/react'
import { afterEach, describe, expect, it, vi } from 'vitest'
import { AgentActivityBar } from './AgentActivityBar'
import type { Participant } from '../types/meetingWorkspace'
import type { AgentActivity, PresenceState } from '../types/realtimeChat'

const me: Participant = { participantId: 'me', displayName: 'Alice', type: 'human', isCurrentUser: true, isCreator: true }
const agentA: Participant = { participantId: 'agent-a', displayName: 'Codex', type: 'agent', isCurrentUser: false, isCreator: false }
const agentB: Participant = { participantId: 'agent-b', displayName: 'Claude', type: 'agent', isCurrentUser: false, isCreator: false }
const agentC: Participant = { participantId: 'agent-c', displayName: 'Gemini', type: 'agent', isCurrentUser: false, isCreator: false }

const activity = (
  participantId: string,
  state: AgentActivity['state'],
  extra: Partial<AgentActivity> = {},
): AgentActivity => ({
  meetingId: 'meeting-1',
  participantId,
  state,
  revision: 1,
  changedAt: new Date('2026-09-09T00:00:00Z'),
  ...extra,
})

afterEach(() => {
  vi.useRealTimers()
  cleanup()
})

describe('AgentActivityBar', () => {
  it('returns null when no online Agent is processing or working', () => {
    const presence: Record<string, PresenceState> = { 'agent-a': 'online', 'agent-b': 'online', 'agent-c': 'offline' }
    const { container } = render(
      <AgentActivityBar
        participants={[me, agentA, agentB, agentC]}
        presence={presence}
        agentActivities={{
          'agent-a': activity('agent-a', 'standby'),
          'agent-b': activity('agent-b', 'awaiting_wakeup'),
          'agent-c': activity('agent-c', 'processing'),
        }}
      />,
    )
    expect(container).toBeEmptyDOMElement()
  })

  it('renders a single active Agent pill with display name, status text and aria-live', () => {
    const { container } = render(
      <AgentActivityBar
        participants={[me, agentA]}
        presence={{ 'agent-a': 'online' }}
        agentActivities={{
          'agent-a': activity('agent-a', 'working', { activityText: '正在对比设计文档' }),
        }}
      />,
    )
    const liveRegion = container.querySelector('[aria-live="polite"]')
    expect(liveRegion).toBeInTheDocument()
    expect(screen.getByText('Codex')).toBeInTheDocument()
    expect(screen.getByText('正在对比设计文档')).toBeInTheDocument()
  })

  it('collapses multiple active Agents into a single pill and reveals details on hover and focus', async () => {
    render(
      <AgentActivityBar
        participants={[me, agentA, agentB, agentC]}
        presence={{ 'agent-a': 'online', 'agent-b': 'online', 'agent-c': 'online' }}
        agentActivities={{
          'agent-a': activity('agent-a', 'processing'),
          'agent-b': activity('agent-b', 'working', { activityText: '正在传输附件…' }),
          'agent-c': activity('agent-c', 'working', { activityText: '正在整理长文…' }),
        }}
      />,
    )
    const trigger = screen.getByRole('button', { name: 'Codex、Claude 等 3 位 Agent 正在处理…' })
    expect(trigger).toBeInTheDocument()
    fireEvent.focus(trigger)
    expect(await screen.findByText('正在处理中…')).toBeInTheDocument()
    expect(screen.getByText('正在传输附件…')).toBeInTheDocument()
    expect(screen.getByText('正在整理长文…')).toBeInTheDocument()
  })

  it('strictly isolates public and private scopes', () => {
    const activities = {
      'agent-a': activity('agent-a', 'processing', { scope: 'public' }),
      'agent-b': activity('agent-b', 'working', { scope: 'private', peerParticipantId: 'me', activityText: '私聊草拟回复中' }),
      'agent-c': activity('agent-c', 'working', { scope: 'private', peerParticipantId: 'other', activityText: '第三方私聊' }),
    }
    const view = render(
      <AgentActivityBar
        participants={[me, agentA, agentB, agentC]}
        presence={{ 'agent-a': 'online', 'agent-b': 'online', 'agent-c': 'online' }}
        agentActivities={activities}
      />,
    )
    expect(screen.getByText('Codex')).toBeInTheDocument()
    expect(screen.queryByText('Claude')).not.toBeInTheDocument()
    expect(screen.queryByText('私聊草拟回复中')).not.toBeInTheDocument()
    expect(screen.queryByText('第三方私聊')).not.toBeInTheDocument()

    view.rerender(
      <AgentActivityBar
        participants={[me, agentA, agentB, agentC]}
        presence={{ 'agent-a': 'online', 'agent-b': 'online', 'agent-c': 'online' }}
        agentActivities={activities}
        peerId="agent-b"
      />,
    )
    expect(screen.getByText('Claude')).toBeInTheDocument()
    expect(screen.getByText('私聊草拟回复中')).toBeInTheDocument()
    expect(screen.queryByText('Codex')).not.toBeInTheDocument()

    view.rerender(
      <AgentActivityBar
        participants={[me, agentA, agentB, agentC]}
        presence={{ 'agent-a': 'online', 'agent-b': 'online', 'agent-c': 'online' }}
        agentActivities={activities}
        peerId="agent-c"
      />,
    )
    expect(screen.queryByText('Gemini')).not.toBeInTheDocument()
  })

  it('automatically hides expired activity after expiresAt elapses', () => {
    vi.useFakeTimers()
    vi.setSystemTime(new Date('2026-09-09T00:00:00Z'))
    const { container } = render(
      <AgentActivityBar
        participants={[me, agentA]}
        presence={{ 'agent-a': 'online' }}
        agentActivities={{
          'agent-a': activity('agent-a', 'working', {
            activityText: '即将超时任务',
            expiresAt: new Date('2026-09-09T00:00:05Z'),
          }),
        }}
      />,
    )
    expect(screen.getByText('即将超时任务')).toBeInTheDocument()
    act(() => {
      vi.advanceTimersByTime(5000)
    })
    expect(container).toBeEmptyDOMElement()
  })
})
