import { createRoot } from 'react-dom/client'
import type { SceneClient } from '@roundtable/scene-sdk'
import { RoomPublicChat } from '../../../../sdk/client/room-chat/src'

export function mount(element: HTMLElement, client: SceneClient) {
  const root = createRoot(element)
  root.render(<RoomPublicChat client={client} meeting/>)
  return () => root.unmount()
}
