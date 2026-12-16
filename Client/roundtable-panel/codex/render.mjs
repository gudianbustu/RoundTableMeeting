import { readFile } from 'node:fs/promises';

export async function renderCodexPanel() {
  const read = path => readFile(new URL(path, import.meta.url), 'utf8');
  const [panel, adapter] = await Promise.all([read('../src/panel.js'), read('adapter.js')]);
  return `<!doctype html>
<html lang="zh-CN"><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1">
<title>圆桌会议</title>
<style>:root{color-scheme:light dark;font:14px/1.5 system-ui,sans-serif}body{margin:0}#panel{height:100dvh}</style>
<div id="panel" data-role-prompts data-manual-refresh></div>
<script type="module">
${panel}
${adapter}
</script></html>
`;
}
