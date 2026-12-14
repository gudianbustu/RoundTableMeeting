import { cleanup, render, screen } from '@testing-library/react'
import { afterEach, expect, vi } from 'vitest'
import type { MeetingListItem, Participant } from '@/features/meetingWorkspace/types/meetingWorkspace'
import { AuthenticationContext } from '@/features/authentication/context/AuthenticationContext'
import type { AuthenticationContextValue } from '@/features/authentication/types/authentication'
import { ConfigProvider } from 'antd'
import { createMemoryRouter, RouterProvider } from 'react-router-dom'
import { appearanceTheme } from '@/app/theme/appearance'
import { colors } from '@/app/theme/appearanceColors'
import '@/shared/styles/global.css'
import '@/features/meetingWorkspace/pages/MeetingWorkspaceShell.css'

// ---- 主题变量注入（与 AppProviders.useLayoutEffect 一致：palette=paper, mode=light）----
for (const [name, value] of Object.entries(colors.paper.light)) {
  document.documentElement.style.setProperty('--rt-' + name, value)
}
document.documentElement.dataset.appearanceMode = 'light'

export const participants: Participant[] = [
  { participantId: '00000000-0000-4000-8000-000000000001', displayName: 'alice', type: 'human', isCurrentUser: true, isCreator: true, membershipState: 'joined' },
  { participantId: '00000000-0000-4000-8000-000000000002', displayName: 'bob', type: 'human', isCurrentUser: false, isCreator: false, membershipState: 'joined' },
  { participantId: '00000000-0000-4000-8000-000000000003', displayName: 'carol', type: 'human', isCurrentUser: false, isCreator: false, membershipState: 'joined' },
  { participantId: '00000000-0000-4000-8000-000000000004', displayName: '纪要助手', type: 'agent', isCurrentUser: false, isCreator: false, membershipState: 'joined' },
]

export const meetingList: MeetingListItem[] = Array.from({ length: 60 }, (_, index) => ({
  meetingId: `00000000-0000-4000-8000-${String(index + 1).padStart(12, '0')}`,
  name: `模拟会议 ${String(index + 1).padStart(2, '0')} 号`,
  myDisplayName: 'alice',
  isCreator: index === 0,
}))

/** 按 getMeetingDetails 返回给 mapper 的 DTO 形状提供数据（permissions 决定 canSend/canDelete 等） */
export const detailsDto = {
  meetingId: meetingList[0].meetingId,
  name: '模拟会议 01 号',
  description: '整体布局预览用模拟会议',
  currentParticipant: participants[0],
  membershipState: 'joined',
  freeDiscussion: false,
  permissions: { canLeave: true, canSend: true, canDelete: true, canInvite: true },
  participants,
}

const authValue: AuthenticationContextValue = {
  state: { status: 'authenticated', user: { userId: participants[0].participantId, username: 'alice', nickname: 'alice', isAdmin: false } },
} as AuthenticationContextValue

type View = 'active' | 'history'
/** 记录当前与历史目录请求及其取消信号。 */
export const list = vi.fn<(view: View, signal: AbortSignal) => Promise<MeetingListItem[]>>()
/** 按会议标识提供详情，允许测试控制返回时机。 */
export const details = vi.fn<(id: string) => Promise<typeof detailsDto>>()
/** 提供场景授权名单，记录每次刷新的房间标识。 */
export const members = vi.fn<(id: string) => Array<Participant & { online: boolean }>>()

vi.mock('@/api/client/apiClient', () => ({
  getApiClient: () => ({ api: { meetings: {
    get: ({ queryParameters, options }: { queryParameters: { view: View }; options: { value: AbortSignal }[] }) =>
      list(queryParameters.view, options[0].value),
    byMeetingId: (id: string) => ({
      get: () => details(id),
      invitation: { post: async () => ({ meetingId: id, meetingCode: 'ABC123' }) },
    }),
  } } }),
}))

// 只替换传输层，目录订阅和场景事件都由主站注册、转发并处理。
type Listener = (payload?: string) => void
const connections = new Map<string, Map<string, Listener>>()
const subscribe = vi.fn()

/** 投递到实际注册的连接回调，未订阅时立即失败。 */
export function emit(key: string, event: string, payload?: string) {
  const listener = connections.get(key)?.get(event)
  if (!listener) throw Error(`未订阅 ${key} / ${event}`)
  listener(payload)
}

vi.mock('@microsoft/signalr', () => ({
  LogLevel: { Warning: 3 },
  HubConnectionBuilder: class {
    private key = ''
    withUrl(url: string) {
      const { pathname, searchParams } = new URL(url, location.href)
      if (pathname === '/hubs/room-directory') this.key = 'directory'
      else if (pathname === '/hubs/scene-events') this.key = searchParams.get('room') ?? ''
      if (!this.key) throw Error(url)
      return this
    }
    withAutomaticReconnect() { return this }
    configureLogging() { return this }
    build() {
      const key = this.key
      const listeners = new Map<string, Listener>()
      return {
        connectionId: key,
        state: 'Disconnected',
        on: (event: string, listener: Listener) => listeners.set(event, listener),
        onclose() {},
        onreconnecting() {},
        onreconnected() {},
        invoke: subscribe,
        async start() {
          connections.set(key, listeners)
          if (key !== 'directory') emit(key, 'sceneReady')
        },
        async stop() {
          if (connections.get(key) === listeners) connections.delete(key)
        },
      }
    }
  },
}))

const unexpected: string[] = []
afterEach(() => {
  cleanup()
  vi.unstubAllGlobals()
  connections.clear()
  expect(unexpected.splice(0)).toEqual([])
})

/** 同时核对成员入口的可访问名称与可见在线人数。 */
export function expectOnline(online: number, total = online) {
  const toggle = screen.getByRole('button', { name: `成员 ${total}，${online} 位在线` })
  expect(toggle.textContent).toContain(`${online}/${total} 在线`)
}

/** 渲染主站路由，等待目录订阅、当前房间场景和成员摘要全部就绪。 */
export async function renderWorkspace(meetings: MeetingListItem[], rooms: Record<string, typeof detailsDto>) {
  const first = meetings[0]
  list.mockImplementation(async view => view === 'active' ? meetings : [])
  details.mockImplementation(async id => rooms[id])
  members.mockImplementation(id => rooms[id].participants.map(member => ({ ...member, online: true })))
  vi.stubGlobal('fetch', async (url: string) => {
    const match = /^\/api\/rooms\/([^/]+)\/scene(.*)$/.exec(url)
    if (match && rooms[match[1]]) {
      const [, id, path] = match
      if (!path) return Response.json({ id: 'discussion', generation: '1', scenes: [{ id: 'discussion', name: '讨论', version: '1' }] })
      if (path === '/members') return Response.json({ members: members(id) })
      if (path === '/discussion/client') return new Response('export function mount(root) { root.textContent = "讨论" }')
    }
    unexpected.push(String(url))
    throw Error(`未模拟请求 ${url}`)
  })
  const { AuthenticatedLayout } = await import('@/app/layouts/AuthenticatedLayout')
  const { MeetingWorkspacePage } = await import('@/features/meetingWorkspace/pages/MeetingWorkspacePage')
  const router = createMemoryRouter([{
    element: <AuthenticatedLayout />,
    children: [
      { path: '/', element: <MeetingWorkspacePage /> },
      { path: '/meetings/:meetingId', element: <MeetingWorkspacePage /> },
    ],
  }], { initialEntries: [`/meetings/${first.meetingId}`] })
  render(
    <ConfigProvider theme={appearanceTheme(colors.paper.light, 'light')}>
      <AuthenticationContext.Provider value={authValue}>
        <RouterProvider router={router} />
      </AuthenticationContext.Provider>
    </ConfigProvider>,
  )
  await vi.waitFor(() => {
    expect(subscribe).toHaveBeenCalledWith('SubscribeAccount', expect.any(String), null)
    expect(document.querySelector('.workspace-topbar-title')?.textContent).toBe(first.name)
    expect(document.querySelector('.scene-frame.is-visible')).not.toBeNull()
    expect(connections.has(first.meetingId)).toBe(true)
    expectOnline(rooms[first.meetingId].participants.length)
  }, { timeout: 5000 })
}
