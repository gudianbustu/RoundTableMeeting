import { useMeetingClient } from '@/sceneClient'
import { useLayoutEffect, useRef, useState, type KeyboardEvent, type PointerEvent, type ReactNode } from 'react'
import './ReadingPane.css'

const minimum = 480
const initial = 1060
const widthPreferenceKey = 'rtm-reading-width-v1'

/** 提供可拖动调宽的阅读区域，宽度变化时通过 onWidthChange 回传像素值。 */
export function ReadingPane({ children, onWidthChange }: { children: ReactNode; onWidthChange?: (width: number) => void }) {
  if (!onWidthChange) return <>{children}</>
  return <ResizableReadingPane onWidthChange={onWidthChange}>{children}</ResizableReadingPane>
}

function ResizableReadingPane({ children, onWidthChange }: { children: ReactNode; onWidthChange: (width: number) => void }) {
  const {localStore} = useMeetingClient()
  const edited = useRef(false)
  const container = useRef<HTMLDivElement>(null)
  const frame = useRef<HTMLDivElement>(null)
  const drag = useRef<{ pointer: number; start: number; width: number; lastWidth?: number } | undefined>(undefined)
  const [available, setAvailable] = useState(initial)
  const [preferred, setPreferred] = useState(initial)
  const [dragging, setDragging] = useState(false)
  const lower = Math.min(minimum, available)
  const clamp = (value: number) => Math.max(lower, Math.min(Math.round(value), available))
  const width = clamp(preferred)

  useLayoutEffect(() => {
    let active = true
    void localStore.getItem(widthPreferenceKey).then(raw => {
      const value = Number(raw)
      if (active && !edited.current && Number.isSafeInteger(value) && value >= minimum) setPreferred(value)
    }).catch(() => {})
    return () => { active = false }
  }, [localStore])

  useLayoutEffect(() => { onWidthChange(width) }, [onWidthChange, width])

  useLayoutEffect(() => {
    const element = container.current
    if (!element) return
    const measure = () => setAvailable(Math.max(0, element.clientWidth - (window.matchMedia('(min-width: 1101px)').matches ? 32 : 0)))
    measure()
    const observer = new ResizeObserver(measure)
    observer.observe(element)
    return () => observer.disconnect()
  }, [])

  function savePreferredWidth(value: number) {
    const preference = Math.max(minimum, value)
    setPreferred(preference)
    edited.current = true
    void localStore.setItem(widthPreferenceKey, String(preference)).catch(() => {})
  }

  function start(event: PointerEvent<HTMLDivElement>) {
    if (!event.isPrimary || event.button !== 0 || !frame.current) return
    event.currentTarget.setPointerCapture(event.pointerId)
    drag.current = { pointer: event.pointerId, start: event.clientX, width: frame.current.getBoundingClientRect().width }
    setDragging(true)
  }
  function move(event: PointerEvent<HTMLDivElement>) {
    const active = drag.current
    if (active?.pointer !== event.pointerId) return
    active.lastWidth = clamp(active.width + (event.clientX - active.start) * 2)
    setPreferred(active.lastWidth)
  }
  function finish() {
    if (drag.current?.lastWidth !== undefined) savePreferredWidth(drag.current.lastWidth)
    drag.current = undefined
    setDragging(false)
  }
  function keydown(event: KeyboardEvent) {
    const values: Record<string, number> = { ArrowLeft: width - 16, ArrowRight: width + 16, Home: lower, End: available }
    if (!Object.hasOwn(values, event.key)) return
    event.preventDefault()
    savePreferredWidth(clamp(values[event.key]))
  }
  return <div ref={container} className={'reading-pane' + (dragging ? ' reading-pane-dragging' : '')}>
    {children}
    <div ref={frame} className="reading-frame" style={{ maxWidth: width }}>
      <div className="reading-resizer" role="separator" aria-orientation="vertical" aria-label="调整阅读区右边缘"
        aria-valuemin={lower} aria-valuemax={available} aria-valuenow={width} tabIndex={0}
        onPointerDown={start} onPointerMove={move} onPointerUp={finish} onPointerCancel={finish}
        onLostPointerCapture={finish} onKeyDown={keydown} />
    </div>
  </div>
}
