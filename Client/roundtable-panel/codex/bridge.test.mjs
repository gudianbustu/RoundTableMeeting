// Run from the repository root. Optional argument is the previous tracked HTML for comparison.
import assert from 'node:assert/strict';
import { execFileSync } from 'node:child_process';
import { join } from 'node:path';
import { tmpdir } from 'node:os';
import { readFile, mkdtemp } from 'node:fs/promises';
import { chromium } from '../../roundTableMeeting/node_modules/@playwright/test/index.mjs';
import { renderCodexPanel } from './render.mjs';

const html=await renderCodexPanel();
assert.equal((await readFile('plugins/Codex/roundtable-meeting/panel.html','utf8')).replaceAll('\r\n','\n'),html.replaceAll('\r\n','\n'));
const browser=await chromium.launch();
try {
  async function fixture(source,{joined=true,snapshot=false}={}){
    const page=await browser.newPage();
    page.setDefaultTimeout(5000);
    await page.clock.install();
    await page.route('**/*',route=>route.abort());
    await page.route('http://127.0.0.1/host',route=>route.fulfill({contentType:'text/html',body:'<body></body>'}));
    await page.goto('http://127.0.0.1/host');
    page.on('pageerror',error=>console.error(error));
    await page.evaluate(({joined,snapshot})=>{
      const site='http://127.0.0.1', meeting={site,siteName:'Local',bindingId:'binding',meetingId:'m',title:'评审会',name:'Alice',wake:true};
      const frame=document.createElement('iframe');
      frame.width=360;frame.height=650;
      document.body.append(frame);
      window.joined=joined;
      window.calls=[];
      let version=1;
      const state=()=>({site,sites:[{url:site,name:'Local',account:'test'}],profiles:[{id:'p',name:'Alice'}],
        meeting:window.joined?meeting:null,meetings:window.joined?[meeting]:[],changeVersion:version});
      window.notify=(method,params)=>frame.contentWindow.postMessage({jsonrpc:'2.0',method,params},'*');
      addEventListener('message',e=>{
        const {method,id,params}=e.data;
        if(!method)return;
        const respond=(result,error)=>frame.contentWindow.postMessage({id,jsonrpc:'2.0',result,error},'*');
        if(method==='ui/initialize')return respond({hostContext:{}});
        if(method==='ui/notifications/initialized'){
          window.ready=true;
          if(snapshot)notify('ui/notifications/tool-result',{_meta:{roundtablePanel:state()}});
          return;
        }
        const op=params?.arguments?.op||method;
        calls.push(op);
        if(op==='leave')window.leaveId=params.arguments.data.bindingId;
        if(window.delay===op){
          window.finish=()=>respond({_meta:{workspace:{requestId:'late'}}});
          return;
        }
        if(window.deny===op)return respond(null,{message:'用户已取消'});
        if(op==='ui/message')return respond({});
        if(op==='wait_state'){
          window.tick=()=>respond({_meta:{workspace:{version:++version}}});
          return;
        }
        if(op==='leave')window.joined=false;
        respond({_meta:{workspace:op==='meetings'?{items:[{meetingId:'m',name:'评审会'}]}:op==='join'?{requestId:'r'}:state()}});
      });
    },{joined,snapshot});
    await page.evaluate(html=>{document.querySelector('iframe').srcdoc=html},source);
    await page.waitForFunction(()=>window.ready);
    const frame=page.frames()[1];
    const click=name=>frame.getByRole('button',{name,exact:true}).click();
    const calls=()=>page.evaluate(()=>window.calls);
    const settle=async()=>{await frame.evaluate(()=>new Promise(r=>requestAnimationFrame(()=>requestAnimationFrame(()=>r()))))};
    const events=async()=>{
      await frame.evaluate(()=>document.dispatchEvent(new Event('visibilitychange')));
      await page.evaluate(()=>{
        notify('ui/notifications/host-context-changed',{theme:'dark'});
        notify('ui/notifications/tool-result',{});
      });
      await settle();
    };
    const close=async()=>{await frame.evaluate(()=>window.dispatchEvent(new Event('pagehide')));await settle()};
    return {page,frame,click,calls,events,settle,close};
  }

  async function sequence(source,manual,baseline=false) {
    const {page,frame,calls,events,settle,close}=await fixture(source,{snapshot:true});
    await frame.getByText('评审会').waitFor();
    await settle();
    const initial=await calls();
    await page.clock.fastForward(12000);
    assert.deepEqual(await calls(),initial);
    await events();
    await page.evaluate(()=>window.tick?.());
    await settle();
    await close();
    const all=await calls();
    console.log(manual?'manual':'event-driven',JSON.stringify({initial,all}));
    if(manual)assert.deepEqual(all,[]);
    else {
      assert.ok(all.includes('wait_state') && all.includes('stop_wait'));
      assert.equal(all.filter(x=>x==='overview').length,baseline?4:3);
    }
    await page.close();
  }
  if(process.argv[2]){
    const before=await readFile(process.argv[2],'utf8');
    await sequence(before,false,true);
  }
  await sequence(html,true);
  const build=await mkdtemp(join(tmpdir(),'roundtable-bridge-'));
  execFileSync(process.execPath,['plugins/build-desktop.mjs'],{env:{...process.env,ROUNDTABLE_PLUGIN_OUTPUT:build}});
  for(const target of ['ZCode','Antigravity']){
    console.log('assembled',target);
    await sequence(await readFile(join(build,target,'roundtable-meeting/panel.html'),'utf8'),false);
  }
  {
    const page=await browser.newPage();
    await page.route('**/*',route=>route.abort());
    await page.route('http://127.0.0.1/dsh',route=>route.fulfill({contentType:'text/html',body:'<body></body>'}));
    await page.goto('http://127.0.0.1/dsh');
    await page.evaluate(()=>{
      window.calls=[];
      window.fetch=async(url,opts)=>{
        const {op,sessionId}=JSON.parse(opts.body);
        window.calls.push([op,sessionId]);
        if(op==='wait_state')return new Promise(()=>{});
        return Response.json({sites:[],changeVersion:1,meeting:{bindingId:'1',title:'评审会',wake:true}});
      };
      const react={useRef:()=>({current:document.body}),useEffect:fn=>{window.dispose=fn()},createElement:()=>{}};
      window.__ModuleLoader__={load:({factory})=>factory(()=>react).apply({
        effect:fn=>fn(),sidebarRightTabs:{register(){}},
        slots:{inject:(key,fn)=>fn(),register:(_,Panel)=>Panel({sessionId:'demo'})}
      })};
    });
    await page.addScriptTag({path:join(build,'DSH/roundtable-meeting/client.js')});
    await page.getByText('评审会').waitFor();
    const calls=await page.evaluate(()=>{window.dispose();return window.calls});
    assert.deepEqual(calls,[['state','demo'],['wait_state','demo'],['stop_wait','demo'],['stop_wait','demo']]);
    console.log('assembled DSH',calls);
    await page.close();
  }
  {
    const {page,click,calls,close,settle}=await fixture(html,{joined:false});
    await page.evaluate(()=>window.delay='join');
    await click('读取圆桌状态');
    await click('加入「评审会」');
    await page.waitForFunction(()=>!!window.finish);
    await close();
    await page.evaluate(()=>window.finish());
    await settle();
    assert.deepEqual(await calls(),['overview','meetings','join']);
    console.log('late join response after close',await calls());
    await page.close();
  }
  {
    const {page,click,calls,close,events}=await fixture(html,{snapshot:true});
    await click('退出会议');
    await page.waitForFunction(()=>window.joined===false);
    await events();await close();
    assert.deepEqual(await calls(),['leave']);
    assert.equal(await page.evaluate(()=>window.leaveId),'binding');
    await page.close();
  }
  {
    const {page,frame,click,calls,events,settle,close}=await fixture(html);
    await events();
    assert.deepEqual(await calls(),[]);
    await page.evaluate(()=>window.deny='overview');
    await click('读取圆桌状态');
    await frame.getByText('用户已取消').waitFor();
    await events();
    assert.deepEqual(await calls(),['overview']);
    await page.evaluate(()=>window.deny=null);
    await click('读取圆桌状态');
    await click('刷新状态');
    await click('刷新状态');
    await page.evaluate(()=>window.deny='leave');
    await click('退出会议');
    await frame.getByText('用户已取消').waitFor();
    await events();await close();await settle();
    assert.deepEqual(await calls(),['overview','overview','overview','overview','leave']);
    console.log('refresh and cancelled write',await calls());
    await page.close();
  }
  for(const deny of [null,'ui/message']){
    const {page,frame,click,calls,events,close}=await fixture(html,{joined:false});
    await click('读取圆桌状态');
    await page.evaluate(value=>window.deny=value,deny);
    await click('加入「评审会」');
    await frame.getByText('等待确认').waitFor();
    await events();
    assert.deepEqual(await calls(),['overview','meetings','join','ui/message']);
    await click('查看入会结果');
    await frame.getByText(/尚未收到入会确认/).waitFor();
    await page.evaluate(()=>window.joined=true);
    await click('查看入会结果');
    await frame.getByRole('button',{name:'退出会议'}).waitFor();
    await events();await close();
    assert.deepEqual(await calls(),['overview','meetings','join','ui/message','overview','overview']);
    console.log(deny?'cancelled delivery':'accepted delivery',await calls());
    await page.close();
  }
}finally{await browser.close()}
