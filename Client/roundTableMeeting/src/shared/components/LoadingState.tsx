import { BrandOrbit } from './BrandOrbit'

/** 路由或请求初始化期间共用的加载状态 */
export function LoadingState() {
  return <div className="page-state" aria-label="正在加载"><BrandOrbit className="page-state-orbit" /><p>正在加载…</p></div>
}
