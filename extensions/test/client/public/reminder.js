export function getNotification(event, page) {
  if (event.type !== 'test.reminder') return null
  if (event.roomId === page.activeRoomId && page.visible && page.focused) return null
  return { title: '规则通知测试', body: '测试插件收到一条提醒。' }
}
