import { createHash, generateKeyPairSync } from 'node:crypto'
import { cpSync, existsSync, mkdirSync, mkdtempSync, readFileSync, readdirSync, realpathSync, renameSync, rmSync, writeFileSync } from 'node:fs'
import { dirname, join } from 'node:path'

// CLI 从源码生成 SDK，独立开发工具从自身资源中复制同版本 SDK。
export function createScene(target, { id, name }, assets) {
  if (!/^[a-z][a-z0-9-]*$/.test(id) || /^(con|prn|aux|nul|com[1-9]|lpt[1-9])$/.test(id) || !name.trim())
    throw new Error('插件标识或名称无效。')
  if (existsSync(target)) throw new Error('目标已存在，请使用新目录。')
  mkdirSync(dirname(target), { recursive: true })
  const stage = mkdtempSync(join(dirname(target), '.new-scene-'))
  try {
    writeScene(stage, id, name, assets)
    renameSync(stage, target)
  } finally {
    if (existsSync(stage)) rmSync(stage, { recursive: true, force: true })
  }
}

function writeScene(target, id, name, { prepareSdk, clientSdk, template }) {
  const sdk = join(target, 'sdk')
  prepareSdk(sdk)
  const packageName = readdirSync(sdk).find(file => file.endsWith('.nupkg'))
  const version = packageName?.match(/^RoundTableMeeting\.Scene\.Sdk\.(\d+\.\d+\.\d+)\.nupkg$/)?.[1]
  if (!version) throw new Error('未生成场景 SDK。')
  cpSync(join(clientSdk, 'index.d.ts'), join(sdk, 'scene.d.ts'))
  for (const file of ['build.mjs', 'client/index.js', 'server/StarterScene.cs', 'server/Starter.csproj'])
    cpSync(join(template, file), join(target, file))
  const project = join(target, 'server/Starter.csproj')
  writeFileSync(project, readFileSync(project, 'utf8').replace('__SDK_VERSION__', version))
  // 同级测试工程也会单独还原传递依赖，不能仅在 Starter.csproj 设置缓存目录。
  writeFileSync(join(target, 'Directory.Build.props'), [
    '<Project>',
    '  <PropertyGroup>',
    '    <RestoreSources Condition="\'$(RestoreSources)\' == \'\'">$(MSBuildThisFileDirectory)sdk</RestoreSources>',
    '    <RestorePackagesPath>$(MSBuildThisFileDirectory)server/obj/packages</RestorePackagesPath>',
    '    <RestoreFallbackFolders>clear</RestoreFallbackFolders>',
    '    <DisableImplicitNuGetFallbackFolder>true</DisableImplicitNuGetFallbackFolder>',
    '  </PropertyGroup>',
    '</Project>', '',
  ].join('\r\n'))
  const manifest = {
    id, name, version: '0.1.0', tags: [],
    client: { entry: 'client/index.js' }, server: { entry: 'server/Starter.dll' },
  }
  writeFileSync(join(target, 'extension.json'), JSON.stringify(manifest, null, 2).replaceAll('\n', '\r\n') + '\r\n')
  writeFileSync(join(target, '.gitignore'), 'dist/\r\nserver/bin/\r\nserver/obj/\r\n!sdk/*.nupkg\r\n')
}

export function createSigningKey(file) {
  mkdirSync(dirname(file), { recursive: true })
  for (let dir = realpathSync(dirname(file)); dirname(dir) !== dir; dir = dirname(dir)) {
    if (existsSync(join(dir, '.git'))) throw new Error('请在 Git 仓库之外保存签名私钥。')
  }
  const { publicKey, privateKey } = generateKeyPairSync('ec', { namedCurve: 'prime256v1' })
  const pem = Buffer.from(privateKey.export({ type: 'pkcs8', format: 'pem' }).replaceAll('\n', '\r\n'))
  try { writeFileSync(file, pem, { flag: 'wx', mode: 0o600 }) }
  finally { pem.fill(0) }
  return createHash('sha256').update(publicKey.export({ type: 'spki', format: 'der' })).digest('hex')
}
