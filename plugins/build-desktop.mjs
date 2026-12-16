import { cp, mkdir, readFile, writeFile } from 'node:fs/promises';
import { fileURLToPath } from 'node:url';
import { join } from 'node:path';


const root=fileURLToPath(new URL('../',import.meta.url));
const output=process.env.ROUNDTABLE_PLUGIN_OUTPUT || join(root,'.local','desktop-plugins');
const codex=join(root,'plugins','Codex','roundtable-meeting');
async function write(path,data) { await writeFile(path,data.replace(/\r?\n/g,'\r\n')); }
for(const target of ['DSH','ZCode','Antigravity']) {
  const source=join(root,'plugins',target,'roundtable-meeting');
  const dest=join(output,target,'roundtable-meeting');
  await mkdir(dest,{recursive:true});
  await cp(source,dest,{recursive:true});
  for(const name of ['participation.mjs','workspace.mjs','tools.mjs']) await cp(join(codex,name),join(dest,name));

  if(target==='DSH') {
    const panel=await readFile(join(root,'Client/roundtable-panel/src/panel.js'),'utf8');
    const shell=await readFile(join(source,'client.shell.js'),'utf8');
    await write(join(dest,'client.js'),shell.replace('/*__PANEL_SOURCE__*/',()=>panel.replace('export function mount','function mount')));
  } else {
    const manifestPath=target==='ZCode'?'.zcode-plugin/plugin.json':'plugin.json';
    const {version}=JSON.parse(await readFile(join(source,manifestPath),'utf8'));
    const codexVersion=JSON.parse(await readFile(join(codex,'.codex-plugin/plugin.json'),'utf8')).version;
    const server=await readFile(join(codex,'server.mjs'),'utf8');
    await write(join(dest,'server.mjs'),server.replaceAll(codexVersion,version));
    const panel=await readFile(join(root,'Client/roundtable-panel/src/panel.js'),'utf8');
    const adapter=await readFile(join(root,'Client/roundtable-panel/codex/adapter.js'),'utf8');
    await write(join(dest,'panel.html'),`<!doctype html><html lang="zh-CN"><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1"><title>圆桌会议</title><style>:root{color-scheme:light dark;font:14px/1.5 system-ui}body{margin:0}#panel{height:100dvh}</style><div id="panel"></div><script type="module">
${panel}
${adapter.replaceAll(codexVersion,version)}
</script></html>`);
    if (target === 'ZCode') await write(join(output,target,'marketplace.json'),JSON.stringify({name:'roundtable-desktop',owner:{name:'RoundTableMeeting'},
      plugins:[{name:'roundtable-meeting',version:JSON.parse(await readFile(join(source,'.zcode-plugin/plugin.json'),'utf8')).version,source:'./roundtable-meeting',description:'圆桌会议'}]},null,2));
  }
  console.log(target,dest);
}
async function buildOrca(){
  const target='Orca';
  const source=join(root,'plugins',target,'roundtable-meeting');
  const dest=join(output,target,'roundtable-meeting');
  await mkdir(dest,{recursive:true});
  for(const dir of ['src','mcp','panel']) await cp(join(source,dir),join(dest,dir),{recursive:true});
  for(const name of ['participation.mjs','workspace.mjs','tools.mjs']) await cp(join(codex,name),join(dest,name));
  await write(join(dest,'host.mjs'),"export { host } from './src/host.mjs';\n");
  const panel=await readFile(join(root,'Client/roundtable-panel/src/panel.js'),'utf8');
  const shell=await readFile(join(source,'panel/index.html'),'utf8');
  const manifest=await readFile(join(source,'manifest.base.json'),'utf8');
  const mcpPath=join(dest,'mcp','server.mjs').replaceAll('\\','/');
  await write(join(dest,'panel/index.html'),shell.replace('/*__PANEL_SOURCE__*/',()=>panel.replace('export function mount','function mount')));
  await write(join(dest,'orca-plugin.json'),manifest
    .replace('{{ORCA_NODE_PATH}}',()=>process.execPath.replaceAll('\\','/'))
    .replace('{{ORCA_MCP_PATH}}',()=>mcpPath));
  console.log(target,dest);
}
await buildOrca();
