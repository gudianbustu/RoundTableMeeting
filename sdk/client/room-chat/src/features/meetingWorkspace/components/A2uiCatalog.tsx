import { Component, createContext, useContext, useRef, useState, type ComponentType, type ReactNode } from 'react'

export type A2uiReference = Readonly<{
  messageId: string
  surfaceId: string
  componentId: string
  reference: string
  snapshot: string
}>

export type A2uiCatalog = ReadonlyMap<string, {
  View: ComponentType<A2uiReference>
  actions?: ReadonlyMap<string, {
    label: string
    run: (item: A2uiReference) => Promise<string>
  }>
}>

export type A2uiCatalogs = ReadonlyMap<string, A2uiCatalog>
export const SceneCatalogs = createContext<A2uiCatalogs>(new Map())

function Snapshot({ text }: { text: string }) {
  return <div>{text}<div className="message-choice-status">只读快照，当前场景无法操作。</div></div>
}

// Keep a broken scene component from taking down the rest of the conversation.
class ViewBoundary extends Component<{ children: ReactNode; snapshot: string }, { failed: boolean }> {
  state = { failed: false }
  static getDerivedStateFromError() { return { failed: true } }
  render() {
    return this.state.failed ? <Snapshot text={this.props.snapshot}/> : this.props.children
  }
}

export function SceneComponent({ catalogId, name, item, event }: {
  catalogId: string
  name: string
  item: A2uiReference
  event?: string
}) {
  const entry = useContext(SceneCatalogs).get(catalogId)?.get(name)
  const action = event ? entry?.actions?.get(event) : undefined
  const running = useRef(false)
  const [busy, setBusy] = useState(false)
  const [notice, setNotice] = useState('')
  if (!entry || (event && !action)) return <Snapshot text={item.snapshot}/>
  const View = entry.View
  return <ViewBoundary snapshot={item.snapshot}>
    <View {...item}/>
    {action && <button type="button" className="message-choice" disabled={busy}
      onClick={async () => {
        if (running.current) return
        running.current = true
        setBusy(true)
        setNotice('')
        try {
          setNotice(await action.run(item))
        } catch {
          setNotice('操作未确认，请在当前场景核对结果。')
        } finally {
          running.current = false
          setBusy(false)
        }
      }}>{action.label}</button>}
    {(busy || notice) && <div className="message-choice-status" role="status">{busy ? '正在处理…' : notice}</div>}
  </ViewBoundary>
}
