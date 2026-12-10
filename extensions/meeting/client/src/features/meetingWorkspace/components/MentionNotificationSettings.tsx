import { FeedbackNotice } from '@/FeedbackNotice'
import { BellOutlined } from '@ant-design/icons'
import { Switch } from 'antd'
import { useEffect, useState } from 'react'
import { useMeetingClient } from '../../../sceneClient'

export function MentionNotificationSettings() {
  const client = useMeetingClient()
  const [enabled,setEnabled] = useState(false)
  const [busy,setBusy] = useState(true)
  const [message,setMessage] = useState('')
  useEffect(() => {
    let mounted = true
    client.notifications.enabled().then(value => { if(mounted) setEnabled(value) })
      .catch(error => { if(mounted) setMessage(String(error)) })
      .finally(() => { if(mounted) setBusy(false) })
    return () => { mounted = false }
  },[client])
  async function toggle(next: boolean) {
    setBusy(true)
    setMessage('')
    try {
      if (next) {
        const permission = await client.permissions.request('notifications')
        if (permission !== 'granted') {
          setMessage(permission === 'denied' ? '浏览器已阻止通知，可在站点设置中更改。' :
            permission === 'unavailable' ? '当前浏览器或连接不支持系统通知。' : '尚未允许通知。')
          return
        }
      }
      setEnabled(await client.notifications.setEnabled(next))
    } catch (error) { setMessage(String(error)) }
    finally { setBusy(false) }
  }
  return <div className="meeting-setting-row">
    <BellOutlined className="meeting-setting-icon" aria-hidden />
    <div className="meeting-setting-label"><strong>提及通知</strong><small>有人 @ 我时发送系统通知</small></div>
    <Switch aria-label="被 @ 时通知我" checked={enabled} disabled={busy} onChange={toggle}/>
    {message && <FeedbackNotice title={message} type="warning"/>}
  </div>
}
