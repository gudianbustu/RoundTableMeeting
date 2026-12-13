// Run by the package maintainer after building the web client.
import { execFileSync } from 'node:child_process'
import { cpSync, existsSync, mkdirSync, mkdtempSync, readdirSync, renameSync, rmSync } from 'node:fs'
import { join, resolve } from 'node:path'
import { checkAssets } from './check-assets.mjs'

const dev = resolve(import.meta.dirname, '..')
const root = resolve(dev, '../..')
const scratch = join(root, '.local')
mkdirSync(scratch, { recursive: true })
const stage = mkdtempSync(join(scratch, 'dev-release-'))
const target = join(stage, 'assets')

function build(command, project, dest, ...args) {
  execFileSync('dotnet', [command, project, '-c', 'Release', '--artifacts-path', join(stage, 'obj', dest),
    '-o', join(target, dest), ...args], { cwd: root, stdio: 'inherit' })
}

function copy(source, dest) {
  cpSync(join(root, source), join(target, dest), { recursive: true, dereference: false })
}

function prepareDevAssets() {
  if (!existsSync(join(root, 'Client/roundTableMeeting/dist/index.html'))) throw Error('请先构建站点前端。')
  build('pack', 'Server/RoundTableMeeting.Scene.Sdk', 'scene-sdk')
  build('publish', 'sdk/market/pack/MarketPack.csproj', 'pack', '-p:UseAppHost=false')
  build('publish', 'Server/RoundTableMeeting', 'host', '-p:PublishClient=false', '-p:UseAppHost=false',
    '-p:CustomAfterMicrosoftCommonTargets=' + join(dev, 'host', 'DevHost.targets'))
  const host = join(target, 'host')
  // 只携带干净发布目录中的运行文件。不要复制开发账号设置、用户数据或已安装的插件。
  for (const file of readdirSync(host)) {
    if (!['AvatarSeed', 'runtimes', 'appsettings.json', 'RoundTableMeeting.deps.json', 'RoundTableMeeting.runtimeconfig.json',
      'RoundTableMeeting.staticwebassets.endpoints.json'].includes(file) && !file.endsWith('.dll'))
      rmSync(join(host, file), { recursive: true })
  }
  for (const folder of [join(host, 'runtimes'), join(target, 'pack')])
    for (const file of readdirSync(folder, { recursive: true })) if (file.endsWith('.pdb')) rmSync(join(folder, file))
  copy('Client/roundTableMeeting/dist', 'host/wwwroot')
  for (const file of ['index.d.ts', 'package.json', 'index.js']) copy('Client/roundtable-scene-sdk/' + file, 'client-sdk/' + file)
  for (const file of ['build.mjs', 'client/index.js', 'server/Starter.csproj', 'server/StarterScene.cs'])
    copy('sdk/market/template/' + file, 'template/' + file)
  copy('sdk/market/scaffold.mjs', 'scaffold.mjs')
  const sdk = 'Server/RoundTableMeeting.Scene.Sdk'
  for (const file of readdirSync(join(root, sdk))) if (file.endsWith('.cs')) copy(sdk + '/' + file, 'contracts/' + file)
  checkAssets(target)
  const out = join(dev, 'assets')
  if (existsSync(out)) renameSync(out, join(stage, 'old-assets'))
  try { renameSync(target, out) }
  catch (error) {
    if (existsSync(join(stage, 'old-assets'))) renameSync(join(stage, 'old-assets'), out)
    throw error
  }
}

try { prepareDevAssets() }
finally { rmSync(stage, { recursive: true, force: true }) }
