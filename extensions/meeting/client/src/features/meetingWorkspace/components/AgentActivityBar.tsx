import { useEffect, useMemo, useState } from 'react'
import { Avatar, Popover } from 'antd'
import { AvatarImage } from '../../../../../../../Client/roundtable-scene-ui/AvatarImage'
import type { Participant } from '../types/meetingWorkspace'
import type { AgentActivity, PresenceState } from '../types/realtimeChat'
import './AgentActivityBar.css'

const MAX_TIMEOUT_MS = 2_147_483_647

type ActiveAgentEntry = {
  participant: Participant
  activity: AgentActivity
}

function getActivityStatusText(activity: AgentActivity): string {
  const custom = activity.activityText?.trim()
  if (custom) return custom
  return activity.state === 'working' ? '正在处理长任务…' : '正在处理中…'
}

function AgentMiniAvatar({ participant }: { participant: Participant }) {
  const initial = Array.from(participant.displayName.trim())[0] ?? 'A'
  if (participant.avatarUrl && participant.avatarColorSlot !== undefined) {
    return (
      <span className="agent-activity-avatar" aria-hidden="true">
        <AvatarImage src={participant.avatarUrl} colorSlot={participant.avatarColorSlot} fallback={initial} />
      </span>
    )
  }
  return (
    <Avatar size={20} src={participant.avatarUrl} className="agent-activity-avatar-fallback" aria-hidden="true">
      {initial}
    </Avatar>
  )
}

/** 在主聊天区输入框正上方以轻量胶囊临时展示当前作用域内正在处理或执行中的在线 Agent。 */
export function AgentActivityBar({
  participants,
  presence,
  agentActivities = {},
  peerId,
}: {
  participants: Participant[]
  presence?: Record<string, PresenceState>
  agentActivities?: Record<string, AgentActivity>
  peerId?: string
}) {
  const [now, setNow] = useState(() => Date.now())

  useEffect(() => {
    let earliest: number | undefined
    const current = Date.now()
    for (const participant of participants) {
      if (participant.membershipState === 'left' || participant.type !== 'agent') continue
      if (presence && presence[participant.participantId] !== 'online') continue
      const activity = agentActivities[participant.participantId]
      if (!activity || (activity.state !== 'processing' && activity.state !== 'working') || !activity.expiresAt) continue
      const expiresMs = activity.expiresAt.getTime()
      if (expiresMs <= current) continue
      if (earliest === undefined || expiresMs < earliest) earliest = expiresMs
    }
    if (earliest === undefined) return
    const delay = Math.min(Math.max(0, earliest - current), MAX_TIMEOUT_MS)
    const timer = window.setTimeout(() => setNow(Date.now()), delay)
    return () => window.clearTimeout(timer)
  }, [agentActivities, participants, presence, now])

  const activeAgents = useMemo<ActiveAgentEntry[]>(() => {
    const currentUserId = participants.find(p => p.isCurrentUser)?.participantId
    const items: ActiveAgentEntry[] = []
    for (const participant of participants) {
      if (participant.membershipState === 'left' || participant.type !== 'agent') continue
      if (presence && presence[participant.participantId] !== 'online') continue
      const activity = agentActivities[participant.participantId]
      if (!activity || (activity.state !== 'processing' && activity.state !== 'working')) continue
      if (activity.expiresAt && activity.expiresAt.getTime() <= now) continue
      if (peerId) {
        if (activity.scope !== 'private' || activity.participantId !== peerId) continue
        if (activity.peerParticipantId && currentUserId && activity.peerParticipantId !== currentUserId) continue
      } else if (activity.scope === 'private') {
        continue
      }
      items.push({ participant, activity })
    }
    return items
  }, [agentActivities, now, participants, peerId, presence])

  if (activeAgents.length === 0) return null

  if (activeAgents.length === 1) {
    const { participant, activity } = activeAgents[0]
    const statusText = getActivityStatusText(activity)
    return (
      <div className="agent-activity-bar" aria-live="polite">
        <div className="agent-activity-pill" title={`${participant.displayName} ${statusText}`}>
          <AgentMiniAvatar participant={participant} />
          <span className="agent-activity-name">{participant.displayName}</span>
          <span className="agent-activity-status">{statusText}</span>
          <span className="agent-activity-dots" aria-hidden="true"><i /><i /><i /></span>
        </div>
      </div>
    )
  }

  const summaryText = `${activeAgents[0].participant.displayName}、${activeAgents[1].participant.displayName} 等 ${activeAgents.length} 位 Agent 正在处理…`
  const popoverContent = (
    <ul className="agent-activity-popover-list">
      {activeAgents.map(({ participant, activity }) => (
        <li key={participant.participantId} className="agent-activity-popover-item">
          <AgentMiniAvatar participant={participant} />
          <div className="agent-activity-popover-info">
            <span className="agent-activity-popover-name">{participant.displayName}</span>
            <span className="agent-activity-popover-status">{getActivityStatusText(activity)}</span>
          </div>
          <span className="agent-activity-dots" aria-hidden="true"><i /><i /><i /></span>
        </li>
      ))}
    </ul>
  )

  return (
    <div className="agent-activity-bar" aria-live="polite">
      <Popover trigger={['hover', 'focus']} placement="topLeft" content={popoverContent}>
        <button type="button" className="agent-activity-pill agent-activity-pill-multi" aria-label={summaryText}>
          <span className="agent-activity-avatars" aria-hidden="true">
            {activeAgents.slice(0, 2).map(({ participant }) => (
              <AgentMiniAvatar key={participant.participantId} participant={participant} />
            ))}
          </span>
          <span className="agent-activity-summary">{summaryText}</span>
          <span className="agent-activity-dots" aria-hidden="true"><i /><i /><i /></span>
        </button>
      </Popover>
    </div>
  )
}
