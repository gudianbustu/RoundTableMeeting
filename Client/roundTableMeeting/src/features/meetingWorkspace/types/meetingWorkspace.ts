import type { ApiError } from '@/api/errors/ApiError'

export type ParticipantKind = 'human' | 'agent'
export type MeetingListItem = { taskCount?: number; meetingId: string; name: string; myDisplayName: string; isCreator: boolean; joinedAt?: Date }
export type Participant = { inviterDisplayName?: string; canManageAgent?: boolean; pluginMode?: string; pluginSeenAt?: Date; agentRequest?: string; avatarUrl?: string; avatarColorSlot?: number; membershipState?: 'joined' | 'left'; participantId: string; displayName: string; type: ParticipantKind; isCurrentUser: boolean; isCreator: boolean; joinedAt?: Date }
export type MeetingDetails = { meetingId: string; name: string; description?: string; createdAt?: Date; currentParticipant?: Participant; membershipState?: 'joined' | 'left'; canLeave?: boolean; canSend?: boolean; canDelete: boolean; canManageInvitation: boolean; participants: Participant[] }
export type MeetingInvitation = { meetingId: string; meetingCode: string; publicSiteUrl?: string }
export type JoinPreview = { meetingId: string; meetingName: string; description?: string; defaultDisplayName: string; alreadyJoined: boolean; existingDisplayName?: string }
export type CreateMeetingInput = { creationRequestId: string; name: string; description?: string; sceneId: string }
export type MeetingWorkspaceApiError = ApiError & { retryAfterSeconds?: number }

export type AgentActivityState = 'standby' | 'awaiting_wakeup' | 'processing' | 'working' | 'offline' | 'waiting' | 'blocked' | 'disconnected' | 'unknown'
export type AgentActivity = {
  meetingId: string; participantId: string; state: AgentActivityState; activeTaskId?: string; failureCode?: string; changedAt: Date
  revision: number; reason?: string; retryExhausted?: boolean; nextRetryAt?: Date; connectionDisposition?: string
  scope?: 'public' | 'private'; peerParticipantId?: string; activityText?: string; expiresAt?: Date
}
