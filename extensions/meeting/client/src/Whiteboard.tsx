import { useCallback, useEffect, useMemo, useRef, useState, type MouseEvent } from 'react'
import type { SceneClient, SceneMember } from '@roundtable/scene-sdk'
import { RoomPublicChat, type A2uiCatalogs, type A2uiReference } from '../../../../sdk/client/room-chat/src'
import './whiteboard.css'

type Note = { author:string; kind:string; text:string; at:string }
type Item = { id:string; title:string; revision:number; notes:Note[] }
type Topic = Item & { messageId:string; quote:string; author:string; confirmedBy?:string; decision:string }
const states = { open:'待认领',active:'进行中',blocked:'阻塞',review:'待验收',done:'已完成' }
type Task = Item & { topicId:string; state:keyof typeof states; owner?:string; criteria:string; dependencies:string[] }
type Board = { topics:Topic[]; tasks:Task[] }
type Source = { messageId:string; content:string }
type Result = { accepted:boolean; item:Topic | Task }
const verbs:Record<string,string> = {excerpt:'摘录',comment:'观点',object:'异议',draft:'起草',confirm:'确认决议',
  task:'拆分任务',claim:'认领',assign:'指派',progress:'记录进度',block:'标记阻塞',resume:'恢复进行',
  submit:'提交验收',accept:'验收通过',return:'退回修改'}
const catalog = 'urn:roundtable:meeting:tasks'

export function MeetingWorkspace({client}:{client:SceneClient}) {
  const [board,setBoard] = useState<Board>({topics:[],tasks:[]})
  const [members,setMembers] = useState<SceneMember[]>(client.context.members)
  const actor = client.context.participantId
  const creator = members.some(m=>m.participantId===actor && m.isCreator)
  const name = (id?:string) => id ? members.find(m=>m.participantId===id)?.displayName ?? '已离场成员' : '暂无负责人'
  const openTab = useRef<(() => void) | null>(null)
  const [tab,setTab] = useState<'topics'|'tasks'>('topics')
  const [selected,setSelected] = useState('')
  const [focused,setFocused] = useState('')
  const [source,setSource] = useState<Source>()
  const [notice,setNotice] = useState('')
  const [offline,setOffline] = useState(false)
  const [busy,setBusy] = useState(false)
  const serial = useRef(0)
  const active = useRef(false)
  const pending = useRef(new Map<string,string>())
  const reload = useCallback(async () => {
    const n = ++serial.current
    try {
      const data = await client.action<Board>('board_read',{})
      if (n === serial.current) { setBoard(data); setOffline(false) }
    } catch { if (n === serial.current) setOffline(true) }
  },[client])

  useEffect(()=>{
    const roster = () => void client.room('members').then(r=>setMembers(r.members)).catch(()=>{})
    const stopMembers = client.onMembersChanged(roster)
    const stop = client.onEvent(e=>{if(e.name==='state.changed') void reload()})
    const reconnect = client.onConnectionStateChanged(s=>{if(s==='connected'){void reload();roster()}})
    void reload()
    roster()
    return ()=>{++serial.current;stop();stopMembers();reconnect()}
  },[client,reload])

  const update = useCallback(async (kind:string,target?:Item,fields:Record<string,unknown>={}) => {
    if (active.current) throw Error('请等待当前操作完成。')
    const body = {kind,id:target?.id,expectedRevision:target?.revision ?? 0,...fields}
    const key = JSON.stringify(body)
    const operationId = pending.current.get(key) ?? crypto.randomUUID()
    pending.current.set(key,operationId)
    active.current = true
    setBusy(true)
    setNotice('')
    try {
      const result = await client.action<Result>('board_update',{...body,operationId})
      pending.current.delete(key)
      if (!result.accepted) throw Error('内容已由其他成员更新，请查看最新状态后再决定。')
      return result.item
    } finally {
      await reload()
      active.current = false
      setBusy(false)
    }
  },[client,reload])

  const topic = board.topics.find(t=>t.id===selected) ?? board.topics[0]
  const task = board.tasks.find(t=>t.id===focused)
  const showTopic = (id:string) => { setSource(undefined);setTab('topics');setSelected(id);setNotice('');openTab.current?.() }
  const showTask = (id:string) => { setSource(undefined);setTab('tasks');setFocused(id);setNotice('');openTab.current?.() }
  const excerpt = useMemo(()=>({label:'摘到白板',run:(message:Source)=>{
    openTab.current?.();setTab('topics');setSource(message);setNotice('')
  }}),[])
  const ready = (t:Task) => t.dependencies.every(id=>board.tasks.some(d=>d.id===id && d.state==='done'))
  const catalogs:A2uiCatalogs = new Map([[catalog,new Map([['Task',{
    View:({reference,snapshot}:A2uiReference)=>{
      const t = board.tasks.find(x=>x.id===reference)
      if (!t || offline) return <div>{snapshot} · 无法读取最新任务</div>
      return <div className="wb-reference"><strong>{t.title}</strong><span>{states[t.state]} · {name(t.owner)}</span>
        <span>验收条件 · {t.criteria}</span>
        <button onClick={()=>showTask(t.id)}>查看任务</button></div>
    },
    actions:new Map([['claim',{label:'认领此任务',run:async ({reference}:A2uiReference)=>{
      const t = board.tasks.find(x=>x.id===reference)
      if (offline || !t) return '当前无法读取此任务。'
      if (t.state!=='open') return '已有负责人 · '+name(t.owner)
      if (!ready(t)) return '请先完成前置任务。'
      try { await update('claim',t); return '已认领' }
      catch { return '未确认认领，请核对最新负责人。' }
    }}]])
  }]])]])

  async function apply(kind:string,target?:Item,fields:Record<string,unknown>={},form?:HTMLFormElement) {
    try {
      const item = await update(kind,target,fields)
      form?.reset()
      if(kind==='excerpt') showTopic(item.id)
      if(kind==='task') showTask(item.id)
      setNotice(verbs[kind]+'成功')
    } catch(error) { setNotice(error instanceof Error ? error.message : '操作未确认，请检查当前状态。') }
  }

  function submit(event:MouseEvent<HTMLButtonElement>,target?:Item) {
    const form = event.currentTarget.form
    if (!form?.reportValidity()) return
    const data = new FormData(form)
    const kind = String(data.get('kind'))
    const fields:Record<string,unknown> = {}
    if (data.has('text')) fields.text = String(data.get('text')).trim()
    if (kind==='excerpt') fields.messageId=source?.messageId
    if (kind==='task') {fields.criteria=data.get('criteria'); fields.dependencies=data.getAll('dependency')}
    if (kind==='assign') fields.assignee=data.get('assignee')
    void apply(kind,target,fields,form)
  }

  async function share(t:Task) {
    const snapshot = t.title+' · '+states[t.state]+' · '+name(t.owner)
    const content = ['~~~a2ui',JSON.stringify({version:'1.0',createSurface:{surfaceId:t.id,catalogId:catalog,
      components:[{id:'root',component:'Task',reference:t.id,snapshot,action:{event:{name:'claim'}}}]}}),'~~~'].join('\n')
    const key='share:'+content
    const submissionId=pending.current.get(key) ?? crypto.randomUUID()
    pending.current.set(key,submissionId)
    setBusy(true)
    try {
      await client.action('chat_send',{content,submissionId,candidates:[],attachmentIds:[]})
      pending.current.delete(key)
      setNotice('任务卡已发送到公屏')
    } catch { setNotice('发送未确认，请核对公屏后重试。') }
    finally { setBusy(false) }
  }

  const log = (item:Item) => <ol className="wb-log">{item.notes.map((n,i)=>
    <li key={i}><span>{name(n.author)} · {verbs[n.kind]} · {new Date(n.at).toLocaleString('zh-CN')}</span>
      <p>{n.text}</p></li>)}</ol>
  const kinds = (values:string[]) => <select aria-label="操作类型" name="kind">
    {values.map(k=><option key={k} value={k}>{verbs[k]}</option>)}</select>
  const button = (kind:string,t:Item) => <button type="button" className="wb-main"
    onClick={()=>void apply(kind,t)}>{verbs[kind]}</button>
  const trail = (t:Task) => board.topics.find(x=>x.id===t.topicId)
  const content = <aside className="wb" aria-label="协作白板">
        <header>
          <button aria-pressed={tab==='topics'} onClick={()=>{setTab('topics');setNotice('')}}>议题 {board.topics.length}</button>
          <button aria-pressed={tab==='tasks'} onClick={()=>{setTab('tasks');setNotice('')}}>任务 {board.tasks.length}</button>
        </header>
        {offline && <div role="alert">无法读取最新白板 <button onClick={()=>void reload()}>重试</button></div>}
        {notice && <div role="status">{notice}</div>}
        <fieldset disabled={busy||offline}>
        {tab==='topics' && (source ? <form className="wb-paper" key={source.messageId} onSubmit={e=>e.preventDefault()}>
          <h2>摘录为新议题</h2><blockquote>{source.content}</blockquote>
          <input type="hidden" name="kind" value="excerpt"/>
          <input autoFocus required name="text" placeholder="议题标题" aria-label="议题标题"/>
          <div><button type="button" className="wb-main" onClick={e=>submit(e)}>创建议题</button> <button type="button" onClick={()=>setSource(undefined)}>取消</button></div>
        </form> : !topic ? <div className="wb-empty"><h2>从一句发言开始</h2>
          在公屏消息菜单中选择“摘到白板”，一起讨论并形成决议。</div> : <>
          <div className="wb-list">{board.topics.map(t=><button key={t.id} aria-pressed={t.id===topic.id}
            onClick={()=>showTopic(t.id)}>{t.title}</button>)}</div>
          <section className="wb-paper" key={topic.id}>
            <span>{topic.confirmedBy?'已确认':'讨论中'}</span><h2>{topic.title}</h2>
            <details><summary>回看原话 · {topic.author}</summary>
              <blockquote>{topic.quote}</blockquote><small>消息 ID · {topic.messageId}</small>
            </details>
            {topic.decision && <div className="wb-decision">
              <b>{topic.confirmedBy?'决议 · '+name(topic.confirmedBy)+' 已确认':'决议草案'}</b>
              <p>{topic.decision}</p>{!topic.confirmedBy && creator && button('confirm',topic)}
            </div>}
            {log(topic)}
            <form onSubmit={e=>e.preventDefault()}>
              {kinds(topic.confirmedBy?['comment','object']:['comment','object','draft'])}
              <textarea name="text" required placeholder="写下观点、异议或决议草案" aria-label="议题内容"/>
              <button type="button" onClick={e=>submit(e,topic)}>发布到议题</button>
            </form>
          </section>
          {topic.confirmedBy && <form className="wb-paper" key={'new'+topic.id} onSubmit={e=>e.preventDefault()}>
            <h3>拆分任务</h3><input type="hidden" name="kind" value="task"/>
            <input name="text" required placeholder="任务标题"/>
            <textarea name="criteria" required placeholder="验收条件"/>
            {board.tasks.length>0 && <details><summary>前置任务</summary>
              {board.tasks.map(t=><label key={t.id}><input name="dependency" type="checkbox" value={t.id}/>{t.title}</label>)}</details>}
            <button type="button" className="wb-main" onClick={e=>submit(e,topic)}>创建任务</button>
          </form>}
        </>)}
        {tab==='tasks' && <>
          {!board.tasks.length && <div className="wb-empty"><h2>还没有任务</h2>确认议题决议后，就可以拆分任务。</div>}
          {task && <section className="wb-paper" key={task.id}>
            <div><button onClick={()=>showTopic(task.topicId)}>来源 · {trail(task)?.title}</button>
              <button className="wb-end" onClick={()=>setFocused('')}>返回任务列表</button></div>
            <h2>{task.title}</h2>
            <span>{states[task.state]} · {name(task.owner)}</span>
            <p>验收条件 · {task.criteria}</p>
            {task.dependencies.map(id=><button key={id} onClick={()=>showTask(id)}>前置任务 · {board.tasks.find(x=>x.id===id)?.title}</button>)}
            <div className="wb-list">
              {task.state==='open' && (ready(task)?button('claim',task):<span>等待前置任务完成</span>)}
              {task.owner===actor && task.state==='blocked' && button('resume',task)}
              {creator && task.state==='review' && button('accept',task)}
              <button onClick={()=>void share(task)}>发送任务卡到公屏</button>
            </div>
            {creator && task.state!=='done' && ready(task) && <form className="wb-pair" onSubmit={e=>e.preventDefault()}>
              <input type="hidden" name="kind" value="assign"/>
              <select name="assignee" aria-label="负责人" defaultValue="" required>
                <option value="" disabled>选择负责人</option>
                {members.filter(m=>m.membershipState==='joined').map(m=>
                  <option key={m.participantId} value={m.participantId}>{m.displayName}</option>)}
              </select><button type="button" onClick={e=>submit(e,task)}>{task.owner?'改派':'指派'}</button>
            </form>}
            {((task.owner===actor && task.state==='active') || (creator && task.state==='review')) &&
              <form key={task.state} onSubmit={e=>e.preventDefault()}>
                {kinds(task.state==='review'?['return']:['progress','block','submit'])}
                <textarea name="text" required placeholder="说明进度、阻塞原因或交付结果"/>
                <button type="button" className="wb-main" onClick={e=>submit(e,task)}>更新任务</button>
              </form>}
            {log(task)}
          </section>}
          {!task && board.tasks.length>0 && Object.entries(states).map(([state,title])=>{
            const tasks = board.tasks.filter(t=>t.state===state)
            return <section key={state} className={'wb-stage wb-'+state}>
              <h3>{title} · {tasks.length}</h3>
              {tasks.map(t=><button className="wb-tile" key={t.id} onClick={()=>showTask(t.id)}>
                <b>{t.title}</b><span>{name(t.owner)} · {trail(t)?.title}</span></button>)}
            </section>
          })}
        </>}
        </fieldset>
    </aside>
  const icon = <svg className="wb-icon" width="14" height="14" viewBox="0 0 16 16" fill="none" stroke="currentColor" aria-hidden="true">
    <rect x="1.5" y="2" width="13" height="10" rx="1.5"/><path d="M5 15l3-3 3 3M5 5h6M5 8h4"/>
  </svg>
  return <RoomPublicChat client={client} meeting catalogs={catalogs} publicMessageAction={excerpt}
    panelTab={{label:'白板',icon,content,openTab}}/>
}
