import { isUntypedNode } from '@microsoft/kiota-abstractions'

export type AvatarChoice = { id: string; name: string; imageUrl: string; category?: string }

/** 将同源 HTTP 或 HTTPS 头像地址转换为路径和查询串；无法安全用于页面时返回 undefined。 */
export function avatarUrl(value: unknown): string | undefined {
  if (typeof value !== 'string' || !value) return
  try {
    const url = new URL(value, window.location.origin)
    if (url.origin === window.location.origin && !url.pathname.startsWith('//') && ['http:', 'https:'].includes(url.protocol)) return url.pathname + url.search
  } catch { /* An unavailable image uses the existing initials or icon. */ }
}

/** 从普通值或 Kiota 节点中读取非负安全整数，用于选择默认头像配色。 */
export function avatarColorSlot(value: unknown): number | undefined {
  const slot = isUntypedNode(value) ? value.getValue() : value
  return typeof slot === 'number' && Number.isSafeInteger(slot) && slot >= 0 ? slot : undefined
}
