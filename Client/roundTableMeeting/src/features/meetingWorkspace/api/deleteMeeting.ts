import { getApiClient } from '@/api/client/apiClient'
import { meetingError, options } from './helpers'
/** 随删除请求提交用户确认的会议名称，由服务端核对后执行删除。 */
export async function deleteMeeting(meetingId: string, confirmationName: string, operationId: string, signal?: AbortSignal): Promise<void> {
  try { await getApiClient().api.meetings.byMeetingId(meetingId as never).deletion.post({ confirmationName, operationId: operationId as never }, options(signal)) } catch (error) { throw meetingError(error) }
}
