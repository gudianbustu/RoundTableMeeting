const styles=`
:host{container-type:size;position:relative;overflow:hidden}
.panel{height:100%;overflow:auto}
.modal-layer{position:absolute;inset:0;z-index:1;display:grid;align-items:center;justify-items:center;background:#0008}
.modal-layer dialog{position:static;margin:0;max-height:calc(100% - 24px)}
:host{display:block;height:100%;min-height:0;font:inherit;color:var(--color-text-primary,CanvasText);background:transparent}
*{box-sizing:border-box}.panel{margin:0 auto 16px;--panel-inset:16px;padding:0 var(--panel-inset)}
header,.row,.item{display:flex;align-items:center;gap:9px}.grow,h2{flex:1;min-width:0}main>header{padding-top:20px;margin-bottom:18px}
h2{font-size:18px;margin:0}h3{font-size:14px;margin:20px 0 8px}p{margin:6px 0;color:var(--color-text-secondary,GrayText)}
button,input,select{font:inherit;color:inherit;border:1px solid var(--color-border-secondary,color-mix(in srgb,currentColor 22%,transparent));border-radius:8px;background:var(--color-background-secondary,color-mix(in srgb,currentColor 5%,transparent));padding:7px 10px;max-width:100%}
button,select{cursor:pointer}button:hover{background:var(--color-background-tertiary,color-mix(in srgb,currentColor 12%,transparent))}button:disabled{opacity:.5;cursor:default}
.github-link{display:grid;place-items:center;flex:none;width:32px;height:32px;border-radius:8px;color:inherit}.github-link:hover{background:var(--color-background-secondary,color-mix(in srgb,currentColor 8%,transparent))}
.site-picker{position:relative;max-width:43%;min-width:0}
.site-picker select{display:block;appearance:none;width:100%;padding-block:4px;padding-inline-end:32px;text-overflow:ellipsis}
.identity-picker{position:relative;width:100%}
select::picker(select){color:CanvasText;background-color:Canvas}
select option{color:CanvasText;background-color:Canvas}
select option:checked{color:HighlightText;background-color:Highlight}
@supports (appearance:base-select){
  select,.site-picker select,select::picker(select){appearance:base-select}
  select::picker(select){border:1px solid GrayText;border-radius:6px;padding:3px}
  select option{padding:4px 8px}
  select option:is(:hover,:focus-visible){color:HighlightText;background-color:Highlight}
  .site-picker select::picker-icon{display:none}
}
.identity-picker select{width:100%;padding:4px 32px 4px 10px}
.identity-picker select::picker-icon{display:none}
.identity-picker select::picker(select){border-radius:8px;padding:4px}
.identity-picker selectedcontent,.identity-picker option{display:flex;align-items:center;gap:8px;min-width:0}
.identity-picker option{padding:5px 6px;border-radius:5px}
.identity-picker option::checkmark{order:1;margin-inline-start:auto}
.identity-picker span{overflow:hidden;white-space:nowrap;text-overflow:ellipsis}
.identity-picker .avatar{width:24px;height:24px;flex:none}
.site-picker::after,.identity-picker::after{content:"";position:absolute;right:12px;top:50%;width:6px;height:6px;border:solid currentColor;border-width:0 1.5px 1.5px 0;transform:translateY(-70%) rotate(45deg);pointer-events:none}
.icon{min-width:32px;padding:4px 7px}.primary,.wide{width:100%;margin:14px 0 8px}.primary{background:var(--color-text-primary,CanvasText);color:var(--color-background-primary,Canvas)}
label{display:grid;gap:4px;margin:12px 0}.item{min-height:52px;border-bottom:1px solid var(--color-border-secondary,color-mix(in srgb,currentColor 15%,transparent));padding:6px 0}.avatar{width:30px;height:30px;object-fit:cover;border-radius:50%}.row select{flex:1}.muted,small{color:var(--color-text-secondary,GrayText)}#error{white-space:pre-wrap;color:var(--color-text-danger,CanvasText)}
.join-assist{padding:12px 14px;border:1px solid var(--color-border-secondary,color-mix(in srgb,CanvasText 15%,transparent));border-radius:10px;background:var(--color-background-secondary,color-mix(in srgb,CanvasText 4%,transparent));color:var(--color-text-primary,CanvasText);white-space:normal}
.join-assist .row{flex-wrap:wrap;justify-content:space-between}
.join-assist .row span{font-size:13px}
.join-assist button{font-weight:600;font-size:13px}
.join-assist details{margin-top:8px;font-size:12px;color:var(--color-text-secondary,GrayText)}
.join-assist summary{cursor:pointer;width:fit-content}
.join-assist textarea{display:block;width:100%;margin-top:8px;padding:8px;border:1px solid var(--color-border-secondary,GrayText);border-radius:6px;background:transparent;color:var(--color-text-primary,CanvasText);font:inherit;line-height:1.5;resize:vertical}
button.primary:hover:enabled{background:color-mix(in srgb,var(--color-text-primary,CanvasText) 90%,var(--color-background-primary,Canvas))}
input[role=switch]{appearance:none;width:36px;height:22px;border:0;border-radius:15px;background:GrayText;padding:3px;cursor:pointer}input[role=switch]:before{content:"";display:block;width:16px;height:16px;background:Canvas;border-radius:50%}input[role=switch]:checked{background:var(--color-text-primary,CanvasText)}input[role=switch]:checked:before{transform:translateX(14px)}
h2 a{color:inherit;text-decoration:underline;text-decoration-thickness:1px;text-underline-offset:3px}
.profile-line{margin:14px 0}.profile-line input{flex:1;min-width:0}.profile-line img{width:48px;height:48px}
dialog.profile-dialog{width:min(480px,calc(100% - 24px));max-width:none;height:min(660px,calc(100cqh - 32px));padding:14px;overflow:hidden}
.profile-dialog[open]{display:flex;flex-direction:column}
.profile-dialog>*{flex-shrink:0}
.profile-dialog header{margin:0}
.profile-dialog textarea{font:inherit;color:inherit;background:transparent;border:1px solid var(--color-border-secondary,GrayText);border-radius:8px;padding:6px 9px;resize:vertical}
.profile-dialog .avatar-list{flex:1;min-height:0;overflow-y:auto;overscroll-behavior:contain;scrollbar-gutter:stable}
.profile-dialog [role=status]:empty{display:none}
.avatar-strip{display:grid;grid-template-columns:repeat(auto-fill,minmax(min(58px,100%),1fr));gap:6px;padding:3px}
.profile-actions{display:flex;gap:8px;padding:10px 0}
.profile-actions button{flex:1;min-width:0;margin:0}
.avatar-choice{position:relative;min-width:0;display:grid;justify-items:center;gap:4px;padding:8px 4px}
.avatar-choice[aria-pressed=true]{outline:2px solid currentColor;outline-offset:-2px}
.avatar-choice[aria-pressed=true]::after{content:"✓";position:absolute;right:4px;top:2px}
.avatar-choice img{width:44px;height:44px;border-radius:50%;object-fit:cover}
.avatar-choice span,.avatar-choice small{max-width:100%;overflow:hidden;text-overflow:ellipsis;white-space:nowrap}
.avatar-search{width:100%}
:is(.identity-list,.meeting-list) [draggable=true],.profile-grip{cursor:grab}
.profile-grip{font-size:18px;opacity:.65;user-select:none}
:is(.identity-list,.meeting-list) [data-drop=before]{box-shadow:inset 0 2px currentColor}
:is(.identity-list,.meeting-list) [data-drop=after]{box-shadow:inset 0 -2px currentColor}
.site-actions{margin:12px 0 20px;gap:6px}
.site-account{overflow:hidden;text-overflow:ellipsis;white-space:nowrap}
.section-heading .icon,.identity-list .icon{display:inline-grid;place-items:center;width:32px;height:32px}
.site-actions .logout{border:0;background:transparent;padding:4px;display:inline-flex}
.site-actions .logout:hover{background:color-mix(in srgb,currentColor 10%,transparent)}
.panel:has(.site-footer,.meeting-list){height:100%;margin-bottom:0;display:flex;flex-direction:column;overflow:hidden}
main:has(.site-footer,.meeting-list){flex:1;min-height:0;display:flex;flex-direction:column}
.panel:has(.site-footer,.meeting-list) #error:empty{display:none}
.site-panel{flex:none}
.identity-panel{container-type:inline-size;flex:1;min-height:0;display:flex;flex-direction:column}
.section-heading{flex:none;justify-content:space-between;margin-bottom:6px}
.section-heading h3{margin:0}
.identity-list,.meeting-list{flex:1;min-height:0;margin-inline-end:calc(-1 * var(--panel-inset));overflow-y:auto;overscroll-behavior:contain}
.identity-list>.item,.meeting-list>.item{width:100cqi;max-width:100%}
.identity-list::-webkit-scrollbar,.meeting-list::-webkit-scrollbar{width:8px}
.identity-list::-webkit-scrollbar-thumb,.meeting-list::-webkit-scrollbar-thumb{background:var(--color-border-secondary,GrayText);border-radius:8px}
.site-footer{flex:none;padding:14px 0 16px}
.delete-site{display:block;width:100%;margin:0}
.danger,.delete-site{color:var(--color-text-danger,light-dark(#a32124,#ff9999))}
dialog{max-width:min(340px,90cqw);color:inherit;background:var(--color-background-primary,Canvas);border:1px solid GrayText;border-radius:10px;padding:16px}
dialog p{overflow-wrap:anywhere}dialog::backdrop{background:#0008}dialog .row{justify-content:flex-end}
.create-dialog{width:min(340px,90cqw)}.create-dialog [role=status]:empty{display:none}
main:has(.meeting-list){container-type:inline-size}
main:has(.meeting-list)>header{margin-bottom:8px}
main:has(.meeting-list)>header+h3{margin-top:0}
.meeting-heading{margin-top:16px}.meeting-heading input{flex:1;min-width:0}.meeting-heading h3{white-space:nowrap}
.panel:has(.joined-footer){margin-bottom:0}
main:has(.joined-footer){display:flex;flex-direction:column;min-height:100cqh}
main:has(.joined-footer)>header{margin-bottom:4px}
main:has(.joined-footer)>header h2{font-size:13px;font-weight:500;color:var(--color-text-secondary,GrayText)}
.joined-title{flex:none;font-size:21px;line-height:1.35;overflow-wrap:anywhere}
.joined-title a{text-decoration:none}.joined-title a::after{content:"↗";display:inline-block;margin-inline-start:6px;font-size:14px;color:var(--color-text-secondary,GrayText)}
.joined-title a:hover,.joined-title a:focus-visible{text-decoration:underline}
.joined-identity{margin:16px 0 20px;gap:10px;overflow-wrap:anywhere}.joined-identity .avatar{width:36px;height:36px}
.joined-identity small,.joined-wake small{display:block}
.joined-wake{padding:14px 0;border-top:1px solid var(--color-border-secondary,color-mix(in srgb,currentColor 15%,transparent))}
.joined-wake p{margin:3px 0 0}
.joined-footer{margin-top:auto;padding:16px 0}.joined-footer button{width:100%}
.panel:has(.joined-footer) #error:empty{display:none}
.auth-panel{margin:clamp(20px,6vh,48px) auto 0;width:100%;max-width:380px}
.auth-panel h1{margin:0;font-size:25px;line-height:1.3;letter-spacing:-.03em}
.auth-panel .auth-origin{display:block;width:fit-content;max-width:100%;font-size:.9em;text-decoration:underline;text-underline-offset:3px;margin:4px 0 22px;overflow-wrap:anywhere}
.auth-panel input{width:100%;padding:9px 11px}
.auth-panel .primary{margin:10px 0;padding:9px}
.auth-switch{text-align:center}.auth-switch button{border:0;background:transparent;text-decoration:underline;text-underline-offset:3px;padding:3px 5px}
`;

/** 挂载当前聊天的面板，宿主卸载视图时调用返回的清理函数。 */
export function mount(root,bridge){
  if (bridge.version !== 1) throw Error('不支持的圆桌面板接口版本');
  const host=document.createElement('div');
  root.append(host);
  const shadow=host.attachShadow({mode:'open'});
  const style=document.createElement('style');
  style.textContent=styles+(bridge.styles||'');
  const container=document.createElement('div');
  container.className='panel';
  const main=document.createElement('main'), feedback=document.createElement('p');
  feedback.id='error';feedback.setAttribute('role','status');
  container.append(main,feedback);shadow.append(style,container);
  let view,page='home',busy=false,edit,disposed=false;
  const action=(op,data={})=>{
    if(disposed)throw Error('面板已关闭');
    return bridge.call(op,op==='state' ? data : {expectedSite:view?.site,...data});
  };
  const manual=bridge.manualRefresh;
  const workspace=bridge.workspace?.({main,el,row,button,action,go,run,feedback});
  function el(tag,text,cls){const e=document.createElement(tag);if(text!=null)e.textContent=text;if(cls)e.className=cls;return e}
  function openDialog(dialog){
    const previous=shadow.activeElement;
    const layer=el('div',null,'modal-layer');
    shadow.append(layer);layer.append(dialog);
    container.inert=true;
    const cancel=()=>{
      if(dialog.dispatchEvent(new Event('cancel',{cancelable:true})))dialog.close();
    };
    layer.onkeydown=event=>{
      if(event.key==='Escape'){event.preventDefault();cancel()}
    };
    dialog.addEventListener('close',()=>{
      layer.remove();container.inert=false;
      if(previous?.isConnected)previous.focus();
    },{once:true});
    dialog.show();
  }
  function button(text,fn,cls,title){
    const b=el('button',text,cls);b.type='button';if(title){b.title=title;b.setAttribute('aria-label',title)}
    b.onclick=()=>run(fn);return b;
  }
  function field(label,value='',type='text',target=main){
    const wrap=el('label',label),input=el('input');input.type=type;input.value=value;wrap.append(input);target.append(wrap);return input;
  }
  function select(options,value){
    const s=el('select');for(const [id,name] of options)s.add(new Option(name,id));s.value=value;return s;
  }
  function avatar(src){const i=el('img',null,'avatar');i.alt='';i.src=src;return i}
  function row(...items){const r=el('div',null,'row');r.append(...items);return r}
  function item(label,control,subtitle,src,target=main){
    const r=el('div',null,'item'),content=el('div',null,'grow');content.append(el('div',label));
    if(subtitle)content.append(el('small',subtitle));if(src)r.append(avatar(src));r.append(content,control);target.append(r);return r;
  }
  async function run(fn){
    if(busy)return;busy=true;main.inert=true;feedback.textContent='';
    try{await fn()}catch(err){
      if(!manual && (err.message.includes('重新登录') || err.message.includes('投递失败'))){
        for(const dialog of shadow.querySelectorAll('dialog[open]'))dialog.close();
        page='home';await draw();
      }
      (shadow.querySelector('.profile-dialog[open] [role=status]')||feedback).textContent=err.message;
    }finally{busy=false;main.inert=false;if(changedWhileBusy)void refresh()}
  }
  async function go(next,model){page=next;edit=model;await draw()}
  async function save(op,data,next='home'){await action(op,data);await go(next)}
  function externalLink(text,url,destination,cls){
    const a=el('a',text,cls);a.href=url;
    a.onclick=e=>{e.preventDefault();run(()=>action('open_link',{destination,url}))};
    return a;
  }
  function header(title,siteSwitch=false){
    const h=el('header');if(page!=='home')h.append(button('‹',()=>go(['site','profile'].includes(page)?'settings':'home'),'icon','返回'));
    const github=externalLink(null,'https://github.com/gudianbustu/RoundTableMeeting','github','github-link');
    github.title='GitHub 项目仓库';github.setAttribute('aria-label',github.title);
    github.innerHTML='<svg aria-hidden="true" width="18" height="18" viewBox="0 0 16 16" fill="currentColor"><path d="M8 0C3.58 0 0 3.58 0 8c0 3.54 2.29 6.53 5.47 7.59.4.07.55-.17.55-.38 0-.19-.01-.82-.01-1.49-2.01.37-2.53-.49-2.69-.94-.09-.23-.48-.94-.82-1.13-.28-.15-.68-.52-.01-.53.63-.01 1.08.58 1.23.82.72 1.21 1.87.87 2.33.66.07-.52.28-.87.51-1.07-1.78-.2-3.64-.89-3.64-3.95 0-.87.31-1.59.82-2.15-.08-.2-.36-1.02.08-2.12 0 0 .67-.21 2.2.82A7.65 7.65 0 0 1 8 3.86c.68 0 1.36.09 2 .27 1.53-1.04 2.2-.82 2.2-.82.44 1.1.16 1.92.08 2.12.51.56.82 1.27.82 2.15 0 3.07-1.87 3.75-3.65 3.95.29.25.54.73.54 1.48 0 1.07-.01 1.93-.01 2.2 0 .21.15.46.55.38A8.009 8.009 0 0 0 16 8c0-4.42-3.58-8-8-8Z"/></svg>';
    h.append(el('h2',title),github);
    if(siteSwitch && view.sites.length){
      const s=select(view.sites.map(x=>[x.url,x.name]),view.site);s.setAttribute('aria-label','切换站点');
      s.onchange=()=>run(()=>save('select_site',{url:s.value},page));const picker=el('span',null,'site-picker');picker.append(s);h.append(picker);
    }
    if(page==='home')h.append(button('⚙',()=>go('settings'),'icon','设置'));
    if(page==='settings')h.append(button('＋',()=>go('site',{}),'icon','添加站点'));
    main.append(h);
  }
  function confirmProfileDeletion(profile){
    const dialog=el('dialog');
    const title=el('h3','删除身份「'+profile.name+'」？');
    title.id='delete-profile-title';dialog.setAttribute('aria-labelledby',title.id);
    const cancel=button('取消',()=>dialog.close());cancel.autofocus=true;
    const remove=button('确认删除',async()=>{
      dialog.close();await updateProfile('remove_profile',{id:profile.id});
    },'danger');
    dialog.append(title,row(cancel,remove));
    dialog.addEventListener('close',()=>dialog.remove(),{once:true});
    main.append(dialog);openDialog(dialog);
  }
  function sortableRows(list,onMove){
    let dragged=null;
    const clearMark=()=>list.querySelector('[data-drop]')?.removeAttribute('data-drop');
    return (line,id)=>{
      const handle=el('span','⠿','profile-grip');
      handle.title='拖动排序';line.prepend(handle);line.draggable=true;
      line.querySelector('img')?.setAttribute('draggable','false');
      line.onpointerdown=event=>{line.draggable=!event.target.closest('button')};
      line.ondragstart=event=>{
        dragged=id;event.dataTransfer.effectAllowed='move';event.dataTransfer.setData('text/plain',id);
      };
      const dropAfter=event=>event.clientY>line.getBoundingClientRect().top+line.offsetHeight/2;
      line.ondragover=event=>{
        if(!dragged||dragged===id)return;
        event.preventDefault();event.dataTransfer.dropEffect='move';clearMark();
        line.dataset.drop=dropAfter(event)?'after':'before';
      };
      line.ondragleave=event=>{if(!line.contains(event.relatedTarget))line.removeAttribute('data-drop')};
      line.ondrop=event=>{
        if(!dragged||dragged===id)return;
        event.preventDefault();
        const move={id:dragged,targetId:id,after:dropAfter(event)};
        clearMark();run(()=>onMove(move));
      };
      line.ondragend=()=>{dragged=null;clearMark()};
    };
  }
  function identityRows(list){
    const offset=list.scrollTop;
    list.replaceChildren();
    const bindDrag=sortableRows(list,move=>updateProfile('move_profile',move));
    for(const profile of view.profiles){
      const editButton=button('',()=>profileEditor(profile),'icon','编辑身份 · '+profile.name);
      editButton.innerHTML='<svg aria-hidden="true" width="16" height="16" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.7" stroke-linejoin="round"><path d="m4 16-1 5 5-1L21 7l-4-4zM14 6l4 4"/></svg>';
      const deleteButton=button('',()=>confirmProfileDeletion(profile),'icon danger','删除身份 · '+profile.name);
      deleteButton.innerHTML='<svg aria-hidden="true" width="16" height="16" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.7" stroke-linecap="round" stroke-linejoin="round"><path d="M3 6h18M9 6V3h6v3M5 6l1 15h12l1-15M10 10v7m4-7v7"/></svg>';
      const line=item(profile.name,row(editButton,deleteButton),'',profile.image,list);
      if(view.profiles.length<2)continue;
      bindDrag(line,profile.id);
    }
    list.scrollTop=offset;
  }
  async function updateProfile(op,data){
    await action(op,data);
    shadow.querySelector('.profile-dialog')?.close();
    if(page==='settings'){
      view=await action('state');identityRows(main.querySelector('.identity-list'));
    }else await draw();
  }
  function settings(site){
    header('设置',true);
    const mode=select([['wake','来信唤醒'],['next','持续参会']],view.defaultMode);
    mode.onchange=()=>run(()=>save('set_default_mode',{mode:mode.value},'settings'));
    const label=el('label','默认入会模式');label.htmlFor='default-join-mode';mode.id=label.htmlFor;
    main.append(row(label,mode));
    if(!site){main.append(el('p','暂无站点，点击右上角的＋添加。'));return}
    const sitePanel=el('section',null,'site-panel');
    siteForm(site,sitePanel);
    const identities=el('section',null,'identity-panel');
    const add=button('＋',()=>profileEditor({}),'icon','添加身份');
    const heading=row(el('h3','常用 Agent 身份'),add);heading.classList.add('section-heading');
    const list=el('div',null,'identity-list');
    identityRows(list);
    identities.append(heading,list);main.append(sitePanel,identities);
    const confirm=el('dialog');
    confirm.setAttribute('aria-labelledby','delete-site-title');
    const title=el('h3','删除「'+site.name+'」？');title.id='delete-site-title';
    const cancel=button('取消',()=>confirm.close());cancel.autofocus=true;
    const remove=button('确认删除',async()=>{confirm.close();await save('remove_site',{url:site.url},'settings')});
    confirm.append(title,el('p',site.url),el('p','将从插件移除此站点及其常用 Agent 身份。'),row(cancel,remove));
    const footer=el('footer',null,'site-footer');
    footer.append(button('删除站点',()=>openDialog(confirm),'delete-site'));main.append(footer,confirm);
  }
  function siteForm(site,target=main){
    const name=field('站点简称',site.name,'text',target),url=field('站点地址',site.url,'url',target);
    const submit=()=>save('save_site',{name:name.value,url:url.value,old:site.url},'settings');
    if(!site.url){target.append(button('保存',submit,'primary'));return}
    const saveSite=button('',submit,'icon','保存站点');
    saveSite.innerHTML='<svg aria-hidden="true" width="17" height="17" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.7" stroke-linejoin="round"><path d="M4 3h13l4 4v14H3V3z"/><path d="M7 3v6h9V3M7 21v-8h10v8"/></svg>';
    const heading=row(el('h3','当前站点'),saveSite);heading.classList.add('section-heading');target.prepend(heading);
    const account=el('small',site.account?'已登录 · '+site.account:'未登录','site-account');
    account.title=account.textContent;
    const controls=row(account);controls.classList.add('site-actions');
    if(site.account){
      const logout=button('',()=>save('logout',{},'settings'),'logout','退出登录');
      logout.innerHTML='<svg aria-hidden="true" width="17" height="17" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.7" stroke-linecap="round" stroke-linejoin="round"><path d="M10 4H5v16h5M9 12h12m-5-5 5 5-5 5"/></svg>';
      controls.append(logout);
    }
    target.append(controls);
  }
  async function profileEditor(edit){
    const site=view.sites.find(x=>x.url===view.site);
    const dialog=el('dialog',null,'profile-dialog');
    const title=el('h2',edit.id?'编辑身份':'添加身份');title.id='profile-editor-title';
    dialog.setAttribute('aria-labelledby',title.id);
    const bar=el('header');bar.append(title,button('×',()=>dialog.close(),'icon','关闭'));
    const message=el('p');message.setAttribute('role','status');
    let observer;
    dialog.addEventListener('close',()=>{observer?.disconnect();dialog.remove()},{once:true});
    main.append(dialog);dialog.append(bar,message);openDialog(dialog);
    const preview=el('img',null,'avatar');preview.alt='';
    const name=el('input');name.value=edit.name||'';name.placeholder='名字';name.setAttribute('aria-label','Agent 名字');
    const identity=row(preview,name);identity.classList.add('profile-line');dialog.append(identity);name.focus();
    let rolePrompt;
    if(bridge.rolePrompts){
      const label=el('label','角色提示词（可选）');
      rolePrompt=el('textarea');rolePrompt.rows=2;rolePrompt.value=edit.rolePrompt||'';
      rolePrompt.placeholder='描述这个身份在会议中的角色、语气或行为';
      label.append(rolePrompt);dialog.append(label);
    }
    if(!site?.account && !edit.id){dialog.append(el('p','请先登录本站以选择头像。'));return}
    message.textContent='正在加载头像…';
    const entries=site?.account?(await action('avatars')).items:[];
    message.textContent='';
    let selected=edit.avatar||entries[0]?.id;
    const images=new Map(),groups=new Map();
    function imageFor(entry){
      if(!images.has(entry.id)){
        const task=action('avatar_preview',{path:entry.imageUrl}).then(r=>r.image)
          .catch(error=>{images.delete(entry.id);throw error});
        images.set(entry.id,task);
      }
      return images.get(entry.id);
    }
    async function choose(entry){
      selected=entry.id;
      preview.removeAttribute('src');
      for(const b of dialog.querySelectorAll('.avatar-choice')){
        b.setAttribute('aria-pressed',String(b.dataset.id===selected));
      }
      try{
        const image=await imageFor(entry);
        if(selected===entry.id){preview.src=image;message.textContent='';}
      }catch{
        if(selected===entry.id)message.textContent='这张头像无法加载，请重试或选择其他头像。';
      }
    }
    if(edit.image){preview.src=edit.image;images.set(edit.avatar,Promise.resolve(edit.image))}
    else if(entries.length){void choose(entries.find(e=>e.id===selected)||entries[0]);}
    for(const entry of entries){
      const group=entry.category||'其他';
      if(!groups.has(group))groups.set(group,[]);
      groups.get(group).push(entry);
    }
    const search=el('input',null,'avatar-search');search.type='search';search.placeholder='搜索头像名称或分组';
    search.setAttribute('aria-label',search.placeholder);
    const list=el('div',null,'avatar-list');dialog.append(search,list);
    function renderChoices(){
      observer?.disconnect();list.replaceChildren();
      const term=search.value.trim().toLowerCase();
      if(disposed || !dialog.isConnected)return;
      observer=new IntersectionObserver(rows=>{
        for(const r of rows){
          if(!r.isIntersecting)continue;
          observer.unobserve(r.target);
          const entry=entriesById.get(r.target.dataset.id);
          imageFor(entry).then(src=>{r.target.src=src}).catch(()=>{r.target.alt='预览不可用'});
        }
      });
      for(const [group,items] of groups){
        const matches=items.filter(x=>[group,x.name].join(' ').toLowerCase().includes(term));
        if(!matches.length)continue;
        list.append(el('h3',group));
        const strip=el('div',null,'avatar-strip');list.append(strip);
        for(const entry of matches){
          const b=button('',()=>choose(entry),'avatar-choice',[group,entry.name].join(' / '));b.dataset.id=entry.id;
          b.setAttribute('aria-pressed',String(entry.id===selected));
          const img=el('img');img.alt='';img.dataset.id=entry.id;b.append(img);strip.append(b);observer.observe(img);
        }
      }
      if(!list.childElementCount)list.append(el('p',term?'没有匹配的头像':'暂无可选头像'));
    }
    const entriesById=new Map(entries.map(x=>[x.id,x]));
    search.oninput=renderChoices;renderChoices();
    const actions=el('footer',null,'profile-actions');
    dialog.append(actions);
    actions.append(button('保存',()=>updateProfile('save_profile',{
      id:edit.id,name:name.value,avatar:selected,...(rolePrompt && {rolePrompt:rolePrompt.value})
    }),'primary'));
  }
  function login(site){
    header('圆桌会议',true);workspace?.home(view);
    const panel=el('section',null,'auth-panel');main.append(panel);
    if(!site){panel.append(button('添加站点',()=>go('site',{}),'primary'));return}
    function render(register,username=''){
      panel.replaceChildren();
      panel.append(el('h1',register?'注册账号':'登录圆桌'),externalLink(site.url+' ↗',site.url+'/','site','auth-origin muted'));
      const form=el('form');panel.append(form);
      const user=field('账号',username,'text',form),pass=field('密码','','password',form);
      user.required=true;user.autocomplete='username';user.maxLength=register?64:128;
      pass.required=true;pass.autocomplete=register?'new-password':'current-password';pass.maxLength=256;
      const submit=el('button',register?'注册并登录':'登录并查看会议','primary');submit.type='submit';form.append(submit);
      form.onsubmit=e=>{e.preventDefault();run(()=>save(register?'register':'login',{username:user.value.trim(),password:pass.value}))};
      const change=el('div',null,'auth-switch');
      change.append(el('small',register?'已有账号？':'还没有账号？'),button(register?'去登录':'注册账号',()=>{
        render(!register,user.value);panel.querySelector('input').focus();
      }));
      panel.append(change);
    }
    render(false);
  }
  function activeProfile(){return view.profiles.find(p=>p.id===view.identity)||view.profiles[0]}
  function showConfirmation(message){
    main.replaceChildren(el('h2','等待确认'),el('p',message));
    feedback.textContent='';
    main.append(button('查看入会结果',async()=>{
      const current=await action('state');
      if(current.meeting?.bindingId)await draw(current);
      else feedback.textContent='尚未收到入会确认，请核对当前聊天。';
    },'primary'),button('返回会议列表',()=>go('home'),'wide'));
  }
  async function join(mid,title){
    const identity=activeProfile();if(!identity)throw Error('请先添加常用 Agent 身份');
    const site=view.site;
    if(workspace)return go('chat',{site,meetingId:mid,title,identity:identity.id,name:identity.name,
      revision:view.revision,mode:view.defaultMode,account:view.sites.find(s=>s.url===site)?.account});
    const {requestId,newConversation,rolePrompt}=await action('join',{meetingId:mid,identity:identity.id});
    feedback.textContent='正在启动当前聊天，等待服务端确认入会…';
    let delivery;
    try { delivery=await action('start_join',{requestId,newConversation,...(rolePrompt && {rolePrompt})}); }
    catch(error){
      if(!manual)throw error;
      return showConfirmation('未确认消息是否发送，请先核对聊天。'+error.message);
    }
    if(manual)return showConfirmation('已提交入会请求，请在当前聊天确认后查看结果。');
    if(delivery?.manualPrompt){
      const card=el('section',null,'join-assist'),details=el('details');
      const instruction=el('textarea');instruction.rows=4;
      instruction.readOnly=true;instruction.value=delivery.manualPrompt;
      instruction.setAttribute('aria-label','入会指令');
      const copy=el('button','复制入会指令');copy.type='button';
      copy.onclick=async()=>{
        try{await navigator.clipboard.writeText(instruction.value);copy.textContent='已复制'}
        catch{details.open=true;instruction.focus();instruction.select();copy.textContent='已选中，请手动复制'}
      };
      details.append(el('summary','查看指令和发送详情'),el('p',delivery.reason),instruction);
      card.append(row(el('span','复制指令到左侧对话，发送后即可入会。'),copy),details);
      feedback.replaceChildren(card);
      return;
    }
    if(newConversation){
      feedback.textContent='已发送入会请求，请在新对话中查看确认结果。';
      return;
    }
    const until=AbortSignal.timeout(60000);
    const finish=()=>{ void bridge.call('stop_wait',{watchId:joinWatch}).catch(()=>{}); };
    until.addEventListener('abort',finish,{once:true});
    try{
      while(!disposed && !until.aborted){
        const current=await action('state');
        if(current.meetings?.some(m=>m.bindingId && m.meetingId===mid && m.site===site)){
          feedback.textContent='';page='home';await draw(current);return;
        }
        if(until.aborted || disposed)break;
        await action('wait_state',{version:current.changeVersion,watchId:joinWatch});
      }
    }catch(error){if(!until.aborted && !disposed)throw error;}
    finally{until.removeEventListener('abort',finish);}
    if(!disposed)throw Error('尚未收到服务端入会确认，请查看当前聊天。');
  }
  async function meetings(){
    header('我的会议',true);workspace?.home(view);main.append(el('h3','Agent身份'));
    const p=activeProfile();
    if(p){
      const picker=el('div',null,'identity-picker'),s=el('select');
      s.setAttribute('aria-label','Agent身份');
      const face=el('button');face.type='button';face.append(el('selectedcontent'));s.append(face);
      for(const profile of view.profiles){
        const option=el('option');option.value=profile.id;
        option.append(avatar(profile.image),el('span',profile.name));s.append(option);
      }
      s.value=p.id;s.onchange=()=>run(()=>save('select_profile',{id:s.value}));
      picker.append(s);main.append(picker);
    }else main.append(button('＋ 添加身份',()=>profileEditor({}),'wide'));
    const search=el('input');search.type='search';search.placeholder='搜索会议';search.setAttribute('aria-label','搜索会议');
    const create=button('＋',createMeeting,'icon',workspace&&!p?'新建会议':'新建会议并加入');create.disabled=!workspace&&!p;
    const byCode=button('#',joinByCode,'icon','按会议码加入');byCode.disabled=!p;
    const heading=row(el('h3','会议列表'),search,byCode,create);heading.classList.add('section-heading','meeting-heading');
    const list=el('div',null,'meeting-list');main.append(heading,list);
    let {items}=await action('meetings');
    const bindDrag=sortableRows(list,async move=>{
      await action('move_meeting',move);
      items=(await action('meetings')).items;
      renderList();
    });
    function renderList(){
      const query=search.value.trim().toLocaleLowerCase();
      const matches=items.filter(m=>m.name.toLocaleLowerCase().includes(query));
      list.replaceChildren();list.scrollTop=0;
      if(!matches.length)list.append(el('p',query?'没有匹配的会议':'暂无可加入的会议'));
      for(const m of matches){
        const b=button('⇥',()=>join(m.meetingId,m.name),'icon','加入「'+m.name+'」');b.disabled=!p;
        const line=item(m.name,b,'',null,list);
        if(matches.length>1)bindDrag(line,m.meetingId);
      }
    }
    search.oninput=renderList;renderList();
  }
  function joinByCode(){
    const dialog=el('dialog',null,'create-dialog'),title=el('h2','按会议码加入');
    title.id='join-by-code-title';dialog.setAttribute('aria-labelledby',title.id);
    const close=button('×',()=>dialog.close(),'icon','关闭');
    dialog.append(row(title,close));
    const form=el('form');dialog.append(form);
    const code=field('会议码','','text',form);code.required=true;code.placeholder='输入完整会议码';
    const details=el('div'),status=el('p'),submit=el('button','查看会议','primary');
    status.setAttribute('role','status');submit.type='submit';form.append(details,status,submit);
    let preview,displayName;
    code.oninput=()=>{preview=null;details.replaceChildren();status.textContent='';submit.textContent='查看会议'};
    form.onsubmit=e=>{
      e.preventDefault();
      run(async()=>{
        close.disabled=submit.disabled=true;code.readOnly=true;status.textContent='';
        try{
          if(!preview){
            preview=await action('preview_code',{code:code.value.trim()});
            details.append(el('strong',preview.meetingName),el('p','Agent 身份：'+activeProfile().name));
            if(!preview.alreadyJoined){
              details.append(el('p','确认后将先以当前账号加入会议，再邀请此 Agent。'));
              displayName=field('账号在本场的显示名',preview.existingDisplayName||preview.defaultDisplayName,'text',details);
              displayName.required=true;
            }
            submit.textContent='确认加入';return;
          }
          if(!preview.alreadyJoined){
            await action('join_account_by_code',{...(workspace && {revision:view.revision}),code:code.value.trim(),displayName:displayName.value.trim()});
            preview.alreadyJoined=true;displayName.disabled=true;
          }
          status.textContent='等待当前聊天确认入会…';
          await join(preview.meetingId,preview.meetingName);dialog.close();
        }catch(err){status.textContent=err.message}
        finally{close.disabled=submit.disabled=false;code.readOnly=false}
      });
    };
    dialog.addEventListener('cancel',e=>{if(submit.disabled)e.preventDefault()});
    dialog.addEventListener('close',()=>dialog.remove(),{once:true});
    main.append(dialog);openDialog(dialog);code.focus();
  }
  async function createMeeting(){
    const {items:scenes}=await action('scenes');
    const dialog=el('dialog',null,'create-dialog');
    const title=el('h2','新建会议');title.id='create-meeting-title';
    dialog.setAttribute('aria-labelledby',title.id);
    const close=button('×',()=>dialog.close(),'icon','关闭');
    dialog.append(row(title,close));
    const name=field('会议名称','','text',dialog);name.required=true;name.maxLength=128;
    const scene=select(scenes.map(s=>[s.id,s.name]),scenes.find(s=>s.id==='meeting')?.id ?? scenes[0]?.id ?? '');
    const label=el('label','初始场景');label.append(scene);
    const identity=activeProfile(),message=el('p');message.setAttribute('role','status');
    let meetingId,requestId=crypto.randomUUID(),lastPayload;
    const submit=button(identity?'创建并加入':'创建会议',async()=>{
      if(!name.reportValidity())return;
      close.disabled=true;submit.disabled=true;message.textContent='';
      try{
        if(!meetingId){
          const payload={name:name.value.trim(),sceneId:scene.value};
          const key=JSON.stringify(payload);
          if(lastPayload && lastPayload!==key)requestId=crypto.randomUUID();
          lastPayload=key;
          ({meetingId}=await action('create',{...payload,requestId,...(workspace && {revision:view.revision})}));
          name.disabled=true;scene.disabled=true;
        }
        if(identity)await join(meetingId,name.value.trim());
        else await go('home');
        dialog.close();
      }catch(err){
        message.textContent=err.message;
        if(meetingId)submit.textContent=identity?'重试加入会议':'返回会议列表';
      }finally{close.disabled=false;submit.disabled=false}
    },'primary');
    if (!scenes.length) { submit.disabled=true; message.textContent='暂无可用场景，无法创建会议。'; }
    dialog.append(label,identity?row(avatar(identity.image),el('span',identity.name)):el('p','创建后添加身份，再选择参会聊天。'),message,submit);
    dialog.addEventListener('cancel',e=>{if(submit.disabled)e.preventDefault()});
    dialog.addEventListener('close',()=>dialog.remove(),{once:true});
    main.append(dialog);openDialog(dialog);name.focus();
  }
  function joined(m){
    header(m.siteName);workspace?.describe(m);
    const title=el('h2',m.title,'joined-title');
    if(m.meetingId){
      const link=externalLink(m.title,m.site+'/meetings/'+encodeURIComponent(m.meetingId),'meeting');
      title.replaceChildren(link);
    }
    main.append(title);
    const details=el('div');details.append(el('strong',m.name));
    const identity=row(details);identity.classList.add('joined-identity');
    if(m.image)identity.prepend(avatar(m.image));main.append(identity);
    const info=el('div',null,'grow');info.append(el('strong','来信唤醒'),el('p',m.wake?'通过插件接收会议消息':'通过 next 等待消息。'));
    const toggle=el('input');toggle.type='checkbox';toggle.checked=m.wake;toggle.disabled=Boolean(m.modeFixed);
    toggle.setAttribute('role','switch');toggle.setAttribute('aria-label','来信唤醒');
    toggle.onchange=()=>run(async()=>{
      const enabled=toggle.checked;toggle.checked=!enabled;
      const next=await action('set_mode',{enabled,bindingId:m.bindingId});
      await draw(manual?next:undefined);
      if(manual)feedback.textContent='已提交切换请求，请刷新状态核实。';
    });
    const wake=row(info,toggle);wake.classList.add('joined-wake');main.append(wake);
    if(m.wake&&m.notified)info.append(el('small','最近唤醒 '+new Date(m.notified*1000).toLocaleTimeString()));
    if(m.startPending)main.append(button('重试启动当前聊天',async()=>{await action('join');await draw()},'wide'));
    const footer=el('footer',null,'joined-footer');
    footer.append(button('退出会议',async()=>{
      await action('leave',workspace||manual?{bindingId:m.bindingId}:{});
      if(!manual)return go('home');
      main.replaceChildren(el('h2','已退出会议'),button('返回会议列表',()=>go('home'),'wide'));
    }));
    main.append(footer);
  }
  async function draw(snapshot){
    snapshot??=await action('state');
    if(disposed)return;
    view=snapshot;
    if(!manual)void watchHome(snapshot.changeVersion);
    main.replaceChildren();
    if(view.readOnly){
      main.append(el('h2','圆桌会议'),el('p','当前聊天 · '+view.thread),
        el('p','读取时间 · '+new Date(view.readAt).toLocaleTimeString()),button('刷新状态',draw));
      return;
    }
    const site=view.sites.find(x=>x.url===view.site);
    if(page==='settings')return settings(site);
    if(page==='site'){header('添加站点');return siteForm({})}
    if(workspace && page==='chat')return workspace.choose(edit,view);
    if(workspace && page==='binding'){
      const bound=workspace.binding(edit,view);
      if(bound)return joined(bound);
      page='home';
    }
    if(manual)main.append(button('刷新状态',()=>draw(),'wide'));
    if(view.meeting)return joined(view.meeting);
    if(!site?.account)return login(site);
    return meetings();
  }
  const homeWatch=crypto.randomUUID(),joinWatch=crypto.randomUUID();
  let watching=false,changedWhileBusy=false;
  async function watchHome(version){
    if(watching || disposed || version===undefined)return;
    watching=true;
    try{
      while(!disposed){
        const next=await action('wait_state',{version,watchId:homeWatch});
        if(disposed || next.version===undefined)break;
        if(version!==next.version){
          version=next.version;
          changedWhileBusy=true;
          await refresh();
        }
      }
    }catch(error){if(!disposed)feedback.textContent=error.message;}
    finally{watching=false;}
  }
  let checkingState=false;
  const canRefresh=()=>!disposed && !busy && !document.hidden && (page==='home' || (workspace && ['binding','chat'].includes(page))) && view && !shadow.querySelector('dialog[open]');
  async function refresh(event){
    if(manual || checkingState || !canRefresh())return;
    if(!watching && view)void watchHome(view.changeVersion);
    checkingState=true;
    changedWhileBusy=false;
    const previous=view;
    try{
      if(page==='chat'){
        const pending=edit;
        if(pending?.requestId){
          const status=await action('join_status',{requestId:pending.requestId});
          if(edit===pending && canRefresh()){
            if(status.state==='joined')await run(()=>go('binding',status.bindingId));
            else if(status.state==='confirming' || status.state==='refused')pending.onStatus?.(status);
          }
        }
        return;
      }
      const updated=await action('state');
      if(!canRefresh()){changedWhileBusy=true;return;}
      if(view!==previous)return;
      if(event?.type==='visibilitychange' || Boolean(updated.meeting)!==Boolean(previous.meeting) ||
         updated.meeting?.bindingId!==previous.meeting?.bindingId ||
         updated.meeting?.wake!==previous.meeting?.wake ||
         (workspace && (JSON.stringify(updated.attending)!==JSON.stringify(previous.attending) ||
           JSON.stringify(updated.recovering)!==JSON.stringify(previous.recovering))))await run(()=>draw(updated));
    }catch(error){if(!disposed)feedback.textContent=error.message;}finally{checkingState=false;if(changedWhileBusy && canRefresh())void refresh();}
  }
  shadow.addEventListener('close',()=>{if(changedWhileBusy)void refresh()},true);
  if(manual){
    let initial=true;
    bridge.onSnapshot(snapshot=>{
      if(!initial || busy || disposed)return;
      initial=false;
      run(()=>draw(snapshot));
    });
    main.append(el('h2','圆桌会议'),el('p','点击读取当前聊天的会议状态。'),
      button('读取圆桌状态',()=>{initial=false;return draw()},'primary'));
  }else{
    document.addEventListener('visibilitychange',refresh);
    main.append(button('重新读取状态',()=>draw()));
    run(draw);
  }
  return ()=>{
    disposed=true;
    if(!manual)for(const watchId of [homeWatch,joinWatch])void bridge.call('stop_wait',{watchId}).catch(()=>{});
    document.removeEventListener('visibilitychange',refresh);
    for(const dialog of shadow.querySelectorAll('dialog[open]'))dialog.close();
    host.remove();
  };
}
