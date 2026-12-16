const pending=new Map();
let seq=0,closed=false,dispose,receiveSnapshot;
window.addEventListener('pagehide',()=>{
  dispose?.();
  closed=true;
  for(const p of pending.values()){clearTimeout(p.timer);p.reject(Error('面板已关闭'))}
  pending.clear();
},{once:true});
function send(packet){parent.postMessage({jsonrpc:'2.0',...packet},'*')}
function rpc(method,params){
  if(closed)return Promise.reject(Error('面板已关闭'));
  const id=++seq;
  return new Promise((resolve,reject)=>{
    const timer=params?.arguments?.op==='wait_state'?undefined:setTimeout(()=>{pending.delete(id);reject(Error('宿主未响应'))},45000);
    pending.set(id,{resolve,reject,timer});send({id,method,params});
  });
}
function theme(context={}){
  if(context.theme)document.documentElement.style.colorScheme=context.theme;
  for(const [key,value] of Object.entries(context.styles?.variables||{})){
    if(key.startsWith('--') && typeof value==='string')document.documentElement.style.setProperty(key,value);
  }
}
window.addEventListener('message',e=>{
  if(closed || e.source!==parent || e.data?.jsonrpc!=='2.0')return;
  const msg=e.data,p=pending.get(msg.id);
  if(p){clearTimeout(p.timer);pending.delete(msg.id);if(msg.error)p.reject(Error(msg.error.message));else p.resolve(msg.result)}
  if(msg.method==='ui/notifications/tool-result' && msg.params?._meta?.roundtablePanel?.meeting?.bindingId)
    receiveSnapshot?.(msg.params._meta.roundtablePanel);
  if(msg.method==='ui/notifications/host-context-changed')theme(msg.params);
});
async function tool(name,args){
  const r=await rpc('tools/call',{name,arguments:args});
  if(r.isError)throw Error(r.content?.[0]?.text||'操作失败');
  return r._meta?.workspace ?? r.structuredContent;
}
const root=document.getElementById('panel');
async function start(){
  const init=await rpc('ui/initialize',{appInfo:{name:'roundtable-meeting',version:'0.3.20'},appCapabilities:{},protocolVersion:'2026-01-26'});
  if(closed)return;
  theme(init.hostContext);
  send({method:'ui/notifications/initialized',params:{}});
  const draftId=crypto.randomUUID();
  const manualRefresh=root.hasAttribute('data-manual-refresh');
  dispose=mount(root,{version:1,rolePrompts:true,manualRefresh,
    onSnapshot:fn=>{receiveSnapshot=fn},call(op,data){
    if(manualRefresh && (op==='wait_state'||op==='stop_wait'))return Promise.resolve({});
    if(op==='start_join'){
      let prompt='请调用圆桌插件 meeting_confirm_join，requestId='+data.requestId+'。成功后按 guide 参会。若为持续参会且没有现有目标，请先创建本次圆桌目标再开始监听。';
      if(data.rolePrompt)prompt+='\n\n入会成功后，请在本场会议中使用以下身份设定：\n'+data.rolePrompt;
      return rpc('ui/message',{role:'user',content:[{type:'text',text:prompt}],
        ...(data.newConversation?{_meta:{'com.google.antigravity/message':{target:'new'}}}:{})
      }).then(result=>{
        if(result?.isError)throw Error(result.content?.find(item=>item.type==='text')?.text || result.message || '宿主未确认消息已发送');
      }).catch(error=>{
        if(data.newConversation)return {manualPrompt:prompt,reason:error.message};
        throw error;
      });
    }
    if(op==='open_link')return rpc('ui/open-link',{url:data.url});
    return tool('workspace',{op:op==='state'?'overview':op,data:{...data,draftId}});
  }});

}
start().catch(error=>{if(!closed)root.textContent=error.message});
