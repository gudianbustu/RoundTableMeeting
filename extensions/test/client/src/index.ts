import layout from './workspace.html?raw'
import styles from './workspace.css?inline'
import { avatarBackgroundColor } from '@roundtable/scene-sdk'
import type { RoomMember, SceneModule } from '@roundtable/scene-sdk'

const memberIcons = {
  '修改会议昵称': 'M4 20l4-1 12-12-3-3L5 16z M14 7l3 3',
  '切换为来信唤醒': 'M4 17h16l-2-3v-4a6 6 0 0 0-12 0v4z M10 20h4',
  '切换为持续参会': 'M5 8a8 8 0 0 1 14-1l1 2 M20 4v5h-5 M19 16a8 8 0 0 1-14 1l-1-2 M4 20v-5h5',
  '顶替位置': 'M3 7h17l-4-4 M21 17H4l4 4',
  '要求离开': 'M10 4H4v16h6 M8 12h13l-5-5 M21 12l-5 5',
  '踢出房间': 'M14 7a4 4 0 1 1-8 0 4 4 0 0 1 8 0 M2 21v-2a7 7 0 0 1 13-3 M16 13l6 6 M22 13l-6 6',
} as const

export const mount: SceneModule['mount'] = (root, client) => {
  root.innerHTML = `<style>${styles}</style>${layout}`
  const applyAppearance = (appearance: typeof client.appearance) => {
    root.style.colorScheme = appearance.mode
    for (const [name, value] of Object.entries(appearance.colors)) root.style.setProperty('--' + name, value)
  }
  applyAppearance(client.appearance)
  const unsubscribeAppearance = client.onAppearanceChanged(applyAppearance)
  const element = <T extends HTMLElement>(selector: string) => root.querySelector<T>(selector)!
  const output = element<HTMLOutputElement>('output')
  const reportError = (reason: unknown) => client.feedback.toast({type: 'error', text: String(reason)}).catch(console.error)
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
    void task().catch(reportError).finally(() => { busy = false; if (dirty) void refresh() })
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
    await client.feedback.toast({ type: 'success', text: member ? `已派给 ${member.displayName}：+${amount}，等待 Agent 执行。` : `已添加 ${amount}。` })
  }
  function memberName(member: RoomMember) {
    const name = document.createElement('strong')
    name.className = 'member-name'
    const avatar = document.createElement('span')
    avatar.className = 'member-avatar'
    avatar.setAttribute('aria-hidden', 'true')
    if (member.avatarColorSlot !== undefined) avatar.style.backgroundColor = avatarBackgroundColor(member.avatarColorSlot) ?? ''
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
    return name
  }
  function assignmentRow(member: RoomMember) {
    const line = document.createElement('div')
    line.className = 'assignment'
    const amount = element<HTMLInputElement>('#amount').cloneNode() as HTMLInputElement
    amount.removeAttribute('id')
    amount.value = drafts.get(member.participantId) ?? '1'
    amount.setAttribute('aria-label', member.displayName + ' 的增加数值')
    amount.oninput = () => drafts.set(member.participantId, amount.value)
    const send = document.createElement('button')
    send.textContent = '派发加值'
    send.setAttribute('aria-label', '派发加值 · ' + member.displayName)
    send.onclick = () => run(() => add(amount, member))
    const status = document.createElement('small')
    status.textContent = member.online ? '在线' : '离线'
    const name = memberName(member)
    name.append(status)
    const actions = document.createElement('div')
    actions.className = 'actions'
    actions.append(amount, send)
    line.append(name, actions)
    return line
  }
  function row(member: RoomMember) {
    const line = document.createElement('div')
    line.className = 'row'
    const actions = document.createElement('div')
    actions.className = 'actions'
    line.append(memberName(member),actions)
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
        await client.feedback.toast({type: 'success', text: '参会模式切换请求已发送。'})
        await roster()
      })
    }
    for (const [command,label,allowed] of [['replace','顶替位置',member.canReplace],['leave','要求离开',member.canLeave],['remove','踢出房间',member.canRemove]] as const)
      if (allowed) button(label, async () => { await client.room(command,{participantId:member.participantId}); await roster() })
    return line
  }
  async function roster() {
    const data = await client.room('members')
    if (!active) return
    const next = JSON.stringify(data.members)
    if (next === signature) return
    signature = next
    const agents = data.members.filter(member => member.membershipState === 'joined' && member.type === 'agent')
    const assignments = element('#assignments')
    assignments.replaceChildren(...agents.map(assignmentRow))
    if (!agents.length) assignments.textContent = '暂无 Agent，请通过顶部的「邀请入会」添加。'
    groups.replaceChildren()
    for (const online of [true,false]) {
      const members = data.members.filter(m => m.membershipState === 'joined' && m.online === online)
      const heading = document.createElement('h3')
      heading.textContent = (online ? '在线' : '离线') + ' · ' + members.length
      groups.append(heading,...members.map(row))
    }
  }
  const open = () => { panel.hidden = false; void roster().catch(reportError) }
  element('#add').onclick = () => run(() => add(element<HTMLInputElement>('#amount')))
  const panes = root.querySelectorAll<HTMLElement>('[data-pane]')
  const menu = root.querySelectorAll<HTMLButtonElement>('[data-view]')
  let currentView = 'counter'
  for (const button of menu) {
    button.onclick = () => {
      currentView = button.dataset.view!
      for (const item of menu) {
        if (item === button) item.setAttribute('aria-current', 'page')
        else item.removeAttribute('aria-current')
      }
      for (const pane of panes) pane.hidden = pane.dataset.pane !== currentView
      if (currentView === 'counter') void refresh()
    }
  }

  const clicks = { title: 0, members: 0 }
  const unsubscribe = client.onHeaderClick(target => {
    element('#' + target + '-count').textContent = ++clicks[target] + ' 次'
    const label = target === 'members' ? '成员' : '会议标题'
    element('#last-click').textContent = label + ' · ' + new Date().toLocaleTimeString()
    if (target === 'members') {
      if (panel.hidden) open()
      else panel.hidden = true
    }
  })
  element('#toast').onclick = () => run(() => client.feedback.toast({ type: 'info', text: '来自测试插件的气泡提示' }))
  element('#notify').onclick = () => run(() => client.feedback.notify({ title: '通知测试', description: '来自测试插件的右上角通知' }))
  element('#rule').onclick = () => run(async () => {
    if (await client.permissions.request('notifications') !== 'granted') {
      await client.feedback.toast({ type: 'warning', text: '尚未获得系统通知权限' })
      return
    }
    await client.notifications.setEnabled(true)
    await client.action('remind', {})
    await client.feedback.toast({ type: 'info', text: '已发起规则提醒测试。' })
  })
  const systemButton = element<HTMLButtonElement>('#system')
  systemButton.onclick = async () => {
    systemButton.disabled = true
    try {
      const permission = await client.permissions.request('notifications')
      if (!active) return
      if (permission !== 'granted') {
        await client.feedback.toast({ type: 'warning', text: permission === 'unavailable' ? '当前环境不支持系统通知' : '尚未获得系统通知权限' })
        return
      }
      await client.notifications.setEnabled(true)
      if (!active) return
      const shown = await client.feedback.system({ eventId: crypto.randomUUID(), title: '通知测试', body: '来自测试插件的系统通知' })
      if (active && !shown) await client.feedback.toast({ type: 'warning', text: '宿主未展示本次系统通知' })
    } catch (error) {
      if (active) await reportError(error)
    } finally {
      systemButton.disabled = false
    }
  }
  let reading = false
  let dirty = false
  const refresh = async () => {
    if (!active || currentView !== 'counter') return
    dirty = true
    if (reading || busy) return
    reading = true
    dirty = false
    try {
      const result = await client.action<{value:number}>('test_read')
      if (active && !busy) output.value = String(result.value)
    } catch (e) { if (active) void reportError(e) }
    finally { reading = false; if (dirty) void refresh() }
  }
  const refreshMembers = () => { void roster().catch(error => { if (active) void reportError(error) }) }
  const unsubscribeMembers = client.onMembersChanged(refreshMembers)
  refreshMembers()
  const stopEvents = client.onEvent(e => { if (e.name === 'state.changed') void refresh() })
  const stopConnection = client.onConnectionStateChanged(state => { if (state === 'connected') void refresh() })
  void refresh()
  return () => { active=false; stopEvents(); stopConnection(); unsubscribe(); unsubscribeAppearance(); unsubscribeMembers() }
}
