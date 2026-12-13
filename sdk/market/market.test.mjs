import { strict as assert } from 'node:assert'
import { spawnSync } from 'node:child_process'
import { createHash, createPublicKey, verify } from 'node:crypto'
import { mkdtempSync, readFileSync, readdirSync, rmSync, symlinkSync, unlinkSync, writeFileSync } from 'node:fs'
import { tmpdir } from 'node:os'
import { dirname, join } from 'node:path'
import { test } from 'node:test'
import { fileURLToPath } from 'node:url'

const here = dirname(fileURLToPath(import.meta.url))
const cli = join(here, 'cli.mjs')
const json = path => JSON.parse(readFileSync(path, 'utf8'))

function run(cwd, executable, args, failure) {
  const result = spawnSync(executable, args, { cwd, encoding: 'utf8' })
  if (result.error) throw result.error
  const output = result.stdout + result.stderr
  if (failure) {
    assert.notEqual(result.status, 0, output)
    assert.match(output, failure)
  } else assert.equal(result.status, 0, output)
  return output
}

// 独立计算协议载荷，防止签名和验证端同时改变编码却未被发现。
function verifyPackage(plugin, pkg) {
  const fields = []
  function number(length) {
    const word = Buffer.alloc(4)
    word.writeUInt32BE(length)
    fields.push(word)
  }
  function text(value) {
    const bytes = Buffer.from(value, 'utf8')
    number(bytes.length)
    fields.push(bytes)
  }
  for (const value of ['RoundTableMeeting.market.package.v1', plugin.id, plugin.name, plugin.description,
    plugin.version, plugin.sdkVersion, plugin.release]) text(value)
  number(plugin.tags.length)
  plugin.tags.forEach(text)
  for (const value of [pkg.platform, pkg.asset, pkg.sha256, pkg.publicKey]) text(value)
  const key = createPublicKey({ key: Buffer.from(pkg.publicKey, 'base64'), type: 'spki', format: 'der' })
  assert.equal(key.asymmetricKeyDetails.namedCurve, 'prime256v1')
  assert.ok(verify('sha256', Buffer.concat(fields), { key, dsaEncoding: 'ieee-p1363' }, Buffer.from(pkg.signature, 'base64')))
}

test('从独立脚手架编译、打包到加载，验证多平台合并和发布保护', async t => {
  const root = mkdtempSync(join(tmpdir(), 'roundtable market-'))
  t.after(() => rmSync(root, { recursive: true, force: true }))
  const project = join(root, 'hello')
  const release = join(root, 'release')
  const index = join(release, 'roundtable-market.json')
  const dist = join(project, 'dist/win-x64')
  const entry = join(dist, 'extension.json')
  const key = join(root, 'local.pem')
  const other = join(root, 'other.pem')
  const info = run(root, process.execPath, [cli, 'keygen', key])
  assert.doesNotMatch(info, /PRIVATE KEY/)
  run(root, process.execPath, [cli, 'keygen', key], /EEXIST/)
  run(root, process.execPath, [cli, 'keygen', other])
  const pack = (rid, error, path = join(project, 'dist', rid), signer = key) =>
    run(root, process.execPath, [cli, 'pack', path, '--platform', rid, '--output', release, '--key', signer], error)
  run(root, process.execPath, [cli, 'init', project, '--id', 'greet', '--name', '示例场景'])
  run(root, process.execPath, [cli, 'init', project, '--id', 'greet', '--name', '重复创建'], /已存在/)
  for (const rid of ['win-x64', 'linux-x64']) {
    run(root, process.execPath, [join(project, 'build.mjs'), rid])
    pack(rid)
  }
  const first = json(index).plugins[0]
  first.packages.forEach(pkg => verifyPackage(first, pkg))
  const fingerprint = createHash('sha256').update(Buffer.from(first.packages[0].publicKey, 'base64')).digest('hex')
  assert.ok(info.includes(fingerprint))
  assert.ok(run(root, process.execPath, [cli, 'verify', release, '--id', 'greet']).includes(fingerprint))
  pack('win-x64')
  assert.deepEqual(json(index).plugins[0], first)
  pack('win-x64', /发布公钥/, dist, other)
  assert.equal(first.release, 'greet-v0.1.0')
  assert.deepEqual(first.packages.map(p => p.platform), ['win-x64', 'linux-x64'])
  const zip = join(release, first.packages[0].asset)
  assert.equal(createHash('sha256').update(readFileSync(zip)).digest('hex'), first.packages[0].sha256)
  run(here, 'dotnet', ['run', '--file', join(here, 'tests/TemplateTest.cs'), '--', zip])

  const heading = {}
  const client = { action: async name => ({ message: name }), onMembersChanged: () => () => {} }
  const { mount } = await import('data:text/javascript;base64,' + readFileSync(join(dist, 'client/index.js')).toString('base64'))
  const previous = globalThis.document
  try {
    globalThis.document = { createElement: () => ({ style: {} }) }
    const dispose = mount({ replaceChildren: child => { heading.current = child } }, client)
    await Promise.resolve()
    assert.equal(heading.current.textContent, 'greet')
    dispose()
    assert.equal(heading.current, undefined)
  } finally {
    globalThis.document = previous
  }

  const original = json(entry)
  const change = fields => writeFileSync(entry, JSON.stringify({ ...original, ...fields }))
  change({ id: 'other' })
  pack('win-x64')
  change({ version: '0.2.0' })
  pack('win-x64')
  const updated = json(index).plugins
  assert.deepEqual(updated.map(p => p.id), ['greet', 'other'])
  assert.equal(updated[0].packages.length, 1)
  assert.equal(updated[0].version, '0.2.0')
  const snapshot = readFileSync(index, 'utf8')
  change({ version: '0.1.0' })
  pack('win-x64', /降级/)
  change({ version: '0.2.0' })
  const unexpected = join(dist, 'client/state.bin')
  writeFileSync(unexpected, 'changed')
  pack('win-x64', /替换同版本/)
  writeFileSync(unexpected, 'SQLite format 3\0')
  pack('win-x64', /数据库/)
  writeFileSync(unexpected, readFileSync(key))
  pack('win-x64', /私钥材料/)
  unlinkSync(unexpected)
  const link = join(dist, 'client/link')
  symlinkSync(release, link, process.platform === 'win32' ? 'junction' : 'dir')
  pack('win-x64', /链接/)
  unlinkSync(link)
  pack('linux-x64', /目标平台/, dist)
  assert.equal(readFileSync(index, 'utf8'), snapshot)
  assert.ok(readdirSync(release).every(file => file.endsWith('.zip') || file === 'roundtable-market.json'))
  const tampered = json(index)
  tampered.plugins[0].name = '冒充其他插件'
  writeFileSync(index, JSON.stringify(tampered))
  run(root, process.execPath, [cli, 'verify', release, '--id', 'greet'], /签名校验失败/)
  writeFileSync(index, snapshot)
  writeFileSync(join(release, updated[0].packages[0].asset), 'changed')
  run(root, process.execPath, [cli, 'verify', release, '--id', 'greet'], /SHA-256/)
})
