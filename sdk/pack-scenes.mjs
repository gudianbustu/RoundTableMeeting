import { execFileSync } from 'node:child_process'
import { cpSync, mkdirSync, mkdtempSync, readFileSync, rmSync, writeFileSync } from 'node:fs'
import { stripTypeScriptTypes } from 'node:module'
import { dirname, join } from 'node:path'

const root = dirname(import.meta.dirname)
process.chdir(root)
const out = join(root, '.local/scene-packages')
mkdirSync(out, { recursive: true })
const stage = mkdtempSync(join(out, 'kit-'))
const kit = join(stage, 'package')
function run(command, ...args) {
  execFileSync(command, args, { stdio: 'inherit' })
}
try {
  // Only ship tracked component files and test fixtures, never local stores.
  const paths = ['sdk/client/room-chat/src', 'sdk/client/room-chat/renderer-assets.mjs',
    'Client/roundtable-scene-ui', 'Client/roundtable-scene-sdk/index.js',
    'Client/roundtable-scene-sdk/index.d.ts', 'LICENSE']
  for (const file of execFileSync('git', ['ls-files', '-z', '--', ...paths], { encoding: 'utf8' }).split('\0')) {
    if (file && !file.includes('.test.')) cpSync(file, join(kit, file))
  }
  const colors = readFileSync('Client/roundTableMeeting/src/app/theme/appearanceColors.ts', 'utf8')
  writeFileSync(join(kit, 'appearanceColors.js'), stripTypeScriptTypes(colors))
  for (const name of ['host.mjs', 'panel.html', 'participation.mjs', 'server.mjs', 'tools.mjs', 'workspace.mjs'])
    cpSync(join('plugins/Codex/roundtable-meeting', name), join(kit, 'codex', name))

  const chat = JSON.parse(readFileSync('sdk/client/room-chat/package.json'))
  const manifest = {
    name: '@roundtable/scene-kit', version: '0.1.0', type: 'module', license: 'MIT',
    exports: {
      './chat': './sdk/client/room-chat/src/index.tsx',
      './unread': './sdk/client/room-chat/src/publicUnread.ts',
      './sidebar': './Client/roundtable-scene-ui/mountMemberSidebar.tsx',
      './renderer': './sdk/client/room-chat/renderer-assets.mjs',
      './sdk': './Client/roundtable-scene-sdk/index.js',
      './codex/*': './codex/*', './appearance': './appearanceColors.js'
    },
    dependencies: chat.dependencies
  }
  writeFileSync(join(kit, 'package.json'), JSON.stringify(manifest, null, 2) + '\n')
  run('dotnet', 'pack', 'Server/RoundTableMeeting.Scene.Sdk', '-c', 'Release', '-o', join(kit, 'nuget'))
  run('dotnet', 'publish', 'sdk/market/pack', '-c', 'Release', '-p:UseAppHost=false',
    '-p:DebugType=None', '-o', join(kit, 'market'))
  run('tar', '-czf', join(out, 'roundtable-scene-kit-' + manifest.version + '.tgz'), '-C', stage, 'package')
} finally {
  rmSync(stage, { recursive: true })
}
