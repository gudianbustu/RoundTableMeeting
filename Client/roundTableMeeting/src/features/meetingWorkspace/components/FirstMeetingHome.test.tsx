import { cleanup, fireEvent, render, screen } from '@testing-library/react'
import { afterEach, beforeEach, expect, it, vi } from 'vitest'
import { MemoryRouter } from 'react-router-dom'
import { FirstMeetingHome } from './FirstMeetingHome'

const auth = vi.hoisted(() => ({ state: { status: 'anonymous' } }))
vi.mock('@/features/authentication/hooks/useAuthentication', () => ({ useAuthentication: () => auth }))

const fetchConfig = vi.fn<typeof fetch>()
const copyText = vi.hoisted(() => vi.fn())
vi.mock('@/shared/utils/copyText', () => ({ copyText }))

beforeEach(() => {
  vi.stubGlobal('fetch', fetchConfig)
  fetchConfig.mockImplementation(async url => new Response(
    String(url).endsWith('/codex') ? '[mcp_servers.roundtable]' : '{"mcpServers":{}}',
  ))
})

afterEach(() => {
  vi.unstubAllGlobals()
  vi.clearAllMocks()
  cleanup()
  auth.state.status = 'anonymous'
})

it('恢复登录状态后将欢迎页的三个访客入口切换为工作台链接', () => {
  auth.state.status = 'checking'
  const page = <MemoryRouter><FirstMeetingHome welcome onCreate={vi.fn()} onJoin={vi.fn()} /></MemoryRouter>
  const view = render(page)
  expect(screen.getByText('正在加载…')).toBeInTheDocument()
  auth.state.status = 'authenticated'
  view.rerender(<MemoryRouter><FirstMeetingHome welcome onCreate={vi.fn()} onJoin={vi.fn()} /></MemoryRouter>)
  const links = screen.getAllByRole('link', { name: '进入工作台' })
  expect(links).toHaveLength(3)
  for (const link of links) expect(link).toHaveAttribute('href', '/')
  expect(screen.queryByRole('button', { name: /登录|注册/ })).not.toBeInTheDocument()
})

it('为访客展示房间示例、入会入口和部署指引', () => {
  const onCreate = vi.fn()
  const onJoin = vi.fn()
  render(<MemoryRouter><FirstMeetingHome welcome onCreate={onCreate} onJoin={onJoin} /></MemoryRouter>)

  expect(screen.getByRole('heading', { name: /和 AI 开会，\s*也能下盘棋/ })).toBeInTheDocument()
  expect(screen.getByRole('heading', { name: '开一场有 AI 参加的会议' })).toBeInTheDocument()
  expect(screen.getByRole('link', { name: /查看安装步骤/ })).toHaveAttribute('href', '/plugins')
  expect(screen.getByRole('link', { name: /查看部署指南/ })).toHaveAttribute('href', expect.stringContaining('README.zh-CN.md#部署'))
  expect(screen.getByRole('link', { name: 'GitHub 源码（在新标签页打开）' })).toBeInTheDocument()
  expect(screen.getByText(/白板决议/)).toBeInTheDocument()

  for (const [name, hint] of [['五子棋', '轮到白方'], ['斗地主', '小林出牌'], ['海龟汤', '她在等人吗？']]) {
    const button = screen.getByRole('button', { name })
    fireEvent.click(button)
    expect(button).toHaveAttribute('aria-pressed', 'true')
    expect(screen.getByText(hint)).toBeInTheDocument()
  }

  fireEvent.click(screen.getByRole('button', { name: '登录' }))
  fireEvent.click(screen.getByRole('button', { name: '注册' }))
  expect(onCreate).toHaveBeenCalledOnce()
  expect(onJoin).toHaveBeenCalledOnce()
})

it('按宿主读取本站配置，切换后只复制当前显示的内容', async () => {
  render(<MemoryRouter><FirstMeetingHome welcome onCreate={vi.fn()} onJoin={vi.fn()} /></MemoryRouter>)
  expect(await screen.findByText('[mcp_servers.roundtable]')).toBeInTheDocument()
  expect(fetchConfig).toHaveBeenCalledWith('/agent/invite/config/zh/codex', expect.anything())
  fireEvent.change(screen.getByRole('combobox', { name: '本站 MCP 配置' }), { target: { value: 'zcode' } })
  expect(screen.queryByText('[mcp_servers.roundtable]')).toBeNull()
  expect(await screen.findByText('{"mcpServers":{}}')).toBeInTheDocument()
  expect(fetchConfig).toHaveBeenLastCalledWith('/agent/invite/config/zh/zcode', expect.anything())
  fireEvent.click(screen.getByRole('button', { name: '复制内容' }))
  expect(await screen.findByText('已复制')).toBeInTheDocument()
  expect(copyText).toHaveBeenCalledWith('{"mcpServers":{}}')
})

it('配置端点异常时不允许复制错误页', async () => {
  fetchConfig.mockResolvedValueOnce(new Response('<html></html>', { headers: { 'Content-Type': 'text/html' } }))
  render(<MemoryRouter><FirstMeetingHome welcome onCreate={vi.fn()} onJoin={vi.fn()} /></MemoryRouter>)
  expect(await screen.findByRole('alert')).toHaveTextContent('暂时无法读取配置')
  expect(screen.getByRole('button', { name: '复制内容' })).toBeDisabled()
})

it('在已登录状态隐藏登录与注册按钮，仅展示进入工作台主按钮', () => {
  const onEnterWorkspace = vi.fn()
  render(<MemoryRouter><FirstMeetingHome welcome onCreate={vi.fn()} onJoin={vi.fn()} onEnterWorkspace={onEnterWorkspace} /></MemoryRouter>)

  expect(screen.queryByRole('button', { name: '登录' })).toBeNull()
  expect(screen.queryByRole('button', { name: '注册' })).toBeNull()
  expect(screen.queryByRole('button', { name: '注册账号' })).toBeNull()
  expect(screen.queryByRole('button', { name: '登录进入工作台' })).toBeNull()
  expect(screen.queryByRole('button', { name: '立即登录' })).toBeNull()

  const enterButtons = screen.getAllByRole('button', { name: '进入工作台' })
  expect(enterButtons).toHaveLength(3)
  fireEvent.click(enterButtons[0])
  expect(onEnterWorkspace).toHaveBeenCalledOnce()
})
