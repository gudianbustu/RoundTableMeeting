import { useState } from 'react'
import { Button, Drawer, Tooltip } from 'antd'
import { FolderOpenOutlined } from '@ant-design/icons'
import { MeetingAttachmentPanel } from './MeetingAttachmentPanel'

/** 为当前公聊或私聊提供文件入口，可交给上层打开面板，也可在抽屉中浏览。 */
export function MeetingAttachmentList({ meetingId, scope, peerParticipantId, onLocate, onOpenPanel }: { meetingId: string; scope: 'public' | 'private'; peerParticipantId?: string; onLocate: (id: string) => Promise<void>; onOpenPanel?: () => void }) {
  const [open, setOpen] = useState(false)
  const [conversation, setConversation] = useState(`${meetingId}:${scope}:${peerParticipantId ?? ""}`)
  if (conversation !== `${meetingId}:${scope}:${peerParticipantId ?? ""}`) {
    setConversation(`${meetingId}:${scope}:${peerParticipantId ?? ""}`)
    setOpen(false)
  }
  if (onOpenPanel) {
    return <Tooltip title="在右侧栏浏览当前会话的文件与图片"><Button type="text" className="browse-attachments" icon={<FolderOpenOutlined aria-hidden />} onClick={onOpenPanel}>附件列表</Button></Tooltip>
  }
  return <><Tooltip title="浏览当前会话的附件"><Button type="text" className="browse-attachments" icon={<FolderOpenOutlined aria-hidden />} onClick={() => setOpen(true)}>附件列表</Button></Tooltip><Drawer title={scope === 'private' ? '此私聊的附件' : '公开讨论附件'} open={open} onClose={() => setOpen(false)}>
    {open && <MeetingAttachmentPanel meetingId={meetingId} scope={scope} peerParticipantId={peerParticipantId} onLocate={onLocate} onClose={() => setOpen(false)} />}
  </Drawer></>
}
