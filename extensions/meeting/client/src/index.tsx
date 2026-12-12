import { createRoot } from 'react-dom/client'
import type { SceneClient } from '@roundtable/scene-sdk'
import { MeetingWorkspace } from './Whiteboard'

export function mount(element: HTMLElement, client: SceneClient) {
  const root = createRoot(element)
  root.render(<MeetingWorkspace client={client}/>)
  return () => root.unmount()
}
