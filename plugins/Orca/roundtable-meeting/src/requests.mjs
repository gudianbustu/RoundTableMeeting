function atomic(db,fn){
  db.exec('BEGIN IMMEDIATE');
  try { const value=fn();db.exec('COMMIT');return value; }
  catch(error){db.exec('ROLLBACK');throw error}
}

// The workspace provides the read-only result builder for this plugin database.
// A late join response must stop before the shared flow sends plugin-control.
const admissionReaders=new WeakMap();
class LateJoin extends Error {
  constructor(result){super('入会已确认');this.result=result}
}
function readCommittedJoin(db,row,room,participantId,requestId=null){
  return atomic(db,()=>{
    const current=db.prepare(`SELECT b.room,b.participant,r.id AS requestId
      FROM bindings b JOIN binding_modes m ON m.binding=b.id
      LEFT JOIN join_requests r ON r.binding=b.id
      WHERE b.id=? AND b.thread=? AND b.site=? AND b.invitation=?
        AND m.mode IN ('wake','next')
        AND (r.id IS NULL OR (r.draft=b.thread AND r.site=b.site AND r.link=''))`)
      .get(row.id,row.thread,row.site,row.invitation);
    if(!current || current.requestId!==requestId || current.room!==room || current.participant!==participantId)
      throw Error('入会状态已变化，请核对原聊天');
    return admissionReaders.get(db)(row.thread,row.id);
  });
}

// A direct invite is owned by its MCP thread, independently of panel login.
// Keep only the invitation digest in bindings. The caller supplies the link on retry.
export async function attendDirect({db,thread,link,mode,reserveAdmission,finishAdmission}){
  const retry='入会未完成，请在原聊天使用同一完整私密邀请重试 meeting_attend';
  const {row,pending}=atomic(db,()=>{
    const current=db.prepare(`SELECT b.id FROM bindings b JOIN orca_direct d ON d.binding=b.id
      WHERE b.thread=? AND b.room IS NULL`).get(thread);
    const row=reserveAdmission(thread,link,current?.id);
    const invitation=new URL('/agent/invite',row.site);
    invitation.searchParams.set('t',new URL(link).searchParams.get('t'));
    if(db.prepare('SELECT 1 FROM join_requests WHERE binding=? OR (site=? AND link=?)')
      .get(row.id,row.site,invitation.href))throw Error('请在原聊天使用面板请求确认入会');
    if(row.room)return {row};
    db.prepare(`INSERT INTO orca_direct(binding,mode) VALUES(?,?)
      ON CONFLICT(binding) DO UPDATE SET unrefused=unrefused+1 WHERE room IS NULL`).run(row.id,mode);
    return {row,pending:db.prepare('SELECT * FROM orca_direct WHERE binding=?').get(row.id)};
  });
  if(!pending)return finishAdmission(row,link,mode);

  const release=(room)=>atomic(db,()=>{
    // A rejection settles only its own join. A lost or interrupted one still counts.
    if(room===null && db.prepare(`UPDATE orca_direct SET unrefused=unrefused-1
      WHERE binding=? AND room IS NULL AND unrefused>1`).run(row.id).changes)return false;
    const removed=db.prepare(`DELETE FROM bindings WHERE id=? AND thread=? AND site=? AND invitation=?
      AND room IS NULL AND EXISTS (SELECT 1 FROM orca_direct d WHERE d.binding=bindings.id
        AND d.room IS ? AND (d.room IS NOT NULL OR d.unrefused=1))`)
      .run(row.id,thread,row.site,row.invitation,room);
    if(!removed.changes)return false;
    db.prepare('DELETE FROM orca_direct WHERE binding=?').run(row.id);
    return true;
  });
  let expired=false,refused=false;
  try{
    return await finishAdmission(row,link,pending.mode,{
      accepted:pending.room ? {room:pending.room,participantId:pending.participant} : undefined,
      checkpoint({room,participantId}){
        if(!room || !participantId)throw Error(retry);
        const saved=db.prepare(`UPDATE orca_direct SET room=?,participant=?
          WHERE binding=? AND (room IS NULL OR (room=? AND participant=?))`)
          .run(room,participantId,row.id,room,participantId);
        if(!saved.changes)throw new LateJoin(readCommittedJoin(db,row,room,participantId));
      },
      refuse(){refused=release(null)},
      expire(room){expired=release(room);return expired},
      record(binding,room){
        // Runs inside the binding commit. A stale response must roll back both writes.
        if(!db.prepare('DELETE FROM orca_direct WHERE binding=? AND room=?').run(binding,room).changes)
          throw Error('入会状态已变化，请核对原聊天');
      }
    });
  }catch(error){
    if(error instanceof LateJoin)return error.result;
    if(expired)throw Error('参会凭据已失效，请使用有效的完整私密邀请重新加入');
    if(refused)throw Error('服务器拒绝入会，请核对私密邀请后重新加入');
    if(db.prepare('SELECT 1 FROM orca_direct WHERE binding=?').get(row.id))throw Error(retry);
    throw Error('入会状态已变化，请核对原聊天');
  }
}

// Only MCP can claim a request. A panel may recover an occupied admission
// for the selected account, but never enumerate other chats' pending drafts.
export function createRequests({db,selected,attend,reserveAdmission,admissionResult,stableChatId,api,defaultMode,requireChat,deliver}) {
  admissionReaders.set(db,admissionResult);
  const panelSite=()=>selected('');
  const pendingDraft=id=>'pending:'+id;
  const transaction=fn=>atomic(db,fn);
  db.exec(`CREATE TABLE IF NOT EXISTS orca_direct(
    binding TEXT PRIMARY KEY,mode TEXT NOT NULL,room TEXT,participant TEXT,unrefused INTEGER NOT NULL DEFAULT 1
  )`);
  // Snapshot versions survive process boundaries and detect A → B → A.
  // Cookie renewal and display-only profile ordering do not rotate a version.
  db.exec(`CREATE TABLE IF NOT EXISTS orca_selection(id INTEGER PRIMARY KEY,revision TEXT NOT NULL);
    INSERT OR IGNORE INTO orca_selection VALUES(1,hex(randomblob(16)));`);
  const changes={
    preference:"INSERT ON preferences WHEN NEW.thread=''",
    site:"UPDATE OF name,identity,account ON sites WHEN OLD.name<>NEW.name OR OLD.identity<>NEW.identity OR OLD.account<>NEW.account",
    removal:"DELETE ON sites",
    profile:"UPDATE ON profiles",
    deletion:"DELETE ON profiles",
    addition:"INSERT ON profiles",
    mode:"INSERT ON plugin_preferences WHEN NEW.key='join_mode'"
  };
  for(const [name,event] of Object.entries(changes)) {
    db.exec(`CREATE TRIGGER IF NOT EXISTS orca_selection_${name} AFTER ${event}
      BEGIN UPDATE orca_selection SET revision=hex(randomblob(16)) WHERE id=1; END;`);
  }
  const revision=()=>db.prepare('SELECT revision FROM orca_selection WHERE id=1').get().revision;
  function validate(site,a) {
    const current=panelSite();
    const person=db.prepare('SELECT name FROM profiles WHERE site=? AND id=?').get(site?.url||'',a.identity||'');
    if(!site?.account || !a.meetingId || !person || a.expectedSite!==site.url || current?.url!==site.url ||
       current.account!==a.account || person.name!==a.name || defaultMode()!==a.mode || a.revision!==revision())
      throw Error('站点、账号、身份或接收方式已变化，请返回会议列表重新选择');
  }
  async function prepare(site,a) {
    validate(site,a);
    if(a.kind==='target')await requireChat(a.target);
    else if(a.kind!=='claim' || a.target!==undefined)throw Error('请选择指定聊天或主动认领');
    validate(site,a);
    db.prepare('DELETE FROM join_requests WHERE expires<=? AND binding IS NULL').run(Date.now());
    return {kind:a.kind,target:a.target,account:site.account,revision:a.revision};
  }
  function publish(site,a,save) {
    transaction(()=>{validate(site,a);save()});
  }

  function read(id) {
    if(typeof id!=='string' || !id)throw Error('请提供面板生成的完整 requestId');
    const request=db.prepare('SELECT * FROM join_requests WHERE id=?').get(id);
    if(!request || (!request.binding && request.expires<=Date.now()))
      throw Error('入会请求已取消、过期或结束，请在面板重新加入');
    const {intent,...details}=JSON.parse(request.details);
    const site=panelSite();
    if(!intent || !['target','claim'].includes(intent.kind) || !site?.account ||
       site.url!==request.site || intent.account!==site.account || details.meetingId!==request.meeting)
      throw Error('站点、账号或请求无效，请重新加入');
    const reservation=request.binding && db.prepare('SELECT * FROM bindings WHERE id=? AND site=? AND thread=?')
      .get(request.binding,request.site,request.draft);
    if(request.binding && !reservation)throw Error('该入会请求已结束');
    if(!reservation && intent.revision!==revision())throw Error('选择已变化，请重新选择');
    if(!reservation?.room && new URL(request.link).origin!==site.url)throw Error('邀请站点不符');
    return {request,intent,details,reservation};
  }
  function owner(id,thread) {
    const data=read(id);
    const {request,intent}=data;
    if(!stableChatId || !thread || thread.startsWith('pending:') ||
       (intent.kind==='target' && intent.target!==thread) ||
       (request.draft!==pendingDraft(id) && request.draft!==thread))
      throw Error('仅指定聊天或已认领的原聊天可以确认');
    return data;
  }
  const updateIntent=(id,intent)=>db.prepare("UPDATE join_requests SET details=json_set(details,'$.intent',json(?)) WHERE id=?")
    .run(JSON.stringify(intent),id);

  async function confirm(thread,id) {
    owner(id,thread);
    await requireChat(thread);
    const {request,intent,details,reservation}=transaction(()=>{
      const data=owner(id,thread);
      if(!data.reservation){
        if(db.prepare('SELECT 1 FROM bindings WHERE thread=?').get(thread))
          throw Error('当前聊天已入会或正在入会，请先核对原绑定');
        data.reservation=reserveAdmission(thread,data.request.link);
        const claim=db.prepare('UPDATE join_requests SET draft=?,binding=? WHERE id=? AND draft=? AND expires>?')
          .run(thread,data.reservation.id,id,pendingDraft(id),Date.now());
        if(!claim.changes)throw Error('该请求已失效或由其他聊天认领，请重新选择');
      }
      if(!data.reservation.room && !data.intent.accepted)
        updateIntent(id,{...data.intent,unrefused:(data.intent.unrefused??0)+1});
      return data;
    });
    const row=reservation.room ? admissionResult(thread,reservation.id) :
      await attend(thread,request.link,details.defaultMode,{
        bindingId:reservation.id,accepted:intent.accepted,
        checkpoint({room,participantId}){
          // Private mode-confirmation checkpoint, never included in a panel view.
          if(!room || !participantId)throw Error('准入结果不完整，请在原聊天恢复');
          const saved=db.prepare(`UPDATE join_requests SET details=json_set(details,'$.intent.accepted',json(?))
            WHERE id=? AND binding=? AND link<>'' AND (json_type(details,'$.intent.accepted') IS NULL
              OR (json_extract(details,'$.intent.accepted.room')=? AND json_extract(details,'$.intent.accepted.participantId')=?))`)
            .run(JSON.stringify({room,participantId}),id,reservation.id,room,participantId);
          if(!saved.changes)throw new LateJoin(readCommittedJoin(db,reservation,room,participantId,id));
        },
        refuse(){
          transaction(()=>{
            const current=db.prepare(`SELECT details FROM join_requests
              WHERE id=? AND binding=? AND draft=? AND site=? AND link<>''`)
              .get(id,reservation.id,thread,request.site);
            if(!current)return;
            const previous=JSON.parse(current.details).intent;
            if(previous.accepted || !previous.unrefused)return;
            if(--previous.unrefused){
              updateIntent(id,previous);
              return;
            }
            const removed=db.prepare(`DELETE FROM bindings WHERE id=? AND thread=? AND site=?
              AND invitation=? AND room IS NULL`).run(reservation.id,thread,request.site,reservation.invitation);
            if(!removed.changes)return;
            db.prepare('UPDATE join_requests SET draft=?,binding=NULL WHERE id=?').run(pendingDraft(id),id);
            updateIntent(id,{...previous,kind:'target',target:thread,refused:true});
          });
        },
        expire(room){
          return transaction(()=>{
            const removed=db.prepare(`DELETE FROM join_requests
              WHERE id=? AND draft=? AND binding=? AND site=? AND link<>''
              AND json_extract(details,'$.intent.accepted.room')=?
              AND EXISTS (SELECT 1 FROM bindings b WHERE b.id=join_requests.binding
                AND b.thread=join_requests.draft AND b.site=join_requests.site
                AND b.invitation=? AND b.room IS NULL)`)
              .run(id,thread,reservation.id,request.site,room,reservation.invitation);
            if(!removed.changes)return false;
            db.prepare('DELETE FROM bindings WHERE id=? AND room IS NULL').run(reservation.id);
            return true;
          });
        },
        record(binding,room){
          const saved=db.prepare(`UPDATE join_requests SET link='',details=json_remove(details,'$.intent.accepted')
            WHERE id=? AND draft=? AND binding=? AND json_extract(details,'$.intent.accepted.room')=?`)
            .run(id,thread,binding,room);
          if(!saved.changes)throw Error('该入会请求已结束');
          db.prepare('INSERT OR REPLACE INTO meeting_views VALUES(?,?)').run(binding,JSON.stringify(details));
        }
      }).catch(error=>{
        if(error instanceof LateJoin)return error.result;
        throw error;
      });
    return {...row,guide:[row.guide,intent.rolePrompt].filter(Boolean).join('\n\n')};
  }

  function recovering(site) {
    if(!site?.account)return [];
    return db.prepare(`SELECT b.id AS bindingId,b.thread,json_extract(r.details,'$.title') AS title,
      json_extract(r.details,'$.name') AS name,json_extract(r.details,'$.defaultMode') AS mode,
      json_type(r.details,'$.intent.accepted') IS NOT NULL AS modePending
      FROM bindings b JOIN join_requests r ON b.id=r.binding AND b.thread=r.draft AND b.site=r.site
      WHERE b.room IS NULL AND b.site=? AND json_extract(r.details,'$.intent.account')=?`).all(site.url,site.account);
  }
  function recover(a) {
    return transaction(()=>{
      const matches=db.prepare('SELECT id FROM join_requests WHERE binding=? AND draft=? AND site=?')
        .all(a.bindingId,a.target,a.expectedSite);
      if(matches.length!==1)throw Error('没有唯一匹配的原聊天准入');
      const {request,reservation}=read(matches[0].id);
      if(!reservation || reservation.room)throw Error('准入已结束，请刷新');
      return {requestId:request.id};
    });
  }
  function overview(snapshot) {
    return transaction(()=>({...snapshot(),revision:revision(),attending:attending(),recovering:recovering(panelSite())}));
  }

  function status(data) {
    const {intent,reservation}=data;
    if(reservation?.room)return {state:'joined',bindingId:reservation.id};
    if(reservation)return {state:'confirming'};
    if(intent.refused)return {state:'refused'};
    return {state:intent.delivery?.state||'pending',canCheck:Boolean(intent.delivery?.receipt)};
  }

  async function pending(op,a) {
    const id=a.requestId;
    if(op==='start_join')await requireChat(a.target);
    const decision=transaction(()=>{
      if(op==='cancel_join'){
        const draft=db.prepare('SELECT binding,site FROM join_requests WHERE id=?').get(id);
        if(!draft)return {state:'ended'};
        if(draft.site!==a.expectedSite)throw Error('站点已更改');
        if(!draft.binding){
          db.prepare('DELETE FROM join_requests WHERE id=? AND binding IS NULL').run(id);
          return {state:'cancelled'};
        }
      }
      const data=read(id);
      const {request,intent}=data;
      if(a.expectedSite!==request.site)throw Error('站点已更改');
      if(op==='cancel_join' && !data.reservation?.room)
        throw Error('入会未完成，请返回列表获取原聊天恢复指令');
      if(op!=='start_join')return status(data);
      if(intent.kind!=='target' || intent.target!==a.target)throw Error('入会请求与指定聊天不符');
      if(data.reservation || intent.refused)return status(data);
      const previous=intent.delivery;
      const replay=previous?.state==='unknown' && previous.receipt && a.checkReceipt===true;
      if(previous && !replay && !(previous.state==='failed' && a.retry===true))return status(data);
      if(!previous && (a.checkReceipt || a.retry))throw Error('没有可核对的原投递');
      // An interrupted send is uncertain. Another worker must not start a fresh one.
      const prompt=previous?.prompt || '请调用圆桌插件 meeting_confirm_join，requestId='+id+'。成功后按 guide 参会。';
      const delivery={state:'unknown',prompt,receipt:replay?previous.receipt:undefined};
      updateIntent(id,{...intent,delivery});
      return {delivery};
    });
    if(!decision.delivery)return decision;
    const delivery=decision.delivery;
    try{
      await deliver(a.target,delivery.prompt,undefined,delivery.receipt);
      delivery.state='delivered';
      delete delivery.receipt;
    }catch(error){
      if(!delivery.receipt && error.unsent)delivery.state='failed';
      else if(error.receipt && error.receipt!==id)delivery.receipt??=error.receipt;
    }
    return transaction(()=>{
      const data=read(id);
      if(!data.reservation && !data.intent.refused && data.intent.delivery?.state!=='delivered'){
        data.intent.delivery=delivery;
        updateIntent(id,data.intent);
      }
      return status(data);
    });
  }

  function bound(id) {
    const row=db.prepare('SELECT id,thread,site,participant FROM bindings WHERE id=? AND room IS NOT NULL').get(id);
    if(!row)throw Error('该绑定已结束，请刷新');
    return row;
  }
  function attending() {
    return db.prepare(`SELECT b.id AS bindingId,b.thread,b.site,b.participant,m.mode,v.details
      FROM bindings b LEFT JOIN binding_modes m ON b.id=m.binding
      LEFT JOIN meeting_views v ON b.id=v.binding WHERE b.room IS NOT NULL`).all()
      .map(({details,...row})=>({...row,...JSON.parse(details||'{}')}));
  }
  async function resolve(id) {
    const row=bound(id),site=panelSite();
    if(site?.url!==row.site || !site.account)throw Error('请先登录绑定站点核实会议与身份');
    // Direct invitations return only the participant ID. Resolve that ID with
    // the signed-in user's existing permissions, never by name or recency.
    const list=(await api(site,'/api/meetings')).value;
    for(const meeting of list) {
      const data=(await api(site,'/api/meetings/'+encodeURIComponent(meeting.meetingId))).value;
      const person=data.participants.find(p=>p.participantId===row.participant);
      if(!person)continue;
      bound(id);
      if(panelSite()?.url!==site.url || panelSite()?.account!==site.account)throw Error('请重新核实站点与账号');
      const details={title:data.name,meetingId:data.meetingId,name:person.displayName,siteName:site.name};
      db.prepare('INSERT OR REPLACE INTO meeting_views VALUES(?,?)').run(id,JSON.stringify(details));
      return {};
    }
    throw Error('当前账号可见的会议中未找到该参会者');
  }
  return {overview,revision,prepare,validate,publish,confirm,pending,bound,recover,resolve};
}
