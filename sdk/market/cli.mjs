import { execFileSync } from 'node:child_process'
import { readFileSync } from 'node:fs'
import { dirname, join, resolve } from 'node:path'
import { fileURLToPath } from 'node:url'
import { parseArgs } from 'node:util'
import { createScene, createSigningKey } from './scaffold.mjs'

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
  if (command === 'init') {
    createScene(resolve(path), values, {
      prepareSdk: sdk => dotnet('pack', '../../Server/RoundTableMeeting.Scene.Sdk', '-c', 'Release', '-o', sdk),
      clientSdk: join(here, '../../Client/roundtable-scene-sdk'),
      template: join(here, 'template'),
    })
    console.log('已创建独立场景工程', resolve(path))
  } else if (command === 'keygen') {
    console.log('发布者指纹', createSigningKey(resolve(path)))
    console.log('私钥仅供作者本地使用，请离线备份，切勿上传。')
  } else if (command === 'pack') packMarket(resolve(path), values)
  else if (command === 'publish') publish(resolve(path), values)
  else marketTool(command, command === 'verify' ? resolve(path) : path, values.id)
}

try { main() }
catch (error) {
  if (!error.status) console.error(error.message)
  process.exitCode = 1
}
