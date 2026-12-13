import { strict as assert } from 'node:assert'
import { spawnSync } from 'node:child_process'
import { createHash } from 'node:crypto'
import { mkdtempSync, readdirSync, readFileSync, rmSync } from 'node:fs'
import { tmpdir } from 'node:os'
import { join } from 'node:path'
import { test } from 'node:test'

const build = join(import.meta.dirname, 'build-official.ps1')
const json = path => JSON.parse(readFileSync(path, 'utf8'))

function invoke(output, ...args) {
  const result = spawnSync('pwsh', ['-NoProfile', '-NonInteractive', '-File', build, '-Output', output, ...args],
    { encoding: 'utf8' })
  if (result.error) throw result.error
  return result
}

test('官方脚本拒绝越界 ID 和未指定具体平台的安装包', t => {
  const output = mkdtempSync(join(tmpdir(), 'roundtable-invalid-'))
  t.after(() => rmSync(output, { recursive: true, force: true }))
  const traversal = invoke(output, '-Id', '../sdk')
  assert.notEqual(traversal.status, 0)
  assert.match(traversal.stderr, / ID/)
  const all = invoke(output, '-Id', 'gomoku', '-Platform', 'all')
  assert.notEqual(all.status, 0)
  assert.match(all.stderr, /win-x64/)
  const unsigned = invoke(output, '-Id', 'gomoku')
  assert.notEqual(unsigned.status, 0)
  assert.match(unsigned.stderr, /-Key/)
  assert.deepEqual(readdirSync(output), [])
})

test('独立构建五子棋，生成与市场清单匹配的 Windows 和 Linux 附件', t => {
  const output = mkdtempSync(join(tmpdir(), 'roundtable official-'))
  t.after(() => rmSync(output, { recursive: true, force: true }))
  const secrets = mkdtempSync(join(tmpdir(), 'roundtable-keys-'))
  t.after(() => rmSync(secrets, { recursive: true, force: true }))
  const key = join(secrets, 'test.pem')
  const cli = join(import.meta.dirname, 'cli.mjs')
  const generated = spawnSync(process.execPath, [cli, 'keygen', key], { encoding: 'utf8' })
  assert.equal(generated.status, 0, generated.stderr)
  const result = invoke(output, '-Id', 'gomoku', '-Description', '邀请伙伴对弈', '-Key', key)
  assert.equal(result.status, 0, result.stdout + result.stderr)
  const manifest = json(join(import.meta.dirname, '../../extensions/gomoku/extension.json'))
  const { plugins } = json(join(output, 'roundtable-market.json'))
  const game = plugins.find(plugin => plugin.id === manifest.id)
  assert.equal(game.description, '邀请伙伴对弈')
  assert.equal(game.version, manifest.version)
  assert.equal(game.release, 'gomoku-v' + manifest.version)
  assert.deepEqual(game.packages.map(p => p.platform).sort(), ['linux-x64', 'win-x64'])
  for (const { platform, asset, sha256, publicKey, signature } of game.packages) {
    assert.equal(Buffer.from(signature, 'base64').length, 64)
    assert.ok(generated.stdout.includes(createHash('sha256').update(Buffer.from(publicKey, 'base64')).digest('hex')))
    assert.equal(asset, ['gomoku', manifest.version, platform].join('-') + '.zip')
    assert.equal(createHash('sha256').update(readFileSync(join(output, asset))).digest('hex'), sha256)
  }
  const checked = spawnSync(process.execPath, [cli, 'verify', output, '--id', 'gomoku'], { encoding: 'utf8' })
  assert.equal(checked.status, 0, checked.stdout + checked.stderr)
})

test('GitHub 工作流只能读取及校验作者已经签名的发行包', () => {
  const workflow = readFileSync(join(import.meta.dirname, '../../.github/workflows/publish-market.yml'), 'utf8')
  assert.match(workflow, /contents: read/)
  assert.match(workflow, /cli\.mjs verify-github/)
  assert.doesNotMatch(workflow, /contents: write|upload-artifact|gh release create|build-official|secrets\.|--key|keygen/)
})
