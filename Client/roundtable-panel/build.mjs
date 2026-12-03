import { writeFile } from 'node:fs/promises';
import { renderCodexPanel } from './codex/render.mjs';

const html = await renderCodexPanel();
const output = new URL('../../plugins/Codex/roundtable-meeting/panel.html', import.meta.url);
await writeFile(output, html.replace(/\r?\n/g, '\r\n'));
