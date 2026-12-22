import { showFeedback } from '@/shared/feedback'
import { displayDesktopNotice, notificationPreference } from '../api/desktopNotification'
import { accessSceneStorage } from './sceneLocalStore'
import { sceneBrowserCapabilities } from './sceneBrowserCapabilities'

/** 发送同源场景请求，并将服务端错误转换为页面提示。 */
export async function request(url: string, options?: RequestInit) {
  const response = await fetch(url, { credentials: 'same-origin', cache: 'no-store', ...options })
  if (!response.ok) throw Error((await response.json().catch(() => null))?.detail ?? `场景请求失败 (${response.status})`)
  return response
}

const sessionValues = new Map<string, string>()

type BridgeOptions = {
  base: string
  room: string
  scene: string
  generation: string
  sceneVersion: string
  user?: string
  storagePrefix?: string
  broadcast: () => BroadcastChannel | null
  navigate: (path: string) => void
  reconnect: () => Promise<void>
  visible: () => void
  guard: (enabled: boolean) => void
  roomAction: (data: { name: string; input: { participantId: string; enabled?: boolean } }) => Promise<unknown>
}

/** 绑定一个场景端口，返回销毁浏览器资源和取消传输的函数。 */
export function bindSceneBridge(port: MessagePort, options: BridgeOptions) {
  const { base, room, scene, generation, user, storagePrefix } = options
  const versionHeader = { 'X-Scene-Version': options.sceneVersion }
  const browser = sceneBrowserCapabilities(() => port.postMessage({ kind: 'recordingInterrupted' }))
  const transfers = new Map<string, AbortController>()
  // The response stream may still be in use after fetch has returned its headers.
  const lifetime = new AbortController()
  let disposed = false
  let shown = false

  function dispose() {
    if (disposed) return
    disposed = true
    port.onmessage = null
    port.removeEventListener('close', dispose)
    options.guard(false)
    lifetime.abort()
    transfers.clear()
    try { browser.dispose() } finally { port.close() }
  }

  async function invoke({ data }: MessageEvent) {
    switch (data.kind) {
      case 'readAsset': {
        if (typeof data.name !== 'string' || !/^[\w-][\w.-]*$/.test(data.name)) throw Error('无效的场景资源名。')
        const response = await request(`${base}/${scene}/assets/${encodeURIComponent(data.name)}`, { cache: 'default', headers: versionHeader })
        return response.blob()
      }
      case 'openExternal': {
        if (typeof data.input !== 'string') throw Error('无效的链接地址。')
        const url = new URL(data.input)
        if (url.protocol !== 'https:' && url.protocol !== 'http:') throw Error('仅允许打开 HTTP(S) 链接。')
        if (!navigator.userActivation.isActive) throw Error('请点击链接以打开新标签页。')
        window.open(url.href, '_blank', 'noopener,noreferrer')
        return
      }
      case 'sessionStore': {
        if (!storagePrefix || typeof data.input?.key !== 'string') throw Error('临时存储键无效。')
        const key = storagePrefix + data.input.key
        if (data.name === 'getItem') return sessionValues.get(key) ?? null
        if (data.name === 'setItem' && typeof data.input.value === 'string') sessionValues.set(key, data.input.value)
        else if (data.name === 'removeItem') sessionValues.delete(key)
        else throw Error('临时存储操作无效。')
        return
      }
      case 'localStore': {
        if (!storagePrefix || typeof data.input?.key !== 'string') throw Error('本地存储键无效。')
        const broadcast = options.broadcast()
        const result = await accessSceneStorage(storagePrefix + data.input.key, data.name, data.input)
        if (result.changed && !disposed) {
          port.postMessage({ kind: 'localStoreChanged', key: data.input.key })
          if (broadcast === options.broadcast()) broadcast?.postMessage(data.input.key)
        }
        return result.value
      }
      case 'reconnect': return options.reconnect()
      case 'activities': return (await request(`${base}/${generation}/activities`)).json()
      case 'feedback': {
        const input = data.input
        if (data.name === 'system') {
          if (typeof input?.eventId !== 'string' || !input.eventId.trim() ||
              typeof input.title !== 'string' || !input.title.trim() ||
              (input.body !== undefined && typeof input.body !== 'string')) throw Error('系统通知需要事件标识和标题。')
          return !!user && displayDesktopNotice(user, {
            id: input.eventId, room, extensionId: scene, title: input.title, body: input.body ?? '',
          }, options.navigate)
        }
        if (data.name === 'notify') return showFeedback('notify', input)
        if (data.name === 'toast') return showFeedback('toast', { title: input?.text, type: input?.type })
        throw Error('提示类型无效。')
      }
      case 'notifications':
        if (!user || !['enabled', 'setEnabled'].includes(data.name)) throw Error('通知设置不可用。')
        if (data.name === 'setEnabled' && typeof data.input !== 'boolean') throw Error('无效的通知设置。')
        return notificationPreference(user, scene, data.name === 'setEnabled' ? data.input : undefined)
      case 'permissions':
      case 'recording':
        return browser.invoke(data.kind, data.name)
      case 'room': return options.roomAction(data)
      case 'binary':
      case 'action': {
        if (typeof data.name !== 'string' || !/^[a-zA-Z0-9_-]+$/.test(data.name)) throw Error('无效的操作名。')
        const chat = data.name.startsWith('chat_')
        const root = chat ? `/api/rooms/${room}/chat` : `${base}/${scene}/${generation}`
        const name = chat ? data.name.slice(5) : data.name
        if (data.kind === 'action') {
          const response = await request(`${root}/${name}`, {
            method: 'POST', headers: { ...versionHeader, 'Content-Type': 'application/json' }, body: JSON.stringify(data.input),
          })
          return response.json()
        }
        const transfer = new AbortController()
        transfers.set(data.id, transfer)
        try {
          const { body, parameters, range } = data.input
          const response = await request(`${root}/binary/${name}?${new URLSearchParams(parameters)}`, {
            method: body instanceof Blob ? 'POST' : 'GET', body, signal: AbortSignal.any([transfer.signal, lifetime.signal]),
            headers: range ? { ...versionHeader, Range: range } : versionHeader,
          })
          return { status: response.status, body: response.body,
            contentType: response.headers.get('Content-Type') ?? 'application/octet-stream',
            contentRange: response.headers.get('Content-Range') }
        } finally { transfers.delete(data.id) }
      }
      default: throw Error('未知场景请求。')
    }
  }

  port.addEventListener('close', dispose)
  port.onmessage = async event => {
    const data = event.data
    if (disposed || !data) return
    if (data.id === undefined && data.kind === 'sceneDisposed') return dispose()
    if (data.id === undefined && (data.kind === 'sceneVisible' || data.kind === 'sceneFailed')) {
      // Failure is terminal. Closing here can discard a following sceneVisible and guard reset.
      if (!shown) { shown = true; options.visible() }
      if (data.kind === 'sceneFailed') dispose()
      return
    }
    if (data.kind === 'roomSwitchGuard') return options.guard(data.enabled === true)
    if (data.kind === 'cancelBinary') return transfers.get(data.id)?.abort()
    if (typeof data.id !== 'string') return
    try {
      const value = await invoke(event)
      if (!disposed) port.postMessage({ id: data.id, value }, data.kind === 'binary' && value.body ? [value.body] : [])
    } catch (error) {
      if (!disposed) port.postMessage({ id: data.id, error: String(error) })
    }
  }
  return dispose
}
