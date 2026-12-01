import { getApiClient } from '@/api/client/apiClient'
import { AbortRequestOption } from '@/api/client/requestOptions'
import { toApiError } from '@/api/errors/toApiError'

/** 向服务端提交指定用户的密码重置请求，调用方可根据完成或异常状态反馈结果。 */
export async function resetPassword(userId: string, signal?: AbortSignal): Promise<void> {
  try {
    await getApiClient().api.users.byUserId(userId).resetPassword.post(signal ? { options: [new AbortRequestOption(signal)] } : undefined)
  } catch (error) { throw toApiError(error) }
}
