import { useEffect, useEffectEvent } from 'react'
import { useNavigate } from 'react-router-dom'
import { subscribeAccountActivity } from '../api/accountActivityConnection'
import { useAuthentication } from '@/features/authentication'
import { mentionPreference, useMentionPreference, useMentionPermission } from './mentionPermission'

/** 当前页面独立判断实时首投是否弹窗；激活页和恢复补投均静默。 */
export function MentionNotificationListener() {
  const { state } = useAuthentication()
  const account = state.status === 'authenticated' ? state.user.userId : undefined
  const navigate = useNavigate()
  const openMeeting = useEffectEvent((id: string) => { window.focus(); void navigate('/meetings/' + id) })
  const permission = useMentionPermission()
  const enabled = useMentionPreference(account)
  useEffect(() => {
    if (!account || !enabled || permission !== 'granted') return
    const shown = new Set<Notification>()
    const unsubscribe = subscribeAccountActivity(account, {
      humanMentioned: notice => {
        if (notice.isReplay || (document.visibilityState === 'visible' && document.hasFocus())) return
        if (!mentionPreference(account) || Notification.permission !== 'granted') return
        const popup = new Notification('圆桌会议', { body: '有人在会议中提到了你。' })
        shown.add(popup)
        popup.onclose = () => shown.delete(popup)
        popup.onclick = () => { openMeeting(notice.meetingId); popup.close() }
      },
    })
    return () => { unsubscribe(); for (const popup of shown) popup.close() }
  }, [account, permission, enabled])
  return null
}
