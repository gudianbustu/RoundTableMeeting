import type { RoomMember, RoomRoster } from '@roundtable/scene-sdk'
import { avatarColorSlot, avatarUrl } from '@/features/avatars/avatar'

type MemberResponse = Omit<RoomMember, 'pluginSeenAt'> & { pluginSeenAt?: string }

/** 读取当前用户可见的名单及操作，转换头像和时间字段。 */
export async function getSceneMembers(room: string, signal?: AbortSignal): Promise<RoomRoster> {
  const response = await fetch(`/api/rooms/${room}/scene/members`, { signal, cache: 'no-store' })
  if (!response.ok) throw Error((await response.json().catch(() => null))?.detail ?? '无法获取成员名单。')
  const { members }: { members: MemberResponse[] } = await response.json()
  return { members: members.map(member => ({
    ...member,
    avatarUrl: avatarUrl(member.avatarUrl),
    avatarColorSlot: avatarColorSlot(member.avatarColorSlot),
    pluginSeenAt: member.pluginSeenAt ? new Date(member.pluginSeenAt) : undefined,
    switchTo: member.switchTo ?? undefined,
    pluginMode: member.pluginMode ?? undefined,
    inviterDisplayName: member.inviterDisplayName ?? undefined,
    agentRequest: member.agentRequest ?? undefined,
  })) }
}
