import { SceneCatalogs, type A2uiReference } from './A2uiCatalog'
import { cleanup, fireEvent, render } from '@testing-library/react'
import { afterEach, expect, it, vi } from 'vitest'
import { MessageBody } from './MessageBody'

vi.mock('@/sceneClient', () => ({ useMeetingClient: () => ({}) }))
afterEach(cleanup)

const surface = {
  surfaceId: 'plan', catalogId: 'https://a2ui.org/specification/v1_0/catalogs/basic/catalog.json',
  components: [
    { id: 'root', component: 'Card', child: 'body' },
    { id: 'body', component: 'Column', children: ['row','line','summary'] },
    { id: 'row', component: 'Row', children: ['title','tag'] },
    { id: 'title', component: 'Text', variant: 'h2', text: '会议方案' },
    { id: 'tag', component: 'Text', variant: 'caption', text: '待确认' },
    { id: 'line', component: 'Divider' },
    { id: 'summary', component: 'Text', text: { '@path': '/a~1b/~0value/0' } },
  ],
  dataModel: { 'a/b': { '~value': ['方案一'] } },
}
function block(createSurface: unknown) {
  return ['~~~a2ui', JSON.stringify([{version:'1.0',createSurface}]), '~~~'].join('\n')
}

it('isolates cards, resolves JSON pointers and keeps surrounding Markdown and source', () => {
  const other = { ...surface, dataModel: { 'a/b': { '~value': ['方案二'] } } }
  const content = ['**说明**', block(surface), block(other), '~~~json', '{}', '~~~'].join('\n')
  const view = render(<MessageBody cards content={content} mentions={[]} />)
  expect(view.getByText('说明')).toBeVisible()
  expect(view.getAllByRole('group', {name:'A2UI 卡片'})).toHaveLength(2)
  expect(view.getByText('方案一')).toBeVisible()
  expect(view.getByText('方案二')).toBeVisible()
  expect(view.getAllByRole('separator')).toHaveLength(2)
  expect(view.container.querySelectorAll('details pre')).toHaveLength(2)
  expect(view.container.querySelector('code.language-json')).toBeInTheDocument()
})

it('does not interpret A2UI in a regular document preview', () => {
  const view = render(<MessageBody diagrams content={block(surface)} mentions={[]} />)
  expect(view.container.querySelector('.message-a2ui')).toBeNull()
  expect(view.container.querySelector('pre')).toHaveTextContent('createSurface')
})

it.each([
  '~~~a2ui\n{\n~~~',
  block({...surface,catalogId:'https://example.invalid'}),
  block({...surface,dataModel:{}}),
  block({...surface,components:[{id:'root',component:'Card',child:'root'}]}),
  block({...surface,components:[...surface.components,surface.components[0]]}),
  block({...surface,components:[{id:'root',component:'Button',action:{event:{name:'claim'}}}]}),
  block({...surface,components:[{id:'root',component:'Text',text:{'@call':'openUrl'}}]}),
])('falls back to code for invalid or unsupported content %#', content => {
  const view = render(<MessageBody cards content={content} mentions={[]} />)
  expect(view.container.querySelector('.message-a2ui, iframe, script')).toBeNull()
  expect(view.container.querySelector('pre')).toBeVisible()
})

it('renders untrusted text literally', () => {
  const content = block({...surface,components:[{id:'root',component:'Text',text:'<img src=x onerror=alert(1)>'}]})
  const view = render(<MessageBody cards content={content} mentions={[]} />)
  expect(view.getByText('<img src=x onerror=alert(1)>')).toBeVisible()
  expect(view.container.querySelector('img')).toBeNull()
})

const sceneNode = {id:'ref',component:'Issue','@catalogId':'urn:example:issues',reference:'I7',
  snapshot:'原始议题',action:{event:{name:'inspect'}}}

function sceneMessage(node: unknown) {
  return <MessageBody cards messageId="m1" mentions={[]} content={block({...surface,
    components:[{id:'root',component:'Card',child:'ref'},node]})}/>
}

it('scopes components and explicit actions to the active scene and falls back after switching', async () => {
  const run = vi.fn(async () => '已打开')
  const catalogs = new Map([['urn:example:issues',new Map([['Issue',{
    View:({reference}:A2uiReference) => <strong>当前议题 {reference}</strong>,
    actions:new Map([['inspect',{label:'查看议题',run}]])
  }]])]])
  const scene = (node:unknown) => <SceneCatalogs.Provider value={catalogs}>{sceneMessage(node)}</SceneCatalogs.Provider>
  const view = render(scene({...sceneNode,label:'恶意按钮名',participantId:'fake'}))
  expect(view.getByText('当前议题 I7')).toBeVisible()
  expect(run).not.toHaveBeenCalled()
  const button = view.getByRole('button',{name:'查看议题'})
  fireEvent.click(button)
  fireEvent.click(button)
  expect(await view.findByRole('status')).toHaveTextContent('已打开')
  expect(run).toHaveBeenCalledTimes(1)
  expect(run).toHaveBeenCalledWith({messageId:'m1',surfaceId:surface.surfaceId,componentId:'ref',
    reference:'I7',snapshot:'原始议题'})
  view.rerender(scene({...sceneNode,action:{event:{name:'constructor'}}}))
  expect(view.container.querySelector('.a2ui-surface button')).toBeNull()
  expect(view.getByText('原始议题')).toBeVisible()
  view.rerender(sceneMessage(sceneNode))
  expect(view.getByText(/只读快照/)).toBeVisible()
  expect(view.container.querySelector('.a2ui-surface button')).toBeNull()
  expect(run).toHaveBeenCalledTimes(1)
})

it.each([{snapshot:''},{reference:null},{action:{event:{name:'inspect',context:{admin:true}}}},
  {action:{event:{name:'respond'}}}])('rejects malformed plugin references %#', patch => {
  const view = render(sceneMessage({...sceneNode,...patch}))
  expect(view.container.querySelector('.message-a2ui')).toBeNull()
  expect(view.container.querySelector('pre')).toBeVisible()
})
