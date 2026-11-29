import { getApiClient } from '@/api/client/apiClient'
import { meetingError } from './helpers'
/** 携带操作标识提交离会请求，以便服务端识别同一次离会操作。 */
export async function leaveMeeting(meetingId: string, operationId: string) {
  try { await getApiClient().api.meetings.byMeetingId(meetingId as never).leave.post({ operationId: operationId as never }) }
  catch (error) { throw meetingError(error) }
}
