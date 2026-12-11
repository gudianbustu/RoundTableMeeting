import { displayDesktopNotice, notificationPreference } from './desktopNotification'

export interface ReminderEvent {
  id: string
  room: string
  extensionId: string
  payload: { type: string; data: unknown }
}

interface ReminderContent { title: string; body?: string }

// Only this bridge runs in the opaque iframe. The extension module runs in its own worker.
const bridge = `<!doctype html><meta http-equiv="Content-Security-Policy"
  content="default-src 'none'; script-src 'unsafe-inline' data:; worker-src data:; connect-src 'none'">
<script>
addEventListener('message', function start(event) {
  if (event.source !== parent || !event.ports[0]) return;
  removeEventListener('message', start);
  const port = event.ports[0];
  const handler = '\\nself.onmessage = async ({data}) => { try { self.postMessage(await getNotification(data.event, data.page)) } catch { self.postMessage(null) } }';
  const url = 'data:text/javascript;charset=utf-8,' + encodeURIComponent(event.data.source + handler);
  const worker = new Worker(url, {type:'module'});
  worker.onerror = () => port.postMessage(null);
  worker.onmessage = ({data}) => port.postMessage(data);
  worker.postMessage(event.data.input);
});
</script>`

function evaluateRule(source: string, event: ReminderEvent, signal: AbortSignal): Promise<ReminderContent | null> {
  return new Promise(resolve => {
    const frame = document.createElement('iframe')
    frame.hidden = true
    frame.setAttribute('sandbox', 'allow-scripts')
    const channel = new MessageChannel()
    const finish = (result: ReminderContent | null) => {
      signal.removeEventListener('abort', cancel)
      clearTimeout(timer)
      channel.port1.close()
      frame.remove()
      resolve(result)
    }
    const cancel = () => finish(null)
    const timer = setTimeout(cancel, 3000)
    if (signal.aborted) return cancel()
    signal.addEventListener('abort', cancel, { once: true })
    channel.port1.onmessage = ({data}) => {
      finish(data && typeof data.title === 'string' && data.title.trim() &&
        (data.body === undefined || typeof data.body === 'string') ? { title: data.title, body: data.body } : null)
    }
    frame.onload = () => {
      const page = {
        activeRoomId: /^\/meetings\/([^/]+)\/?$/.exec(location.pathname)?.[1] ?? null,
        visible: document.visibilityState === 'visible',
        focused: document.hasFocus(),
      }
      frame.contentWindow?.postMessage({source, input: {
        event: {id: event.id, roomId: event.room, type: event.payload.type, data: event.payload.data}, page,
      }}, '*', [channel.port2])
    }
    frame.srcdoc = bridge
    document.body.append(frame)
  })
}

export async function handleSceneReminder(user: string, event: ReminderEvent, open: (path: string) => void, signal: AbortSignal) {
  if (event.payload.type === 'room.chat.mentioned') {
    if (signal.aborted || (location.pathname === '/meetings/' + event.room && document.visibilityState === 'visible' && document.hasFocus())) return
    await displayDesktopNotice(user, {...event, extensionId:'room-chat', title:'圆桌会议', body:'有人在房间中提到了你。'}, open)
    return
  }
  if (!/^[a-z][a-z0-9-]*$/.test(event.extensionId) || !notificationPreference(user, event.extensionId)) return
  const response = await fetch('/api/scenes/' + event.extensionId + '/reminder', { signal })
  if (!response.ok) return
  const result = await evaluateRule(await response.text(), event, signal)
  if (result && !signal.aborted) await displayDesktopNotice(user, { ...event, title: result.title, body: result.body ?? '' }, open)
}
