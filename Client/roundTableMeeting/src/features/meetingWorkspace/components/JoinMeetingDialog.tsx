import { FeedbackNotice } from '@/shared/FeedbackNotice'
import { Button, Flex, Input, Modal, Typography } from 'antd'
import { useEffect, useState } from 'react'
import type { JoinPreview } from '../types/meetingWorkspace'

export const meetingCodePattern = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i
type Props = {
  initialCode?: string; open: boolean; loading?: boolean; succeeded?: boolean; previewLoading?: boolean; preview?: JoinPreview
  error?: string; errorCode?: string; retryAfterSeconds?: number; onCancel: () => void; onCodeChange?: () => void
  onPreview: (code: string) => void; onSubmit: (value: { code: string; displayName: string }) => void
}

/** 收集会议码和本场显示名，先展示入会预览，再提交加入请求；限流时按服务端给出的秒数等待。 */
export function JoinMeetingDialog({ initialCode, open, loading, succeeded, previewLoading, preview, error, errorCode, retryAfterSeconds, onCancel, onCodeChange, onPreview, onSubmit }: Props) {
  const [code, setCode] = useState(open && !succeeded ? initialCode ?? '' : '')
  const [name, setName] = useState(preview?.existingDisplayName ?? preview?.defaultDisplayName ?? '')
  const [previous, setPrevious] = useState({ open, initialCode, succeeded, preview })
  if (previous.open !== open || previous.initialCode !== initialCode || previous.succeeded !== succeeded || previous.preview !== preview) {
    setPrevious({ open, initialCode, succeeded, preview })
    if (open && initialCode && (previous.open !== open || previous.initialCode !== initialCode)) setCode(initialCode)
    if ((!open || succeeded) && (previous.open !== open || previous.succeeded !== succeeded)) {
      setCode('')
      setName('')
    }
    if (preview && previous.preview !== preview) setName(preview.existingDisplayName ?? preview.defaultDisplayName)
  }
  const throttle = JSON.stringify([open, retryAfterSeconds, error])
  const [cooldown, setCooldown] = useState({ throttle, expired: false })
  if (cooldown.throttle !== throttle) setCooldown({ throttle, expired: false })
  const retryBlocked = Boolean(open && retryAfterSeconds && !cooldown.expired)
  useEffect(() => {
    if (!open || !retryAfterSeconds) return
    const timer = window.setTimeout(() => setCooldown({ throttle, expired: true }), retryAfterSeconds * 1000)
    return () => window.clearTimeout(timer)
  }, [open, retryAfterSeconds, throttle])
  const normalizedCode = code.trim().toLowerCase()
  function changeCode(value: string) {
    setCode(value)
    const next = value.trim().toLowerCase()
    if (next === normalizedCode) return
    setName('')
    onCodeChange?.()
    if (meetingCodePattern.test(next)) onPreview(next)
  }
  return <Modal width={600} centered className="meeting-form-modal join-form-modal" open={open} title="加入会议" okText={preview?.alreadyJoined ? '打开会议' : '加入会议'} cancelText="取消"
    confirmLoading={loading} okButtonProps={{ disabled: !meetingCodePattern.test(normalizedCode) || !preview || retryBlocked || previewLoading || (!preview.alreadyJoined && !name.trim()) }}
    onCancel={onCancel} onOk={() => onSubmit({ code: normalizedCode, displayName: name })}>
    <Flex vertical gap="small">
      <label htmlFor="join-meeting-code">会议码</label>
      <Input id="join-meeting-code" status={error ? 'error' : undefined} value={code} disabled={loading} placeholder="输入标准 GUID 会议码" onChange={event => changeCode(event.target.value)} />
      {previewLoading && <Typography.Text role="status">正在查找会议…</Typography.Text>}
      {code.trim().length >= 36 && !meetingCodePattern.test(normalizedCode) && <FeedbackNotice type="error" title="会议码格式有误，请检查后重试" />}
      {error && errorCode === 'meeting_not_found' && <FeedbackNotice title="没有找到对应会议，请核对会议码。" />}
      {error && errorCode !== 'meeting_not_found' && <FeedbackNotice type="error" title={error} description={retryBlocked && retryAfterSeconds ? retryAfterSeconds + ' 秒后可以重试' : undefined}
        action={<Button size="small" disabled={!meetingCodePattern.test(normalizedCode) || retryBlocked || previewLoading || loading} onClick={() => preview ? onSubmit({ code: normalizedCode, displayName: name }) : onPreview(normalizedCode)}>重试</Button>} />}
      {preview && <>
        <div className="join-meeting-preview">
          <strong>{preview.meetingName}</strong>
          {preview.alreadyJoined ? <p>你已加入这场会议</p> : preview.description && <p>{preview.description}</p>}
        </div>
        <label htmlFor="join-display-name">我的会议昵称</label>
        <Input id="join-display-name" disabled={preview.alreadyJoined || loading} value={name} maxLength={64} onChange={event => setName(event.target.value)} />
      </>}
    </Flex>
  </Modal>
}
