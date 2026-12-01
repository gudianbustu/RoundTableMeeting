import { getApiClient } from '@/api/client/apiClient'
import { meetingError, options } from './helpers'
import type { MeetingDetails } from '../types/meetingWorkspace'
import { mapMeetingDetails } from './mappers'
/** 获取指定会议的详情，并转换为工作区使用的成员和会议数据。 */
export async function getMeetingDetails(meetingId: string, signal?: AbortSignal): Promise<MeetingDetails> {
  try {
    const value = await getApiClient().api.meetings.byMeetingId(meetingId as never).get(options(signal))
    if (!value) throw new Error('Invalid meeting details response')
    return mapMeetingDetails(value)
  } catch (error) { throw meetingError(error) }
}
