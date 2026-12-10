import { useEffect, useRef, type ReactNode } from 'react'
import type { SceneFeedback } from '@roundtable/scene-sdk'
import { showFeedback } from './feedback'

export function FeedbackNotice({title, description, type = 'error', action}: SceneFeedback & {action?: ReactNode}) {
  const last = useRef<SceneFeedback | null>(null)
  useEffect(() => {
    if (last.current?.title === title && last.current.description === description && last.current.type === type) return
    last.current = {title, description, type}
    showFeedback(description ? 'notify' : 'toast', {title, description, type})
  }, [title, description, type])
  return <>{action}</>
}
