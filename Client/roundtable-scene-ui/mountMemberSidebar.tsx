import { ConfigProvider } from 'antd'
import { useState } from 'react'
import { createRoot } from 'react-dom/client'
import { flushSync } from 'react-dom'
import type { RoomMember, SceneClient } from '@roundtable/scene-sdk'
import { MeetingSidePanel } from './MeetingSidePanel'
import { RoomMembers } from './RoomMembers'
import { meetingTheme } from './meetingTheme'

export function mountMemberSidebar(parent: HTMLElement, client: SceneClient, options: {
  members: () => RoomMember[]
  badge: (member: Pick<RoomMember,'participantId'>) => string
  refresh: () => Promise<void>
  onError: (message: string) => void
}) {
  const container = document.createElement('div')
  container.className = 'scoped-chat scene-member-overlay'
  parent.append(container)
  const root = createRoot(container)
  let open = false
  let mounted = false
  function Panel() {
    const [shown, setShown] = useState(open)
    if (open && !shown) setShown(true)
    const members = options.members().filter(m => m.membershipState !== 'left')
    return <ConfigProvider theme={meetingTheme(client.appearance)}>
      <MeetingSidePanel tab={open || shown ? 'members' : undefined} reader={false} store={client.localStore}
        open={open} online={members.filter(m => m.online).length} total={members.length}
        onTab={() => {}} onClose={() => toggle(false)} onClosed={() => setShown(false)}>
        {(open || shown) && <RoomMembers client={client} members={members} badge={options.badge}
          refresh={options.refresh} onError={options.onError}/>}
      </MeetingSidePanel>
    </ConfigProvider>
  }
  function update() { if (mounted) root.render(<Panel/>) }
  function toggle(next: boolean) {
    if (!mounted) {
      mounted = true
      flushSync(() => root.render(<Panel/>))
      container.getBoundingClientRect()
    }
    open = next
    update()
    if (open) void options.refresh()
  }
  const unsubscribe = client.onHeaderClick(target => { if (target === 'members') toggle(!open) })
  return { update, dispose() { unsubscribe(); root.unmount(); container.remove() } }
}
