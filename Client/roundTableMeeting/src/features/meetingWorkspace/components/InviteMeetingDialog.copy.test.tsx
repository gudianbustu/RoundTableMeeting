import * as avatarApi from '@/features/avatars/avatarApi'
import { cleanup, fireEvent, render, screen, waitFor } from '@testing-library/react'
import { afterEach, beforeEach, expect, it, vi } from 'vitest'
import { InviteMeetingDialog } from './InviteMeetingDialog'
import { buildAgentInvitePrompt } from '../invitePrompts'

const invitation = { meetingId: 'meeting', meetingCode: 'copy-code' }
let copied: string[]
const original = Object.getOwnPropertyDescriptor(navigator, 'clipboard')
beforeEach(() => {
  window.localStorage.removeItem('roundtable.invitePromptLanguage')
  copied = []
  Object.defineProperty(navigator, 'clipboard', { configurable: true, value: undefined })
  Object.defineProperty(document, 'execCommand', { configurable: true, value: vi.fn(() => { copied.push((document.activeElement as HTMLTextAreaElement).value); return true }) })
})
afterEach(() => {
  cleanup(); vi.restoreAllMocks()
  if (original) Object.defineProperty(navigator, 'clipboard', original)
  else Reflect.deleteProperty(navigator, 'clipboard')
  Reflect.deleteProperty(document, 'execCommand')
})
it('copies human invitation address and code on HTTP', async () => {
  render(<InviteMeetingDialog open meetingName={'  设计\n  评审  '} invitation={invitation} onCancel={() => {}} siteUrl="http://test.local" />)
  fireEvent.click(screen.getByRole('radio', { name: '人类成员' }))
  fireEvent.click(screen.getByRole('button', { name: '复制完整邀请文案' }))
  await waitFor(() => expect(copied).toEqual(['邀请你加入「设计 评审」。\n\n网站地址：http://test.local/#join=copy-code\n\n会议码：copy-code']))
})
it('copies the single-line Agent invitation on HTTP', async () => {
  vi.spyOn(avatarApi, 'listAvatars').mockResolvedValue([{ id: 'fox', name: '狐狸', imageUrl: '/fox.png' }])
  const bind = vi.spyOn(avatarApi, 'bindAgentAvatar').mockResolvedValue('0123456789abcdef0123456789abcdef')
  render(<InviteMeetingDialog open invitation={invitation} onCancel={() => {}} mcpUrl="http://test.local/mcp" />)
  fireEvent.click(screen.getByRole('radio', { name: 'AI Agent' }))
  const page = screen.getByRole('link', {name: '圆桌插件'})
  expect(page).toHaveAttribute('href', '/welcome#sec-plugins')
  expect(page).toHaveAttribute('target', '_blank')
  fireEvent.click(screen.getByRole('button', {name: '复制插件安装提示词'}))
  await waitFor(() => expect(copied).toEqual(['请在 Codex 中将 https://github.com/gudianbustu/RoundTableMeeting 添加为插件市场源，然后安装 roundtable-meeting@roundtable-market。面板 MCP 随插件安装。如果安装前已打开的聊天提示找不到 meeting_panel，请提醒我完成当前工作后重启 Codex，再回到原聊天打开面板。']))
  expect(bind).not.toHaveBeenCalled()
  copied.length = 0
  fireEvent.change(screen.getByLabelText('Agent 显示名称'), { target: { value: '助手😀' } })
  expect(await screen.findByRole('radio', { name: '狐狸' })).toBeChecked()
  fireEvent.click(screen.getByRole('button', { name: '生成永久邀请' }))
  expect(bind).toHaveBeenCalledWith(invitation.meetingId, '助手😀', 'fox', false)
  await waitFor(() => expect(copied).toHaveLength(1))
  expect(copied[0]).toBe(buildAgentInvitePrompt('http://test.local/mcp', '0123456789abcdef0123456789abcdef', 'zh'))
  fireEvent.click(await screen.findByRole('button', { name: '复制邀请提示词' }))
  await waitFor(() => expect(copied).toEqual([copied[0], copied[0]]))
  const language = screen.getByRole('button', { name: '切换为英文提示词' })
  expect(language).toHaveTextContent('中')
  fireEvent.click(language)
  const english = buildAgentInvitePrompt('http://test.local/mcp', '0123456789abcdef0123456789abcdef', 'en')
  expect(screen.getByRole('region', { name: 'Agent 接入提示词' })).toHaveTextContent(english)
  fireEvent.click(screen.getByRole('button', { name: '复制邀请提示词' }))
  await waitFor(() => expect(copied.at(-1)).toBe(english))
  fireEvent.click(screen.getByRole('radio', { name: '人类成员' }))
  fireEvent.click(screen.getByRole('radio', { name: 'AI Agent' }))
  expect(screen.queryByRole('button', { name: /切换为.*提示词/ })).toBeNull()
  expect(screen.queryByRole('region', { name: 'Agent 接入提示词' })).toBeNull()
  expect(bind).toHaveBeenCalledTimes(1)
  fireEvent.change(screen.getByLabelText('Agent 显示名称'), { target: { value: '助手' } })
  fireEvent.click(await screen.findByRole('button', { name: '生成临时邀请' }))
  expect(await screen.findByRole('button', { name: '切换为中文提示词' })).toHaveTextContent('En')
  expect(copied.at(-1)).toBe(english)
})
