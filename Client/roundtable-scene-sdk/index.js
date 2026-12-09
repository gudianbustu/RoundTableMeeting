export function connectScene(port, context) {
  const handlers = new Set()
  const events = new Set()
  const pending = new Map()
  port.onmessage = ({ data }) => {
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
    if (data.error) request.reject(new Error(data.error))
    else request.resolve(data.value)
  }
  function send(kind, name, input) {
      const id = crypto.randomUUID()
      return new Promise((resolve, reject) => {
        pending.set(id, { resolve, reject })
        port.postMessage({ kind, id, name, input })
      })
    }
  return {
    context,
    permissions: { request: name => send('permissions', name) },
    recording: {
      start: () => send('recording', 'start'),
      stop: () => send('recording', 'stop'),
      cancel: () => send('recording', 'cancel'),
    },
    notifications: { enabled: () => send('notifications', 'enabled'), setEnabled: value => send('notifications', 'setEnabled', value) },
    binary: (name, options = {}) => send("binary", name, options),
    action: (name, input = {}) => send("action", name, input),
    room: (name, input = {}) => send("room", name, input),
    onEvent(listener) {
      events.add(listener)
      return () => events.delete(listener)
    },
    onHeaderClick(callback) {
      handlers.add(callback)
      return () => handlers.delete(callback)
    },
  }
}

// The opaque sandbox receives only its room-bound port and the installed module.
export function createSceneDocument() {
  return `<!doctype html><meta charset="utf-8"><body><main></main><script type="module">
    addEventListener('message', async function init(event) {
      if (event.source !== parent || !event.ports[0]) return
      removeEventListener('message', init)
      const port = event.ports[0]
      const url = URL.createObjectURL(new Blob([event.data.module], {type:'text/javascript'}))
      try {
        const scene = await import(url)
        const client = (${connectScene.toString()})(port, event.data.context)
        const unmount = await scene.mount(document.querySelector('main'), client)
        addEventListener('pagehide', () => { unmount?.(); port.close() }, {once:true})
      } catch { document.querySelector('main').textContent = '场景加载失败' }
      finally { URL.revokeObjectURL(url) }
    })
  <\/script>`
}
