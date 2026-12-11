// The scene owns the active tab. Both React and native plugins supply an element factory.
export function sidebar(h, {label,tabs,selected,onSelect,onClose,content,closeControl,hideHeader,reader,frame,panelProps,leading}) {
  function navigate(event) {
    const current=tabs.findIndex(tab=>tab.id===selected)
    const index={ArrowRight:(current+1)%tabs.length,ArrowLeft:(current+tabs.length-1)%tabs.length,
      Home:0,End:tabs.length-1}[event.key]
    if (index===undefined) return
    event.preventDefault()
    event.currentTarget.querySelectorAll('[role=tab]')[index]?.focus()
    onSelect(tabs[index].id)
  }
  const header=hideHeader ? null : h('div',{className:'workspace-right-panel-header'},
    tabs.length===1 ? h('div',{className:'workspace-right-panel-tabs'},h('span',{className:'single-panel-tab'},tabs[0].icon,tabs[0].label,tabs[0].detail)) :
    h('div',{className:'workspace-right-panel-tabs',role:'tablist','aria-label':label,onKeyDown:navigate},
      ...tabs.map(tab=>h('button',{key:tab.id,type:'button',role:'tab','aria-selected':selected===tab.id,
        className:selected===tab.id?'is-active':undefined,onClick:()=>onSelect(tab.id)},
        tab.icon,h('span',{},tab.label),tab.detail))),
    closeControl ?? h('button',{type:'button','aria-label':'关闭侧栏',onClick:onClose},'关闭'))
  const body=h('div',{className:'workspace-right-panel-body'+(reader?' is-reader':'')},content)
  if (frame) return frame(header,body)
  return h('aside',{'aria-label':label,className:'scene-sidebar',onKeyDown:event=>{if (event.key==='Escape' && !event.defaultPrevented) onClose()},...panelProps},
    h('div',{className:'workspace-right-panel-inner'},leading,header,body))
}
