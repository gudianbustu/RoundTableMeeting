import { useRef, type ReactNode } from 'react'
import { closestCenter, DndContext, KeyboardSensor, MouseSensor, TouchSensor, useSensor, useSensors, type CollisionDetection } from '@dnd-kit/core'
import { rectSortingStrategy, SortableContext, sortableKeyboardCoordinates, verticalListSortingStrategy } from '@dnd-kit/sortable'

export type Reorder = (from: string, target: string, after: boolean) => void

/** 把鼠标、触摸或键盘排序操作转换为起点、目标和插入方向，由调用方更新列表顺序。 */
export function SortableList({ ids, groups = false, listClassName, onMove, children }: {
  ids: string[]; groups?: boolean; listClassName?: string; onMove: Reorder; children: ReactNode
}) {
  const container = useRef<HTMLDivElement>(null)
  const sensors = useSensors(
    useSensor(MouseSensor, { activationConstraint: { distance: 6 } }),
    useSensor(TouchSensor, { activationConstraint: { delay: 220, tolerance: 6 } }),
    useSensor(KeyboardSensor, {
      coordinateGetter: sortableKeyboardCoordinates,
      keyboardCodes: { start: ['Space'], end: ['Space', 'Enter'], cancel: ['Escape'] },
    }),
  )
  const collision: CollisionDetection = args => {
    const p = args.pointerCoordinates
    const viewport = container.current?.closest('[data-sort-viewport]')
    const bounds = (viewport ?? container.current)?.getBoundingClientRect()
    if (p && bounds && (p.x < bounds.left || p.x > bounds.right || p.y < bounds.top || p.y > bounds.bottom)) return []
    return closestCenter(args)
  }
  return <DndContext sensors={sensors} collisionDetection={collision}
    accessibility={{ screenReaderInstructions: { draggable: '按空格开始排序，用方向键移动，再按空格确认，按 Escape 取消。' } }}
    onDragEnd={({ active, over }) => {
      if (!over || active.id === over.id) return
      const from = ids.indexOf(String(active.id)), to = ids.indexOf(String(over.id))
      if (from >= 0 && to >= 0) onMove(ids[from], ids[to], from < to)
    }}>
    <SortableContext items={ids} strategy={groups ? verticalListSortingStrategy : rectSortingStrategy}>
      <div ref={container} className={listClassName ?? (groups ? 'library-groups' : 'library-avatars')}>{children}</div>
    </SortableContext>
  </DndContext>
}
