const code = location.hash.slice(1)
history.replaceState(null, '', '/preview')
fetch('/api/preview', {
  method: 'POST', headers: { 'Content-Type': 'application/json' },
  body: JSON.stringify({ code }), mode: 'same-origin', redirect: 'error',
}).then(async response => {
  if (!response.ok) throw Error()
  location.replace((await response.json()).room)
}).catch(() => {
  document.querySelector('p').textContent = '预览链接已失效，请从工作台重新打开。'
})
