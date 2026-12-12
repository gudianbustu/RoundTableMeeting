import { useEffect, useRef, type HTMLAttributes } from 'react'

const interactive = 'a,button,input,textarea,select,summary,[role="button"],[contenteditable="true"]'

/** Leave native scrolling, links, card controls and desktop context menus intact. */
export function useMessageHold(showActions: (point: { x: number; y: number }) => void, mention?: () => void): HTMLAttributes<HTMLElement> {
  const timer = useRef<number | undefined>(undefined)
  const touch = useRef(false)
  function cancel() {
    window.clearTimeout(timer.current)
    timer.current = undefined
  }
  useEffect(() => cancel, [])
  return {
    onPointerDown(event) {
      cancel()
      touch.current = false
      if (!event.isPrimary || (event.pointerType !== 'touch' && event.pointerType !== 'pen')) return
      const target = event.target
      if (!(target instanceof Element) || !event.currentTarget.contains(target)) return
      const avatar = target.closest('.chat-author-avatar')
      const action = avatar ? mention : () => showActions({ x: event.clientX, y: event.clientY })
      if (!action || (!avatar && target.closest(interactive))) return
      touch.current = true
      timer.current = window.setTimeout(() => {
        // The synthesized click can land on the newly opened actions.
        if (event.pointerType !== 'touch') return action()
        const controller = new AbortController()
        const options = { once: true, passive: false, signal: controller.signal }
        target.addEventListener('touchend', end => {
          end.preventDefault()
          controller.abort()
        }, options)
        target.addEventListener('touchcancel', () => controller.abort(), options)
        action()
      }, 500)
    },
    onPointerMove: cancel,
    onPointerLeave: cancel,
    onPointerUp: cancel,
    onPointerCancel: cancel,
    onContextMenu(event) {
      if (touch.current && event.currentTarget.contains(event.target as Node)
          && (event.nativeEvent as PointerEvent).pointerType !== 'mouse') event.preventDefault()
    },
  }
}
