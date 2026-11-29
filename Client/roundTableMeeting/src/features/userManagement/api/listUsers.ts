import { getApiClient } from '@/api/client/apiClient'
import { AbortRequestOption } from '@/api/client/requestOptions'
import { toApiError } from '@/api/errors/toApiError'
import type { UserSummaryDto } from '@/api/generated/models'
import type { UserSummaryViewModel } from '../types/userManagement'

const toUser = (value: Partial<UserSummaryDto>): UserSummaryViewModel => {
  if (!value.userId || !value.username || !value.nickname || typeof value.isAdmin !== 'boolean') throw new Error('Invalid user summary response')
  return { userId: value.userId, username: value.username, nickname: value.nickname, isAdmin: value.isAdmin }
}

/** 获取用户管理目录，并将服务端记录转换为列表使用的用户摘要。 */
export async function listUsers(signal?: AbortSignal): Promise<UserSummaryViewModel[]> {
  try {
    const values = await getApiClient().api.users.get(signal ? { options: [new AbortRequestOption(signal)] } : undefined)
    return (values ?? []).map((value) => toUser(value ?? {}))
  } catch (error) { throw toApiError(error) }
}
