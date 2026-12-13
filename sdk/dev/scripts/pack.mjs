import { execFileSync } from 'node:child_process'
import { cpSync, existsSync, mkdirSync, mkdtempSync, renameSync, rmSync, writeFileSync } from 'node:fs'
import { join } from 'node:path'
import { installNativeAssets, nativeRuntime, platforms } from '../dist/native.js'
import { checkAssets } from './check-assets.mjs'
import { dev, output, scratch, source } from './release.mjs'

const assets = join(dev, 'assets')
const { name, version, repository, homepage, bugs } = source
const stage = mkdtempSync(join(scratch, 'npm-pack-'))
const archives = join(stage, 'archives')

function packRelease() {
  checkAssets(assets)
  const optionalDependencies = {}
  const dirs = []
  mkdirSync(archives)
  for (const platform of platforms) {
    const { rid, cpu, os, libc } = platform
    const child = name + '-' + rid
    const dir = join(stage, rid)
    optionalDependencies[child] = version
    installNativeAssets(nativeRuntime(rid), dir)
    const metadata = {
      name: child, version, description: '圆桌插件开发测试站原生依赖 (' + rid + ')',
      repository, homepage, bugs, os: [os], cpu: [cpu], libc: libc && [libc],
      license: '(Apache-2.0 AND MIT)',
    }
    // 使用随本仓库构建工具提供的 Apache 2.0 标准条款文本。
    cpSync(join(dev, 'node_modules/typescript/LICENSE.txt'), join(dir, 'notices/Apache-2.0.txt'))
    for (const dependency of ['sqlitepclraw.lib.e_sqlite3', 'skiasharp.nativeassets.' +
      ({win32:'win32', darwin:'macos', linux:'linux.nodependencies'})[os]]) {
      cpSync(join(assets, 'notices/nuget', dependency), join(dir, 'notices', dependency), { recursive: true })
    }
    writeFileSync(join(dir, 'package.json'), JSON.stringify(metadata, null, 2))
    writeFileSync(join(dir, 'README.md'), '# ' + child + '\n\n由 ' + name + ' 自动选择。请安装主包。原生组件许可见 notices 目录。\n')
    dirs.push(dir)
  }
  const main = join(stage, 'main')
  mkdirSync(main)
  const { private: local, devDependencies, scripts, ...metadata } = source
  writeFileSync(join(main, 'package.json'), JSON.stringify({ ...metadata, optionalDependencies }, null, 2))
  for (const file of [...source.files, 'README.md', 'LICENSE']) {
    cpSync(join(dev, file), join(main, file), { recursive: true, filter: path => path !== join(assets, 'runtimes') })
  }
  if (existsSync(join(main, 'assets/runtimes')) || existsSync(join(main, 'assets/host/runtimes')))
    throw Error('主包不能内嵌平台运行库。')
  // 一次生成整套同版本归档，绝不在此脚本中上传。
  execFileSync(process.execPath, [process.env.npm_execpath, 'pack', '--ignore-scripts', '--offline',
    '--silent', '--pack-destination', archives, ...dirs, main], { cwd: stage, stdio: 'inherit' })
  const old = join(stage, 'previous')
  if (existsSync(output)) renameSync(output, old)
  try { renameSync(archives, output) }
  catch (error) {
    if (existsSync(old)) renameSync(old, output)
    throw error
  }
  console.log(output)
}

try { packRelease() }
finally { rmSync(stage, { recursive: true, force: true }) }
