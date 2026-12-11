import { useEffect, useState, type ComponentType } from 'react'
import { Button, Spin } from 'antd'
import { useMeetingClient } from './sceneClient'

// Each scene has its own module instance. A data URL also works in the nested opaque Mermaid iframe.
const renderers = new Map<string, Promise<string>>()
function loadRenderer(name: string, client: ReturnType<typeof useMeetingClient>) {
  const existing = renderers.get(name)
  if (existing) return existing
  const loading = client.readAsset(name).then(blob => new Promise<string>((resolve, reject) => {
    const reader = new FileReader()
    reader.onerror = () => reject(reader.error)
    reader.onload = () => resolve(String(reader.result))
    reader.readAsDataURL(blob.slice(0, blob.size, 'text/javascript'))
  })).catch(error => { renderers.delete(name); throw error })
  renderers.set(name, loading)
  return loading
}

/** Load the packaged renderer on first mount and share it between previews in the room. */
export function withRenderer<P extends object>(name: string, Preview: ComponentType<P & { rendererUrl: string }>) {
  return function RendererPreview(props: P) {
    const client = useMeetingClient()
    const [url, setUrl] = useState('')
    const [failed, setFailed] = useState(false)
    const [attempt, setAttempt] = useState(0)
    useEffect(() => {
      let active = true
      setFailed(false)
      void loadRenderer(name, client).then(value => { if (active) setUrl(value) }, () => { if (active) setFailed(true) })
      return () => { active = false }
    }, [client, attempt])
    if (failed) return <Button onClick={() => setAttempt(value => value + 1)}>重新加载预览组件</Button>
    return url ? <Preview {...props} rendererUrl={url} /> : <Spin aria-label="正在加载预览组件" />
  }
}
