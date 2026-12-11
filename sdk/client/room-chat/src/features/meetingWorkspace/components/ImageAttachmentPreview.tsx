import { FeedbackNotice } from '@/FeedbackNotice'
import { useCallback, useEffect, useRef, useState } from 'react'
import { Button, Spin } from 'antd'
import './AttachmentViewer.css'

const fit = { scale: 1, x: 0, y: 0 }

/** 展示可平移和缩放的图片；maxScale 限制放大倍数，加载失败时可重新请求。 */
export default function ImageAttachmentPreview({ url, name, maxScale = 8 }: { url: string; name: string; maxScale?: number }) {
  const [attempt, setAttempt] = useState(0)
  const [state, setState] = useState<'loading' | 'loaded' | 'failed'>('loading')
  const [view, setView] = useState(fit)
  const stage = useRef<HTMLDivElement>(null)
  const image = useRef<HTMLImageElement>(null)
  const pointers = useRef(new Map<number, { x: number; y: number }>())

  function contained(scale: number, x: number, y: number) {
    const limitX = Math.max(0, ((image.current?.clientWidth ?? 0) * scale - (stage.current?.clientWidth ?? 0)) / 2)
    const limitY = Math.max(0, ((image.current?.clientHeight ?? 0) * scale - (stage.current?.clientHeight ?? 0)) / 2)
    return { scale, x: Math.min(limitX, Math.max(-limitX, x)), y: Math.min(limitY, Math.max(-limitY, y)) }
  }

  const zoom = useCallback((factor: number, cx = 0, cy = 0) => {
    setView(previous => {
      const scale = Math.min(maxScale, Math.max(1, previous.scale * factor))
      const ratio = scale / previous.scale
      return contained(scale, cx + (previous.x - cx) * ratio, cy + (previous.y - cy) * ratio)
    })
  }, [maxScale])

  useEffect(() => {
    const element = stage.current
    if (!element || state !== 'loaded') return
    const wheel = (event: WheelEvent) => {
      event.preventDefault()
      if (!event.deltaY) return
      const rect = element.getBoundingClientRect()
      zoom(event.deltaY < 0 ? 1.2 : 1 / 1.2, event.clientX - rect.left - rect.width / 2, event.clientY - rect.top - rect.height / 2)
    }
    element.addEventListener('wheel', wheel, { passive: false })
    const resize = new ResizeObserver(() => setView(v => contained(v.scale, v.x, v.y)))
    resize.observe(element)
    return () => { element.removeEventListener('wheel', wheel); resize.disconnect() }
  }, [state, zoom])

  return <div className="image-viewer">
    <div ref={stage} className="image-viewer-stage" data-zoomed={view.scale > 1}
      onPointerDown={event => {
        if (event.button !== 0 || event.pointerType !== 'touch' && view.scale <= 1) return
        pointers.current.set(event.pointerId, { x: event.clientX, y: event.clientY })
        event.currentTarget.setPointerCapture(event.pointerId)
      }}
      onPointerMove={event => {
        const points = pointers.current
        const from = points.get(event.pointerId)
        if (!from) return
        const to = { x: event.clientX, y: event.clientY }
        points.set(event.pointerId, to)
        if (points.size === 1) {
          setView(v => contained(v.scale, v.x + to.x - from.x, v.y + to.y - from.y))
        } else if (points.size === 2) {
          const other = [...points].find(([id]) => id !== event.pointerId)![1]
          const distance = Math.hypot(from.x - other.x, from.y - other.y)
          if (distance < 1) return
          const rect = event.currentTarget.getBoundingClientRect()
          zoom(Math.hypot(to.x - other.x, to.y - other.y) / distance,
            (from.x + other.x - rect.width) / 2 - rect.left,
            (from.y + other.y - rect.height) / 2 - rect.top)
        }
      }}
      onLostPointerCapture={event => pointers.current.delete(event.pointerId)}>
      {state === 'loading' && <Spin />}
      {state === 'failed' && <FeedbackNotice type="error" title="图片预览失败，文件可能已损坏或暂时无法访问。" action={
        <Button onClick={() => { setView(fit); setState('loading'); setAttempt(value => value + 1) }}>重试</Button>} />}
      <img key={attempt} ref={image} alt={name} draggable={false} hidden={state === 'failed'}
        src={url.startsWith('blob:') ? url : `${url}${url.includes('?') ? '&' : '?'}previewAttempt=${attempt}`}
        style={{ transform: `translate(${view.x}px, ${view.y}px) scale(${view.scale})` }}
        onLoad={() => setState('loaded')} onError={() => setState('failed')} />
    </div>
    {state === 'loaded' && <div className="image-viewer-tools">
      <button type="button" aria-label="缩小图片" disabled={view.scale <= 1} onClick={() => zoom(.8)}>−</button>
      <button type="button" aria-label="恢复适应画面" onClick={() => setView(fit)}>{Math.round(view.scale * 100)}%</button>
      <button type="button" aria-label="放大图片" disabled={view.scale >= maxScale} onClick={() => zoom(1.25)}>＋</button>
    </div>}
  </div>
}
