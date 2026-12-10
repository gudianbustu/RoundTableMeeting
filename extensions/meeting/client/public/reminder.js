export function getNotification(event, page) {
  if (event.type !== 'meeting.mentioned') return null
  if (event.roomId === page.activeRoomId && page.visible && page.focused) return null
  return { title: '圆桌会议', body: '有人在会议中提到了你。' }
}
