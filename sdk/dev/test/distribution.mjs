import assert from 'node:assert/strict'
import { execFileSync } from 'node:child_process'
import { existsSync, readFileSync, readdirSync, writeFileSync } from 'node:fs'
import { join } from 'node:path'
import { pathToFileURL } from 'node:url'
import { platforms } from '../dist/native.js'
import { releaseFiles, source } from '../scripts/release.mjs'

const { name, version } = source

// 在临时项目里替换下载地址，仍由 npm 根据主包的可选依赖和子包平台声明进行选择。
export function installRelease(work, rid, flags = []) {
  const local = Object.fromEntries(releaseFiles.map(file => [file.name, pathToFileURL(file.archive).href]))
  const { [name]: main, ...overrides } = local
  writeFileSync(join(work, 'package.json'), JSON.stringify({ private: true, dependencies: { [name]: main }, overrides }))
  execFileSync(process.execPath, [process.env.npm_execpath, 'install', '--no-audit', '--no-fund',
    '--ignore-scripts', '--prefer-offline', ...flags], { cwd: work, stdio: 'pipe' })
  const installed = join(work, 'node_modules', name)
  const manifest = JSON.parse(readFileSync(join(installed, 'package.json'), 'utf8'))
  assert.equal(manifest.name, name)
  assert.equal(manifest.version, version)
  assert.deepEqual(manifest.optionalDependencies, Object.fromEntries(Object.keys(overrides).map(key => [key, version])))
  assert.ok(!manifest.scripts && !manifest.private)
  for (const path of ['assets/host/runtimes', 'assets/runtimes', 'assets/host/AvatarSeed'])
    assert.ok(!existsSync(join(installed, path)), path)
  const scope = join(work, 'node_modules/@roundtablemeeting')
  assert.deepEqual(readdirSync(scope).sort(), rid ? ['dev', 'dev-' + rid] : ['dev'])
  if (rid) {
    const root = join(scope, 'dev-' + rid)
    const target = platforms.find(item => item.rid === rid)
    assert.equal(JSON.parse(readFileSync(join(root, 'package.json'), 'utf8')).version, version)
    const files = readdirSync(join(root, 'runtimes'), { recursive: true, withFileTypes: true })
      .filter(item => item.isFile()).map(item => join(item.parentPath, item.name)).sort()
    assert.deepEqual(files, target.files.map(file => join(root, 'runtimes', file)).sort())
  }
  return installed
}
