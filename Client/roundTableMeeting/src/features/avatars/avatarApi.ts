import { getApiClient } from '@/api/client/apiClient'
import { AbortRequestOption } from '@/api/client/requestOptions'
import { toApiError } from '@/api/errors/toApiError'
import { notifyUnauthorized } from '@/api/client/authenticationEvents'
import { avatarUrl, type AvatarChoice } from './avatar'

function avatarError(cause: unknown) {
  const error = toApiError(cause)
  return new Error([error.message, ...Object.values(error.fieldErrors ?? {}).flat(), error.code].filter(Boolean).join(' '))
}

/** 获取可选头像并转换为选择器所需的数据，目录响应格式异常时抛错。 */
export async function listAvatars(signal?: AbortSignal): Promise<AvatarChoice[]> {
  const items = await getApiClient().api.avatars.get(signal ? { options: [new AbortRequestOption(signal)] } : undefined)
    .catch(cause => { throw avatarError(cause) })
  if (!Array.isArray(items)) throw new Error('invalid_avatar_catalog')
  return items.map(item => {
    const imageUrl = avatarUrl(item?.imageUrl)
    if (typeof item?.id !== 'string' || !item.id || typeof item.name !== 'string' || !imageUrl) throw new Error('invalid_avatar')
    return { id: item.id, name: item.name, imageUrl, category: typeof item.category === 'string' ? item.category : undefined }
  })
}

async function upload(path: string, file: File, name?: string, group?: string) {
  const body = new FormData()
  body.append('file', file)
  if (name !== undefined) body.append('name', name)
  if (group !== undefined) body.append('group', group)
  const response = await fetch(path, { method: 'POST', body, credentials: 'same-origin' })
  if (response.status === 401) notifyUnauthorized()
  if (!response.ok) throw avatarError({ responseStatusCode: response.status, responseBody: await response.text() })
  return response.json()
}

/** 将图片以指定名称上传到公共头像库的目标分组。 */
export const uploadPublicAvatar = (name: string, file: File, group: string) => upload('/api/avatars', file, name, group)
/** 将本地图片提交到当前账号的头像接口，作为个人头像使用。 */
export const uploadPersonalAvatar = (file: File) => upload('/api/account/avatar', file)
/** 将当前账号的头像切换为头像库中指定 ID 对应的图片。 */
export const selectPersonalAvatar = (avatarId: string) => getApiClient().api.account.avatar.put({ avatarId })
  .catch(cause => { throw avatarError(cause) })

/** 为指定会议登记 Agent 的显示名和头像，返回生成邀请指令所需的邀请密钥。 */
export async function bindAgentAvatar(meetingId: string, displayName: string, avatarId: string, temporary: boolean) {
  const result = await getApiClient().api.meetings.byMeetingId(meetingId as never).agentInvitations.post({ displayName, avatarId, temporary })
    .catch(cause => { throw avatarError(cause) })
  if (!result?.signedTicket) throw new Error('invalid_invitation')
  return result.signedTicket
}
