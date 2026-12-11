import type { ComponentProps } from 'react'
import type { RoomMember, SceneClient } from '@roundtable/scene-sdk'
import { ParticipantList } from './ParticipantList'

type Props = Pick<ComponentProps<typeof ParticipantList>, 'badge' | 'agentActivities' | 'onMention' | 'onPrivateChat'> & {
  client: SceneClient
  members: RoomMember[]
  refresh: () => Promise<void>
  onError: (message: string) => void
}

export function RoomMembers({ client, members, refresh, onError, ...extras }: Props) {
  async function act(action: string, participantId?: string) {
    try {
      if (action === 'renameSelf' || action === 'leaveSelf') await client.room(action)
      else if (participantId && (action === 'next' || action === 'wake' || action === 'replace' || action === 'leave' || action === 'remove'))
        await client.room(action, { participantId })
      await refresh()
    } catch (error) { onError(String(error)) }
  }
  return <ParticipantList compact {...extras}
    participants={members.map(m => ({...m, isCurrentUser:m.participantId === client.context.participantId}))}
    presence={Object.fromEntries(members.map(m => [m.participantId, m.online ? 'online' : 'offline']))}
    onLeaveMeeting={() => void act('leaveSelf')}
    onEditNickname={() => void act('renameSelf')}
    onAgentAction={(m,action) => void act(action,m.participantId)}
    onRemove={m => void act('remove',m.participantId)}/>
}
