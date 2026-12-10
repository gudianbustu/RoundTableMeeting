import { useEffect, useState } from 'react'
import { CheckOutlined, CommentOutlined } from '@ant-design/icons'
import { Select, message } from 'antd'
import { useMeetingClient } from '../../../sceneClient'
import './DiscussionModeControl.css'

const modes = [{ value: 'directed', label: '点名讨论' }, { value: 'free', label: '自由讨论' }]

/** 将选定的讨论模式提交到当前会议，保存成功后通知上层刷新会议状态。 */
export function DiscussionModeControl() {
  const client = useMeetingClient()
  const [current, setCurrent] = useState<string>()
  useEffect(() => {
    let active = true
    let revision = 0
    const off = client.onEvent(e => {
      if (e.name === 'discussion.changed') { ++revision; setCurrent((e.payload as {mode:string}).mode) }
    })
    client.action<{mode:string}>('discussion').then(result => { if (active && !revision) setCurrent(result.mode) })
      .catch(() => { if (active) setCurrent(undefined) })
    return () => { active = false; off() }
  }, [client])
  const [saving, setSaving] = useState(false)
  const [feedback, feedbackHolder] = message.useMessage()
  const setMode = async (mode: string) => {
    setSaving(true)
    try {
      await client.action('setDiscussion', {mode})
      setCurrent(mode)
    } catch (error) { void feedback.error(String(error)) }
    finally { setSaving(false) }
  }
  const editable = current && client.context.members.some(m => m.participantId === client.context.participantId && m.isCreator)
  return <div className="meeting-setting-row">
    {feedbackHolder}
    <CommentOutlined className="meeting-setting-icon" aria-hidden />
    <div className="meeting-setting-label"><strong>讨论模式</strong><small>由房主设置，对全体成员生效</small></div>
    {editable ? <Select aria-label="讨论模式" value={current} options={modes}
      classNames={{ popup: { root: 'discussion-mode-options' } }} virtual={false}
      loading={saving} disabled={saving} onChange={value => void setMode(value)}
      optionRender={option => <span className="discussion-mode-option">{option.label}{option.value === current && <CheckOutlined aria-hidden />}</span>} />
      : <strong>{modes.find(mode => mode.value === current)?.label ?? '未知'}</strong>}
  </div>
}
