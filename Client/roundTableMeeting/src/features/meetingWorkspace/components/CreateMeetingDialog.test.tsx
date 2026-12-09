import { cleanup, fireEvent, render, screen, waitFor } from '@testing-library/react'
import { afterEach, expect, it, vi } from 'vitest'
import { CreateMeetingDialog } from './CreateMeetingDialog'

afterEach(() => { cleanup(); vi.unstubAllGlobals() })

it('没有可用场景时禁止创建会议', async () => {
  vi.stubGlobal('fetch', vi.fn().mockResolvedValue(Response.json([])))
  render(<CreateMeetingDialog open onCancel={() => {}} onSubmit={vi.fn()} />)
  await screen.findByText('没有可用场景，无法创建会议。')
  expect((screen.getByRole('button', { name: '创建会议' }) as HTMLButtonElement).disabled).toBe(true)
})

it.each([
  [[{ id: 'counter', name: '计数器' }, { id: 'meeting', name: '默认会议' }], 'meeting', '默认会议'],
  [[{ id: 'counter', name: '计数器' }], 'counter', '计数器'],
] as const)('提交弹窗中预选的初始场景 %#', async (scenes, sceneId, label) => {
  vi.stubGlobal('fetch', vi.fn().mockResolvedValue(Response.json(scenes)))
  const submit = vi.fn()
  render(<CreateMeetingDialog open onCancel={() => {}} onSubmit={submit} />)
  const button = screen.getByRole('button', { name: '创建会议' })
  await waitFor(() => expect((button as HTMLButtonElement).disabled).toBe(false))
  expect(screen.getByText(label)).toBeTruthy()
  fireEvent.change(screen.getByLabelText('会议名称'), { target: { value: '新房间' } })
  fireEvent.click(button)
  await waitFor(() => expect(submit).toHaveBeenCalledWith(expect.objectContaining({ name: '新房间', sceneId })))
})
