import { execFileSync } from 'node:child_process'
import { createHash, generateKeyPairSync } from 'node:crypto'
import { cpSync, existsSync, mkdirSync, mkdtempSync, readFileSync, readdirSync, realpathSync, renameSync, rmSync, writeFileSync } from 'node:fs'
import { dirname, join, resolve } from 'node:path'
import { fileURLToPath } from 'node:url'
import { parseArgs } from 'node:util'

const here = dirname(fileURLToPath(import.meta.url))
const usage = [
  'node sdk/market/cli.mjs init <工程目录> --id <标识> --name <名称>',
  'node sdk/market/cli.mjs keygen <仓库外的私钥文件.pem>',
  'node sdk/market/cli.mjs pack <成品目录> --key <私钥文件.pem> --platform <平台> --output <发布目录> [--market-name <市场名>] [--description <插件简介>] [--release <标签>]',
  'node sdk/market/cli.mjs verify <发布目录> --id <标识>',
  'node sdk/market/cli.mjs verify-github <owner/repo> --id <标识>',
  'node sdk/market/cli.mjs publish <发布目录> --id <标识> --repo <owner/repo>',
].join('\n')

function dotnet(...args) {
  execFileSync('dotnet', args, { cwd: here, stdio: 'inherit' })
}

function createScene(target, { id, name }) {
  if (!/^[a-z][a-z0-9-]*$/.test(id) || /^(con|prn|aux|nul|com[1-9]|lpt[1-9])$/.test(id) || !name.trim())
    throw new Error('插件标识或名称无效。')
  if (existsSync(target)) throw new Error('目标已存在，请使用新目录。')
  mkdirSync(dirname(target), { recursive: true })
  const stage = mkdtempSync(join(dirname(target), '.new-scene-'))
  try {
    writeScene(stage, id, name)
    renameSync(stage, target)
  } finally {
    if (existsSync(stage)) rmSync(stage, { recursive: true, force: true })
  }
  console.log('已创建独立场景工程', target)
}

function writeScene(target, id, name) {
  const sdk = join(target, 'sdk')
  dotnet('pack', '../../Server/RoundTableMeeting.Scene.Sdk', '-c', 'Release', '-o', sdk)
  const packageName = readdirSync(sdk).find(file => file.endsWith('.nupkg'))
  const version = packageName?.match(/^RoundTableMeeting\.Scene\.Sdk\.(\d+\.\d+\.\d+)\.nupkg$/)?.[1]
  if (!version) throw new Error('未生成场景 SDK。')
  cpSync(join(here, '../../Client/roundtable-scene-sdk/index.d.ts'), join(sdk, 'scene.d.ts'))
  for (const file of ['build.mjs', 'client/index.js', 'server/StarterScene.cs', 'server/Starter.csproj'])
    cpSync(join(here, 'template', file), join(target, file))
  const project = join(target, 'server/Starter.csproj')
  writeFileSync(project, readFileSync(project, 'utf8').replace('__SDK_VERSION__', version))
  const manifest = {
    id, name, version: '0.1.0', tags: [],
    client: { entry: 'client/index.js' }, server: { entry: 'server/Starter.dll' },
  }
  writeFileSync(join(target, 'extension.json'), JSON.stringify(manifest, null, 2).replaceAll('\n', '\r\n') + '\r\n')
  writeFileSync(join(target, '.gitignore'), 'dist/\r\nserver/bin/\r\nserver/obj/\r\n!sdk/*.nupkg\r\n')
}

function createSigningKey(file) {
  mkdirSync(dirname(file), { recursive: true })
  for (let dir = realpathSync(dirname(file)); dirname(dir) !== dir; dir = dirname(dir)) {
    if (existsSync(join(dir, '.git'))) throw new Error('请在 Git 仓库之外保存签名私钥。')
  }
  const { publicKey, privateKey } = generateKeyPairSync('ec', { namedCurve: 'prime256v1' })
  const pem = Buffer.from(privateKey.export({ type: 'pkcs8', format: 'pem' }).replaceAll('\n', '\r\n'))
  try { writeFileSync(file, pem, { flag: 'wx', mode: 0o600 }) }
  finally { pem.fill(0) }
  console.log('发布者指纹', createHash('sha256').update(publicKey.export({ type: 'spki', format: 'der' })).digest('hex'))
  console.log('私钥仅供作者本地使用，请离线备份，切勿上传。')
}

function marketTool(...args) {
  dotnet('run', '--project', 'pack/MarketPack.csproj', '-c', 'Release', '--no-launch-profile', '--', ...args)
}

function packMarket(input, values) {
  marketTool('pack', input, resolve(values.output), values.platform, values['market-name'] ?? '',
    values.description ?? '', values.release ?? '', resolve(values.key))
}

function publish(directory, { id, repo }) {
  if (!/^[a-z\d][a-z\d-]*\/[a-z\d._-]+$/i.test(repo) || /\/\.{1,2}$/.test(repo))
    throw new Error('请提供目标仓库 owner/repo。')
  const index = join(directory, 'roundtable-market.json')
  const content = readFileSync(index, 'utf8')
  marketTool('verify', directory, id)
  if (readFileSync(index, 'utf8') !== content) throw new Error('发布目录已变化，请重新校验。')
  const { plugins } = JSON.parse(content)
  const plugin = plugins.find(item => item.id === id)
  const assets = plugin.packages.map(item => item.asset)
  execFileSync('gh', ['release', 'create', plugin.release, ...assets, '--repo', 'github.com/' + repo,
    '--title', plugin.release, '--notes', plugin.description || plugin.name, '--latest=false'], { cwd: directory, stdio: 'inherit' })
  console.log('请在默认分支根目录审阅并更新 roundtable-market.json。')
}

function main() {
  const [command, path, ...args] = process.argv.slice(2)
  if (command === '--help') return console.log(usage)
  const commands = new Map([
    ['init', ['id', 'name']], ['keygen', []], ['pack', ['platform', 'output', 'key']],
    ['verify', ['id']], ['verify-github', ['id']], ['publish', ['id', 'repo']],
  ])
  const required = commands.get(command)
  if (!required || !path || path.startsWith('-')) throw new Error(usage)
  if (process.env.GITHUB_ACTIONS === 'true' && !['verify', 'verify-github'].includes(command))
    throw new Error('GitHub Actions 仅用于校验已签名的产物。')
  const options = command === 'pack' ? [...required, 'market-name', 'description', 'release'] : required
  const { values } = parseArgs({ args, options: Object.fromEntries(options.map(key => [key, { type: 'string' }])) })
  if (required.some(key => !values[key]?.trim())) throw new Error(usage)
  if (command === 'init') createScene(resolve(path), values)
  else if (command === 'keygen') createSigningKey(resolve(path))
  else if (command === 'pack') packMarket(resolve(path), values)
  else if (command === 'publish') publish(resolve(path), values)
  else marketTool(command, command === 'verify' ? resolve(path) : path, values.id)
}

try { main() }
catch (error) {
  if (!error.status) console.error(error.message)
  process.exitCode = 1
}
