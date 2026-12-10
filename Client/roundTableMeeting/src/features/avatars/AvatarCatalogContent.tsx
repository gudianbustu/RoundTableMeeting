import { FeedbackNotice } from '@/shared/FeedbackNotice'
import { Button, Empty, Spin } from 'antd'
import type { ReactNode } from 'react'
import type { useAvatarCatalog } from './useAvatarCatalog'

/** 根据头像库的加载、失败或空列表状态提供反馈，有可用头像时显示选择区。 */
export function AvatarCatalogContent({ catalog, children }: { catalog: ReturnType<typeof useAvatarCatalog>; children: ReactNode }) {
  if (catalog.status === 'loading') return <Spin aria-label="正在加载头像" />
  if (catalog.status === 'error') return <FeedbackNotice title="头像库加载失败。" action={<Button type="link" onClick={catalog.reload}>重试</Button>}/>
  if (!catalog.items.length) return <Empty image={Empty.PRESENTED_IMAGE_SIMPLE} description="暂无可用头像" />
  return <>{children}</>
}
