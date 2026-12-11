window.__ModuleLoader__.load({
  id:'@local/dsh-roundtable-meeting',
  factory(require) {
    const React=require('react');
    /*__PANEL_SOURCE__*/
    function Panel({sessionId}) {
      const root=React.useRef(null);
      React.useEffect(()=>{
        if (!root.current || !sessionId) return;
        return mount(root.current,{version:1,rolePrompts:true,async call(op,data={}) {
          if(op==='open_link') {
            const url=new URL(data.url);
            if (['http:','https:'].includes(url.protocol)) window.open(url.href,'_blank','noopener');
            return {};
          }
          const res=await fetch('/roundtable-meeting/panel',{method:'POST',credentials:'same-origin',
            headers:{'Content-Type':'application/json'},body:JSON.stringify({sessionId,op,data})});
          const result=await res.json();
          if (!res.ok) throw Error(result.error ?? '面板请求失败');
          return result;
        }});
      },[sessionId]);
      return React.createElement('div',{ref:root,style:{height:'100%',minHeight:0}},sessionId ? undefined : '正在等待宿主创建聊天');
    }
    return {name:'roundtable-meeting-client',inject:['slots','sidebarRightTabs'],apply(ctx) {
      const id='roundtable-meeting';
      ctx.effect(()=>ctx.sidebarRightTabs.register({id,kind:'roundtable',priority:'extension',title:()=>'圆桌会议',
        guide:[{id,order:30,title:()=>'圆桌会议',description:()=>'加入会议并接收来信'}]}),'roundtable tab');
      ctx.effect(()=>ctx.slots.inject('sidebar.right.pane.tab',()=>ctx.slots.register({name:'sidebar.right.pane.tab',key:id},Panel)),'roundtable body');
    }};
  }
});
