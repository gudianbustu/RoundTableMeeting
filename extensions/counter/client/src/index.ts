import type { RoomMember, SceneModule } from '@roundtable/scene-sdk'

const slotColors = [
  '#4CB5AA', '#E58D65', '#879DE8', '#D2AA45', '#BE88C7', '#77AA70', '#DC8197', '#72ADCD',
  '#357F77', '#A06347', '#5F6EA2', '#937730', '#855F8B', '#53774E', '#9A5A6A', '#507990',
]

const memberIcons = {
  '修改会议昵称': 'M4 20l4-1 12-12-3-3L5 16z M14 7l3 3',
  '切换为来信唤醒': 'M4 17h16l-2-3v-4a6 6 0 0 0-12 0v4z M10 20h4',
  '切换为持续参会': 'M5 8a8 8 0 0 1 14-1l1 2 M20 4v5h-5 M19 16a8 8 0 0 1-14 1l-1-2 M4 20v-5h5',
  '派发加值': 'M3 11l18-8-6 18-4-7z M11 14L21 3',
  '顶替位置': 'M3 7h17l-4-4 M21 17H4l4 4',
  '要求离开': 'M10 4H4v16h6 M8 12h13l-5-5 M21 12l-5 5',
  '踢出房间': 'M14 7a4 4 0 1 1-8 0 4 4 0 0 1 8 0 M2 21v-2a7 7 0 0 1 13-3 M16 13l6 6 M22 13l-6 6',
} as const

export const mount: SceneModule['mount'] = (root, client) => {
  root.innerHTML = `<style>
    :root{color-scheme:dark;font:15px system-ui;color:#ecf3fa}body{margin:0}
    main{display:flex;align-items:stretch;min-height:100vh}
    .counter-body{flex:1;min-width:0;padding:clamp(18px,4vw,48px)}
    #panel{box-sizing:border-box;width:clamp(320px,32vw,440px);height:100vh;overflow:auto;position:sticky;top:0;
      padding:20px;background:#132537;border-left:1px solid #354c61}
    @media(max-width:700px){#panel{position:fixed;inset:0 0 0 auto;width:min(92vw,380px);z-index:1}}
    h1,h2,h3{margin:0 0 12px}h1{font-size:22px}h2{font-size:19px}h3{font-size:14px;color:#aac1d5;margin-top:20px}
    output{display:block;font-size:48px;font-variant-numeric:tabular-nums}button,input{font:inherit;border-radius:6px;border:1px solid #52718a;padding:7px 12px}
    button{cursor:pointer;background:#233f58;color:#fff}button:disabled{opacity:.55;cursor:default}.primary{background:#a6ceef;color:#142b40}
    input{width:6em;background:#152a3e;color:#fff}.actions,.row,.bar{display:flex;align-items:center;gap:8px;flex-wrap:wrap}
    .bar,.row{justify-content:space-between}.row{padding:10px 0;border-bottom:1px solid #354c61}section{margin-top:22px}
    .member-name{display:flex;align-items:center;gap:8px;min-width:0;overflow-wrap:anywhere}
    .member-avatar{flex:none;display:grid;place-items:center;width:30px;height:30px;padding:2px;box-sizing:border-box;border-radius:50%;background:#a6ceef;color:#101820}
    .member-avatar img{width:100%;height:100%;min-height:0;object-fit:cover;border-radius:50%}
    .row .actions{gap:4px}.row input{width:4.5em;box-sizing:border-box;padding:5px}
    .row button{width:30px;height:30px;padding:0;display:grid;place-items:center;background:transparent;border-color:transparent}
    .row button:hover,.row button:focus-visible{background:#29445a}.row button.danger{color:#ffaba5}
    p{color:#b2c9da}button:focus-visible,input:focus-visible{outline:2px solid #a6ceef}
  </style><div class="counter-body"><h1>计数器</h1><output aria-label="当前计数">…</output>
  <section class="actions"><label>增加数值 <input type="number" min="1" max="2147483647" step="1" value="1"></label>
    <button class="primary" id="add">自己添加</button></section>
  <p role="status" aria-live="polite"></p></div>
  <aside id="panel" aria-label="房间成员"><div class="bar"><h2>房间成员</h2></div><div id="groups"></div></aside>`
  const element = <T extends HTMLElement>(selector: string) => root.querySelector<T>(selector)!
  const output = element<HTMLOutputElement>('output')
  const status = element('p')
  const panel = element('#panel')
  const groups = element('#groups')
  let active = true
  let busy = false
  let signature = ''
  const drafts = new Map<string,string>()
  const retries = new Map<string,string>()
  function run(task: () => Promise<void>) {
    if (busy) return
    busy = true
    void task().catch(error => { status.textContent = String(error) }).finally(() => { busy = false })
  }
  async function add(input: HTMLInputElement, member?: RoomMember) {
    if (!input.reportValidity() || !Number.isInteger(input.valueAsNumber)) { input.focus(); return }
    const amount = input.valueAsNumber
    const key = JSON.stringify([member?.participantId,amount])
    const operationId = retries.get(key) ?? crypto.randomUUID()
    retries.set(key,operationId)
    const result = await client.action<{value:number}>(member ? 'assign' : 'add', { amount, operationId, recipient:member?.participantId })
    retries.delete(key)
    output.value = String(result.value)
    status.textContent = member ? `已派给 ${member.displayName}：+${amount}，等待 Agent 执行。` : `已添加 ${amount}。`
  }
  function row(member: RoomMember) {
    const line = document.createElement('div')
    line.className = 'row'
    const name = document.createElement('strong')
    name.className = 'member-name'
    const avatar = document.createElement('span')
    avatar.className = 'member-avatar'
    avatar.setAttribute('aria-hidden', 'true')
    if (member.avatarColorSlot !== undefined) avatar.style.backgroundColor = slotColors[member.avatarColorSlot % slotColors.length]
    const initial = Array.from(member.displayName.trim())[0] ?? ''
    avatar.textContent = initial
    if (member.avatarUrl) {
      const image = document.createElement('img')
      image.alt = ''
      image.onerror = () => { avatar.textContent = initial }
      image.src = member.avatarUrl
      avatar.replaceChildren(image)
    }
    name.append(avatar, member.displayName)
    const actions = document.createElement('div')
    actions.className = 'actions'
    line.append(name,actions)
    const button = (label:keyof typeof memberIcons, task:()=>Promise<void>) => {
      const b = document.createElement('button')
      b.type = 'button'
      b.title = label
      b.setAttribute('aria-label', label + ' · ' + member.displayName)
      if (label === '踢出房间') b.className = 'danger'
      b.innerHTML = `<svg aria-hidden="true" width="18" height="18" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.8" stroke-linecap="round" stroke-linejoin="round"><path d="${memberIcons[label]}"/></svg>`
      b.onclick = () => run(task)
      actions.append(b)
    }
    if (member.canRenameSelf) button('修改会议昵称', () => client.room('renameSelf'))
    if (member.switchTo) {
      const mode = member.switchTo
      button(mode === 'wake' ? '切换为来信唤醒' : '切换为持续参会', async () => {
        await client.room(mode,{participantId:member.participantId})
        status.textContent = '参会模式切换请求已发送。'
        await roster()
      })
    }
    if (member.type === 'agent') {
      const amount = element<HTMLInputElement>('input').cloneNode() as HTMLInputElement
      amount.value = drafts.get(member.participantId) ?? '1'
      amount.setAttribute('aria-label', member.displayName + ' 的增加数值')
      amount.oninput = () => drafts.set(member.participantId,amount.value)
      actions.append(amount)
      button('派发加值', () => add(amount, member))
    }
    for (const [command,label,allowed] of [['replace','顶替位置',member.canReplace],['leave','要求离开',member.canLeave],['remove','踢出房间',member.canRemove]] as const)
      if (allowed) button(label, async () => { await client.room(command,{participantId:member.participantId}); await roster() })
    return line
  }
  async function roster() {
    const data = await client.room('members')
    if (!active || panel.hidden) return
    const next = JSON.stringify(data.members)
    if (next === signature) return
    signature = next
    groups.replaceChildren()
    for (const online of [true,false]) {
      const members = data.members.filter(m => m.online === online)
      const heading = document.createElement('h3')
      heading.textContent = (online ? '在线' : '离线') + ' · ' + members.length
      groups.append(heading,...members.map(row))
    }
  }
  const open = () => { panel.hidden = false; void roster().catch(e => {status.textContent=String(e)}) }
  element('#add').onclick = () => run(() => add(element<HTMLInputElement>('input')))
  const unsubscribe = client.onHeaderClick(target => { if (target !== 'members') return; if (panel.hidden) open(); else panel.hidden = true })
  let polling = false
  const refresh = async () => {
    if (polling || busy) return
    polling = true
    try {
      const result = await client.action<{value:number}>('counter_read')
      if (active && !busy) output.value = String(result.value)
      if (active && !panel.hidden) await roster()
    } catch (e) { if (active) status.textContent = String(e) }
    finally { polling = false }
  }
  void refresh()
  const timer = setInterval(refresh,2000)
  return () => { active=false; clearInterval(timer); unsubscribe() }
}
