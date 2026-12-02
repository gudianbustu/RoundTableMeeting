import { AvatarImage } from '@/features/avatars/AvatarImage'
import { Avatar, Button, Collapse, Empty, Popconfirm, Tag, Tooltip, Typography } from 'antd'
import { EditOutlined, LogoutOutlined, UserDeleteOutlined, MessageOutlined, UserAddOutlined } from '@ant-design/icons'
import './ParticipantList.css'
import type { AgentActivity } from '../types/realtimeChat'
import type { Participant } from '../types/meetingWorkspace'

function AgentModeTag({ member, onAction }: { member: Participant; onAction?: (member: Participant, action: string) => void }) {
  const wake = member.pluginMode === 'wake'
  const offline = !member.pluginSeenAt || Date.now() - member.pluginSeenAt.getTime() > 75000
  const mode = wake ? '来信唤醒' : '持续参会'
  const label = member.agentRequest === 'leave' ? '等待退会' : member.agentRequest ? '切换中' : mode
  if (!member.pluginMode && !member.agentRequest) return null
  const appearance = `participant-mode-tag${wake ? ' is-wake' : ''}`
  if (!onAction || !member.canManageAgent || member.agentRequest || offline) {
    return <Tag className={appearance} title={offline && member.pluginMode ? '插件离线' : undefined}>{label}{offline && member.pluginMode && !member.agentRequest ? ' · 离线' : ''}</Tag>
  }
  const hint = `切换为${wake ? '持续参会' : '来信唤醒'}`
  return <Tooltip title={hint}><button type="button" className={appearance} aria-label={`${member.displayName}：${mode}，${hint}`}
    onClick={() => onAction(member, wake ? 'next' : 'wake')}>{mode}</button></Tooltip>
}

/** 展示成员及其在线状态，并按传入的操作入口提供提及、私聊等成员操作。 */
export function ParticipantList({ compact = false, onAgentAction, onRemove, onEditNickname, onInvite, onMention, onPrivateChat, participants, presence = {} }: { onAgentAction?: (member: Participant, action: string) => void; compact?: boolean; onRemove?: (participant: Participant) => void; onEditNickname?: () => void; onInvite?: () => void; onMention?: (participant: Participant) => void; onPrivateChat?: (participant: Participant) => void; participants: Participant[]; presence?: Record<string, 'online' | 'offline'>; agentActivities?: Record<string, AgentActivity> }) {
  const members = participants.filter(p => p.membershipState !== 'left')
  const online = members.filter(p => presence[p.participantId] === 'online')
  const offline = members.filter(p => presence[p.participantId] !== 'online')
  const rows = (items: Participant[]) => <div className="participant-list-items">{items.map(participant => <div key={participant.participantId} className="participant-list-item">
    {participant.avatarUrl && participant.avatarColorSlot !== undefined
      ? <span className="rt-member-avatar"><AvatarImage src={participant.avatarUrl} colorSlot={participant.avatarColorSlot} fallback={Array.from(participant.displayName)[0]} /></span>
      : <Avatar size={compact ? 28 : 32} src={participant.avatarUrl}>{Array.from(participant.displayName)[0]}</Avatar>}
    <div className="participant-list-item-content">
      <div className="participant-list-item-name">
        <span className="participant-name-stack">
          <Typography.Text strong ellipsis={{ tooltip: participant.displayName }}>{participant.displayName}</Typography.Text>
          {participant.type === 'agent' && <small className="participant-inviter">{participant.inviterDisplayName ? `${participant.inviterDisplayName}邀请` : '邀请人未记录'}</small>}
        </span>
        {participant.type === 'agent' && <Tag className="participant-role-tag participant-role-agent">AI</Tag>}
        {participant.type === 'agent' && <AgentModeTag member={participant} onAction={onAgentAction} />}
        {participant.isCurrentUser && <Tag className="participant-role-tag">我</Tag>}
        {participant.isCreator && <Tag className="participant-role-tag" color="gold">创建者</Tag>}
      </div>
      {!compact && participant.type !== 'agent' && <div>
        <Typography.Text type="secondary">人类参与者</Typography.Text>
      </div>}
    </div>
    <div className="participant-list-item-actions">
      {participant.type === 'agent' && participant.canManageAgent && onAgentAction && <Popconfirm
        title={`要求「${participant.displayName}」退出会议？`} okText="确认要求退会" cancelText="取消"
        disabled={!!participant.agentRequest} onConfirm={() => onAgentAction(participant, 'leave')}>
        <Button type="text" size="small" disabled={!!participant.agentRequest} aria-label={`要求 ${participant.displayName} 退会`}
          icon={<LogoutOutlined />} title={`要求 ${participant.displayName} 退会`}>{compact ? null : '要求退会'}</Button>
      </Popconfirm>}
      {onRemove && !participant.isCurrentUser && !participant.isCreator && <Tooltip placement="topRight" title={`移除 ${participant.displayName}`}><Button type="text" danger size="small" aria-label={`移除 ${participant.displayName}`}
        icon={<UserDeleteOutlined />} onClick={() => onRemove(participant)}>{compact ? null : '移除'}</Button></Tooltip>}
      {participant.isCurrentUser && onEditNickname && <Tooltip placement="topRight" title="修改会议昵称"><Button type="text" aria-label="修改会议昵称" size="small" icon={<EditOutlined />} onClick={onEditNickname}>{compact ? null : '改昵称'}</Button></Tooltip>}
      {onMention && <Tooltip placement="topRight" title={`提及 ${participant.displayName}`}><Button type="text" size="small" aria-label={`提及 ${participant.displayName}`} icon={<span className="participant-mention-icon" aria-hidden="true">@</span>} onClick={() => onMention(participant)}>{compact ? null : '提及'}</Button></Tooltip>}
      {!participant.isCurrentUser && onPrivateChat && <Tooltip placement="topRight" title={`私聊 ${participant.displayName}`}><Button type="text" size="small" aria-label={`私聊 ${participant.displayName}`} icon={<MessageOutlined />} onClick={() => onPrivateChat(participant)}>{compact ? null : '私聊'}</Button></Tooltip>}
    </div>
  </div>)}</div>
  return <section className={compact ? 'participant-list participant-list-compact' : 'participant-list'}><div className="participant-list-heading"><Typography.Title level={4}>参与者</Typography.Title>{onInvite && <Button type="text" aria-label="邀请入会" title="邀请入会" icon={<UserAddOutlined />} onClick={onInvite} />}</div>
    {members.length === 0 ? <Empty image={Empty.PRESENTED_IMAGE_SIMPLE} description="暂无参与者" /> : <>
      <Typography.Text type="secondary" className="participant-group-label">在线 · {online.length}</Typography.Text>{rows(online)}
      {offline.length > 0 && <Collapse ghost size="small" items={[{ key: 'offline', label: `离线 · ${offline.length}`, children: rows(offline) }]} />}
    </>}
  </section>
}
