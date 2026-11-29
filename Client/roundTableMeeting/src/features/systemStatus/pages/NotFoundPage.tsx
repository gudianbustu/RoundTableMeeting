import { Typography } from 'antd'
import { Link } from 'react-router-dom'

/** 为未知路由渲染兜底页面 */
export function NotFoundPage() { return <section className="page-state"><Typography.Title level={2}>页面不存在</Typography.Title><Typography.Text>请返回系统状态页面。</Typography.Text><Link to="/system/status">返回系统状态</Link></section> }
