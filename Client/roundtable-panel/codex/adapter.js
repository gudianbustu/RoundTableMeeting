const pending=new Map();
let seq=0;
function send(packet){parent.postMessage({jsonrpc:'2.0',...packet},'*')}
function rpc(method,params){
  const id=++seq;
  return new Promise((resolve,reject)=>{
    const timer=setTimeout(()=>{pending.delete(id);reject(Error('宿主未响应'))},45000);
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
  if(e.source!==parent || e.data?.jsonrpc!=='2.0')return;
  const msg=e.data,p=pending.get(msg.id);
  if(p){clearTimeout(p.timer);pending.delete(msg.id);if(msg.error)p.reject(Error(msg.error.message));else p.resolve(msg.result)}
  if(msg.method==='ui/notifications/host-context-changed')theme(msg.params);
});
async function tool(name,args){
  const r=await rpc('tools/call',{name,arguments:args});
  if(r.isError)throw Error(r.content?.[0]?.text||'操作失败');
  return r._meta?.workspace ?? r.structuredContent;
}
const root=document.getElementById('panel');
async function start(){
  const init=await rpc('ui/initialize',{appInfo:{name:'roundtable-meeting',version:'0.3.3'},appCapabilities:{},protocolVersion:'2026-01-26'});
  theme(init.hostContext);
  send({method:'ui/notifications/initialized',params:{}});
  const dispose=mount(root,{version:1,call(op,data){
    if(op==='start_join')return rpc('ui/message',{role:'user',content:[{type:'text',text:'请调用圆桌插件 meeting_confirm_join，requestId='+data.requestId+'。成功后告知我已入会，结束本轮并等待插件来信。'}]});
    if(op==='open_link')return rpc('ui/open-link',{url:data.url});
    if(op==='set_mode')return tool('set_mode',{enabled:data.enabled});
    return tool('workspace',{op:op==='state'?'overview':op,data});
  }});
  window.addEventListener('pagehide',dispose,{once:true});
}
start().catch(error=>{root.textContent=error.message});
