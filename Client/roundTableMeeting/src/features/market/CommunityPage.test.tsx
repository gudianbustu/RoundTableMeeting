import { cleanup, fireEvent, render, screen } from '@testing-library/react'
import { afterEach, expect, it, vi } from 'vitest'
import { MemoryRouter } from 'react-router-dom'
import { AuthenticationContext } from '@/features/authentication/context/AuthenticationContext'
import { CommunityPage } from './CommunityPage'
import type { Community, CommunityItem, Review } from './marketApi'

const item: CommunityItem = {
  id: 'poll', repositoryId: 15, repository: 'sample/poll', name: '匿名投票', fingerprint: 'a'.repeat(64),
  description: '收集决策意见', version: '1.0.0', tags: ['办公'], featured: false, reason: '', reviews: [],
}
const review: Review = { nickname: '小张', recommended: true, comment: '很好上手', mine: true }
const community: Community = { signedIn: true, canManage: false, items: [item] }

function setup(replies: Community[]) {
  const signedIn = replies[0].signedIn
  const fetchMock = vi.fn(async () => Response.json(replies.shift()))
  vi.stubGlobal('fetch', fetchMock)
  const user = { userId: 'a', username: 'alice', nickname: '小张', isAdmin: false }
  render(<AuthenticationContext.Provider value={{
    state: signedIn ? { status: 'authenticated', user } : { status: 'anonymous' },
    login: vi.fn(), logout: vi.fn(), retry: vi.fn(), refreshCurrentUser: vi.fn(), invalidateAdminAccess: vi.fn(),
    identityRevision: 1, refreshRevision: 1, isLoggingIn: false, isLoggingOut: false,
  }}><MemoryRouter><CommunityPage /></MemoryRouter></AuthenticationContext.Provider>)
  return fetchMock
}

afterEach(() => { cleanup(); vi.unstubAllGlobals() })

it('ranks featured entries first, then popular ones, without requesting private market data', async () => {
  const featured = { ...item, name: '白板', id: 'board', featured: true, reason: '支持同步编辑' }
  const popular = { ...item, name: '象棋', id: 'chess', reviews: [{ ...review, mine: false }] }
  const fetchMock = setup([{ ...community, signedIn: false, items: [item, popular, featured] }])
  expect((await screen.findAllByRole('article')).map(row => row.getAttribute('aria-label'))).toEqual(['白板', '象棋', '匿名投票'])
  expect(screen.getByText(/支持同步编辑/)).toBeInTheDocument()
  expect(screen.getAllByRole('link', { name: '登录后评价' })[0]).toHaveAttribute('href', '/login')
  expect(screen.queryByRole('button', { name: '写评价' })).not.toBeInTheDocument()
  fireEvent.change(screen.getByLabelText('搜索社区插件'), { target: { value: '匿名投票' } })
  expect(screen.getAllByRole('article')).toHaveLength(1)
  expect(screen.getByRole('link', { name: item.repository })).toHaveAttribute('href', 'https://github.com/sample/poll')
  expect(fetchMock).toHaveBeenCalledExactlyOnceWith('/api/community', expect.objectContaining({ cache: 'no-store' }))
})

it('lets users write, edit and withdraw their own public review', async () => {
  const posted = { ...community, items: [{ ...item, reviews: [review] }] }
  const changed = { ...community, items: [{ ...item, reviews: [{ ...review, recommended: false }] }] }
  const fetchMock = setup([community, posted, changed, community])
  fireEvent.click(await screen.findByRole('button', { name: '写评价' }))
  expect(screen.getByRole('button', { name: '公开评价' })).toBeDisabled()
  fireEvent.click(screen.getByRole('radio', { name: '推荐' }))
  fireEvent.change(screen.getByLabelText('使用体验（选填）'), { target: { value: review.comment } })
  fireEvent.click(screen.getByRole('button', { name: '公开评价' }))
  fireEvent.click(await screen.findByRole('button', { name: '修改评价' }))
  expect(screen.getByLabelText('使用体验（选填）')).toHaveValue(review.comment)
  fireEvent.click(screen.getByRole('radio', { name: '不推荐' }))
  fireEvent.click(screen.getByRole('button', { name: '更新评价' }))
  expect(await screen.findByText(/0 人推荐 · 1 人不推荐/)).toBeInTheDocument()
  expect(fetchMock).toHaveBeenLastCalledWith('/api/community/review', expect.objectContaining({
    method: 'POST', body: JSON.stringify({ repositoryId: item.repositoryId, id: item.id, recommended: false, comment: review.comment }),
  }))
  fireEvent.click(screen.getByRole('button', { name: '修改评价' }))
  fireEvent.click(screen.getByRole('button', { name: '撤回评价' }))
  expect(await screen.findByRole('button', { name: '写评价' })).toBeInTheDocument()
  expect(fetchMock).toHaveBeenLastCalledWith('/api/community/withdraw', expect.objectContaining({
    method: 'POST', body: JSON.stringify({ repositoryId: item.repositoryId, id: item.id }),
  }))
})
