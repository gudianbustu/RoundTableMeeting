import { copyFileSync, mkdirSync, readFileSync, statSync } from 'node:fs'
import { createRequire } from 'node:module'
import { dirname, join } from 'node:path'

// 只组合发布目录中同时有 SQLite 和 SkiaSharp 的目标。macOS 的 SkiaSharp 是通用二进制。
export const platforms = [
  'win-x64', 'win-arm64', 'win-x86', 'osx-x64', 'osx-arm64',
  'linux-x64', 'linux-arm64', 'linux-arm', 'linux-x86', 'linux-riscv64',
  'linux-musl-x64', 'linux-musl-arm64', 'linux-musl-arm', 'linux-musl-riscv64',
].map(rid => {
  const [system, ...parts] = rid.split('-')
  const arch = parts.at(-1)!
  const cpu = arch === 'x86' ? 'ia32' : arch
  const os = system === 'win' ? 'win32' : system === 'osx' ? 'darwin' : system
  const libc = os === 'linux' ? (parts[0] === 'musl' ? 'musl' : 'glibc') : undefined
  const suffix = os === 'win32' ? 'dll' : os === 'darwin' ? 'dylib' : 'so'
  const files = [
    rid + '/native/' + (os === 'win32' ? '' : 'lib') + 'e_sqlite3.' + suffix,
    (os === 'darwin' ? 'osx' : rid) + '/native/libSkiaSharp.' + suffix,
  ]
  return { rid, os, cpu, libc, files }
})

export function currentPlatform() {
  const os = process.platform
  const cpu = process.arch === 'ia32' ? 'x86' : process.arch
  if (os === 'linux') {
    const report = process.report.getReport() as { header: { glibcVersionRuntime?: string } }
    return (report.header.glibcVersionRuntime ? 'linux-' : 'linux-musl-') + cpu
  }
  return (os === 'win32' ? 'win' : os === 'darwin' ? 'osx' : os) + '-' + cpu
}

const require = createRequire(import.meta.url)
const main = require('../package.json')

export function nativeRuntime(rid: string) {
  const target = platforms.find(item => item.rid === rid)
  if (!target) throw Error('没有适用于 ' + rid + ' 的测试站原生包。')
  const name = main.name + '-' + rid
  try {
    // 源码调试直接读取本次 .NET 发布结果。正式包只使用 npm 安装的同版本依赖。
    let root = join(import.meta.dirname, '../assets/runtimes')
    if (!main.private) {
      const manifest = require.resolve(name + '/package.json')
      const installed = JSON.parse(readFileSync(manifest, 'utf8'))
      if (installed.name !== name || installed.version !== main.version) throw Error('版本不匹配')
      root = join(dirname(manifest), 'runtimes')
    }
    for (const file of target.files) {
      const info = statSync(join(root, file))
      if (!info.isFile() || !info.size) throw Error('原生库不完整')
    }
    return { root, files: target.files }
  } catch (cause) {
    const fix = main.private ? '请在 sdk/dev 执行 npm run assets。' :
      '请在安装目录执行 npm install --include=optional，确认 Node.js 和 .NET 使用相同的系统架构。'
    throw Error('无法加载 ' + name + '@' + main.version + '。' + fix, { cause })
  }
}

export function installNativeAssets(runtime: ReturnType<typeof nativeRuntime>, host: string) {
  for (const file of runtime.files) {
    const dest = join(host, 'runtimes', file)
    mkdirSync(dirname(dest), { recursive: true })
    copyFileSync(join(runtime.root, file), dest)
  }
}
