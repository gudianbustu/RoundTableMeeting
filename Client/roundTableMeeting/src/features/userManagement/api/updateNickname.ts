import { getApiClient } from '@/api/client/apiClient'
import { AbortRequestOption } from '@/api/client/requestOptions'
import { toApiError } from '@/api/errors/toApiError'
import type { UpdateNicknameRequest } from '@/api/generated/models'
import type { UpdateNicknameInput, UserSummaryViewModel } from '../types/userManagement'

/** 以用户管理操作修改目标账号的昵称，返回服务端确认的新资料。 */
export async function updateNickname(userId: string, input: UpdateNicknameInput, signal?: AbortSignal): Promise<UserSummaryViewModel> {
  try {
    const body: UpdateNicknameRequest = { nickname: input.nickname }
    const user = await getApiClient().api.users.byUserId(userId).nickname.patch(body, signal ? { options: [new AbortRequestOption(signal)] } : undefined)
    if (!user?.userId || !user.username || !user.nickname || typeof user.isAdmin !== 'boolean') throw new Error('Invalid user summary response')
    return { userId: user.userId, username: user.username, nickname: user.nickname, isAdmin: user.isAdmin }
  } catch (error) { throw toApiError(error) }
}
