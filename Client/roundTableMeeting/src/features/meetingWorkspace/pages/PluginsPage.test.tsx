import { cleanup, fireEvent, render, screen, waitFor, within } from '@testing-library/react'
import { afterEach, describe, expect, it, vi } from 'vitest'
import { MemoryRouter } from 'react-router-dom'
import { PluginsPage } from './PluginsPage'

const auth = vi.hoisted(() => ({ state: { status: 'anonymous' as 'anonymous' | 'authenticated' | 'checking' }, retry: vi.fn() }))
vi.mock('@/features/authentication/hooks/useAuthentication', () => ({ useAuthentication: () => auth }))

const copyTextMock = vi.hoisted(() => vi.fn(async () => true))
vi.mock('@/shared/utils/copyText', () => ({ copyText: copyTextMock }))

afterEach(() => {
  cleanup()
  auth.state.status = 'anonymous'
  copyTextMock.mockReset()
  copyTextMock.mockResolvedValue(true)
})

describe('PluginsPage', () => {
  it('进入页面时自动将滚动位置重置到顶部', () => {
    const scrollToSpy = vi.spyOn(window, 'scrollTo').mockImplementation(() => {})
    render(<MemoryRouter><PluginsPage /></MemoryRouter>)
    expect(scrollToSpy).toHaveBeenCalledWith({ top: 0, left: 0, behavior: 'instant' })
    scrollToSpy.mockRestore()
  })

  it('展示插件主要作用、四款 Harness 功能矩阵并支持切换接入指南与复制提示词', async () => {
    render(<MemoryRouter><PluginsPage /></MemoryRouter>)

    expect(screen.getByRole('heading', { name: '用你熟悉的 Harness 接入圆桌' })).toBeInTheDocument()
    expect(screen.getByRole('heading', { name: '为什么推荐使用圆桌插件' })).toBeInTheDocument()
    expect(screen.getByRole('heading', { name: '各 Harness 核心能力支持情况' })).toBeInTheDocument()

    // 验证 5 个矩阵能力列标题
    for (const col of ['入会', '离会', '参会模式切换', '空闲会话唤醒', '重启恢复后唤醒']) {
      expect(screen.getByRole('columnheader', { name: col })).toBeInTheDocument()
    }

    // 验证 4 款已开发插件均出现在矩阵中
    for (const harness of ['Codex', 'ZCode', 'DeepSeek Harness', 'Orca']) {
      expect(screen.getByRole('rowheader', { name: new RegExp(harness) })).toBeInTheDocument()
    }

    // Orca 在矩阵中标注插件生效范围
    expect(screen.getByRole('rowheader', { name: /Orca/ })).toHaveTextContent('仅聊天方式')

    // 切换到 ZCode 接入指南
    const guidePicker = screen.getByRole('group', { name: '选择 Harness 接入指南' })
    fireEvent.click(within(guidePicker).getByRole('button', { name: /ZCode/ }))
    expect(screen.getByRole('heading', { name: 'ZCode' })).toBeInTheDocument()
    expect(screen.getByRole('note')).toHaveTextContent('当前暂沿用通用安装提示词与操作步骤')

    // 复制安装提示词
    fireEvent.click(screen.getByRole('button', { name: '复制插件安装提示词' }))
    await waitFor(() => expect(copyTextMock).toHaveBeenCalledOnce())
    expect(screen.getByRole('button', { name: '已复制 ✓' })).toBeInTheDocument()
  })

  it('切换到 Orca 时提示插件仅在以聊天方式启动的 Harness 中可用', () => {
    render(<MemoryRouter><PluginsPage /></MemoryRouter>)

    const guidePicker = screen.getByRole('group', { name: '选择 Harness 接入指南' })
    fireEvent.click(within(guidePicker).getByRole('button', { name: /Orca/ }))

    expect(screen.getByRole('heading', { name: 'Orca' })).toBeInTheDocument()
    const note = screen.getByRole('note')
    expect(note).toHaveTextContent('仅聊天方式启动的 Harness 支持插件')
    expect(note).toHaveTextContent('终端会话不会被注入插件工具')
    expect(screen.getByText('在聊天中安装圆桌插件')).toBeInTheDocument()
  })

  it('在已登录状态下展示进入工作台入口而非登录注册按钮', () => {
    auth.state.status = 'authenticated'
    render(<MemoryRouter><PluginsPage /></MemoryRouter>)

    expect(screen.getByRole('link', { name: '进入工作台' })).toHaveAttribute('href', '/')
    expect(screen.queryByRole('link', { name: '登录' })).toBeNull()
    expect(screen.queryByRole('link', { name: '注册' })).toBeNull()
  })
})
