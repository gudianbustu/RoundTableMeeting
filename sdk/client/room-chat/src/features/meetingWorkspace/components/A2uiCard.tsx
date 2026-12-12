import type { ReactNode } from 'react'
import { SceneComponent } from './A2uiCatalog'
import { MessageResponses, ResponseButton } from './MessageResponses'
import './A2uiCard.css'

const basicCatalog = 'https://a2ui.org/specification/v1_0/catalogs/basic/catalog.json'
type RecordValue = Record<string, unknown>

function record(value: unknown): value is RecordValue {
  return typeof value === 'object' && value !== null && !Array.isArray(value)
}

function label(value: unknown, model: unknown): string {
  if (typeof value === 'string') return value
  const path = record(value) && value['@path']
  if (typeof path !== 'string' || !path.startsWith('/') || /~(?![01])/.test(path))
    throw new Error('Invalid text binding')
  for (const token of path.slice(1).split('/')) {
    const key = token.replaceAll('~1', '/').replaceAll('~0', '~')
    if ((!record(model) && !Array.isArray(model)) || !Object.hasOwn(model, key))
      throw new Error('Missing data')
    model = (model as RecordValue)[key]
  }
  if (typeof model !== 'string') throw new Error('Expected text')
  return model
}

// One self-contained tree per surface. Never instantiate arbitrary tags,
// spread message properties onto DOM elements or evaluate functions from the message.
function renderSurface(message: unknown, surfaces: Set<string>, choices: Set<string>, messageId?: string) {
  if (!record(message) || message.version !== '1.0' || !record(message.createSurface) ||
      Object.keys(message).some(key => key !== 'version' && key !== 'createSurface'))
    throw new Error('Expected createSurface')
  const { surfaceId, catalogId, components, dataModel } = message.createSurface
  if (typeof surfaceId !== 'string' || !surfaceId || surfaces.has(surfaceId) ||
      typeof catalogId !== 'string' || !catalogId.trim() || !Array.isArray(components)) throw new Error('Unsupported surface')
  surfaces.add(surfaceId)
  const currentSurface = surfaceId
  const nodes = new Map<string, RecordValue>()
  for (const node of components) {
    if (!record(node) || typeof node.id !== 'string' || !node.id || nodes.has(node.id) ||
        ('@catalogId' in node && (typeof node['@catalogId'] !== 'string' || !node['@catalogId'].trim())))
      throw new Error('Invalid component')
    nodes.set(node.id, node)
  }
  function visit(id: unknown): ReactNode {
    if (typeof id !== 'string') throw new Error('Invalid reference')
    const node = nodes.get(id)
    if (!node) throw new Error('Missing or repeated component')
    // Consume once to reject cycles and prevent exponential subtree expansion.
    nodes.delete(id)
    const catalog = node['@catalogId'] ?? catalogId
    if (catalog !== basicCatalog) {
      if (!messageId || typeof catalog !== 'string' || typeof node.component !== 'string' ||
          !node.component.trim() || typeof node.snapshot !== 'string' || !node.snapshot.trim() ||
          typeof node.reference !== 'string' || !node.reference.trim() ||
          'child' in node || 'children' in node) throw new Error('Invalid scene component')
      let event: string | undefined
      if ('action' in node) {
        const action = node.action
        if (!record(action) || !record(action.event) || typeof action.event.name !== 'string' ||
            !action.event.name.trim() || action.event.name === 'respond' ||
            Object.keys(action).length !== 1 || Object.keys(action.event).length !== 1)
          throw new Error('Invalid scene action')
        event = action.event.name
      }
      const item = {messageId, surfaceId:currentSurface, componentId:id, reference:node.reference, snapshot:node.snapshot}
      return <SceneComponent key={JSON.stringify([messageId,surfaceId,id])} catalogId={catalog}
        name={node.component} item={item} event={event}/>
    }
    if ('action' in node && node.component !== 'Button') throw new Error('Invalid action')
    switch (node.component) {
      case 'Card':
        return <div key={id} className="a2ui-card">{visit(node.child)}</div>
      case 'Column':
      case 'Row':
        if (!Array.isArray(node.children)) throw new Error('Expected child references')
        return <div key={id} className={node.component === 'Row' ? 'a2ui-row' : 'a2ui-column'}>
          {node.children.map(visit)}
        </div>
      case 'Text': {
        const text = label(node.text, dataModel)
        const heading = typeof node.variant === 'string' && /^h[1-6]$/.test(node.variant)
        if (heading) return <strong key={id} className="a2ui-title">{text}</strong>
        return <span key={id} className={node.variant === 'caption' ? 'a2ui-caption' : undefined}>{text}</span>
      }
      case 'Button': {
        const event = record(node.action) && node.action.event
        const context = record(event) && event.context
        const child = typeof node.child === 'string' && nodes.get(node.child)
        if (!record(event) || event.name !== 'respond' || !record(context) ||
            typeof context.blockId !== 'string' || !context.blockId.trim() ||
            typeof context.value !== 'string' || !context.value.trim() || !child || child.component !== 'Text')
          throw new Error('Unsupported response')
        const choice = JSON.stringify([context.blockId, context.value])
        if (choices.has(choice)) throw new Error('Duplicate response')
        choices.add(choice)
        return <ResponseButton key={id} blockId={context.blockId} value={context.value}>{visit(node.child)}</ResponseButton>
      }
      case 'Divider':
        return <div key={id} role="separator" className="a2ui-divider" />
      default: throw new Error('Unsupported component')
    }
  }
  const tree = visit('root')
  if (nodes.size) throw new Error('Unreachable components')
  return <div className="a2ui-surface" key={surfaceId}>{tree}</div>
}

export function A2uiCard({ source, children, messageId }: { source: string; children: ReactNode; messageId?: string }) {
  const choices = new Set<string>()
  let cards: ReactNode
  try {
    const parsed: unknown = JSON.parse(source)
    const messages = Array.isArray(parsed) ? parsed : [parsed]
    if (!messages.length) throw new Error('Empty card')
    const surfaces = new Set<string>()
    cards = messages.map(message => renderSurface(message, surfaces, choices, messageId))
  } catch {
    return <>{children}</>
  }
  if (choices.size && !messageId) return <>{children}</>
  return <div className="message-a2ui" role="group" aria-label={choices.size ? 'A2UI 表态卡片' : 'A2UI 卡片'}>
    {choices.size && messageId ? <MessageResponses key={messageId} messageId={messageId}>{cards}</MessageResponses> : cards}
    <details><summary>查看 A2UI 源码</summary>{children}</details>
  </div>
}
