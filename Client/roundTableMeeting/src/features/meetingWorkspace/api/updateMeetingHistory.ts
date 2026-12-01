import { getApiClient } from '@/api/client/apiClient'
import { meetingError } from './helpers'

/** 对历史会议执行重新加入或隐藏操作；隐藏会从本人的历史目录移除该项。 */
export async function updateMeetingHistory(id: string, action: 'rejoin' | 'hide') {
  const meeting = getApiClient().api.meetings.byMeetingId(id as never)
  try {
    if (action === 'rejoin') await meeting.rejoin.post()
    else await meeting.history.delete()
  } catch (error) { throw meetingError(error) }
}
