import { afterEach, expect, it, vi } from 'vitest'
import { cleanup, fireEvent, render, screen, waitFor } from '@testing-library/react'
import { MemoryRouter } from 'react-router-dom'
import { AuthenticationContext } from '@/features/authentication/context/AuthenticationContext'
import { MarketPage } from '@/features/market/MarketPage'

afterEach(() => { cleanup(); vi.unstubAllGlobals() })

it('requires separate consent to replace a source with active rooms', async () => {
  const pkg = { platform: 'linux-x64', asset: 'vote.zip', sha256: 'a'.repeat(64) }
  const plugin = { id: 'vote', name: '投票', tags: [], version: '1.0.0', sdkVersion: '0.1.0',
    description: '', release: 'vote-v1.0.0', packages: [pkg] }
  const old = { id: plugin.id, repositoryId: 7, repository: 'old/repo', version: '2.0.0', impact: 'snapshot' }
  const view = { platform: pkg.platform, sdkVersion: plugin.sdkVersion, canManage: true,
    sources: [{ repositoryId: 9, repository: 'new/repo', name: '新仓库', plugins: [plugin] }],
    installed: [{ ...old, name: plugin.name, tags: [], loaded: true, roomCount: 3, eventCount: 2 }],
    pending: [], issues: [], reservations: [old], published: [] }
  const requests = vi.fn(async () => Response.json(view))
  vi.stubGlobal('fetch', requests)
  const user = { userId: 'a', username: 'alice', nickname: 'Alice', isAdmin: true }
  render(<AuthenticationContext.Provider value={{
    state: { status: 'authenticated', user }, login: vi.fn(), logout: vi.fn(), retry: vi.fn(), refreshCurrentUser: vi.fn(),
    invalidateAdminAccess: vi.fn(), identityRevision: 1, refreshRevision: 1, isLoggingIn: false, isLoggingOut: false,
  }}><MemoryRouter><MarketPage /></MemoryRouter></AuthenticationContext.Provider>)
  fireEvent.click(await screen.findByRole('button', { name: /换\s*源/ }))
  const dialog = screen.getByRole('dialog').textContent
  for (const label of ['old/repo', 'new/repo', '房间 3 个', '撤销旧待办', pkg.sha256]) expect(dialog).toContain(label)
  expect(requests).toHaveBeenCalledTimes(1)
  fireEvent.click(screen.getByRole('button', { name: '信任并换源' }))
  await waitFor(() => expect(requests).toHaveBeenCalledWith('/api/market/replace',
    expect.objectContaining({ body: expect.stringContaining('"impact":"snapshot"') })))
})
