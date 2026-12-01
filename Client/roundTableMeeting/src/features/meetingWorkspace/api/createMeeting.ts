import { getApiClient } from '@/api/client/apiClient'
import { meetingError, options, guid } from './helpers'
import type { CreateMeetingRequest } from '@/api/generated/models'
import type { CreateMeetingInput, MeetingInvitation, MeetingDetails } from '../types/meetingWorkspace'
import { mapMeetingDetails } from './mappers'
/** 携带本次创建请求的标识提交会议资料，并同时返回会议详情和邀请信息。 */
export async function createMeeting(input: CreateMeetingInput, signal?: AbortSignal): Promise<{ meeting: MeetingDetails; invitation: MeetingInvitation }> {
  try { const body: CreateMeetingRequest = { creationRequestId: input.creationRequestId as never, name: input.name, description: input.description, initialDiscussionMode: input.initialDiscussionMode }; const value = await getApiClient().api.meetings.post(body, options(signal)); if (!value?.meeting || !value.invitation?.meetingId || !value.invitation.meetingCode) throw new Error('Invalid create response'); return { meeting: mapMeetingDetails(value.meeting), invitation: { meetingId: guid(value.invitation.meetingId), meetingCode: value.invitation.meetingCode, publicSiteUrl: value.invitation.publicSiteUrl ?? undefined } } } catch (error) { throw meetingError(error) }
}
