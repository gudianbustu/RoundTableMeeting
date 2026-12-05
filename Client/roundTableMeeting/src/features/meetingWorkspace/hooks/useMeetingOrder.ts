import { useRef, useState } from 'react'
import type { MeetingListItem } from '../types/meetingWorkspace'

/** 服务端确定当前账号的目录顺序，移动后重新读取。 */
export function useMeetingOrder(meetings: MeetingListItem[], refresh?: () => void) {
  const pending = useRef(false)
  const [orderError, setOrderError] = useState('')
  async function move(from: string, target: string) {
    const start = meetings.findIndex(m => m.meetingId === from)
    const end = meetings.findIndex(m => m.meetingId === target)
    if (pending.current || start < 0 || end < 0 || start === end) return
    pending.current = true
    setOrderError('')
    try {
      const result = await fetch('/api/meetings/' + encodeURIComponent(from) + '/order', {
        method: 'POST', credentials: 'same-origin', headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({ targetId: target, after: start < end }),
      })
      if (!result.ok) throw new Error()
    } catch {
      setOrderError('会议排序保存失败，请重试。')
    } finally {
      pending.current = false
      refresh?.()
    }
  }
  return { ordered: meetings, move, orderError }
}
