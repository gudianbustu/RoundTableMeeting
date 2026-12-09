import { SourceRepositoryLink } from '@/shared/components/SourceRepositoryLink'
import { connectRoomDirectory } from '@/features/meetingWorkspace/api/roomDirectoryConnection'
import { useEffect, useState } from 'react'
import { Link, Outlet, useLocation, useNavigate } from 'react-router-dom'
import { displayDesktopNotice } from '@/features/meetingWorkspace/api/desktopNotification'
import { CurrentUserBar, useAuthentication } from '@/features/authentication'

/** 为登录后的子页面提供导航；从会议进入设置时，保留返回该会议的入口。 */
export function AuthenticatedLayout() {
  const { state: authentication } = useAuthentication()
  const user = authentication.status === 'authenticated' ? authentication.user.userId : undefined
  const navigate = useNavigate()
  useEffect(() => user ? connectRoomDirectory(notice => {
    void displayDesktopNotice(user, notice, path => { void navigate(path) }).catch(console.error)
  }) : undefined, [user, navigate])
  const [navigation, setNavigation] = useState<HTMLSpanElement | null>(null)
  const [topbar, setTopbar] = useState<HTMLDivElement | null>(null)
  const { pathname, state } = useLocation()
  const origin = state?.settingsReturnTo
  const returnTo = typeof origin === 'string' && /^\/meetings\/[0-9a-f]{8}(?:-[0-9a-f]{4}){3}-[0-9a-f]{12}\/?$/i.test(origin) ? origin : '/'
  return <main className="app-shell authenticated-shell">
    <header className="app-header top-navigation">
      {pathname.startsWith('/meetings/') && <span ref={setNavigation} id="workspace-navigation-trigger" />}
      <Link className="app-brand" to="/welcome"><img className="brand-mark" src="/roundtable-mark.png" alt="" />圆桌会议</Link>
      {pathname.startsWith('/meetings/') && <div ref={setTopbar} id="workspace-topbar-content" />}
      {pathname === '/' && <SourceRepositoryLink />}
      {pathname.replace(/\/$/, '') === '/admin/avatars' ? <Link to="/settings/profile">返回个人设置 ›</Link> :
        ['/settings/profile', '/users'].includes(pathname.replace(/\/$/, '')) ? <Link to={returnTo}>返回</Link> : <CurrentUserBar />}
    </header>
    <Outlet context={{ navigation, topbar }} />
  </main>
}
