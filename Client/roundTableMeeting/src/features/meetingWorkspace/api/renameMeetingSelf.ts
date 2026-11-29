import { getApiClient } from '@/api/client/apiClient'
import { meetingError } from './helpers'

/** 修改本人在指定会议中的显示名，供会议成员列表展示。 */
export async function renameMeetingSelf(meetingId: string, displayName: string) {
  try {
    await getApiClient().api.meetings.byMeetingId(meetingId as never).participants.me.displayName.put({ displayName })
  } catch (error) { throw meetingError(error) }
}
