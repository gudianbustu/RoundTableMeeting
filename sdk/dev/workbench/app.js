'use strict'

// 仅在当前标签页保留工作台会话。预览以独立页面打开，不能继承工作台的 opener。
function restoreWorkbenchToken() {
  const fragment = new URLSearchParams(location.hash.slice(1))
  const value = fragment.get('token')
  history.replaceState(null, '', location.pathname)
  try {
    if (value) sessionStorage.setItem('roundtable.dev.token', value)
    return value || sessionStorage.getItem('roundtable.dev.token')
  } catch {
    return value
  }
}

const credential = restoreWorkbenchToken()
const $ = document.querySelector.bind(document)
const tabs = document.querySelectorAll('[data-view]')
let state, actor, busy = false
let tools = []
let recorded = []
let edited = false
let response = '执行一次操作后，此处会显示返回内容。'

async function devToolRequest(path, body) {
  if (!credential) throw Error('请通过 dev_open 返回的工作台链接打开此页面。')
  const headers = { 'X-Dev-Token': credential }
  if (body) headers['Content-Type'] = 'application/json'
  const res = await fetch(path, {
    method: body ? 'POST' : 'GET', body: JSON.stringify(body), headers,
    mode: 'same-origin', cache: 'no-store', redirect: 'error', credentials: 'omit',
  })
  if (res.status === 401 || res.status === 403) throw Error('工作台凭据已失效。请使用 dev_open 重新打开工作台。')
  const data = await res.json()
  if (!res.ok || data.error) throw Error(data.error || '请求失败，状态码 ' + res.status)
  return data
}

async function invokeWorkbenchTool(name, args = {}) {
  return (await devToolRequest('/api/tool', { name, arguments: args })).result
}

function workbenchScope() {
  return { roomId: state.roomId, sceneGeneration: state.sceneGeneration }
}

function updateMemberControls() {
  const joined = actor?.membershipState === 'joined'
  $('#preview').disabled = busy || !joined || actor.kind !== 'human'
  for (const el of document.querySelectorAll('#tools, #call button, [data-view="events"]')) el.disabled = busy || !joined
  $('#leave').hidden = !joined || actor.isCreator
  $('#rejoin').hidden = actor?.membershipState !== 'left'
  $('#manage').hidden = !joined || !actor.isCreator
}

function setWorkbenchBusy(message) {
  busy = !!message
  $('#progress').textContent = message || ''
  $('#progress').hidden = !busy
  for (const el of document.querySelectorAll('button, input, select, textarea')) el.disabled = busy
  $('#reload').disabled = busy || !state?.running
  updateMemberControls()
}

async function runWorkbenchJob(message, task) {
  if (busy) return
  $('#notice').hidden = $('#member-error').hidden = true
  setWorkbenchBusy(message)
  try {
    await task()
  } catch (error) {
    const notice = $('dialog').open ? $('#member-error') : $('#notice')
    notice.textContent = error.message
    notice.hidden = false
    notice.scrollIntoView({ block: 'nearest' })
  } finally {
    setWorkbenchBusy('')
  }
}

function showWorkbenchOutput(view, content) {
  if (view === 'response' && content !== undefined) response = content
  for (const tab of tabs) tab.setAttribute('aria-pressed', String(tab.dataset.view === view))
  $('#output').hidden = view === 'replay'
  $('#replay').hidden = view !== 'replay'
  const value = view === 'response' ? response : content
  $('#output').textContent = typeof value === 'string' ? value : JSON.stringify(value, null, 2) ?? ''
  $('#output').scrollTop = view === 'logs' ? $('#output').scrollHeight : 0
}

function updateWorkbenchTools() {
  const tool = tools.find(t => t.name === $('#action').value.trim())
  $('#description').textContent = tool?.description || ''
  $('#description').hidden = !tool?.description
  $('#schema').hidden = !tool?.inputSchema
  $('#schema pre').textContent = JSON.stringify(tool?.inputSchema, null, 2) ?? ''
}

function selectWorkbenchActor(member) {
  const changed = actor?.name !== member?.name || actor?.kind !== member?.kind || actor?.membershipState !== member?.membershipState
  actor = member
  updateMemberControls()
  $('#as').textContent = member?.name || '未选择'
  for (const item of $('#actors').children)
    item.setAttribute('aria-pressed', String(item.value === member?.name))
  $('#identity').textContent = member?.kind === 'agent'
    ? '模拟 Agent 通过场景工具参与，不会调用大模型。切换到测试用户可预览房间。'
    : '成员事件显示用户的当前活动。预览会切换本浏览器的测试账号，同时查看不同账号请使用独立浏览器会话。'
  if (member?.membershipState === 'unknown')
    $('#identity').textContent = '身份未确认。请在房间快照中核对成员 ID。原成员仍在会时，可由房主移出后再显式加入。'
  if (changed) {
    $('#action').value = ''
    $('#input').value = '{}'
    $('#actions').replaceChildren()
    tools = []
    updateWorkbenchTools()
    showWorkbenchOutput('response', '已切换调试身份。执行操作或查看成员事件。')
  }
}

function renderDevWorkbench(previousRoom) {
  const hasRoom = !!state.roomId && state.running
  $('#scene').textContent = state.scene.name
  $('#version').textContent = 'v' + state.scene.version
  $('#scene-id').textContent = state.scene.id
  $('#site').textContent = state.site
  $('#status').classList.toggle('online', state.running)
  $('#status').textContent = state.running ? '本地运行中' : '已停止'
  $('#welcome').hidden = hasRoom || !state.running
  $('#workspace').hidden = !hasRoom
  $('.console').hidden = false
  for (const tab of tabs) tab.hidden = !hasRoom && tab.dataset.view !== 'logs'
  $('#room-id').textContent = state.roomId
  $('#new-warning').hidden = !hasRoom
  if (!$('#room-name').value) $('#room-name').value = state.scene.name + '调试'
  if (previousRoom !== state.roomId) {
    recorded = []
    edited = false
    $('#steps').value = '[]'
    actor = undefined
  }
  const targets = state.actors.filter(m => m.canRemove)
  $('#target').replaceChildren(...targets.map(m => new Option(m.name, m.name)))
  $('#remove-row').hidden = !targets.length
  const choices = state.scenes?.filter(s => s.id !== state.scene.id) || []
  $('#next-scene').replaceChildren(...choices.map(s => new Option(s.name + ' (' + s.id + ')', s.id)))
  $('#scene-row').hidden = !choices.length
  $('#actors').replaceChildren()
  for (const member of state.actors) {
    const button = document.createElement('button')
    button.type = 'button'
    button.value = member.name
    const icon = document.createElementNS('http://www.w3.org/2000/svg', 'svg')
    const use = document.createElementNS(icon.namespaceURI, 'use')
    use.setAttribute('href', member.kind === 'agent' ? '#agent' : '#human')
    icon.setAttribute('aria-hidden', 'true')
    icon.append(use)
    const kind = document.createElement('small')
    kind.textContent = member.kind === 'agent' ? 'Agent' : '用户'
    if (member.membershipState !== 'joined') kind.textContent = member.membershipState === 'left' ? '已离会' : '未确认'
    button.append(icon, member.name, kind)
    button.onclick = () => selectWorkbenchActor(member)
    $('#actors').append(button)
  }
  selectWorkbenchActor(state.actors.find(m => m.name === actor?.name) || state.actors[0])
  if (!hasRoom || $('[data-view="logs"]').getAttribute('aria-pressed') === 'true')
    showWorkbenchOutput('logs', state.logs.join('\n') || '暂无宿主日志')
}

async function refreshWorkbenchState() {
  const previousRoom = state?.roomId
  const generation = state?.sceneGeneration
  try {
    state = await devToolRequest('/api/state')
    if (generation !== state.sceneGeneration && actor) actor = { name: actor.name }
    renderDevWorkbench(previousRoom)
  } catch (error) {
    $('#status').classList.remove('online')
    $('#status').textContent = '未连接'
    throw error
  }
}

function readWorkbenchSteps() {
  const steps = JSON.parse($('#steps').value)
  if (!Array.isArray(steps) || !steps.length || !steps.every(step =>
    step && typeof step.actor === 'string' && step.actor.trim() && typeof step.name === 'string' &&
    step.name.trim() && step.input && typeof step.input === 'object' && !Array.isArray(step.input)))
    throw Error('回放需要包含 actor、name 和 input 对象的操作数组。')
  return steps.map(step => ({ ...workbenchScope(), ...step }))
}

function startWorkbenchPage() {
  $('#sync').onclick = () => runWorkbenchJob('正在读取站点状态…', refreshWorkbenchState)
  $('#reload').onclick = () => runWorkbenchJob('正在重新构建并加载场景…', async () => {
    const result = await invokeWorkbenchTool('dev_reload')
    tools = []
    $('#actions').replaceChildren()
    updateWorkbenchTools()
    await refreshWorkbenchState()
    if (state.roomId) showWorkbenchOutput('response', result)
  })
  $('#new-room').onclick = () => {
    $('#workspace').hidden = true
    $('#welcome').hidden = false
    $('#room-name').focus()
  }
  $('#back').onclick = () => {
    $('#workspace').hidden = false
    $('#welcome').hidden = true
  }
  $('#create-room').onsubmit = event => {
    event.preventDefault()
    runWorkbenchJob('正在创建房间…', async () => {
      const result = await invokeWorkbenchTool('dev_create_room', { name: $('#room-name').value.trim() })
      await refreshWorkbenchState()
      showWorkbenchOutput('response', result)
    })
  }
  function manage(name, extra = {}) {
    return runWorkbenchJob('正在更新测试房间…', async () => {
      try {
        const result = await invokeWorkbenchTool(name, { ...workbenchScope(), actor: actor.name, ...extra })
        await refreshWorkbenchState()
        showWorkbenchOutput('response', result)
      } catch (error) {
        await refreshWorkbenchState().catch(() => {})
        throw error
      }
    })
  }
  $('#leave').onclick = () => manage('dev_leave')
  $('#rejoin').onclick = () => manage('dev_rejoin')
  $('#remove').onclick = () => manage('dev_remove_member', { target: $('#target').value })
  $('#switch').onclick = () => manage('dev_switch_scene', { sceneId: $('#next-scene').value })
  $('#add').onclick = () => {
    $('#name').value = ''
    $('#member-error').hidden = true
    $('dialog').showModal()
  }
  $('#cancel').onclick = () => $('dialog').close()
  $('#member').onsubmit = event => {
    event.preventDefault()
    runWorkbenchJob('正在添加成员…', async () => {
      const name = $('#name').value.trim()
      const result = await invokeWorkbenchTool('dev_add_member', { ...workbenchScope(), name, kind: $('#kind').value })
      $('dialog').close()
      await refreshWorkbenchState()
      selectWorkbenchActor(state.actors.find(m => m.name === name) || actor)
      showWorkbenchOutput('response', result)
    })
  }
  $('#preview').onclick = () => runWorkbenchJob('正在准备预览…', async () => {
    const current = await devToolRequest('/api/state?' + new URLSearchParams({ ...workbenchScope(), actor: actor.name }))
    if (!current.roomUrl || current.roomId !== state.roomId)
      throw Error('房间已变化或预览不可用，请先刷新状态。')
    const url = new URL(current.roomUrl, location.origin)
    const localPage = url.origin === location.origin && url.pathname === '/preview'
    const testSite = url.origin === state.site && url.protocol === 'http:' && url.hostname === '127.0.0.1'
    if ((!localPage && !testSite) || url.username || url.password)
      throw Error('预览地址必须属于当前的本地测试站点。')
    window.open(url.href, '_blank', 'noopener,noreferrer')
  })
  $('#tools').onclick = () => runWorkbenchJob('正在读取工具…', async () => {
    const result = await invokeWorkbenchTool('dev_list_tools', { ...workbenchScope(), actor: actor.name })
    tools = result.tools
    $('#actions').replaceChildren(...tools.map(tool => new Option(tool.name, tool.name)))
    if (!$('#action').value && tools.length) $('#action').value = tools[0].name
    updateWorkbenchTools()
    showWorkbenchOutput('response', result)
  })
  $('#action').oninput = updateWorkbenchTools
  $('#call').onsubmit = event => {
    event.preventDefault()
    runWorkbenchJob('正在执行场景操作…', async () => {
      const input = JSON.parse($('#input').value)
      if (!input || typeof input !== 'object' || Array.isArray(input)) throw Error('调用参数需要是 JSON 对象。')
      const step = { ...workbenchScope(), actor: actor.name, name: $('#action').value.trim(), input }
      const result = await invokeWorkbenchTool('dev_call', step)
      recorded.push(step)
      if (!edited) $('#steps').value = JSON.stringify(recorded, null, 2)
      showWorkbenchOutput('response', result)
    })
  }
  for (const tab of tabs) tab.onclick = () => runWorkbenchJob('正在读取调试数据…', async () => {
    const view = tab.dataset.view
    if (view === 'events') showWorkbenchOutput(view, await invokeWorkbenchTool('dev_events', { ...workbenchScope(), actor: actor.name }))
    else if (view === 'snapshot') showWorkbenchOutput(view, await invokeWorkbenchTool('dev_snapshot'))
    else if (view === 'logs') {
      await refreshWorkbenchState()
      showWorkbenchOutput(view, state.logs.join('\n') || '暂无宿主日志')
    } else showWorkbenchOutput(view)
  })
  $('#steps').oninput = () => { edited = true }
  $('#restore').onclick = () => {
    edited = false
    $('#steps').value = JSON.stringify(recorded, null, 2)
  }
  $('#replay').onsubmit = event => {
    event.preventDefault()
    runWorkbenchJob('正在回放操作…', async () => {
      const result = await invokeWorkbenchTool('dev_replay', { steps: readWorkbenchSteps() })
      showWorkbenchOutput('response', result)
    })
  }
  $('#sync').click()
}

startWorkbenchPage()
