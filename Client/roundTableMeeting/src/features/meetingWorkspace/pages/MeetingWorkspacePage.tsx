import { FeedbackNotice } from '@/shared/FeedbackNotice'
import { RoomMembersToggle } from '../components/RoomMembersToggle'
import { RoomSceneWorkspace } from '../components/RoomSceneWorkspace'
import { SceneLoadingIndicator } from '../components/SceneLoadingIndicator'
import { useAuthentication } from '@/features/authentication'
import './MeetingWorkspaceShell.css'
import { createPortal } from 'react-dom'
import { MenuOutlined, UserAddOutlined } from '@ant-design/icons'
import { useLocation, useNavigate, useOutletContext } from 'react-router-dom'
import { Button, Drawer, Flex, Input, Modal, Typography } from 'antd'
import { useEffect, useState } from 'react'
import { MeetingInformationDialog } from '../components/MeetingInformationDialog'
import { MeetingNavigation } from '../components/MeetingNavigation'
import { CreateMeetingDialog } from '../components/CreateMeetingDialog'
import { InviteMeetingDialog } from '../components/InviteMeetingDialog'
import { JoinMeetingDialog, meetingCodePattern } from '../components/JoinMeetingDialog'
import { useMeetingWorkspace } from '../hooks/useMeetingWorkspace'
export function MeetingWorkspacePage() {
  const { state: identity } = useAuthentication()
  const workspace = useMeetingWorkspace()
  const navigate = useNavigate()
  const location = useLocation()
  const invitedCode = new URLSearchParams(location.hash.slice(1)).get('join') ?? ''
  const previewCode = workspace.previewCode
  useEffect(() => {
    if (meetingCodePattern.test(invitedCode)) void previewCode(invitedCode)
  }, [invitedCode, previewCode])
  const [createOpen, setCreateOpen] = useState(false)
  const [joinOpen, setJoinOpen] = useState(false)
  const activeMeeting = workspace.lists.active.find(item => item.meetingId === workspace.selectedId)
  const meetingName = workspace.details?.name ?? (!workspace.error ? activeMeeting?.name : undefined)
  useEffect(() => {
    if (!meetingName) return
    const previousTitle = document.title
    document.title = meetingName + ' - 圆桌会议'
    return () => { document.title = previousTitle }
  }, [meetingName])
  const [inviteOpen, setInviteOpen] = useState(false)
  const [editingId, setEditingId] = useState<string>()
  const [navigationOpen, setNavigationOpen] = useState(false)
  const slots = useOutletContext<{ navigation: HTMLElement | null; topbar: HTMLElement | null } | null>()
  const navigationTrigger = slots?.navigation
  const [leaveOpen, setLeaveOpen] = useState(false)
  const [deleteOpen, setDeleteOpen] = useState(false)
  const [hideId, setHideId] = useState<string>()
  const [confirmName, setConfirmName] = useState('')
  const [created, setCreated] = useState(workspace.createSucceeded)
  if (created !== workspace.createSucceeded) {
    setCreated(workspace.createSucceeded)
    if (workspace.createSucceeded) setCreateOpen(false)
  }
  const [joined, setJoined] = useState(workspace.joinSucceeded)
  if (joined !== workspace.joinSucceeded) {
    setJoined(workspace.joinSucceeded)
    if (workspace.joinSucceeded) setJoinOpen(false)
  }
  const [previousMeeting, setPreviousMeeting] = useState(workspace.selectedId)
  if (previousMeeting !== workspace.selectedId) {
    setPreviousMeeting(workspace.selectedId)
    setEditingId(undefined); setNavigationOpen(false); setHideId(undefined)
    setCreateOpen(false); setJoinOpen(false)
    setInviteOpen(false); setDeleteOpen(false); setLeaveOpen(false); setConfirmName('')
  }
  const openInvite = () => setInviteOpen(true)
  const closeDelete = () => { setDeleteOpen(false); setConfirmName('') }
  const historical = workspace.details ? workspace.details.membershipState === 'left'
    : activeMeeting ? false
    : workspace.lists.history.some(meeting => meeting.meetingId === workspace.selectedId) || workspace.view === 'history'
  const listError = workspace.listError && <FeedbackNotice type="error" title={workspace.listError.message}
    action={<Button size="small" loading={workspace.loading} onClick={workspace.refresh}>重试加载会议列表</Button>} />
  const navigation = (
    <MeetingNavigation onEditInformation={id => { setNavigationOpen(false); setEditingId(id) }} onOrderRefresh={workspace.refreshList} orderOwner={identity.status === 'authenticated' ? identity.user.userId : undefined} details={workspace.details} detailLoading={workspace.detailLoading} operationLoading={workspace.operationLoading} onRejoin={id => void workspace.updateHistory(id, 'rejoin')} onHide={id => { setNavigationOpen(false); setHideId(id) }} onLeave={() => { setNavigationOpen(false); setLeaveOpen(true) }} onDelete={() => { setNavigationOpen(false); setDeleteOpen(true) }} meetings={workspace.lists.active} historyMeetings={workspace.lists.history} selectedId={workspace.selectedId} loading={workspace.loading} onSelect={id => { setNavigationOpen(false); workspace.select(id) }} onCreate={() => { setNavigationOpen(false); setCreateOpen(true) }} onJoin={() => { setNavigationOpen(false); setJoinOpen(true) }} />
  )
  const [sceneSelectorSlot, setSceneSelectorSlot] = useState<HTMLSpanElement | null>(null)
  const topbarSlot = slots?.topbar
  const notifyScene = (target: 'title' | 'members') => {
    const meetingId = workspace.selectedId
    if (!meetingId || workspace.details?.meetingId !== meetingId) return
    window.dispatchEvent(new CustomEvent('roundtable:room-header-click', { detail: { meetingId, target } }))
  }
  const canManageInvitation = workspace.details ? workspace.details.canManageInvitation : Boolean(activeMeeting?.isCreator)
  const topicHeader = Boolean(meetingName) && !historical && <div className="workspace-topic-header">
    <h1 aria-label={meetingName} className="workspace-topbar-title" title={meetingName}><button type="button"
      className="workspace-topic-trigger"
      disabled={!workspace.details}
      onClick={() => notifyScene('title')}>{meetingName}</button></h1>
    <div className="workspace-member-tools">
      <div className="workspace-room-summary">
        <span className="workspace-scene-slot" ref={setSceneSelectorSlot} />
        <RoomMembersToggle key={workspace.selectedId} meeting={workspace.details} onClick={() => notifyScene('members')} />
      </div>
      {canManageInvitation && <Button type="primary" aria-label="邀请入会" title="邀请入会" disabled={!workspace.details} onClick={openInvite}>
        <UserAddOutlined /><span className="workspace-invite-label">邀请入会</span>
      </Button>}
    </div>
  </div>
  return <section className={workspace.selectedId ? "meeting-workspace" : "meeting-workspace workspace-home"}>
    {navigation}
    {!workspace.selectedId ? <>
      {(listError || workspace.error) && <div className="workspace-home-errors">{listError}
        {workspace.error && <FeedbackNotice type="error" title={workspace.error.code === 'meeting_not_found' ? '会议已不可访问' : workspace.error.message} />}
      </div>}
      <div className="workspace-home-prompt">选择一个房间</div>
    </> : <>
    {navigationTrigger && createPortal(<Button type="text" icon={<MenuOutlined />} aria-label="打开会议导航"
      onClick={() => setNavigationOpen(true)} />, navigationTrigger)}
    {!historical && topbarSlot && topicHeader && createPortal(topicHeader, topbarSlot)}
    <Drawer title="会议导航" placement="left" open={navigationOpen} onClose={() => setNavigationOpen(false)} size={280}>
      {navigationOpen && navigation}
    </Drawer>
    <main className="meeting-main">
      {!historical && !topbarSlot && topicHeader}
      {listError}
      {workspace.error && <FeedbackNotice type="error" title={workspace.error.code === 'meeting_not_found' ? '会议已不可访问' : '操作未能完成'} description={workspace.error.message} />}
      {workspace.detailLoading ? <SceneLoadingIndicator label="正在加载会议" /> : workspace.details ? <>
        {!historical && <RoomSceneWorkspace key={workspace.details.meetingId} meeting={workspace.details} onLeaveMeeting={() => setLeaveOpen(true)} selectorSlot={sceneSelectorSlot} />}
        {historical && <header className="workspace-history-header">
          <Button type="link" onClick={() => navigate('/')}>‹ 我的会议</Button>
          <div className="workspace-history-heading"><h1>{workspace.details.name}</h1><span>已退出</span>
            <div className="workspace-history-actions">
              <Button onClick={() => setHideId(workspace.selectedId)}>从我的历史移除</Button>
              <Button type="primary" loading={workspace.operationLoading} onClick={() => void workspace.updateHistory(workspace.details!.meetingId, 'rejoin')}>重新入会</Button>
            </div>
          </div>
        </header>}
      </> : <Flex vertical gap="middle" className="meeting-empty"><Typography.Title level={2}>开始一场圆桌会议</Typography.Title><Typography.Text type="secondary">创建新会议，或使用邀请码加入已有会议。</Typography.Text><Flex gap="small"><Button type="primary" onClick={() => setCreateOpen(true)}>创建会议</Button><Button onClick={() => setJoinOpen(true)}>加入会议</Button></Flex></Flex>}
    </main>
    </>}
    {editingId && workspace.details?.meetingId === editingId && <MeetingInformationDialog
      meeting={workspace.details} onClose={() => setEditingId(undefined)} onSaved={workspace.refresh} />}
    <CreateMeetingDialog open={createOpen} loading={workspace.operationLoading} onCancel={() => setCreateOpen(false)} onSubmit={value => void workspace.create(value)} />
    <InviteMeetingDialog meetingName={workspace.details?.name} open={inviteOpen} invitation={workspace.invitation} loading={!workspace.invitation && workspace.operationLoading} onCancel={() => setInviteOpen(false)} />
    <JoinMeetingDialog initialCode={invitedCode} open={joinOpen || Boolean(invitedCode)} loading={workspace.operationLoading} succeeded={workspace.joinSucceeded} previewLoading={workspace.previewLoading} preview={workspace.preview} error={workspace.joinError?.message} errorCode={workspace.joinError?.code} retryAfterSeconds={workspace.joinError?.retryAfterSeconds} onCancel={() => { workspace.clearJoin(); setJoinOpen(false); if (invitedCode) navigate(location.pathname + location.search, { replace: true }) }} onCodeChange={workspace.clearJoin} onPreview={workspace.previewCode} onSubmit={value => void workspace.join(value.code, value.displayName)} />
    <Modal open={leaveOpen} title="退出会议" okText="确认退出" cancelText="取消" confirmLoading={workspace.operationLoading} onCancel={() => setLeaveOpen(false)} onOk={() => void workspace.leave().then(success => { if (success) setLeaveOpen(false) })}>
      <Typography.Paragraph>退出后可以在历史列表中重新入会，也可通过邀请码加入。</Typography.Paragraph>
    </Modal>
    <Modal width={540} centered className="history-remove-confirm" styles={{ mask: { backgroundColor: 'rgb(20 23 19 / 40%)' } }} open={!!hideId} title="从我的历史移除" okText="确认移除" cancelText="取消" okButtonProps={{ danger: true }} confirmLoading={workspace.operationLoading} onCancel={() => setHideId(undefined)} onOk={() => { if (hideId) void workspace.updateHistory(hideId, 'hide').then(ok => { if (ok) setHideId(undefined) }) }}>
      <Typography.Paragraph>确定从你的历史列表中移除“{workspace.lists.history.find(item => item.meetingId === hideId)?.name}”吗？</Typography.Paragraph>
      <Typography.Paragraph type="secondary">会议、消息和其他人的记录都会保留。之后仍可使用邀请码加入。</Typography.Paragraph>
    </Modal>
    <Modal width={540} centered className="history-remove-confirm" styles={{ mask: { backgroundColor: 'rgb(20 23 19 / 40%)' } }} open={deleteOpen} title="永久删除会议" okText="永久删除" cancelText="取消" okButtonProps={{ danger: true, disabled: confirmName.normalize().trim() !== workspace.details?.name }} confirmLoading={workspace.operationLoading} onCancel={closeDelete} onOk={() => { if (workspace.selectedId) void workspace.remove(workspace.selectedId, confirmName).then(success => { if (success) { closeDelete() } }) }}>
      <Typography.Paragraph>请输入完整会议名称“<strong>{workspace.details?.name}</strong>”确认删除。房间和成员关系将永久删除，会议码失效，此操作不可恢复。</Typography.Paragraph><Input aria-label="确认会议名称" value={confirmName} onChange={event => setConfirmName(event.target.value)} />
    </Modal>
  </section>
}
