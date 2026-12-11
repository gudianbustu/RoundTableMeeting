export function memberList(h, {members,isOnline,heading,renderAvatar,renderIdentity,renderActions,
  onLeaveMeeting,renderOffline,empty,compact=false,offlineOpen,onOfflineToggle}) {
  const joined=members.filter(member=>member.membershipState!=='left')
  const online=joined.filter(isOnline)
  const offline=joined.filter(member=>!isOnline(member))
  const rows=items=>h('div',{className:'participant-list-items'},...items.map(member=>
    h('div',{key:member.participantId,className:'participant-list-item'},
      renderAvatar(member),
      h('div',{className:'participant-list-item-content'},renderIdentity(member)),
      renderActions && h('div',{className:'participant-list-item-actions'},renderActions(member)))))
  const label='离线 · '+offline.length
  return h('section',{className:'participant-list'+(compact?' participant-list-compact':'')},heading,
    joined.length===0 ? (empty ?? '暂无参与者') : h('div',{className:'participant-groups'},
      h('span',{className:'participant-group-label'},'在线 · '+online.length),rows(online),
      offline.length>0 && (renderOffline ? renderOffline(label,rows(offline)) :
        h('details',{open:offlineOpen,onToggle:onOfflineToggle},h('summary',{},label),rows(offline)))),
    onLeaveMeeting && joined.some(member=>member.canLeaveSelf) &&
      h('button',{type:'button',className:'member-leave-meeting',onClick:onLeaveMeeting},'退出会议'))
}
