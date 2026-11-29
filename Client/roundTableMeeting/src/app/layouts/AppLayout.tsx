import { Link, Outlet } from 'react-router-dom'

/** 为状态页面提供统一页头、首页链接和子路由内容区域。 */
export function AppLayout() {
  return <div className="status-shell">
    <header className="status-brand"><Link to="/"><img src="/roundtable-mark.png" alt="" />圆桌会议</Link></header>
    <main><Outlet /></main>
  </div>
}
