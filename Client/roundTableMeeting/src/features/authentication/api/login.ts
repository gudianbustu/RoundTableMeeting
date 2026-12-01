import { saveRememberedLogin } from '../rememberedLogin'
import { avatarUrl } from '@/features/avatars/avatar'
import { getApiClient } from '@/api/client/apiClient'
import { AbortRequestOption } from '@/api/client/requestOptions'
import { toApiError } from '@/api/errors/toApiError'
import type { CurrentUserDto } from '@/api/generated/models'
import type { LoginInput, CurrentUserViewModel } from '../types/authentication'

/** 校验生成的当前用户 DTO 并映射为界面模型 */
export function toCurrentUserViewModel(value: Partial<CurrentUserDto>): CurrentUserViewModel {
  if (!value.userId || !value.username || !value.nickname || typeof value.isAdmin !== 'boolean') throw new Error('Invalid current user response')
  return { avatarUrl: avatarUrl(value.avatarUrl), userId: value.userId, username: value.username, nickname: value.nickname, isAdmin: value.isAdmin }
}

/** 使用登录表单中的凭据注册账号，并将响应转换为界面使用的当前用户资料。 */
export async function register(input: LoginInput, signal?: AbortSignal): Promise<CurrentUserViewModel> {
  try {
    const value = await getApiClient().api.auth.register.post(input, signal ? { options: [new AbortRequestOption(signal)] } : undefined)
    return toCurrentUserViewModel(value ?? {})
  } catch (error) {
    throw toApiError(error)
  }
}

/** 发送登录凭据并返回规范化的当前用户 */
export async function login(input: LoginInput, signal?: AbortSignal): Promise<CurrentUserViewModel> {
  try {
    const auth = getApiClient().api.auth
    const options = signal ? { options: [new AbortRequestOption(signal)] } : undefined
    if (input.encryptedPassword) {
      const value = await auth.remembered.post({ username: input.username, encryptedPassword: input.encryptedPassword }, options)
      return toCurrentUserViewModel(value ?? {})
    }
    const credentials = { username: input.username, password: input.password }
    if (input.remember) {
      const result = await auth.remember.post(credentials, options)
      const user = toCurrentUserViewModel(result?.user ?? {})
      if (result?.encryptedPassword && !signal?.aborted) saveRememberedLogin({ username: user.username, encryptedPassword: result.encryptedPassword })
      return user
    }
    const value = await auth.login.post(credentials, options)
    return toCurrentUserViewModel(value ?? {})
  } catch (error) {
    throw toApiError(error)
  }
}
