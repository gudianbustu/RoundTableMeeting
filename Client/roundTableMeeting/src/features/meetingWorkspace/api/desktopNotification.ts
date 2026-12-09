export interface DesktopNotice { id: string; room: string; extensionId: string; title: string; body: string }

export function notificationPreference(user: string, extension: string, enabled?: boolean) {
  const key = 'roundtable.notifications.' + user + '.' + extension
  if (enabled !== undefined) localStorage.setItem(key, enabled ? 'on' : 'off')
  return localStorage.getItem(key) === 'on'
}

export async function displayDesktopNotice(user: string, notice: DesktopNotice, open: (path: string) => void) {
  if (!('Notification' in window) || Notification.permission !== 'granted' ||
      !notificationPreference(user, notice.extensionId) || !notice.title || !/^[0-9a-f-]{36}$/i.test(notice.room)) return
  const key = 'roundtable.notification-receipts.' + user
  const show = () => {
    const receipts: string[] = JSON.parse(localStorage.getItem(key) ?? '[]')
    if (receipts.includes(notice.id)) return
    const path = '/meetings/' + notice.room
    if (location.pathname === path && document.hasFocus()) return
    const notification = new Notification(notice.title, {body: notice.body, tag: notice.id})
    notification.onclick = () => { window.focus(); open(path); notification.close() }
    localStorage.setItem(key, JSON.stringify([...receipts.slice(-255), notice.id]))
  }
  if (navigator.locks) await navigator.locks.request(key, show)
  else show()
}
