import { createContext, useContext } from 'react'
import type { SceneClient } from '@roundtable/scene-sdk'

export const MeetingClient = createContext<SceneClient | null>(null)
export function useMeetingClient() {
  const client = useContext(MeetingClient)
  if (!client) throw Error('会议扩展尚未连接。')
  return client
}
