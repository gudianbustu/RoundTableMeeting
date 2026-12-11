import { useEffect, useRef, useState, type ReactNode } from 'react'
import { useMeetingClient } from '@/sceneClient'
import { loadAttachment } from '../api/messageResources'
import type { ChatAttachment } from '../types/realtimeChat'

/** 附件进入可视区域后通过场景通道读取，失败时保留消息和重试入口。 */
export function AttachmentContent({file, children}: {file: ChatAttachment; children: (url: string) => ReactNode}) {
  const client = useMeetingClient()
  const host = useRef<HTMLSpanElement>(null)
  const [url, setUrl] = useState('')
  const [failed, setFailed] = useState(false)
  const [attempt, setAttempt] = useState(0)
  useEffect(() => {
    let active = true
    const load = () => {
      void loadAttachment(client,file.attachmentId).then(value => { if (active) setUrl(value) })
        .catch(() => { if (active) setFailed(true) })
    }
    const observer = typeof IntersectionObserver === 'undefined' ? undefined : new IntersectionObserver(entries => {
      if (entries.some(entry => entry.isIntersecting)) { observer?.disconnect(); load() }
    }, {rootMargin:'120px'})
    if (observer && host.current) observer.observe(host.current)
    else load()
    return () => { active = false; observer?.disconnect() }
  }, [attempt, client, file.attachmentId])
  if (url) return <>{children(url)}</>
  return <span ref={host}>{failed ? <button onClick={() => { setFailed(false); setAttempt(n => n + 1) }}>重新读取 {file.name}</button> : file.name}</span>
}
