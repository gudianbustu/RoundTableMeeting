import { spawn } from 'node:child_process'
import { copyFileSync, lstatSync, mkdirSync, readdirSync, readFileSync } from 'node:fs'
import { isAbsolute, join, relative, resolve, sep } from 'node:path'
import { fileURLToPath, pathToFileURL } from 'node:url'
import { currentPlatform, nativeRuntime } from './native.js'

const assets = fileURLToPath(new URL('../assets/', import.meta.url))
const pack = join(assets, 'pack', 'MarketPack.dll')
const scaffold = () => import(pathToFileURL(join(assets, 'scaffold.mjs')).href)
const reserved = /^(?:con|prn|aux|nul|com[1-9]|lpt[1-9])$/i

function checkId(id: string) {
  if (typeof id !== 'string' || !/^[a-z][a-z0-9-]*$/.test(id) || reserved.test(id))
    throw new Error('插件 ID 应以小写字母开头，只包含小写字母、数字和连字符，且不能使用设备名。')
}

function checkPlatform(platform: string) {
  if (!/^[a-z0-9]+(-[a-z0-9]+)*$/.test(platform) || reserved.test(platform))
    throw new Error('目标平台无效，请提供 .NET 运行时标识，如 win-x64。')
}

function checkDirectory(directory: string) {
  if (!isAbsolute(directory)) throw new Error('请提供绝对路径。')
  // 即使目标尚未创建，也要排除已有父目录中的符号链接和 Windows 联接。
  let part = resolve(directory)
  while (true) {
    const info = lstatSync(part, { throwIfNoEntry: false })
    if (info && !info.isDirectory()) throw new Error('请使用普通目录，不能包含文件或链接。')
    const parent = resolve(part, '..')
    if (parent === part) break
    part = parent
  }
}

function contains(root: string, file: string) {
  const path = relative(root, file)
  return path !== '..' && !path.startsWith('..' + sep) && !isAbsolute(path)
}

function sdkPackage(directory: string) {
  for (const name of readdirSync(directory)) {
    const sdkVersion = /^RoundTableMeeting\.Scene\.Sdk\.(\d+\.\d+\.\d+)\.nupkg$/.exec(name)?.[1]
    if (sdkVersion) return { name, sdkVersion }
  }
  throw new Error('缺少 RoundTableMeeting.Scene.Sdk 的本地 NuGet 包。')
}

// stdout 专供 MCP 协议，构建工具的输出只能作为函数结果或诊断返回。
async function run(executable: string, args: string[], cwd: string, key?: string) {
  const child = spawn(executable, args, { cwd, windowsHide: true, stdio: ['ignore', 'pipe', 'pipe'] })
  const chunks: string[] = []
  for (const stream of [child.stdout, child.stderr])
    stream.setEncoding('utf8').on('data', (chunk: string) => chunks.push(chunk))
  return new Promise<string>((accept, reject) => {
    child.once('error', () => reject(new Error('无法启动 ' + executable + '，请检查安装和工作目录。')))
    child.once('close', code => {
      let text = chunks.join('').trim().replace(/-----BEGIN [^-]*PRIVATE KEY-----[\s\S]*/g, '[已隐藏密钥材料]')
      if (key) text = text.replaceAll(key, '[私钥文件]')
      if (code === 0) accept(text)
      else reject(new Error(text || executable + ' 执行失败。'))
    })
  })
}

export async function environment() {
  const dotnet = await run('dotnet', ['--list-sdks'], assets).catch(() => '')
  const sdks = dotnet.split(/\r?\n/).map(line => line.split(' ')[0]).filter(Boolean)
  const platform = currentPlatform()
  const issues: string[] = []
  try { nativeRuntime(platform) }
  catch (error) { issues.push((error as Error).message) }
  if (!sdks.some(v => v.startsWith('10.'))) issues.push('构建场景需要安装 .NET 10 SDK。')
  return {
    node: process.version, dotnet: sdks, platform,
    sdkVersion: sdkPackage(join(assets, 'scene-sdk')).sdkVersion, issues,
  }
}

export async function createProject(root: string, id: string, name: string) {
  checkId(id)
  checkDirectory(root)
  const installed = sdkPackage(join(assets, 'scene-sdk'))
  const { createScene } = await scaffold()
  createScene(root, { id, name }, {
    template: join(assets, 'template'), clientSdk: join(assets, 'client-sdk'),
    prepareSdk(directory: string) {
      mkdirSync(directory)
      copyFileSync(join(assets, 'scene-sdk', installed.name), join(directory, installed.name))
    },
  })
  return inspectProject(root)
}

function manifest(directory: string) {
  const path = join(directory, 'extension.json')
  if (!lstatSync(path, { throwIfNoEntry: false })?.isFile()) throw new Error('缺少普通文件 extension.json。')
  const { id, name, version, tags = [], client, server, reminder } = JSON.parse(readFileSync(path, 'utf8'))
  checkId(id)
  if (typeof name !== 'string' || !name.trim() || typeof version !== 'string' || !/^\d+\.\d+\.\d+$/.test(version) ||
      !Array.isArray(tags) || tags.some(tag => typeof tag !== 'string' || !tag.trim()))
    throw new Error('extension.json 需要名称、三段正式版本号及有效标签。')
  function entry(value: unknown, prefix: string, suffix: string) {
    if (typeof value !== 'string' || !value.startsWith(prefix + '/') || !value.toLowerCase().endsWith(suffix) ||
        value.includes('\\') || value.split('/').some(part => !part || part === '.' || part === '..' || part.includes(':')))
      throw new Error('extension.json 的 ' + prefix + ' 入口必须是包内相对路径。')
    return value
  }
  return {
    id: id as string, name, version, tags: tags as string[],
    client: entry(client?.entry, 'client', '.js'), server: entry(server?.entry, 'server', '.dll'),
    reminder: reminder ? entry(reminder.entry, 'client', '.js') : undefined,
  }
}

export async function inspectProject(root: string) {
  checkDirectory(root)
  const info = manifest(root)
  if (!lstatSync(join(root, 'build.mjs'), { throwIfNoEntry: false })?.isFile())
    throw new Error('缺少工程构建脚本 build.mjs。')
  const { sdkVersion } = sdkPackage(join(root, 'sdk'))
  const supported = sdkPackage(join(assets, 'scene-sdk')).sdkVersion
  if (sdkVersion !== supported)
    throw new Error('当前工程 SDK ' + sdkVersion + ' 与开发工具 SDK ' + supported + ' 不匹配。')
  return { root, ...info, sdkVersion }
}

export async function validateProject(root: string, platform: string) {
  checkPlatform(platform)
  const project = await inspectProject(root)
  const directory = join(root, 'dist', platform)
  checkDirectory(directory)
  const built = manifest(directory)
  if (Object.entries(built).some(([field, value]) => JSON.stringify(value) !== JSON.stringify(project[field as keyof typeof project])))
    throw new Error('工程与成品清单不一致，请重新构建。')
  await run('dotnet', [pack, 'validate', directory, platform], assets)
  return { ...project, directory, platform }
}

export async function buildProject(root: string, platform: string) {
  checkPlatform(platform)
  await inspectProject(root)
  checkDirectory(join(root, 'dist', platform))
  await run(process.execPath, [join(root, 'build.mjs'), platform], root)
  return validateProject(root, platform)
}

export async function verifyRelease(directory: string, id: string) {
  checkId(id)
  checkDirectory(directory)
  const report = await run('dotnet', [pack, 'verify', directory, id], assets)
  return { id, directory, report }
}

// 仅供作者本地 CLI 使用，不在 MCP 或工作台注册密钥操作。
function localOnly() {
  if (process.env.GITHUB_ACTIONS === 'true') throw new Error('GitHub Actions 仅用于校验已签名的产物。')
}

export async function generateKey(keyFile: string) {
  localOnly()
  const { createSigningKey } = await scaffold()
  return { fingerprint: createSigningKey(resolve(keyFile)) as string }
}

export async function packageRelease(root: string, platform: string, output: string, keyFile: string,
  marketName = '', description = '') {
  localOnly()
  checkDirectory(output)
  checkPlatform(platform)
  const key = resolve(keyFile)
  const dist = join(root, 'dist')
  if (contains(root, key) || contains(output, key)) throw new Error('签名私钥需要保存在工程与发布目录之外。')
  if (contains(output, root) || contains(dist, output)) throw new Error('发布目录不得覆盖工程或位于 dist 目录下。')
  const { id, directory } = await validateProject(root, platform)
  await run('dotnet', [pack, 'pack', directory, output, platform, marketName, description, '', key], assets, key)
  return verifyRelease(output, id)
}
