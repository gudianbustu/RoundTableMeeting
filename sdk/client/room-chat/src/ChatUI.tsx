import type { ComponentProps, CSSProperties, ReactNode } from 'react'
import { MessageTimeline } from './features/meetingWorkspace/components/MessageTimeline'
import { MessageComposer } from './features/meetingWorkspace/components/MessageComposer'

/** 消息列表、点名与附件输入共用一套视图，数据和收发回调来自当前会话。 */
export function ChatUI({privateChat, readingWidth, conversationKey, header, activity, timeline, composer}: {
  privateChat: boolean
  readingWidth?: number
  conversationKey: string
  header?: ReactNode
  activity?: ReactNode
  timeline: ComponentProps<typeof MessageTimeline>
  composer: ComponentProps<typeof MessageComposer>
}) {
  return <div className={'realtime-chat-region' + (privateChat ? ' chat-private' : '')}
    style={{'--reading-width': readingWidth === undefined ? undefined : readingWidth + 'px'} as CSSProperties}>
    {header}
    <MessageTimeline key={'timeline-' + conversationKey} {...timeline}/>
    {activity}
    <MessageComposer key={'composer-' + conversationKey} {...composer}/>
  </div>
}
