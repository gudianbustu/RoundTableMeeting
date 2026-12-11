import { clearResources } from '../api/messageResources'
const attachmentClient = vi.hoisted(() => ({
  context: {meetingId:'meeting'},
  binary: vi.fn(async () => new Response('attachment'))
}))
vi.mock('@/sceneClient', () => ({useMeetingClient: () => attachmentClient}))
import { cleanup, fireEvent, render, screen, waitFor } from '@testing-library/react'
import { beforeEach, afterEach, expect, it, vi } from 'vitest'
import { MeetingAttachmentList } from './MeetingAttachmentList'
import { listAttachments } from '../api/messageResources'

vi.mock('../api/messageResources', async original => ({ ...await original<object>(), listAttachments: vi.fn() }))
vi.mock('./AttachmentCard', async original => ({ ...await original<object>(), default: ({ file, onPreview }: { file: { name: string }; onPreview: () => void }) => <button onClick={onPreview}>{file.name}</button> }))
beforeEach(() => {
  Object.defineProperty(URL,'createObjectURL',{configurable:true,value:() => 'blob:test-' + crypto.randomUUID()})
  Object.defineProperty(URL,'revokeObjectURL',{configurable:true,value:vi.fn()})
})
afterEach(clearResources)
afterEach(() => { cleanup(); vi.clearAllMocks() })
const row = (id: string, mediaType: string) => ({ attachment: { attachmentId: id, name: id, mediaType, sizeBytes: 1, state: 'bound' }, messageId: `message-${id}`, sequence: 9, author: 'Alice', createdAt: new Date() })

it('keeps file and image tabs separate while retaining scope, shared pagination and locate', async () => {
  vi.mocked(listAttachments).mockResolvedValueOnce({ items: [row('report.pdf', 'application/pdf')], nextBeforeSequence: 8 })
    .mockResolvedValueOnce({ items: [row('motion.gif', 'image/gif')], nextBeforeSequence: undefined })
  const locate = vi.fn().mockResolvedValue(undefined)
  render(<MeetingAttachmentList meetingId="meeting" scope="private" peerParticipantId="bob" onLocate={locate} />)
  fireEvent.click(screen.getByRole('button', { name: '附件列表' }))
  expect(await screen.findByRole('button', {name:'report.pdf'})).toBeVisible()
  fireEvent.click(screen.getByRole('tab', { name: '图片' }))
  expect(await screen.findByText('当前已加载内容中暂无图片，可继续加载更早附件。')).toBeVisible()
  expect(screen.queryByText('report.pdf')).toBeNull()
  expect(listAttachments).toHaveBeenCalledTimes(1)
  fireEvent.click(screen.getByRole('button', { name: '加载更早附件' }))
  expect(await screen.findByRole('button', {name:'motion.gif'})).toBeVisible()
  expect(listAttachments).toHaveBeenLastCalledWith('meeting', { scope: 'private', peerParticipantId: 'bob', limit: 50, beforeSequence: 8 }, expect.any(AbortSignal))
  fireEvent.click(screen.getByRole('tab', { name: '文件' }))
  expect(await screen.findByRole('button', {name:'report.pdf'})).toBeVisible()
  expect(screen.queryByText('motion.gif')).toBeNull()
  fireEvent.click(screen.getByRole('button', { name: '跳转原消息' }))
  await waitFor(() => expect(locate).toHaveBeenCalledWith('message-report.pdf'))
})
it('shows a definitive empty state only after the available pages are exhausted', async () => {
  vi.mocked(listAttachments).mockResolvedValue({ items: [], nextBeforeSequence: undefined })
  render(<MeetingAttachmentList meetingId="meeting" scope="public" onLocate={vi.fn()} />)
  fireEvent.click(screen.getByRole('button', { name: '附件列表' }))
  expect(await screen.findByText('此交流范围还没有文件')).toBeVisible()
  fireEvent.click(screen.getByRole('tab', { name: '图片' }))
  expect(await screen.findByText('此交流范围还没有图片')).toBeVisible()
  expect(screen.queryByRole('button', { name: '加载更早附件' })).toBeNull()
})

it('opens the scoped drawer gallery and loads older images across non-image pages', async () => {
  const latest = { ...row('latest.png', 'image/png'), sequence: 21, author: 'Beta' }
  const other = { ...row('other.png', 'image/png'), sequence: 20, author: 'Ada' }
  const earlier = { ...row('first.png', 'image/png'), sequence: 3, author: 'Beta' }
  vi.mocked(listAttachments)
    .mockResolvedValueOnce({ items: [latest, other], nextBeforeSequence: 20 })
    .mockResolvedValueOnce({ items: [row('middle.pdf', 'application/pdf')], nextBeforeSequence: 9 })
    .mockResolvedValueOnce({ items: [earlier], nextBeforeSequence: undefined })
  render(<MeetingAttachmentList meetingId="meeting" scope="private" peerParticipantId="beta" onLocate={vi.fn()} />)
  fireEvent.click(screen.getByRole('button', { name: '附件列表' }))
  fireEvent.click(await screen.findByRole('tab', { name: '图片' }))
  fireEvent.click(await screen.findByRole('button', { name: 'other.png' }))
  expect(await screen.findByText('Ada · 私聊')).toBeInTheDocument()
  expect(screen.getByRole('button', { name: '查看 latest.png' })).toBeEnabled()
  fireEvent.click(screen.getByRole('button', { name: '上一张图片' }))
  expect(await screen.findByText('Beta · 私聊')).toBeInTheDocument()
  expect(screen.getByRole('button', { name: '上一张图片' })).toBeDisabled()
  expect(screen.getByRole('button', { name: '查看 first.png' })).toHaveAttribute('aria-current', 'true')
  expect(listAttachments).toHaveBeenLastCalledWith('meeting', { scope: 'private', peerParticipantId: 'beta', beforeSequence: 9, limit: 50 }, expect.any(AbortSignal))
})
