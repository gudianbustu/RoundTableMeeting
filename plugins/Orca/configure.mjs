import { readFile, writeFile } from 'node:fs/promises';
import { fileURLToPath } from 'node:url';

// Orca passes stdio arguments verbatim, so resolve them on the installation host.
const manifest = JSON.parse(await readFile(new URL('./manifest.base.json', import.meta.url), 'utf8'));
const [server] = manifest.contributes.mcpServers;
server.command = process.execPath;
server.args = [fileURLToPath(new URL('./mcp/server.mjs', import.meta.url))];
await writeFile(new URL('./orca-plugin.json', import.meta.url), JSON.stringify(manifest, null, 2).replaceAll('\n', '\r\n') + '\r\n');
