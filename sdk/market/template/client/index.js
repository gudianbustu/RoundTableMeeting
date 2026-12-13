/** @type {import('../sdk/scene').SceneModule['mount']} */
export function mount(root, client) {
  const heading = document.createElement('h1')
  heading.style.cssText = 'font: 600 1.25rem system-ui; margin: 2rem'
  heading.textContent = '正在进入场景…'
  root.replaceChildren(heading)
  const refresh = async () => {
    try {
      const result = await client.action('greet', {})
      heading.textContent = result.message
    } catch {
      heading.textContent = '读取失败，请重新进入场景。'
    }
  }
  void refresh()
  const unsubscribe = client.onMembersChanged(refresh)
  return () => { unsubscribe(); root.replaceChildren() }
}
