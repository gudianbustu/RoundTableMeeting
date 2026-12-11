import { memberList } from './member-list.mjs'
import { createElement, useEffect, useState } from 'react'
import { AvatarImage } from './AvatarImage'
import { Avatar, Button, Collapse, Empty, Tag, Tooltip, Typography } from 'antd'
import { EditOutlined, LogoutOutlined, UserDeleteOutlined, MessageOutlined, UserAddOutlined } from '@ant-design/icons'
import './ParticipantList.css'
import type { RoomMember } from '@roundtable/scene-sdk'

type Participant = Pick<RoomMember,'participantId' | 'displayName' | 'type' | 'isCreator'> &
  Partial<RoomMember> & { isCurrentUser: boolean }
type AgentActivity = {
  scope?: 'public' | 'private'
  peerParticipantId?: string
  activityText?: string
  expiresAt?: Date
  state: string
}

type ResolvedAgentStatus = {
  kind: 'standby' | 'awaiting_wakeup' | 'processing' | 'working'
  text: string
}

const MAX_TIMEOUT_MS = 2_147_483_647

function resolveOnlineAgentStatus(
  activity: AgentActivity | undefined,
  currentUserId: string | undefined,
  now: number,
): ResolvedAgentStatus {
  if (!activity) return { kind: 'standby', text: '正在待命' }
  if (activity.scope === 'private' && activity.peerParticipantId !== currentUserId) {
    return { kind: 'standby', text: '正在待命' }
  }
  const expired = Boolean(activity.expiresAt && activity.expiresAt.getTime() <= now)
  if ((activity.state === 'processing' || activity.state === 'working') && expired) {
    return { kind: 'standby', text: '正在待命' }
  }
  switch (activity.state) {
    case 'awaiting_wakeup':
      return { kind: 'awaiting_wakeup', text: '等待唤醒' }
    case 'processing':
      return { kind: 'processing', text: activity.activityText ?? '正在处理…' }
    case 'working':
      return { kind: 'working', text: activity.activityText?.trim() || '正在处理长任务…' }
    default:
      return { kind: 'standby', text: '正在待命' }
  }
}

function AgentModeTag({ member, onAction }: { member: Participant; onAction?: (member: Participant, action: string) => void }) {
  const wake = member.pluginMode === 'wake'
  const mode = wake ? '来信唤醒' : '持续参会'
  const label = member.agentRequest === 'leave' ? '等待退会' : member.agentRequest ? '切换中' : mode
  if (!member.pluginMode && !member.agentRequest) return null
  const appearance = `participant-mode-tag${wake ? ' is-wake' : ''}`
  const offline = !member.pluginOnline
  if (!onAction || !member.switchTo || member.agentRequest || offline) {
    return <Tag className={appearance} title={offline && member.pluginMode ? '插件离线' : undefined}>{label}{offline && member.pluginMode && !member.agentRequest ? ' · 离线' : ''}</Tag>
  }
  const hint = `切换为${wake ? '持续参会' : '来信唤醒'}`
  return <Tooltip title={hint}><button type="button" className={appearance} aria-label={`${member.displayName}：${mode}，${hint}`}
    onClick={() => onAction(member, member.switchTo!)}>{mode}</button></Tooltip>
}

/** 展示成员及其在线状态，并按传入的操作入口提供提及、私聊等成员操作。 */
export function ParticipantList({ compact = false, badge, onLeaveMeeting, onAgentAction, onRemove, onEditNickname, onInvite, onMention, onPrivateChat, participants, presence = {}, agentActivities = {} }: { badge?: (member: Participant) => string; onLeaveMeeting?: () => void; onAgentAction?: (member: Participant, action: string) => void; compact?: boolean; onRemove?: (participant: Participant) => void; onEditNickname?: () => void; onInvite?: () => void; onMention?: (participant: Participant) => void; onPrivateChat?: (participant: Participant) => void; participants: Participant[]; presence?: Record<string, 'online' | 'offline'>; agentActivities?: Record<string, AgentActivity> }) {
  const [now, setNow] = useState(() => Date.now())
  useEffect(() => {
    let earliest: number | undefined
    const current = Date.now()
    for (const participant of participants) {
      if (participant.membershipState === 'left' || participant.type !== 'agent') continue
      if (presence[participant.participantId] !== 'online') continue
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
  const members = participants.filter(p => p.membershipState !== 'left')
  const currentUserId = members.find(p => p.isCurrentUser)?.participantId
  const renderSubtitle = (participant: Participant) => {
    const isOnline = presence[participant.participantId] === 'online'
    if (participant.type === 'agent' && isOnline) {
      const status = resolveOnlineAgentStatus(agentActivities[participant.participantId], currentUserId, now)
      const label = <Typography.Text
        type="secondary"
        className="participant-activity-text"
        tabIndex={status.kind === 'working' ? 0 : undefined}
      >{status.text}</Typography.Text>
      return <div className="participant-list-activity">
        <span className={`participant-activity-dot is-${status.kind}`} aria-hidden="true" />
        {status.kind === 'working' ? <Tooltip title={status.text}>{label}</Tooltip> : label}
      </div>
    }
    if (compact) return null
    return <div>
      <Typography.Text type="secondary">{participant.type === 'agent' ? 'AI Agent' : '人类参与者'}</Typography.Text>
    </div>
  }
  return memberList(createElement,{members:participants,compact,onLeaveMeeting,
    isOnline:(p:Participant)=>presence[p.participantId]==='online',
    heading:<div className="participant-list-heading"><Typography.Title level={4}>参与者</Typography.Title>{onInvite && <Button type="text" aria-label="邀请入会" title="邀请入会" icon={<UserAddOutlined />} onClick={onInvite}/>}</div>,
    empty:<Empty image={Empty.PRESENTED_IMAGE_SIMPLE} description="暂无参与者"/>,
    renderOffline:(label:string,rows:React.ReactNode)=><Collapse ghost size="small" items={[{key:'offline',label,children:rows}]}/>,
    renderAvatar:(participant:Participant)=>participant.avatarUrl && participant.avatarColorSlot !== undefined
      ? <span className="rt-member-avatar"><AvatarImage src={participant.avatarUrl} colorSlot={participant.avatarColorSlot} fallback={Array.from(participant.displayName)[0]} /></span>
      : <Avatar size={compact ? 28 : 32} src={participant.avatarUrl}>{Array.from(participant.displayName)[0]}</Avatar>,
    renderIdentity:(participant:Participant)=><>
      <div className="participant-list-item-name">
        <span className="participant-name-stack">
          <Typography.Text strong ellipsis={{ tooltip: participant.displayName }}>{participant.displayName}</Typography.Text>
          {participant.type === 'agent' && <small className="participant-inviter">{participant.inviterDisplayName ? `${participant.inviterDisplayName}邀请` : '邀请人未记录'}</small>}
        </span>
        {participant.type === 'agent' && <Tag className="participant-role-tag participant-role-agent">AI</Tag>}
        {participant.type === 'agent' && <AgentModeTag member={participant} onAction={onAgentAction} />}
        {participant.isCurrentUser && <Tag className="participant-role-tag">我</Tag>}
        {participant.isCreator && <Tag className="participant-role-tag" color="gold">创建者</Tag>}
        {badge && <Tag className="participant-role-tag participant-badge">{badge(participant)}</Tag>}
      </div>
      {renderSubtitle(participant)}
    </>,
    renderActions:(participant:Participant)=><>
      {participant.canLeave && onAgentAction && <Button type="text" size="small" aria-label={`要求 ${participant.displayName} 退会`}
        icon={<LogoutOutlined />} title="要求退会" onClick={() => onAgentAction(participant,'leave')}>{compact ? null : '要求退会'}</Button>}
      {participant.canReplace && onAgentAction && <Button type="text" size="small" aria-label={`顶替 ${participant.displayName}`}
        icon={<UserAddOutlined />} title="顶替位置" onClick={() => onAgentAction(participant,'replace')}>{compact ? null : '顶替位置'}</Button>}
      {onRemove && participant.canRemove && !participant.isCurrentUser && !participant.isCreator && <Tooltip placement="topRight" title={`移除 ${participant.displayName}`}><Button type="text" danger size="small" aria-label={`移除 ${participant.displayName}`}
        icon={<UserDeleteOutlined />} onClick={() => onRemove(participant)}>{compact ? null : '移除'}</Button></Tooltip>}
      {participant.isCurrentUser && onEditNickname && <Tooltip placement="topRight" title="修改会议昵称"><Button type="text" aria-label="修改会议昵称" size="small" icon={<EditOutlined />} onClick={onEditNickname}>{compact ? null : '改昵称'}</Button></Tooltip>}
      {onMention && <Tooltip placement="topRight" title={`提及 ${participant.displayName}`}><Button type="text" size="small" aria-label={`提及 ${participant.displayName}`} icon={<span className="participant-mention-icon" aria-hidden="true">@</span>} onClick={() => onMention(participant)}>{compact ? null : '提及'}</Button></Tooltip>}
      {!participant.isCurrentUser && onPrivateChat && <Tooltip placement="topRight" title={`私聊 ${participant.displayName}`}><Button type="text" size="small" aria-label={`私聊 ${participant.displayName}`} icon={<MessageOutlined />} onClick={() => onPrivateChat(participant)}>{compact ? null : '私聊'}</Button></Tooltip>}
    </>
  })
}
