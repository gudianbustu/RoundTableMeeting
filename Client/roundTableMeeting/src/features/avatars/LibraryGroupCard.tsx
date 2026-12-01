import { useSortable } from '@dnd-kit/sortable'
import { CSS } from '@dnd-kit/utilities'
import { DeleteOutlined, EditOutlined, EllipsisOutlined, HolderOutlined, PlusOutlined } from '@ant-design/icons'
import { Button, Dropdown } from 'antd'
import { AvatarImage } from './AvatarImage'
import type { AvatarChoice } from './avatar'
import { SortableList, type Reorder } from './SortableList'

export type AvatarGroup = { name: string; items: AvatarChoice[] }
export type LibraryDialog = { kind: 'createGroup'; group?: undefined; item?: undefined } | { kind: 'renameGroup' | 'deleteGroup' | 'upload' | 'renameAvatar' | 'deleteAvatar'; group: AvatarGroup; item?: AvatarChoice }

type TileProps = { busy: boolean; selected: string; select: (id: string) => void; open: (dialog: LibraryDialog) => void }

/** 展示可排序的头像分组，在卡片内提供头像排序和分组管理入口。 */
export function LibraryGroupCard({ group, onMove, ...controls }: TileProps & { group: AvatarGroup; onMove: Reorder }) {
  const { isDragging, setNodeRef, transform, transition, setActivatorNodeRef, attributes, listeners } = useSortable({ id: group.name, disabled: controls.busy })
  const open = (kind: 'renameGroup' | 'deleteGroup' | 'upload') => controls.open({ kind, group })
  return <section className="library-group" aria-label={group.name} data-dragging={isDragging || undefined}
    ref={setNodeRef} style={{ transform: CSS.Translate.toString(transform), transition: transition }}>
    <div className="library-group-head">
      <h2><button ref={setActivatorNodeRef} {...attributes} {...listeners} disabled={controls.busy}
        className="library-handle" aria-label={`拖动分组「${group.name}」排序`}><HolderOutlined />{group.name}</button></h2>
      <div className="library-group-actions">
        <Button size="small" icon={<PlusOutlined />} disabled={controls.busy} onClick={() => open('upload')}>上传头像</Button>
        <Dropdown trigger={['hover', 'click']} placement="bottomRight" disabled={controls.busy}
          menu={{ items: [
            { key: 'renameGroup', label: '编辑分组', icon: <EditOutlined />, onClick: () => open('renameGroup') },
            { key: 'deleteGroup', label: '删除分组', icon: <DeleteOutlined />, danger: true, onClick: () => open('deleteGroup') },
          ] }}>
          <Button size="small" type="text" icon={<EllipsisOutlined />} disabled={controls.busy}
            aria-label={`更多分组操作：${group.name}`} aria-haspopup="menu" />
        </Dropdown>
      </div>
    </div>
    {group.items.length ? <SortableList ids={group.items.map(item => item.id)} onMove={onMove}>
      {group.items.map(item => <AvatarTile key={item.id} group={group} item={item} {...controls} />)}
    </SortableList> : <p className="library-empty">暂无头像</p>}
  </section>
}

function AvatarTile({ group, item, busy, selected, select, open }: TileProps & { group: AvatarGroup; item: AvatarChoice }) {
  const { setNodeRef, isDragging, transform, transition, setActivatorNodeRef, attributes, listeners } = useSortable({ id: item.id, disabled: busy })
  const active = item.id === selected
  return <div ref={setNodeRef} className="library-tile" data-dragging={isDragging || undefined}
    style={{ transform: CSS.Translate.toString(transform), transition: transition }}>
    <button ref={setActivatorNodeRef} {...attributes} {...listeners} type="button" disabled={busy}
      aria-label={item.name} aria-pressed={active} className="library-choice" onClick={() => select(item.id)}>
      <span className="library-face"><AvatarImage src={item.imageUrl} fallback={Array.from(item.name)[0]} /></span>
      <span className="library-filename" title={item.name}>{item.name}</span>
    </button>
    {active && <>
      <button type="button" className="library-edit" aria-label={`修改头像「${item.name}」文件名`} disabled={busy}
        onClick={() => open({ kind: 'renameAvatar', group, item })}><EditOutlined /></button>
      <button type="button" className="library-delete" aria-label={`删除头像「${item.name}」`} disabled={busy}
        onClick={() => open({ kind: 'deleteAvatar', group, item })}><DeleteOutlined /></button>
    </>}
  </div>
}
