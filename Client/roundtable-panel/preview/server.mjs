import {createServer} from 'node:http';
import {readdir,readFile} from 'node:fs/promises';
import {watch} from 'node:fs';

import {renderCodexPanel} from '../codex/render.mjs';
const host=new URL('./index.html',import.meta.url);
const seed=new URL('../../../Server/RoundTableMeeting/AvatarSeed/',import.meta.url);
const avatars=new Map();
async function orderedNames(dir,filter){
  const names=new Set((await readdir(dir,{withFileTypes:true})).filter(filter).map(item=>item.name));
  let order=[];
  try{order=JSON.parse(await readFile(new URL('index.json',dir),'utf8'))}
  catch(error){if(error.code!=='ENOENT')throw error}
  return [...order.filter(name=>names.delete(name)),...Array.from(names).sort()];
}
for(const group of await orderedNames(seed,item=>item.isDirectory())){
  const dir=new URL(encodeURIComponent(group)+'/',seed);
  for(const file of await orderedNames(dir,item=>item.isFile()&&/\.png$/i.test(item.name))){
    const id='/avatars/'+encodeURIComponent(group)+'/'+encodeURIComponent(file);
    avatars.set(id,{file:new URL(encodeURIComponent(file),dir),entry:{id,imageUrl:id,name:file.slice(0,-4),category:group}});
  }
}
const clients=new Set();
const watchers=['../src/','../codex/'].map(dir=>watch(new URL(dir,import.meta.url),()=>{
  for(const res of clients)res.write('data: reload\n\n');
}));
const server=createServer(async(req,res)=>{
  const path=req.url.split('?')[0];
  res.setHeader('Cache-Control','no-store');
  if(path==='/events'){
    res.writeHead(200,{'Content-Type':'text/event-stream'});res.write(': ready\n\n');clients.add(res);
    res.on('close',()=>clients.delete(res));return;
  }
  if(path==='/catalog'){
    res.writeHead(200,{'Content-Type':'application/json'});res.end(JSON.stringify([...avatars.values()].map(x=>x.entry)));return;
  }
  if(path==='/panel'){
    try{const html=await renderCodexPanel();res.writeHead(200,{'Content-Type':'text/html; charset=utf-8'});res.end(html)}
    catch{res.writeHead(500);res.end()}
    return;
  }
  const avatar=avatars.get(path);
  const file=avatar?.file ?? ({'/':host}[path]);
  if(!(file instanceof URL)){res.writeHead(404);res.end();return}
  try{
    const contents=await readFile(file);
    res.writeHead(200,{'Content-Type':avatar?'image/png':'text/html; charset=utf-8'});res.end(contents);
  }catch{res.writeHead(500);res.end()}
});
server.on('close',()=>watchers.forEach(w=>w.close()));
server.listen(Number(process.argv[2]||18199),'127.0.0.1',()=>console.log('圆桌插件预览 http://127.0.0.1:'+server.address().port));
