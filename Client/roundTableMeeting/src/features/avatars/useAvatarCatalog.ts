import { useCallback, useEffect, useState } from 'react'
import type { AvatarChoice } from './avatar'
import { listAvatars } from './avatarApi'

/** 仅在选择器启用时加载头像目录，向界面提供加载状态和手动重试入口。 */
export function useAvatarCatalog(active: boolean) {
  const [items, setItems] = useState<AvatarChoice[]>([])
  const [status, setStatus] = useState<'loading' | 'ready' | 'error'>('loading')
  const [revision, setRevision] = useState(0)
  const reload = useCallback(() => setRevision(n => n + 1), [])
  const [loadingKey, setLoadingKey] = useState(`${active}:${revision}`)
  if (loadingKey !== `${active}:${revision}`) {
    setLoadingKey(`${active}:${revision}`)
    if (active) setStatus('loading')
  }
  useEffect(() => {
    if (!active) return
    const controller = new AbortController()
    void listAvatars(controller.signal).then(result => {
      if (!controller.signal.aborted) { setItems(result); setStatus('ready') }
    }).catch(() => { if (!controller.signal.aborted) setStatus('error') })
    return () => controller.abort()
  }, [active, revision])
  return { items, status, reload }
}
