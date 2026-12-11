import { useEffect, useRef, type ReactNode } from 'react'
import type { SceneFeedback } from '@roundtable/scene-sdk'
import { useMeetingClient } from './sceneClient'

export function FeedbackNotice({title, description, type = 'error', action}: SceneFeedback & {action?: ReactNode}) {
  const client = useMeetingClient()
  const last = useRef<SceneFeedback | null>(null)
  useEffect(() => {
    if (last.current?.title === title && last.current.description === description && last.current.type === type) return
    last.current = {title, description, type}
    const shown = description ? client.feedback.notify({title, description, type}) : client.feedback.toast({text: title, type})
    void shown.catch(console.error)
  }, [title, description, type, client])
  return <>{action}</>
}
