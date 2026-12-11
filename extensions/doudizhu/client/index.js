import { createElement } from 'react'
import { RoomPublicChat } from '../../../sdk/client/room-chat/src'
import { observePublicUnread } from '../../../sdk/client/room-chat/src/publicUnread'
import { mountMemberSidebar } from '../../../Client/roundtable-scene-ui/mountMemberSidebar'
import './table.css'

const ranks = ['3','4','5','6','7','8','9','10','J','Q','K','A','2']
const suits = ['♣','♦','♥','♠']
const phaseText = {setup:'候场', bidding:'叫分', playing:'出牌', finished:'终局'}
function element(tag, text, cls) {
  const node = document.createElement(tag)
  if (text != null) node.textContent = text
  if (cls) node.className = cls
  return node
}
function button(label, onClick, disabled = false) {
  const b = element('button', label, 'ddz-btn')
  b.type = 'button'
  b.disabled = disabled
  b.onclick = onClick
  return b
}
function card(id, toggle, selected) {
  const joker = id >= 52
  const rank = joker ? (id === 53 ? '大王' : '小王') : ranks[Math.floor(id / 4)]
  const suit = joker ? '★' : suits[id % 4]
  const red = joker ? id === 53 : [1,2].includes(id % 4)
  const node = element(toggle ? 'button' : 'span',rank,'ddz-card' + (red ? ' red' : ''))
  node.append(element('i',suit))
  if (toggle) {
    node.type = 'button'
    node.setAttribute('aria-label',rank + suit)
    node.setAttribute('aria-pressed',String(selected))
    node.onclick = () => toggle(id,node)
  }
  return node
}

export function mount(root, client) {
  const shell = element('main',null,'ddz')
  const game = element('section',null,'ddz-game')
  const head = element('header',null,'ddz-head')
  const chat = button('对话', () => sidebar.openChat())
  head.append(element('h1','斗地主'),chat)
  const desk = element('div',null,'ddz-desk')
  const error = element('div','','ddz-error')
  error.setAttribute('role','status')
  game.append(head,desk,error)
  shell.append(game)
  root.replaceChildren(shell)

  let state, busy = false, reading = false, active = true, pending
  let members = client.context.members
  let rosterRequest = 0
  const me = client.context.participantId
  const selected = new Set()
  const mySeat = () => state.seats.findIndex(s => s?.id === me)
  function applyAppearance({ mode, colors }) {
    shell.style.colorScheme = mode
    for (const [name,value] of Object.entries(colors)) {
      shell.style.setProperty('--' + name,value)
      document.documentElement.style.setProperty('--rt-' + name,value)
    }
  }
  function showError(message) { if (active) error.textContent = String(message?.message ?? message) }
  async function roster() {
    const request = ++rosterRequest
    try {
      const result = await client.room('members')
      if (active && request === rosterRequest) {
        members = result.members
        if (state?.phase === 'setup') render()
        sidebar.update()
      }
    } catch (e) { showError(e) }
  }
  const sidebar = mountMemberSidebar(shell,client,{
    members: () => members, chat: () => createElement(RoomPublicChat,{client}), refresh: roster,
    badge: member => state?.seats.some(s => s?.id === member.participantId) ? '牌手' : '观众',
    onError: showError,
  })
  applyAppearance(client.appearance)
  const stopStyle = client.onAppearanceChanged(a => { applyAppearance(a); sidebar.update() })
  const stopRoster = client.onMembersChanged(() => { void roster(); void read() })
  const stopUnread = observePublicUnread(client,n => { chat.textContent = n ? '对话 · ' + n : '对话' },showError)

  function accept(next) {
    if (!active || (state && next.revision <= state.revision)) return
    state = next
    selected.clear()
    pending = undefined
    render()
    sidebar.update()
  }
  let pendingRead = false
  async function read() {
    if (!active) return
    if (reading) { pendingRead = true; return }
    reading = true
    try { accept(await client.action('doudizhu_read')) }
    catch (e) { showError(e) }
    finally {
      reading = false
      if (pendingRead) { pendingRead = false; void read() }
    }
  }
  async function write(name, fields = {}) {
    if (busy) return
    const signature = JSON.stringify([state.revision,name,fields])
    if (pending?.signature !== signature) pending = {signature, operationId:crypto.randomUUID()}
    const input = {expectedRevision:state.revision,operationId:pending.operationId,...fields}
    busy = true
    error.textContent = ''
    render()
    try { accept(await client.action('doudizhu_' + name,input)) }
    catch (e) { showError(e); await read() }
    finally { busy = false; if (active) render() }
  }
  function seatTile(i) {
    const s = state.seats[i]
    const node = element('div',null,'ddz-seat' + (state.turn === i ? ' current' : ''))
    node.append(element('strong',s ? s.name + (s.id === me ? '（你）' : '') : '空席'))
    const details = ['第 ' + (i + 1) + ' 席']
    if (s && state.phase !== 'setup') {
      if (state.landlord >= 0) details.push(state.landlord === i ? '地主' : '农民')
      details.push('余 ' + s.count + ' 张')
      if (state.phase === 'bidding' && state.bids[i] >= 0) details.push(state.bids[i] ? state.bids[i] + ' 分' : '不叫')
      if (state.turn === i) details.push('行动中')
    }
    node.append(element('small',details.join(' · ')))
    if (state.phase === 'setup' && !s && mySeat() < 0) node.append(button('入座',()=>write('seat',{seat:i}),busy))
    if (state.phase === 'setup' && !s && members.some(m => m.participantId === me && m.type === 'human')) {
      const choices = members.filter(m => m.type === 'agent' && m.membershipState === 'joined' &&
        !state.seats.some(player => player?.id === m.participantId))
      const select = element('select',null,'ddz-ai-select')
      select.setAttribute('aria-label','第 ' + (i + 1) + ' 席选择 AI')
      select.add(new Option(choices.length ? '选择 AI' : '暂无可选 AI',''))
      select.options[0].disabled = true
      for (const member of choices) select.add(new Option(member.displayName,member.participantId))
      select.disabled = busy || choices.length === 0
      select.onchange = () => write('assign_ai',{seat:i,participantId:select.value})
      node.append(select)
    }
    if (state.phase === 'setup' && s?.id === me) node.append(button('离座',()=>write('unseat'),busy))
    return node
  }
  function render() {
    if (!state) return
    const bottom = mySeat() < 0 ? 0 : mySeat()
    const meta = element('div',null,'ddz-line ddz-meta')
    meta.append(element('strong',phaseText[state.phase]))
    const kitty = element('div',null,'ddz-cards')
    if (state.phase !== 'setup') {
      kitty.append(element('small','底牌'))
      if (state.kitty.length) kitty.append(...state.kitty.map(id => card(id)))
      else kitty.append(element('span','▧　▧　▧'))
    }
    meta.append(kitty)
    const opponents = element('div',null,'ddz-opponents')
    opponents.append(seatTile((bottom + 2) % 3),seatTile((bottom + 1) % 3))
    const center = element('div',null,'ddz-center')
    const actions = element('div',null,'ddz-actions')
    const turnName = state.seats[state.turn]?.name
    let title
    if (state.phase === 'setup') {
      const ready = state.seats.every(Boolean)
      title = ready ? '三席已齐，等待开局' : '等待牌手入座'
      actions.append(button('开局',()=>write('start'),busy || !ready))
    } else if (state.phase === 'finished') {
      title = (state.winners.includes(state.landlord) ? '地主胜' : '农民胜') + ' · ' +
        state.winners.map(i => state.seats[i].name).join('、')
      actions.append(button('返回候场',()=>write('reset'),busy))
    } else if (state.phase === 'bidding') {
      title = '轮到' + turnName + '叫分'
      if (mySeat() === state.turn) {
        for (const points of [0,1,2,3].filter(n => !n || n > Math.max(...state.bids)))
          actions.append(button(points ? points + ' 分' : '不叫',()=>write('bid',{points}),busy))
      }
    } else {
      if (state.last) {
        center.append(element('small',state.seats[state.last.seat].name + ' · ' + state.last.shape.name))
        const played = element('div',null,'ddz-cards')
        played.append(...state.last.cards.map(id => card(id)))
        center.append(played)
      }
      title = (state.passes ? state.seats[(state.turn + 2) % 3].name + '不出，' : '') +
        '轮到' + turnName + (state.last ? '跟牌' : '领出')
      if (mySeat() === state.turn) {
        if (state.last) actions.append(button('不出',()=>write('pass'),busy))
        const play = button('出牌',()=>write('play_cards',{cards:[...selected].sort((a,b)=>a-b)}),busy || !selected.size)
        play.dataset.play = ''
        actions.append(play)
      }
    }
    center.append(element('h2',title))
    const footer = element('div',null,'ddz-line ddz-bottom')
    footer.append(seatTile(bottom),actions)
    const hand = element('div',null,'ddz-cards hand')
    const canPick = !busy && state.phase === 'playing' && mySeat() === state.turn
    function toggle(id,node) {
      if (selected.has(id)) selected.delete(id)
      else selected.add(id)
      node.setAttribute('aria-pressed',String(selected.has(id)))
      actions.querySelector('[data-play]').disabled = !selected.size
    }
    if (state.phase !== 'finished')
      hand.append(...state.hand.map(id => card(id,canPick ? toggle : null,selected.has(id))))
    desk.replaceChildren(meta,opponents,center,footer,hand)
  }
  void roster()
  const stopEvents = client.onEvent(event => { if (event.name === 'state.changed') void read() })
  void read()
  return () => {
    active = false
    stopEvents()
    stopStyle(); stopUnread(); stopRoster(); sidebar.dispose()
  }
}
