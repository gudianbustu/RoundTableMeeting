import { avatarColorSlot, avatarUrl } from '@/features/avatars/avatar'
import type { MeetingDetailsDto, ParticipantDto } from '@/api/generated/models'
import type { MeetingDetails, Participant } from '../types/meetingWorkspace'
import { guid } from './helpers'

/** 校验成员标识和显示名，将服务端成员类型与头像信息转换为工作区模型。 */
export function mapParticipant(value: Partial<ParticipantDto>): Participant {
  if (!value.participantId || !value.displayName) throw new Error('Invalid participant response')
  const type = String(value.type).toLowerCase() === 'agent' ? 'agent' : 'human'
  return {
    participantId: guid(value.participantId),
    displayName: value.displayName,
    inviterDisplayName: value.inviterDisplayName ?? undefined,
    canManageAgent: value.canManageAgent ?? false,
    pluginMode: value.pluginMode ?? undefined,
    pluginSeenAt: value.pluginSeenAt ?? undefined,
    agentRequest: value.agentRequest ?? undefined,
    avatarColorSlot: avatarColorSlot(value.avatarColorSlot),
    avatarUrl: avatarUrl(value.avatarUrl),
    type,
    membershipState: value.membershipState === 'left' ? 'left' : 'joined',
    isCurrentUser: Boolean(value.isCurrentUser),
    isCreator: Boolean(value.isCreator),
    joinedAt: value.joinedAt ?? undefined,
  }
}

/** 校验会议标识和名称，整理成员列表及当前参会身份供详情页使用。 */
export function mapMeetingDetails(value: Partial<MeetingDetailsDto>): MeetingDetails {
  if (!value.meetingId || !value.name) throw new Error('Invalid meeting details response')
  return {
    meetingId: guid(value.meetingId),
    name: value.name,
    description: value.description ?? undefined,
    createdAt: value.createdAt ?? undefined,
    currentParticipant: value.currentParticipant ? mapParticipant(value.currentParticipant) : undefined,
    membershipState: value.membershipState === 'left' ? 'left' : 'joined',
    canLeave: Boolean(value.permissions?.canLeave),
    canSend: Boolean(value.permissions?.canSend),
    freeDiscussion: value.freeDiscussion ?? undefined,
    canDelete: Boolean(value.permissions?.canDelete),
    canManageInvitation: Boolean(value.permissions?.canInvite),
    participants: (value.participants ?? []).map(mapParticipant),
  }
}
