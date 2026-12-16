import { cleanup, fireEvent, render, screen, waitFor, within } from '@testing-library/react'
import { afterEach, expect, it, vi } from 'vitest'
import { MemoryRouter } from 'react-router-dom'
import { AuthenticationContext } from '@/features/authentication/context/AuthenticationContext'
import { listPlugins } from './catalog'
import { MarketPage } from './MarketPage'
import type { Installed, MarketView, Source } from './marketApi'

const pkg = { platform: 'linux-x64', asset: 'vote.zip', sha256: 'a'.repeat(64) }
const plugin = {
  id: 'vote', name: '匿名投票', tags: ['协作'], version: '1.10.0', description: '投票后独立计票',
  release: 'vote-v1.10.0', sdkVersion: '0.1.0', packages: [pkg],
}
const source: Source = { repositoryId: 7, repository: 'example/tools', name: '团队工具', description: '团队协作', plugins: [plugin] }
const installed: Installed = {
  id: plugin.id, name: plugin.name, version: '1.9.0', tags: plugin.tags, repositoryId: source.repositoryId, repository: source.repository,
  loaded: true, roomCount: 0, eventCount: 0,
}
const view: MarketView = {
  platform: pkg.platform, sdkVersion: plugin.sdkVersion, canManage: true, sources: [source], installed: [], pending: [], issues: [], reservations: [], published: [],
}
const pending = {
  id: plugin.id, name: plugin.name, version: plugin.version, repositoryId: source.repositoryId, repository: source.repository,
  sha256: pkg.sha256, operation: 'install' as const, ticket: '0b54fe08-1194-4aaf-b721-75e36c3c080b',
}

function setup(replies: (MarketView | Source | Response)[], isAdmin = true) {
  const fetchMock = vi.fn(async () => {
    const data = replies.shift()
    if (!data) throw new Error('Unexpected request')
    return data instanceof Response ? data : Response.json(data)
  })
  vi.stubGlobal('fetch', fetchMock)
  const refreshCurrentUser = vi.fn().mockResolvedValue({ status: 'cancelled' })
  const user = { userId: 'a', username: 'alice', nickname: 'Alice', isAdmin }
  render(<AuthenticationContext.Provider value={{
    state: { status: 'authenticated', user }, login: vi.fn(), logout: vi.fn(), retry: vi.fn(), refreshCurrentUser,
    invalidateAdminAccess: vi.fn(), identityRevision: 1, refreshRevision: 1, isLoggingIn: false, isLoggingOut: false,
  }}><MemoryRouter><MarketPage /></MemoryRouter></AuthenticationContext.Provider>)
  return { fetchMock, refreshCurrentUser }
}

afterEach(() => { cleanup(); vi.unstubAllGlobals() })

const official = { ...source, repository: 'gudianbustu/RoundTableMeeting.Extensions', repositoryId: 1495963388 }
const officialUrl = 'https://github.com/' + official.repository
const empty = { ...view, sources: [] }

it.each([[false, true], [true, false]])('shows the default source read-only for admin=%s and canManage=%s', async (admin, canManage) => {
  const { fetchMock } = setup([{ ...view, canManage }], admin)
  fireEvent.click(await screen.findByRole('tab', { name: '插件源 2' }))
  expect(screen.getByText(officialUrl)).toBeVisible()
  expect(screen.getByText('未订阅')).toBeVisible()
  expect(screen.getByText(source.name)).toBeVisible()
  expect(screen.queryByRole('button', { name: '预览官方源' })).toBeNull()
  expect(fetchMock).toHaveBeenCalledTimes(1)
})

it('previews only on demand, pins the repository ID and restores the entry after removal', async () => {
  const subscribed = { ...view, sources: [{ ...official, repository: official.repository.toLowerCase() }] }
  const { fetchMock } = setup([empty, empty, official, subscribed, subscribed, empty, empty])
  fireEvent.click(await screen.findByRole('tab', { name: '插件源 1' }))
  expect(screen.getByText('官方')).toBeVisible()
  expect(screen.getByText(officialUrl)).toBeVisible()
  fireEvent.click(screen.getByRole('button', { name: '刷新状态' }))
  const preview = screen.getByRole('button', { name: '预览官方源' })
  await waitFor(() => expect(preview).toBeEnabled())
  expect(fetchMock).toHaveBeenCalledTimes(2)
  expect(fetchMock).toHaveBeenCalledWith('/api/market', expect.not.objectContaining({ method: 'POST' }))
  fireEvent.click(preview)
  expect(await screen.findByRole("dialog")).toHaveTextContent(String(official.repositoryId))
  expect(fetchMock).toHaveBeenNthCalledWith(3, '/api/market/preview', expect.objectContaining({
    body: JSON.stringify({ repository: officialUrl }),
  }))
  expect(fetchMock).toHaveBeenCalledTimes(3)
  fireEvent.click(screen.getByRole('button', { name: '确认仓库并订阅' }))
  expect(await screen.findByRole('button', { name: /安\s*装/ })).toBeVisible()
  expect(fetchMock).toHaveBeenNthCalledWith(4, '/api/market/subscribe', expect.objectContaining({
    body: JSON.stringify({ repository: official.repository, repositoryId: official.repositoryId }),
  }))
  fireEvent.click(screen.getByRole('tab', { name: '插件源 1' }))
  expect(screen.getAllByRole('article')).toHaveLength(1)
  expect(screen.getByText('官方')).toBeVisible()
  expect(screen.queryByText('未订阅')).toBeNull()
  fireEvent.click(screen.getByRole('button', { name: /刷\s*新$/ }))
  await screen.findByText('已刷新插件源。')
  fireEvent.click(screen.getByRole('button', { name: '取消订阅' }))
  fireEvent.click(await screen.findByRole('button', { name: '确认取消订阅' }))
  expect(await screen.findByText('未订阅')).toBeVisible()
  fireEvent.click(screen.getByRole('button', { name: '刷新状态' }))
  await waitFor(() => expect(screen.getByRole('button', { name: '预览官方源' })).toBeEnabled())
  expect(fetchMock).toHaveBeenCalledTimes(7)
})

it.each([
  [{ ...official, repositoryId: 7 }, '仓库身份与官方插件源不符，已中止预览。'],
  [{ ...official, repository: 'example/tools' }, '仓库身份与官方插件源不符，已中止预览。'],
  [Response.json({ detail: '该仓库尚未提供可用目录' }, { status: 400 }), '该仓库尚未提供可用目录'],
  [Response.json({ detail: '无法获取 GitHub 资源' }, { status: 502 }), '无法获取 GitHub 资源'],
] as const)('blocks invalid official previews %#', async (reply, message) => {
  const { fetchMock } = setup([empty, reply])
  fireEvent.click(await screen.findByRole('tab', { name: '插件源 1' }))
  fireEvent.click(screen.getByRole('button', { name: '预览官方源' }))
  expect(await screen.findByText(message)).toBeVisible()
  expect(screen.queryByRole('dialog')).toBeNull()
  expect(fetchMock).toHaveBeenCalledTimes(2)
})

it('previews a repository, subscribes, stages only the confirmed digest, then cancels the plan', async () => {
  const { fetchMock } = setup([{ ...view, sources: [] }, source, view, { ...view, pending: [pending] }, view])
  fireEvent.click(await screen.findByRole('button', { name: '添加 GitHub 源' }))
  fireEvent.change(screen.getByLabelText('公开仓库地址'), { target: { value: 'https://github.com/example/tools' } })
  fireEvent.click(screen.getByRole('button', { name: '预览插件' }))
  expect(await screen.findByText(source.description)).toBeInTheDocument()
  expect(screen.getByRole('dialog')).toHaveTextContent('SDK 0.1.0 · linux-x64')
  expect(screen.getByRole('dialog')).toHaveTextContent('标签 · 协作')
  expect(screen.getByRole('dialog')).toHaveTextContent(String(source.repositoryId))
  expect(screen.getByRole('dialog')).toHaveTextContent('仓库易主')
  expect(fetchMock).toHaveBeenCalledTimes(2)
  fireEvent.click(await screen.findByRole('button', { name: '确认仓库并订阅' }))
  expect(fetchMock).toHaveBeenNthCalledWith(3, '/api/market/subscribe', expect.objectContaining({
    method: 'POST', body: JSON.stringify({ repository: source.repository, repositoryId: source.repositoryId }),
  }))
  fireEvent.click(await screen.findByRole('button', { name: /安\s*装/ }))
  expect(screen.getByText(/第三方服务端代码/)).toBeInTheDocument()
  expect(screen.getByText(pkg.sha256)).toBeInTheDocument()
  expect(screen.getByRole('dialog')).toHaveTextContent(String(source.repositoryId))
  expect(fetchMock).toHaveBeenCalledTimes(3)
  fireEvent.click(screen.getByRole('button', { name: '信任并安装' }))
  expect(await screen.findByText('可立即应用，或等待圆桌服务重启。')).toBeInTheDocument()
  expect(fetchMock).toHaveBeenNthCalledWith(4, '/api/market/stage', expect.objectContaining({
    method: 'POST', body: JSON.stringify({ id: 'vote', version: plugin.version, sha256: pkg.sha256, repositoryId: 7 }),
  }))
  fireEvent.click(screen.getByRole('button', { name: /撤\s*销/ }))
  expect(await screen.findByText('已撤销待执行的操作。')).toBeInTheDocument()
  expect(fetchMock).toHaveBeenNthCalledWith(5, '/api/market/cancel', expect.objectContaining({
    method: 'POST', body: JSON.stringify({ id: 'vote', ticket: pending.ticket }),
  }))
  expect(screen.queryByRole('button', { name: '立即应用' })).not.toBeInTheDocument()
})

it('lets a viewer search and inspect subscribed sources without any write action', async () => {
  const { fetchMock } = setup([{ ...view, canManage: false }], false)
  expect(await screen.findByText('匿名投票')).toBeInTheDocument()
  expect(screen.queryByText('添加 GitHub 源')).not.toBeInTheDocument()
  const input = screen.getByLabelText('搜索插件')
  fireEvent.change(input, { target: { value: '不存在' } })
  expect(screen.queryByText('匿名投票')).not.toBeInTheDocument()
  fireEvent.change(input, { target: { value: 'TOOLS' } })
  expect(screen.getByText('匿名投票')).toBeInTheDocument()
  fireEvent.click(screen.getByRole('tab', { name: /插件源/ }))
  fireEvent.click(screen.getByRole('button', { name: /查\s*看/ }))
  const dialog = within(screen.getByRole('dialog'))
  expect(dialog.getByText('插件源详情')).toBeInTheDocument()
  expect(dialog.queryByText('上一步')).not.toBeInTheDocument()
  expect(dialog.getByText(String(source.repositoryId))).toBeInTheDocument()
  expect(dialog.queryByText('确认仓库并订阅')).not.toBeInTheDocument()
  expect(fetchMock).toHaveBeenCalledTimes(1)
})

it('binds uninstall to the displayed repository and installation', async () => {
  const instance = '737cb6ea-5415-46ee-9410-9a9c2801b79c'
  const { fetchMock } = setup([{ ...view, installed: [{ ...installed, instance }] }, view, view])
  fireEvent.click(await screen.findByRole('button', { name: /卸\s*载/ }))
  fireEvent.click(within(await screen.findByRole('dialog')).getByRole('button', { name: '确认卸载' }))
  await waitFor(() => expect(fetchMock).toHaveBeenCalledWith('/api/market/uninstall', expect.objectContaining({
    method: 'POST', body: JSON.stringify({ id: 'vote', version: '1.9.0', repositoryId: 7, instance }),
  })))
})

it('shows impact on upgrades and disables uninstall while rooms or events reference the plugin', async () => {
  setup([{ ...view, installed: [{ ...installed, roomCount: 2, eventCount: 3 }] }])
  expect(await screen.findByRole('button', { name: /卸\s*载/ })).toBeDisabled()
  fireEvent.click(screen.getByRole('button', { name: /更\s*新/ }))
  expect(screen.getByText(/正在使用的房间 2 个，待交付事件 3 条/)).toBeInTheDocument()
})

it('preserves a detached installation and its local failure status', async () => {
  setup([{ ...view, sources: [], installed: [{ ...installed, loaded: false }], issues: [{ id: 'vote', message: '初始化未完成' }] }])
  expect(await screen.findByText('已取消订阅')).toBeInTheDocument()
  expect(screen.getByText('加载失败')).toBeInTheDocument()
  expect(screen.getByText('初始化未完成')).toBeInTheDocument()
  expect(screen.queryByRole('button', { name: /更\s*新/ })).not.toBeInTheDocument()
})

it('closes confirmations on loss of admin permission', async () => {
  const { refreshCurrentUser } = setup([view, Response.json({ detail: '权限已失效' }, { status: 403 })])
  fireEvent.click(await screen.findByRole('button', { name: /安\s*装/ }))
  fireEvent.click(screen.getByRole('button', { name: '信任并安装' }))
  await waitFor(() => expect(refreshCurrentUser).toHaveBeenCalled())
  expect(screen.queryByRole('dialog')).not.toBeInTheDocument()
  expect(screen.queryByText('添加 GitHub 源')).not.toBeInTheDocument()
  expect(screen.getByText('权限已失效')).toBeInTheDocument()
})

it('never offers cross-repository takeover, wrong binaries or older versions', () => {
  const reserved = { id: plugin.id, repositoryId: 8, repository: 'other/repo', version: '1.0.0' }
  for (const changed of [
    { reservations: [reserved] }, { platform: 'osx-arm64' }, { sdkVersion: '0.5.0' }, { pending: [pending] },
    { installed: [{ ...installed, version: '2.0.0' }] }, { installed: [{ ...installed, repositoryId: null }] },
  ]) expect(listPlugins({ ...view, ...changed })[0].offer).toBeUndefined()
})

it('binds the hot update to the reviewed ticket and shows its actual result', async () => {
  const plan = { ...pending, operation: 'update' as const }
  const { fetchMock } = setup([
    { ...view, pending: [plan], installed: [{ ...installed, roomCount: 3 }] },
    { ...view, installed: [{ ...installed, version: plugin.version }] },
  ])
  fireEvent.click(await screen.findByRole('button', { name: '立即应用' }))
  const dialog = screen.getByRole('dialog')
  expect(dialog).toHaveTextContent(String(source.repositoryId))
  expect(dialog).toHaveTextContent('3 个房间使用中')
  expect(dialog).toHaveTextContent('短暂中断')
  expect(fetchMock).toHaveBeenCalledTimes(1)
  fireEvent.click(within(dialog).getByRole('button', { name: '确认应用' }))
  expect(await screen.findByText('操作已生效。')).toBeInTheDocument()
  expect(fetchMock).toHaveBeenLastCalledWith('/api/market/apply', expect.objectContaining({
    method: 'POST', body: JSON.stringify({ id: plugin.id, ticket: plan.ticket }),
  }))
  expect(screen.queryByRole('button', { name: '立即应用' })).not.toBeInTheDocument()
})

it('reports a rolled-back application instead of success', async () => {
  setup([{ ...view, pending: [pending] }, { ...view, issues: [{ id: plugin.id, message: '加载失败，已回退' }] }])
  fireEvent.click(await screen.findByRole('button', { name: '立即应用' }))
  fireEvent.click(screen.getByRole('button', { name: '确认应用' }))
  expect(await screen.findByText('加载失败，已回退')).toBeInTheDocument()
  expect(screen.queryByText('操作已生效。')).not.toBeInTheDocument()
})

it('shows read-only pending operations to ordinary users', async () => {
  setup([{ ...view, pending: [{ ...pending, ticket: null }], canManage: false }], false)
  expect(await screen.findByText('管理员应用操作或圆桌服务重启后生效。')).toBeInTheDocument()
  expect(screen.queryByRole('button', { name: '立即应用' })).not.toBeInTheDocument()
  expect(screen.queryByRole('button', { name: /撤\s*销/ })).not.toBeInTheDocument()
})

it('requires explicit publishing, refreshes the chosen version, and withdraws only that listing', async () => {
  const post = { repositoryId: source.repositoryId, id: plugin.id, version: plugin.version, reason: '便于收集反馈' }
  const published = { ...view, published: [post] }
  const { fetchMock } = setup([view, published, published, view])
  fireEvent.click(await screen.findByRole('tab', { name: /插件源/ }))
  fireEvent.click(screen.getByRole('button', { name: '查看与发布' }))
  fireEvent.click(screen.getByRole('button', { name: '发布到社区' }))
  fireEvent.change(screen.getByLabelText('站点推荐理由（选填）'), { target: { value: post.reason } })
  expect(fetchMock).toHaveBeenCalledTimes(1)
  fireEvent.click(screen.getByRole('button', { name: '确认公开' }))
  expect(await screen.findByText('插件已在本站社区公开展示。')).toBeInTheDocument()
  expect(fetchMock).toHaveBeenNthCalledWith(2, '/api/market/publish', expect.objectContaining({
    method: 'POST', body: JSON.stringify({ repositoryId: post.repositoryId, id: post.id, version: post.version, reason: post.reason }),
  }))
  fireEvent.click(screen.getByRole('button', { name: '查看与发布' }))
  fireEvent.click(screen.getByRole('button', { name: '更新公开信息' }))
  expect(screen.getByLabelText('站点推荐理由（选填）')).toHaveValue(post.reason)
  fireEvent.click(screen.getByRole('button', { name: '确认更新' }))
  expect(await screen.findByText('插件已在本站社区公开展示。')).toBeInTheDocument()
  fireEvent.click(screen.getByRole('button', { name: '查看与发布' }))
  fireEvent.click(screen.getByRole('button', { name: '停止公开' }))
  fireEvent.click(screen.getByRole('button', { name: '确认停止公开' }))
  expect(await screen.findByText('插件已停止公开展示。')).toBeInTheDocument()
  expect(fetchMock).toHaveBeenLastCalledWith('/api/market/unpublish', expect.objectContaining({
    method: 'POST', body: JSON.stringify({ repositoryId: source.repositoryId, id: plugin.id }),
  }))
})
