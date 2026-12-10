import { useEffect, useState } from 'react'
import { AvatarImage } from '@/features/avatars/AvatarImage'
import { getMeetingDetails } from '../api/getMeetingDetails'
import type { MeetingDetails, Participant } from '../types/meetingWorkspace'

export function RoomMembersToggle({ meeting, onClick }: { meeting?: MeetingDetails | null; onClick: () => void }) {
  const [summary, setSummary] = useState<{ total: number; online: Participant[] }>()
  useEffect(() => {
    if (!meeting) return
    let controller: AbortController
    const refresh = async (reload: boolean) => {
      controller?.abort()
      controller = new AbortController()
      const { signal } = controller
      try {
        const [details, response] = await Promise.all([
          reload ? getMeetingDetails(meeting.meetingId, signal) : meeting,
          fetch(`/api/rooms/${meeting.meetingId}/scene/online`, { signal, cache: 'no-store' }),
        ])
        if (!response.ok) throw Error()
        const presence: { members: string[] } = await response.json()
        const members = details.participants.filter(member => member.membershipState !== 'left')
        if (!signal.aborted) setSummary({ total: members.length, online: members.filter(member => presence.members.includes(member.participantId)) })
      } catch {
        if (!signal.aborted) setSummary(undefined)
      }
    }
    const changed = (event: Event) => {
      if ((event as CustomEvent<string>).detail === meeting.meetingId) void refresh(true)
    }
    window.addEventListener('roundtable:room-members-changed', changed)
    void refresh(false)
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
