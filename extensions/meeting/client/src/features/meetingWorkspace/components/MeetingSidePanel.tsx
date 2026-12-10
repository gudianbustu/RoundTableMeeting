import { useEffect, useRef, useState, type CSSProperties, type ReactNode, type KeyboardEvent, type PointerEvent } from 'react'
import { Button, Drawer } from 'antd'
import { CloseOutlined, FolderOpenOutlined, SettingOutlined, PictureOutlined, TeamOutlined } from '@ant-design/icons'
import { useMeetingClient } from '@/sceneClient'
import './MeetingSidePanel.css'

type Tab = 'info' | 'members' | 'files' | 'images'
export function MeetingSidePanel({ open, onClosed, tab, reader, online, total, onTab, onClose, children }: {
  open: boolean; onClosed: () => void; tab?: Tab; reader: boolean; online: number; total: number; onTab: (tab: Tab) => void; onClose: () => void; children: ReactNode
}) {
  const client = useMeetingClient()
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
    void client.localStore.getItem(key).then(raw => {
      const value = Number(raw)
      if (active && !edited.current.has(key) && Number.isSafeInteger(value) && value >= min)
        setPreferred(old => ({...old,[key]:value}))
    }).catch(() => {})
    return () => { active = false }
  }, [client, key, min])
  const width = clamp(preferred[key] ?? (reader ? 520 : 330))
  const save = (value:number) => {
    edited.current.add(key)
    const next = clamp(value)
    setPreferred(old => ({...old,[key]:next}))
    void client.localStore.setItem(key,String(next)).catch(() => {})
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
  const header = !reader && <div className="workspace-right-panel-header">
    <div className="workspace-right-panel-tabs" role="tablist" aria-label="会议侧栏">
      <button type="button" role="tab" aria-selected={tab === 'members'} className={tab === 'members' ? 'is-active' : undefined}
        onClick={() => onTab('members')}><TeamOutlined aria-hidden="true" /><span>成员</span><small>{online}/{total}</small></button>
      <button type="button" role="tab" aria-selected={tab === 'files'} className={tab === 'files' ? 'is-active' : undefined}
        onClick={() => onTab('files')}><FolderOpenOutlined aria-hidden="true" /><span>文件</span></button>
      <button type="button" role="tab" aria-selected={tab === 'images'} className={tab === 'images' ? 'is-active' : undefined}
        onClick={() => onTab('images')}><PictureOutlined aria-hidden="true" /><span>图片</span></button>
      <button type="button" role="tab" aria-selected={tab === 'info'} className={tab === 'info' ? 'is-active' : undefined}
        onClick={() => onTab('info')}><SettingOutlined aria-hidden="true" /><span>设置</span></button>
    </div>
    <Button type="text" size="small" aria-label="关闭右侧面板" icon={<CloseOutlined/>} onClick={onClose}/>
  </div>
  const view = (open || tab || reader) && <div key={reader ? 'reader' : tab} className="workspace-right-panel-view">{children}</div>
  if (available < 964) return <Drawer title={header || undefined} closable={false} placement="right" size="min(360px, calc(100vw - 18px))"
    open={open} destroyOnHidden afterOpenChange={visible => { if (!visible) onClosed() }} onClose={onClose}
    rootClassName={reader ? 'workspace-right-drawer is-reader' : 'workspace-right-drawer'}>{view}</Drawer>
  return <aside className={open ? 'workspace-right-panel is-open' : 'workspace-right-panel'} aria-label="会议侧栏" inert={!open}
    style={{ '--panel-width': width + 'px' } as CSSProperties}
    onTransitionEnd={event => { if (event.target === event.currentTarget && event.propertyName === 'width' && !open) onClosed() }}>
    <div className="workspace-right-panel-inner">
    <div className="workspace-right-resizer" role="separator" aria-orientation="vertical" aria-label="调整右侧栏宽度"
      aria-valuemin={min} aria-valuemax={max} aria-valuenow={width} tabIndex={0}
      onPointerDown={start} onPointerMove={move} onPointerUp={finish} onPointerCancel={finish} onLostPointerCapture={finish} onKeyDown={resizeKey}/>
    {header}<div className={reader ? 'workspace-right-panel-body is-reader' : 'workspace-right-panel-body'}>{view}</div>
    </div>
  </aside>
}
