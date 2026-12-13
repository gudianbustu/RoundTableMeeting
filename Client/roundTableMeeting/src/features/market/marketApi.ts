import { notifyUnauthorized } from '@/api/client/authenticationEvents'

export type Package = { platform: string; asset: string; sha256: string; publicKey: string; signature: string }
export type Plugin = {
  id: string; name: string; description: string; tags: string[]; version: string
  sdkVersion: string; release: string; packages: Package[]
}
export type Source = {
  repositoryId: number; repository: string; fingerprint: string; name: string; description: string; plugins: Plugin[]
}
export type Installed = {
  id: string; name: string; version: string; tags: string[]
  repositoryId: number | null; repository: string | null; fingerprint: string | null
  roomCount: number; eventCount: number; loaded: boolean
}
export type Plan = {
  id: string; name: string; version: string; repositoryId: number; repository: string; operation: 'install' | 'update' | 'uninstall'
  fingerprint: string; ticket: string | null
}
export type Publication = { repositoryId: number; id: string; version: string; reason: string }
export type Review = { nickname: string; recommended: boolean; comment: string; mine: boolean }
export type CommunityItem = Pick<Plugin, 'id' | 'name' | 'description' | 'tags' | 'version'> &
  Pick<Source, 'repositoryId' | 'repository' | 'fingerprint'> & { featured: boolean; reason: string; reviews: Review[] }
export type Community = { signedIn: boolean; canManage: boolean; items: CommunityItem[] }
export type MarketView = {
  platform: string; sdkVersion: string; canManage: boolean
  sources: Source[]; installed: Installed[]; pending: Plan[]
  published: Publication[]
  reservations: { id: string; repositoryId: number; repository: string }[]
  issues: { id: string; message: string }[]
}

type Command =
  | { action: 'subscribe'; repository: string; repositoryId: number; fingerprint: string }
  | { action: 'refresh' | 'remove'; repositoryId: number }
  | { action: 'stage'; id: string; repositoryId: number; version: string; sha256: string; fingerprint: string }
  | { action: 'uninstall'; id: string; version: string }
  | { action: 'apply' | 'cancel'; id: string; ticket: string }
  | ({ action: 'publish'; fingerprint: string } & Publication)
  | { action: 'unpublish'; repositoryId: number; id: string }

type ReviewCommand = { repositoryId: number; id: string } & (
  | { action: 'review'; recommended: boolean; comment: string }
  | { action: 'withdraw' }
)

/** 用 HTTP 状态区分权限变更与其它业务错误。 */
export class MarketError extends Error {
  constructor(status: number, message: string) {
    super(message)
    this.status = status
  }
  readonly status: number
}

async function request<T>(base: '/api/market' | '/api/community', signal: AbortSignal,
  command?: Command | ReviewCommand | { action: 'preview'; repository: string }): Promise<T> {
  const { action, ...body } = command ?? { action: '' }
  const response = await fetch(action ? base + '/' + action : base, {
    signal, cache: 'no-store', credentials: 'same-origin',
    ...(action && { method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify(body) }),
  })
  signal.throwIfAborted()
  if (response.status === 401) notifyUnauthorized()
  if (!response.ok) {
    const problem = await response.json().catch(() => null)
    const fallback = response.status === 403 ? '操作权限已失效，请刷新页面。' : '服务暂时不可用，请稍后重试。'
    throw new MarketError(response.status, typeof problem?.detail === 'string' && problem.detail || fallback)
  }
  return response.json()
}

/** 市场快照由服务端统一生成，预览仓库不会订阅或执行插件。 */
export const marketApi = {
  read: (signal: AbortSignal) => request<MarketView>('/api/market', signal),
  preview: (signal: AbortSignal, repository: string) => request<Source>('/api/market', signal, { action: 'preview', repository }),
  apply: (signal: AbortSignal, command: Command) => request<MarketView>('/api/market', signal, command),
}

/** 社区只读取公开快照和评价，不请求站点的安装目录。 */
export const communityApi = {
  read: (signal: AbortSignal) => request<Community>('/api/community', signal),
  review: (signal: AbortSignal, command: ReviewCommand) => request<Community>('/api/community', signal, command),
}
