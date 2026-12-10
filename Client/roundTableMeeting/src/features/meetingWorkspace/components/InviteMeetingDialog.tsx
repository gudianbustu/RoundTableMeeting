import { FeedbackNotice } from '@/shared/FeedbackNotice'
import { showFeedback } from '@/shared/feedback'
import { CopyOutlined } from '@ant-design/icons'
import { Button, Flex, Modal, Segmented, Spin, Typography } from 'antd'
import { useState } from 'react'
import { copyText } from '@/shared/utils/copyText'
import { AgentAvatarInvitation } from '@/features/avatars/AgentAvatarInvitation'
import type { MeetingInvitation } from '../types/meetingWorkspace'

/** 展示当前会议的邀请信息，供用户复制入会内容或准备 Agent 邀请指令。 */
export function InviteMeetingDialog({ open, initialStep = 'human', invitation, meetingName, loading, onCancel, siteUrl: siteOverride, mcpUrl: mcpOverride }: { initialStep?: 'human' | 'agent'; open: boolean; invitation?: MeetingInvitation; meetingName?: string; loading?: boolean; onCancel: () => void; siteUrl?: string; mcpUrl?: string }) {
  const siteUrl = invitation?.publicSiteUrl ?? siteOverride ?? window.location.origin
  const mcpUrl = mcpOverride ?? new URL('mcp', siteUrl.replace(/\/?$/, '/')).href
  const [step, setStep] = useState<'human' | 'agent'>(initialStep)
  if (!open && step !== initialStep) setStep(initialStep)
  const meetingCode = invitation?.meetingCode ?? ''
  const copyValue = async (value: string, success: string) => {
    try {
      await copyText(value)
      showFeedback('toast', {type:'success', title:success})
      return true
    } catch { showFeedback('toast', {type:'error', title:'复制失败，请手动选择并复制'}); return false }
  }
  const title = meetingName?.replace(/\s+/g, ' ').trim()
  const inviteUrl = new URL(siteUrl)
  inviteUrl.hash = new URLSearchParams({ join: meetingCode }).toString()
  const humanCopy = [title ? `邀请你加入「${title}」。` : '邀请你加入圆桌会议。', `网站地址：${inviteUrl.href}`, `会议码：${meetingCode}`].join('\n\n')
  return <Modal centered className="meeting-form-modal invite-form-modal" open={open} width={560} footer={null} onCancel={onCancel} title="邀请入会">
    {title && <p>{title}</p>}
    <Segmented block aria-label="邀请对象" value={step} onChange={value => setStep(value as 'human' | 'agent')}
      options={[{ label: '人类成员', value: 'human' }, { label: 'AI Agent', value: 'agent' }]} />
    {!invitation ? <Flex vertical align="center" gap="small" className="invite-panel">{loading ? <><Spin /><Typography.Text>正在获取会议码…</Typography.Text></> : <FeedbackNotice title="会议码获取失败，请关闭后重试。"/>}</Flex>
      : step === 'human' ? <div className="invite-panel">
        <strong>邀请文案</strong>
        <div className="invite-copy">{humanCopy}</div>
        <Button block type="primary" icon={<CopyOutlined aria-hidden="true" />} onClick={() => void copyValue(humanCopy, '邀请文案已复制')}>复制完整邀请文案</Button>
      </div> : open && <AgentAvatarInvitation key={invitation.meetingId} meetingId={invitation.meetingId} mcpUrl={mcpUrl}
        onCopy={value => copyValue(value, '提示词已复制')} />}
  </Modal>
}
