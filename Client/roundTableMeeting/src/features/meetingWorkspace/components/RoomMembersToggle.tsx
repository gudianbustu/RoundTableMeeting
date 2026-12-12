import { useEffect, useState } from 'react'
import { AvatarImage } from '@/features/avatars/AvatarImage'
import { getSceneMembers } from '../api/getSceneMembers'
import type { RoomMember } from '@roundtable/scene-sdk'
import type { MeetingDetails } from '../types/meetingWorkspace'

/** 用授权名单展示当前房间的在线人数和成员入口。 */
export function RoomMembersToggle({ meeting, onClick }: { meeting?: MeetingDetails | null; onClick: () => void }) {
  const [summary, setSummary] = useState<{ total: number; online: RoomMember[] }>()
  useEffect(() => {
    if (!meeting) return
    let controller: AbortController
    const refresh = async () => {
      controller?.abort()
      controller = new AbortController()
      const { signal } = controller
      try {
        const roster = await getSceneMembers(meeting.meetingId, signal)
        const members = roster.members.filter(member => member.membershipState === 'joined')
        if (!signal.aborted) setSummary({ total: members.length, online: members.filter(member => member.online) })
      } catch {
        if (!signal.aborted) setSummary(undefined)
      }
    }
    const changed = (event: Event) => {
      if ((event as CustomEvent<string>).detail === meeting.meetingId) void refresh()
    }
    window.addEventListener('roundtable:room-members-changed', changed)
    void refresh()
    return () => {
      controller.abort()
      window.removeEventListener('roundtable:room-members-changed', changed)
    }
  }, [meeting])
  return <button type="button" className="workspace-members-toggle" disabled={!meeting} onClick={onClick}
    aria-label={summary ? `成员 ${summary.total}，${summary.online.length} 位在线` : '成员，在线状态待获取'}>
    {!!summary?.online.length && <span className="workspace-member-faces" aria-hidden="true">{summary.online.slice(0, 3).map(person =>
      <i key={person.participantId}><AvatarImage src={person.avatarUrl} colorSlot={person.avatarColorSlot} fallback={Array.from(person.displayName)[0]} /></i>)}</span>}
    {summary ? `${summary.online.length}/${summary.total} 在线` : '… 在线'}
  </button>
}
