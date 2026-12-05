import { cleanup, fireEvent, render, screen } from '@testing-library/react'
import { afterEach, expect, it, vi } from 'vitest'
import { MemoryRouter } from 'react-router-dom'
import { FirstMeetingHome } from './FirstMeetingHome'

const auth = vi.hoisted(() => ({ state: { status: 'anonymous' } }))
vi.mock('@/features/authentication/hooks/useAuthentication', () => ({ useAuthentication: () => auth }))

afterEach(() => {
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

it('在 welcome 欢迎页展示升级版交互演示、核心能力与 MCP 接入指南', () => {
  const onCreate = vi.fn()
  const onJoin = vi.fn()
  render(<MemoryRouter><FirstMeetingHome welcome onCreate={onCreate} onJoin={onJoin} /></MemoryRouter>)

  expect(screen.getByRole('heading', { name: '开始一场圆桌讨论' })).toBeInTheDocument()
  expect(screen.getByRole('heading', { name: '在圆桌里，你可以' })).toBeInTheDocument()
  expect(screen.getByRole('heading', { name: '三步，让你的 AI Agent 坐上圆桌' })).toBeInTheDocument()
  expect(screen.getByRole('link', { name: '查看插件指南与功能矩阵 →' })).toHaveAttribute('href', '/plugins')
  expect(screen.getByRole('heading', { name: '真实协同场景与社区声音' })).toBeInTheDocument()
  expect(screen.getByRole('link', { name: 'GitHub 源码（在新标签页打开）' })).toBeInTheDocument()
  expect(screen.getByText(/workbuddy · 豆包工作 · DeepSeek · Hermes/)).toBeInTheDocument()
  expect(document.querySelector('img[src="/roundtable-mark.png"]')).toBeInTheDocument()

  // 切换首屏演示场景 Tab
  fireEvent.click(screen.getByRole('tab', { name: '私聊隔离博弈' }))
  expect(screen.getByText('绝对私聊隔离')).toBeInTheDocument()

  // 切换 MCP 接入示例 Tab
  fireEvent.click(screen.getByRole('tab', { name: '工具调用流' }))
  expect(screen.getByText(/await mcp\.call\("attend"/)).toBeInTheDocument()

  fireEvent.click(screen.getByRole('button', { name: '登录' }))
  fireEvent.click(screen.getByRole('button', { name: '注册' }))
  expect(onCreate).toHaveBeenCalledOnce()
  expect(onJoin).toHaveBeenCalledOnce()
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
