import { execFileSync, execSync } from 'node:child_process';
import { cp, mkdir, mkdtemp, readFile, rm, writeFile } from 'node:fs/promises';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { fileURLToPath } from 'node:url';

const root = fileURLToPath(new URL('../', import.meta.url));
const staging = await mkdtemp(join(tmpdir(), 'roundtable-plugins-'));
const packages = join(root, 'plugins', 'packages');
const readJson = async path => JSON.parse(await readFile(path, 'utf8'));
const writeJson = (path, value) => writeFile(path, JSON.stringify(value, null, 2).replaceAll('\n', '\r\n') + '\r\n');

try {
  // Build in a fresh directory so local development files never enter a release.
  execFileSync(process.execPath, ['plugins/build-desktop.mjs'], {
    cwd: root, env: { ...process.env, ROUNDTABLE_PLUGIN_OUTPUT: staging }, stdio: 'inherit',
  });
  const zcodePath = 'plugins/ZCode/roundtable-meeting';
  const zcode = join(staging, 'ZCode', 'roundtable-meeting');
  for (const file of ['panel.html', 'server.mjs', 'participation.mjs', 'tools.mjs', 'workspace.mjs']) {
    await cp(join(zcode, file), join(root, zcodePath, file));
  }
  const market = await readJson(join(staging, 'ZCode', 'marketplace.json'));
  market.plugins[0].source = './' + zcodePath;
  await writeJson(join(root, 'marketplace.json'), market);

  const orca = join(staging, 'Orca', 'roundtable-meeting');
  const manifest = join(root, 'plugins/Orca/roundtable-meeting/manifest.base.json');
  await cp(manifest, join(orca, 'manifest.base.json'));
  await cp(join(root, 'plugins/Orca/configure.mjs'), join(orca, 'configure.mjs'));
  await writeJson(join(orca, 'package.json'), {
    name: 'roundtable-orca', version: (await readJson(manifest)).version, private: true,
    files: ['configure.mjs', 'manifest.base.json', 'src', 'mcp', 'panel', 'host.mjs', 'participation.mjs', 'tools.mjs', 'workspace.mjs'],
  });
  await mkdir(packages, { recursive: true });
  for (const host of ['DSH', 'Orca']) {
    const directory = join(staging, host, 'roundtable-meeting');
    const [packed] = JSON.parse(execSync('npm pack --json --ignore-scripts', { cwd: directory, encoding: 'utf8' }));
    await cp(join(directory, packed.filename), join(packages, packed.filename));
  }
} finally {
  await rm(staging, { recursive: true, force: true });
}
