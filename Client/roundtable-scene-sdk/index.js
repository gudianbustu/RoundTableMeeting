const slotColors = [
  '#4CB5AA', '#E58D65', '#879DE8', '#D2AA45', '#BE88C7', '#77AA70', '#DC8197', '#72ADCD',
  '#357F77', '#A06347', '#5F6EA2', '#937730', '#855F8B', '#53774E', '#9A5A6A', '#507990',
]

export function avatarBackgroundColor(slot) {
  if (!Number.isInteger(slot) || slot < 0) return undefined
  return slotColors[slot % slotColors.length]
}

export function connectScene(port, context, state = 'connecting', appearance) {
  const recordingListeners = new Set()
  const switchListeners = new Set()
  const appearanceListeners = new Set()
  const storageListeners = new Set()
  const connectionListeners = new Set()
  const handlers = new Set()
  const events = new Set()
  const memberListeners = new Set()
  const activities = new Set()
  const sync = new Set()
  const pending = new Map()
  port.onmessage = ({ data, ports }) => {
    if (data.kind === 'recordingInterrupted') {
      for (const listener of recordingListeners) listener()
      return
    }
    if (data.kind === 'beforeRoomSwitch') {
      const reply = ports[0]
      try {
        const warnings = [...switchListeners].map(listener => listener(data.targetRoomId))
        reply.postMessage(warnings.filter(value => typeof value === 'string' && value.trim()).join('\n'))
      } catch {
        reply.postMessage('')
      } finally {
        reply.close()
      }
      return
    }
    if (data.kind === 'appearance') {
      appearance = data.appearance
      for (const listener of appearanceListeners) listener(appearance)
      return
    }
    if (data.kind === 'localStoreChanged') {
      for (const listener of storageListeners) listener(data.key)
      return
    }
    if (data.kind === 'connectionState') {
      if (state !== data.state) {
        state = data.state
        for (const listener of connectionListeners) listener(state)
      }
      return
    }
    if (data.kind === 'membersChanged') {
      for (const listener of memberListeners) listener()
      return
    }
    if (data.kind === 'activitySync') {
      for (const refresh of sync) refresh()
      return
    }
    if (data.kind === 'agentActivity') {
      for (const update of activities) update(data.activity)
      return
    }
    if (data.kind === 'sceneEvent') {
      for (const listener of events) listener(data.event)
      return
    }
    if (data.kind === 'header') {
      for (const callback of handlers) callback(data.target)
      return
    }
    const request = pending.get(data.id)
    if (!request) return
    pending.delete(data.id)
    request.cleanup?.()
    if (data.error) request.reject(new Error(data.error))
    else request.resolve(data.value)
  }
  function send(kind, name, input, signal) {
    const id = crypto.randomUUID()
    return new Promise((resolve, reject) => {
      signal?.throwIfAborted()
      const cancel = () => {
        pending.delete(id)
        reject(signal.reason)
        port.postMessage({ kind: 'cancelBinary', id })
      }
      const cleanup = () => signal?.removeEventListener('abort', cancel)
      signal?.addEventListener('abort', cancel, { once: true })
      pending.set(id, { resolve, reject, cleanup })
      try {
        port.postMessage({ kind, id, name, input })
      } catch (error) {
        cleanup()
        pending.delete(id)
        reject(error)
      }
    })
  }
  return {
    context,
    readAsset: name => send('readAsset', name),
    get appearance() { return appearance },
    onAppearanceChanged(listener) {
      appearanceListeners.add(listener)
      return () => appearanceListeners.delete(listener)
    },
    sessionStore: {
      getItem: key => send('sessionStore', 'getItem', {key}),
      setItem: (key, value) => send('sessionStore', 'setItem', {key, value}),
      removeItem: key => send('sessionStore', 'removeItem', {key}),
    },
    localStore: {
      compareExchange: (key, expected, value) => send('localStore', 'compareExchange', {key, expected, value}),
      getItem: key => send('localStore', 'getItem', {key}),
      setItem: (key, value) => send('localStore', 'setItem', {key, value}),
      removeItem: key => send('localStore', 'removeItem', {key}),
      subscribe(listener) {
        storageListeners.add(listener)
        return () => storageListeners.delete(listener)
      },
    },
    onConnectionStateChanged(listener) {
      connectionListeners.add(listener)
      listener(state)
      return () => connectionListeners.delete(listener)
    },
    reconnect: () => send('reconnect'),
    permissions: { request: name => send('permissions', name) },
    openExternal: url => send('openExternal', undefined, url),
    recording: {
      onInterrupted(listener) {
        recordingListeners.add(listener)
        return () => recordingListeners.delete(listener)
      },
      start: () => send('recording', 'start'),
      stop: () => send('recording', 'stop'),
      cancel: () => send('recording', 'cancel'),
    },
    feedback: {
      system: input => send('feedback', 'system', input),
      notify: input => send('feedback', 'notify', input),
      toast: input => send('feedback', 'toast', input),
    },
    notifications: { enabled: () => send('notifications', 'enabled'), setEnabled: value => send('notifications', 'setEnabled', value) },
    binary: (name, { signal, ...options } = {}) => send("binary", name, options, signal),
    action: (name, input = {}) => send("action", name, input),
    room: (name, input = {}) => send("room", name, input),
    onMembersChanged(listener) {
      memberListeners.add(listener)
      return () => memberListeners.delete(listener)
    },
    onAgentActivity(listener, onError) {
      const states = new Map()
      const ended = new Set()
      let timer, buffer
      let sequence = 0
      let online = state !== 'disconnected' && state !== 'reconnecting'
      const keyOf = a => a.member + '/' + (a.activityId ?? '')
      const apply = activity => {
        const key = keyOf(activity)
        if (ended.has(key) || (states.get(key)?.version ?? -1) >= activity.version) return
        if (activity.state === 'completed') {
          ended.add(key)
          states.delete(key)
        } else states.set(key, activity)
      }
      const notify = () => {
        clearTimeout(timer)
        const now = Date.now()
        let expiry = Infinity
        const visible = []
        for (const activity of states.values()) {
          if (activity.expiresAt) {
            const until = Date.parse(activity.expiresAt)
            if (!(until > now)) continue
            expiry = Math.min(expiry, until)
          }
          visible.push(activity)
        }
        if (online && Number.isFinite(expiry)) timer = setTimeout(notify, expiry - now)
        listener(online ? visible : [])
      }
      const update = activity => {
        if (!online) return
        if (buffer) buffer.push(activity)
        apply(activity)
        notify()
      }
      const refresh = async () => {
        if (!online) return
        const request = ++sequence
        buffer = []
        try {
          const snapshot = await send('activities')
          if (request !== sequence) return
          const present = new Set([...snapshot, ...buffer].map(keyOf))
          for (const [key, activity] of states) {
            if (present.has(key)) continue
            states.delete(key)
            if (activity.activityId) ended.add(key)
          }
          for (const activity of snapshot) apply(activity)
          for (const activity of buffer) apply(activity)
          notify()
        } catch (error) { if (sequence === request) onError?.(error) }
        finally { if (request === sequence) buffer = undefined }
      }
      const connection = next => {
        online = next === 'connected'
        sequence++
        buffer = undefined
        clearTimeout(timer)
        if (online) void refresh()
        else listener([])
      }
      activities.add(update)
      sync.add(refresh)
      connectionListeners.add(connection)
      void refresh()
      return () => {
        sequence++
        clearTimeout(timer)
        activities.delete(update)
        sync.delete(refresh)
        connectionListeners.delete(connection)
      }
    },
    onEvent(listener) {
      events.add(listener)
      return () => events.delete(listener)
    },
    onBeforeRoomSwitch(listener) {
      switchListeners.add(listener)
      port.postMessage({ kind: 'roomSwitchGuard', enabled: true })
      return () => {
        switchListeners.delete(listener)
        if (!switchListeners.size) port.postMessage({ kind: 'roomSwitchGuard', enabled: false })
      }
    },
    onHeaderClick(callback) {
      handlers.add(callback)
      return () => handlers.delete(callback)
    },
  }
}

// The opaque sandbox receives only its room-bound port and the installed module.
// Acceptance markers live on <html>: data-scene-state is loading, mounted or failed and a failure adds
// data-scene-phase import, entry or mount. The port reports sceneMounted or sceneFailed with the same phase.
// sceneVisible only tells the host that content is shown; it is not a success signal and is sent at most once.
// A failure shows a fixed hint, then releases the observer, the port and the host's room switch guard.
// pagehide during import or mount disposes the page: late results never report success or failure and a
// returned cleanup runs at most once. Only functions are called as cleanup, a cleanup's synchronous throw or
// asynchronous rejection never escapes, and the port and the guard are always released.
// Chromium offers no port close notification, so pagehide also sends sceneDisposed once while the port is
// still open; a page that already failed does not repeat a terminal signal, and cancelling the room switch
// guard alone is not a disposal.
export function createSceneDocument() {
  return `<!doctype html><html data-scene-state="loading"><meta charset="utf-8"><meta name="color-scheme" content="light dark"><style>:where(body) { margin: 0; }</style><body><main></main><script type="module">
    addEventListener('message', async function init(event) {
      if (event.source !== parent || !event.ports[0]) return
      removeEventListener('message', init)
      const port = event.ports[0]
      const root = document.querySelector('main')
      let disposed = false
      let closed = false
      let visible = false
      let cleanup
      const reportVisible = () => { if (visible) return; visible = true; port.postMessage({ kind: 'sceneVisible' }) }
      const release = () => {
        const unmount = cleanup
        cleanup = undefined
        if (typeof unmount !== 'function') return
        try { Promise.resolve(unmount()).catch(() => {}) } catch {}
      }
      const observer = new MutationObserver(() => {
        if (!root.textContent.trim() && !root.querySelector(':scope > :not(style, script, link)')) return
        observer.disconnect()
        reportVisible()
      })
      const shutdown = () => {
        if (closed) return
        closed = true
        port.postMessage({ kind: 'roomSwitchGuard', enabled: false })
        port.onmessage = null
        port.close()
      }
      addEventListener('pagehide', () => {
        disposed = true
        observer.disconnect()
        // The host cannot see the port close: report the disposal once, before the port closes. A failed page
        // already closed its port and must not repeat a terminal signal.
        if (!closed) port.postMessage({ kind: 'sceneDisposed' })
        try { release() } finally { shutdown() }
      }, {once:true})
      observer.observe(root, { childList: true, subtree: true, characterData: true })
      const mark = (state, phase) => {
        document.documentElement.dataset.sceneState = state
        if (phase) document.documentElement.dataset.scenePhase = phase
        port.postMessage(phase ? { kind: 'sceneFailed', phase } : { kind: 'sceneMounted' })
      }
      // Fixed hints only. The error, stack, script, blob URL and module text are never echoed;
      // files are named by the static extension.json clue, not by a runtime path.
      const hints = {
        import: '场景脚本无法加载。请检查 extension.json 的 client.entry 所指文件的语法和顶层代码，重新构建后再刷新页面。',
        entry: '场景入口不符合约定。请在 extension.json 的 client.entry 所指文件中导出 mount(root, client) 函数。',
        mount: '场景初始化失败。请检查 client.entry 所指文件中 mount 函数的初始化逻辑，修正后重新加载插件。',
      }
      // Nothing is reported once the page is disposed: a late import or mount failure is not a signal.
      const fail = phase => {
        if (disposed) return
        mark('failed', phase)
        const notice = document.createElement('p')
        notice.setAttribute('role', 'alert')
        notice.style.cssText = 'font: 500 1rem system-ui; margin: 2rem'
        notice.textContent = '场景加载失败。' + hints[phase]
        root.replaceChildren(notice)
        // The hint is the visible content: report it once, then stop observing and release the host.
        observer.disconnect()
        reportVisible()
        release()
        shutdown()
      }
      if (typeof event.data.module !== 'string') return fail('import')
      const url = URL.createObjectURL(new Blob([event.data.module], {type:'text/javascript'}))
      let scene
      try { scene = await import(url) }
      catch { return fail('import') }
      finally { URL.revokeObjectURL(url) }
      if (disposed) return
      if (typeof scene?.mount !== 'function') return fail('entry')
      let unmount
      try {
        const client = (${connectScene.toString()})(port, event.data.context, event.data.state, event.data.appearance)
        unmount = await scene.mount(root, client)
      } catch { return fail('mount') }
      // pagehide already disposed the page: run a returned cleanup once (functions only) and report nothing.
      if (disposed) { cleanup = unmount; release(); return }
      if (unmount != null && typeof unmount !== 'function') return fail('mount')
      cleanup = unmount
      mark('mounted')
    })
  <\/script>`
}
