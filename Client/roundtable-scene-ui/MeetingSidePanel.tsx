import { sidebar } from './sidebar.mjs'
import { createElement, useEffect, useRef, useState, type CSSProperties, type ReactNode, type KeyboardEvent, type PointerEvent } from 'react'
import { Button, Drawer } from 'antd'
import { CloseOutlined, TeamOutlined } from '@ant-design/icons'
import type { SceneClient } from '@roundtable/scene-sdk'
import './MeetingSidePanel.css'

export function MeetingSidePanel<Tab extends string>({ store, extraTabs = [], onWidthChange, open, onClosed, tab, reader, online, total, onTab, onClose, children }: {
  onWidthChange?: (width: number) => void; store: SceneClient['localStore']; extraTabs?: { id: Tab; label: string; icon?: ReactNode }[]; open: boolean; onClosed: () => void; tab?: Tab | 'members'; reader: boolean; online: number; total: number; onTab: (tab: Tab | 'members') => void; onClose: () => void; children: ReactNode
}) {
  const [available,setAvailable] = useState(window.innerWidth)
  useEffect(() => {
    const resized = () => setAvailable(window.innerWidth)
    window.addEventListener('resize', resized)
    return () => window.removeEventListener('resize', resized)
  }, [])
  const key = reader ? 'readerPanelWidth' : 'rightPanelWidth'
  const min = reader ? 360 : 280
  const max = reader ? Math.max(min, Math.min(960, available - 380)) : 520
  const clamp = (width: number) => Math.max(min, Math.min(max, Math.round(width)))
  const [preferred, setPreferred] = useState<Record<string, number>>({})
  const edited = useRef(new Set<string>())
  const drag = useRef<{pointer:number; x:number; width:number; last?:number} | undefined>(undefined)
  useEffect(() => {
    let active = true
    void store.getItem(key).then(raw => {
      const value = Number(raw)
      if (active && !edited.current.has(key) && Number.isSafeInteger(value) && value >= min)
        setPreferred(old => ({...old,[key]:value}))
    }).catch(() => {})
    return () => { active = false }
  }, [store, key, min])
  const width = clamp(preferred[key] ?? (reader ? 520 : 330))
  useEffect(() => { onWidthChange?.(width) }, [width, onWidthChange])
  const save = (value:number) => {
    edited.current.add(key)
    const next = clamp(value)
    setPreferred(old => ({...old,[key]:next}))
    void store.setItem(key,String(next)).catch(() => {})
  }
  function start(event:PointerEvent<HTMLDivElement>) {
    if (!event.isPrimary || event.button !== 0) return
    event.currentTarget.setPointerCapture(event.pointerId)
    drag.current = {pointer:event.pointerId, x:event.clientX, width}
  }
  function move(event:PointerEvent<HTMLDivElement>) {
    const current = drag.current
    if (!current || current.pointer !== event.pointerId) return
    current.last = clamp(current.width + current.x - event.clientX)
    const next = current.last
    setPreferred(old => ({...old,[key]:next}))
  }
  function finish() {
    if (drag.current?.last !== undefined) save(drag.current.last)
    drag.current = undefined
  }
  function resizeKey(event:KeyboardEvent) {
    const values:Record<string,number> = {ArrowLeft:width + 16, ArrowRight:width - 16, Home:min, End:max}
    if (Object.hasOwn(values,event.key)) { event.preventDefault(); save(values[event.key]) }
  }
  const tabs = [
    {id:'members',label:'成员',icon:<TeamOutlined/>,detail:<small>{online}/{total}</small>},
    ...extraTabs,
  ]
  const view = (open || tab || reader) && <div key={reader ? 'reader' : tab} className="workspace-right-panel-view">{children}</div>
  return sidebar(createElement,{label:tabs.length===1 ? tabs[0].label : '会议侧栏',tabs,selected:tab,onSelect:onTab,onClose,reader,
    hideHeader:reader,content:view,
    closeControl:<Button type="text" size="small" aria-label="关闭右侧面板" icon={<CloseOutlined/>} onClick={onClose}/>,
    frame:available < 964 ? (header:ReactNode)=><Drawer title={header || undefined} closable={false} placement="bottom" size="min(80dvh, 660px)"
      open={open} destroyOnHidden afterOpenChange={visible => { if (!visible) onClosed() }} onClose={onClose}
      rootClassName={reader ? 'workspace-right-drawer is-reader' : 'workspace-right-drawer'}>{view}</Drawer> : undefined,
    panelProps:{className:open ? 'workspace-right-panel is-open' : 'workspace-right-panel',inert:!open,'aria-hidden':!open,
      style:{'--panel-width':width+'px'} as CSSProperties,
      onTransitionEnd:(event:React.TransitionEvent)=>{if (event.target===event.currentTarget && event.propertyName==='width' && !open) onClosed()}},
    leading:<div className="workspace-right-resizer" role="separator" aria-orientation="vertical" aria-label="调整右侧栏宽度"
          aria-valuemin={min} aria-valuemax={max} aria-valuenow={width} tabIndex={0}
          onPointerDown={start} onPointerMove={move} onPointerUp={finish} onPointerCancel={finish} onLostPointerCapture={finish} onKeyDown={resizeKey}/>
  })
}
