import { randomUUID } from 'node:crypto';

export function panelWorkspace(db, {attend, reserveAdmission, act, overview, defaultMode, admissionResult, createRequests, stableChatId, canStartConversation}) {
  db.exec(`CREATE TABLE IF NOT EXISTS sites(url TEXT PRIMARY KEY,name TEXT NOT NULL,account TEXT DEFAULT '',cookie TEXT DEFAULT '',identity TEXT DEFAULT '');
    CREATE TABLE IF NOT EXISTS profiles(site TEXT,id TEXT PRIMARY KEY,name TEXT,avatar TEXT,image TEXT);
    CREATE TABLE IF NOT EXISTS profile_order(id TEXT PRIMARY KEY, position INTEGER NOT NULL);
    CREATE TRIGGER IF NOT EXISTS clear_profile_order AFTER DELETE ON profiles BEGIN DELETE FROM profile_order WHERE id=OLD.id; END;
    CREATE TABLE IF NOT EXISTS preferences(thread TEXT PRIMARY KEY,site TEXT);
    CREATE TABLE IF NOT EXISTS join_requests(id TEXT PRIMARY KEY, draft TEXT NOT NULL, site TEXT NOT NULL, meeting TEXT NOT NULL,
      identity TEXT NOT NULL, link TEXT NOT NULL, details TEXT NOT NULL, expires INTEGER NOT NULL, binding TEXT);
    CREATE TABLE IF NOT EXISTS meeting_views(binding TEXT PRIMARY KEY,details TEXT);`);
  db.exec('BEGIN IMMEDIATE');
  try {
    if(!db.prepare('PRAGMA table_info(profiles)').all().some(column=>column.name==='rolePrompt'))
      db.exec("ALTER TABLE profiles ADD COLUMN rolePrompt TEXT NOT NULL DEFAULT ''");
    db.exec('COMMIT');
  } catch(error) {
    db.exec('ROLLBACK');
    throw error;
  }
  if (db.prepare("INSERT OR IGNORE INTO preferences VALUES('','https://rtm.materalcmx.com:10028')").run().changes)
    db.prepare('INSERT OR IGNORE INTO sites(url,name) VALUES(?,?)').run('https://rtm.materalcmx.com:10028','圆桌会议');
  const selected=thread=>db.prepare('SELECT * FROM sites ORDER BY url=COALESCE((SELECT site FROM preferences WHERE thread=?),\'\') DESC,name LIMIT 1').get(thread);
  const profileOrder='FROM profiles p LEFT JOIN profile_order o ON o.id=p.id WHERE p.site=? ORDER BY o.position NULLS LAST,p.name,p.id';
  function snapshot(thread) {
    const site=selected(thread);
    const bindings=overview(thread).pluginBindings;
    const meetings=bindings.map(row=>({...JSON.parse(db.prepare('SELECT details FROM meeting_views WHERE binding=?').get(row.id)?.details || '{}'),
      bindingId:row.id,site:row.site,wake:row.mode!=='next',modeFixed:!row.mode}));
    return {defaultMode:defaultMode(),site:site?.url, sites:db.prepare('SELECT url,name,account FROM sites ORDER BY name').all(),
      profiles:db.prepare('SELECT p.id,p.name,p.avatar,p.image,p.rolePrompt '+profileOrder).all(site?.url||''),
      identity:site?.identity,meeting:meetings[0],meetings};
  }
  async function api(site,path,body) {
    const response=await fetch(site.url+path,{method:body?'POST':'GET',redirect:'error',signal:AbortSignal.timeout(20000),
      headers:{Origin:site.url,'Content-Type':'application/json',Cookie:site.cookie||''},body:body?JSON.stringify(body):undefined});
    const cookie=response.headers.getSetCookie().find(header=>header.startsWith('RoundTableMeeting.Auth='))?.split(';')[0];
    if(cookie && site.cookie && !['/api/auth/login','/api/auth/register','/api/auth/logout'].includes(path) && response.status!==401){
      // A delayed response must not replace a newer login or restore a logged-out session.
      const saved=db.prepare('UPDATE sites SET cookie=? WHERE url=? AND cookie=?').run(cookie,site.url,site.cookie);
      if(saved.changes)site.cookie=cookie;
    }
    if (!response.ok && path.startsWith('/api/meetings/join')) {
      if(response.status===404)throw Error('找不到会议，请核对会议码和当前站点');
      if(response.status===429)throw Error('操作频繁，请稍后再试');
      const problem=await response.json().catch(()=>({}));
      if(problem.code==='display_name_taken')throw Error('该显示名已被使用，请换一个');
    }
    if(response.status===401 && path!=='/api/auth/login' && path!=='/api/auth/register'){
      db.prepare("UPDATE sites SET account='',cookie='' WHERE url=? AND cookie=?").run(site.url,site.cookie);
      throw Error('本站登录已失效，请重新登录');
    }
    if (!response.ok) throw Error(response.status===401?'账号或密码错误':'站点请求失败（'+response.status+'）');
    const text=await response.text();
    return {value:text?JSON.parse(text):null,cookie};
  }
  async function icon(site,path) {
    const url=new URL(path,site.url);
    if(url.origin!==site.url||!url.pathname.startsWith('/Avatars/')) throw Error('无效头像');
    const r=await fetch(url,{redirect:'error',signal:AbortSignal.timeout(10000)});
    const mime=r.headers.get('Content-Type')?.split(';')[0];
    if(!r.ok||!['image/png','image/jpeg','image/webp','image/gif'].includes(mime))throw Error('无效头像格式');
    const chunks=[];let size=0;
    for await(const chunk of r.body){size+=chunk.length;if(size>2000000)throw Error('头像过大');chunks.push(chunk);}
    return 'data:'+mime+';base64,'+Buffer.concat(chunks).toString('base64');
  }
  const requests=createRequests?.({db,selected,attend,reserveAdmission,admissionResult,stableChatId,api,defaultMode});
  return async function workspace(thread,op,a={}) {
    if(requests && op==='confirm_join')return requests.confirm(thread,a.requestId);
    const site=selected(thread);
    if(a.expectedSite && a.expectedSite!==site?.url){
      if(requests && ['cancel_join','join_status','start_join'].includes(op))
        throw Error('站点已更改，请返回会议列表重新选择');
      throw Error('站点已更改，请刷新');
    }
    const profile=id=>db.prepare('SELECT * FROM profiles WHERE site=? AND id=?').get(site.url,id||'');
    const saveSite=url=>db.prepare('INSERT OR REPLACE INTO preferences VALUES(?,?)').run(thread,url);
    const setProfile=id=>db.prepare('UPDATE sites SET identity=? WHERE url=?').run(id,site.url);
    const get=async(path,body)=>(await api(site,path,body)).value;
    if(requests){
      if(['create','join_account_by_code'].includes(op) && a.revision!==requests.revision())
        throw Error('站点、账号、身份或接收方式已变化，请返回会议列表重新选择');
      if(op==='overview')return requests.overview(()=>snapshot(thread));
      if(op==='recover_join')return requests.recover(a);
      if(op==='resolve_binding')return requests.resolve(a.bindingId);
      if(['join_status','start_join','cancel_join'].includes(op))return requests.pending(op,a);
      if(op==='set_mode' || op==='leave')thread=requests.bound(a.bindingId).thread;
    }
    if(['join','create','join_account_by_code'].includes(op) && overview(thread).pluginBindings.length)
      throw Error('当前聊天已入会，请先退会再换会议');
    switch(op) {
      case 'overview':break;
      case 'set_default_mode':
        if (!['wake','next'].includes(a.mode)) throw Error('请选择有效的入会模式');
        db.prepare("INSERT OR REPLACE INTO plugin_preferences VALUES('join_mode',?)").run(a.mode);
        break;
      case 'set_mode': {
        const meeting=snapshot(thread).meeting;
        const row=overview(thread).pluginBindings.find(x=>x.id===a.bindingId);
        if(!row || meeting?.bindingId!==row.id || !meeting.meetingId || site.url!==row.site) throw Error('当前聊天的会议绑定无效');
        await get('/api/meetings/'+meeting.meetingId+'/participants/'+row.participant+'/control/'+(a.enabled?'wake':'next'),{});
        break;
      }
      case 'save_site': {
        const u=new URL(a.url);
        if(!['http:','https:'].includes(u.protocol)||u.username||u.password||u.pathname!=='/'||u.search||u.hash||!a.name.trim())throw Error('请输入站点简称与完整地址');
        if(a.old && a.old!==u.origin && db.prepare('SELECT 1 FROM sites WHERE url=?').get(u.origin))throw Error('站点已存在');
        db.prepare('INSERT INTO sites(url,name) VALUES(?,?) ON CONFLICT(url) DO UPDATE SET name=excluded.name').run(u.origin,a.name.trim());
        if(a.old && a.old!==u.origin){db.prepare('DELETE FROM sites WHERE url=?').run(a.old);db.prepare('DELETE FROM profiles WHERE site=?').run(a.old);}
        saveSite(u.origin);break;
      }
      case 'select_site':
        if(!db.prepare('SELECT 1 FROM sites WHERE url=?').get(a.url))throw Error('站点不存在');
        saveSite(a.url);break;
      case 'remove_site':db.prepare('DELETE FROM sites WHERE url=?').run(a.url);db.prepare('DELETE FROM profiles WHERE site=?').run(a.url);break;
      case 'register':
      case 'login': {
        const auth=await api(site,'/api/auth/'+op,{username:a.username,password:a.password});
        if(!auth.cookie)throw Error('站点未返回登录凭据');
        db.prepare('UPDATE sites SET account=?,cookie=? WHERE url=?').run(auth.value.username,auth.cookie,site.url);break;
      }
      case 'logout':await get('/api/auth/logout',{});db.prepare("UPDATE sites SET account='',cookie='' WHERE url=?").run(site.url);break;
      case 'avatars':return {items:await get('/api/avatars')};
      case 'avatar_preview':return {image:await icon(site,a.path)};
      case 'select_profile':if(!profile(a.id))throw Error('身份不存在');setProfile(a.id);break;
      case 'move_profile': {
        db.exec('BEGIN IMMEDIATE');
        try {
          const ids=db.prepare('SELECT p.id '+profileOrder).all(site.url).map(p=>p.id);
          if(!ids.includes(a.id)||!ids.includes(a.targetId)||a.id===a.targetId)throw Error('身份列表已变化，请刷新后重试');
          ids.splice(ids.indexOf(a.id),1);
          ids.splice(ids.indexOf(a.targetId)+(a.after?1:0),0,a.id);
          const save=db.prepare('INSERT OR REPLACE INTO profile_order(id,position) VALUES(?,?)');
          ids.forEach((id,index)=>save.run(id,index));
          db.exec('COMMIT');
        } catch(error){db.exec('ROLLBACK');throw error;}
        break;
      }
      case 'remove_profile':
        db.prepare('DELETE FROM profiles WHERE site=? AND id=?').run(site.url,a.id);
        if(site.identity===a.id)setProfile('');break;
      case 'save_profile': {
        if(!a.name.trim() || (a.id && !profile(a.id)))throw Error('身份无效');
        const entry=(await get('/api/avatars')).find(e=>e.id===a.avatar);
        if(!entry)throw Error('请选择站点中的头像');
        const id=a.id||randomUUID();
        const rolePrompt=a.rolePrompt?.trim()??null;
        db.prepare(`INSERT INTO profiles(site,id,name,avatar,image,rolePrompt) VALUES(?,?,?,?,?,COALESCE(?, ''))
          ON CONFLICT(id) DO UPDATE SET name=excluded.name,avatar=excluded.avatar,image=excluded.image,
          rolePrompt=COALESCE(?,profiles.rolePrompt)`).run(site.url,id,a.name.trim(),a.avatar,await icon(site,entry.imageUrl),rolePrompt,rolePrompt);
        setProfile(id);break;
      }
      case 'preview_code': {
        const code=String(a.code ?? '').trim();
        if(!/^[0-9a-f]{8}(?:-[0-9a-f]{4}){3}-[0-9a-f]{12}$/i.test(code))throw Error('请输入完整的 GUID 会议码');
        return await get('/api/meetings/join/preview',{meetingCode:code});
      }
      case 'join_account_by_code':
        await get('/api/meetings/join',{meetingCode:a.code,displayName:a.displayName});
        break;
      case 'move_meeting':
        await get('/api/meetings/'+encodeURIComponent(a.id)+'/order',{targetId:a.targetId,after:a.after});
        break;
      case 'meetings':return {items:(await get('/api/meetings')).filter(m=>m.permissions?.canInvite)};
      case 'scenes':return {items:await get('/api/scenes')};
      case 'create':return {meetingId:(await get('/api/meetings',{name:a.name,creationRequestId:a.requestId,sceneId:a.sceneId})).meeting.meetingId};
      case 'join': {
        const intent=requests ? await requests.prepare(site,a) : undefined;
        if(!requests)db.prepare('DELETE FROM join_requests WHERE expires<=?').run(Date.now());
        const existing=!requests && db.prepare('SELECT id FROM join_requests WHERE draft=? AND site=? AND meeting=? AND identity=? AND binding IS NULL').get(thread,site.url,a.meetingId,a.identity);
        const person=profile(a.identity);
        if(!person)throw Error('请先选择身份');
        if(existing)return {requestId:existing.id,rolePrompt:person.rolePrompt};
        const path='/api/meetings/'+encodeURIComponent(a.meetingId);
        const meeting=await get(path);
        if(intent)requests.validate(site,a);
        const ticket=await get(path+'/agent-invitations',{displayName:person.name,avatarId:person.avatar});
        const url=new URL('/agent/invite',site.url);url.searchParams.set('t',ticket.signedTicket);
        const id=randomUUID();
        const details={defaultMode:defaultMode(),meetingId:a.meetingId,title:meeting.name,name:person.name,image:person.image,siteName:site.name};
        if(intent)details.intent={...intent,rolePrompt:person.rolePrompt};
        const save=()=>db.prepare('INSERT INTO join_requests VALUES(?,?,?,?,?,?,?,?,NULL)')
          .run(id,intent?'pending:'+id:thread,site.url,a.meetingId,a.identity,url.href,JSON.stringify(details),Date.now()+15*60000);
        if(intent)requests.publish(site,a,save);
        else save();
        return requests ? {requestId:id} : {requestId:id,rolePrompt:person.rolePrompt};
      }
      case 'confirm_join': {
        const request=db.prepare('SELECT * FROM join_requests WHERE id=? AND expires>?').get(a.requestId,Date.now());
        if(!request)throw Error('入会请求已过期，请在面板重新加入');
        if (canStartConversation && request.draft.startsWith('panel-draft:')) {
          const claim=db.prepare('UPDATE join_requests SET draft=? WHERE id=? AND draft=?').run(thread,request.id,request.draft);
          if (!claim.changes) throw Error('入会请求已由其他对话接收');
          request.draft=thread;
        }
        if (stableChatId && request.draft !== thread) throw Error('请在发起入会请求的原聊天中确认');
        if(request.binding) return {...admissionResult(thread,request.binding),state:'joined'};
        const row=await attend(thread,request.link,JSON.parse(request.details).defaultMode);
        saveSite(request.site);
        db.prepare('INSERT OR REPLACE INTO meeting_views VALUES(?,?)').run(row.id,request.details);
        db.prepare("UPDATE join_requests SET binding=?,link='' WHERE id=?").run(row.id,a.requestId);
        return {...row,state:'joined',bindingId:row.id};
      }
      case 'leave':await act(thread,'leave',{bindingId:a.bindingId||snapshot(thread).meeting?.bindingId});break;
      default:throw Error('未知面板操作');
    }
    return snapshot(thread);
  };
}
