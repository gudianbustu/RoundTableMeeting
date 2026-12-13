import assert from 'node:assert/strict'
import { appendFile, cp, mkdir, mkdtemp, readFile, rename, rm, symlink, writeFile } from 'node:fs/promises'
import { tmpdir } from 'node:os'
import { join } from 'node:path'
import { test } from 'node:test'
import { checkAssets } from '../scripts/check-assets.mjs'
import {
  buildProject, createProject, environment, generateKey, inspectProject,
  packageRelease, validateProject, verifyRelease,
} from '../dist/project.js'

async function workspace(t) {
  const cwd = await mkdtemp(join(tmpdir(), 'roundtable dev-'))
  t.after(() => rm(cwd, { recursive: true, force: true }))
  return { root: join(cwd, '问候'), output: join(cwd, 'release'), key: join(cwd, 'author.pem') }
}

test('开发工具禁止分发拼音组件或残留的宿主依赖声明', async t => {
  const { output } = await workspace(t)
  const assets = join(import.meta.dirname, '../assets')
  await cp(assets, output, { recursive: true, filter: file => file !== join(assets, 'runtimes') })
  checkAssets(output)

  const dll = join(output, 'host/PinYinConverterCore.dll')
  await writeFile(dll, '')
  assert.throws(() => checkAssets(output), /PinYinConverterCore/)
  await rm(dll)

  const file = join(output, 'host/RoundTableMeeting.deps.json')
  const deps = JSON.parse(await readFile(file, 'utf8'))
  deps.libraries['PinYinConverterCore/1.0.2'] = { type: 'package' }
  await writeFile(file, JSON.stringify(deps))
  assert.throws(() => checkAssets(output), /PinYinConverterCore/)
})

test('从包内模板创建独立工程，按同一 SDK 构建并使用市场规则校验', async t => {
  const { root } = await workspace(t)
  const { sdkVersion, platform } = await environment()
  const created = await createProject(root, 'welcome', '独立开发')
  assert.equal(created.sdkVersion, sdkVersion)
  assert.deepEqual(await inspectProject(root), created)
  assert.match(await readFile(join(root, 'sdk/scene.d.ts'), 'utf8'), /Scene/)
  await assert.rejects(() => createProject(root, 'other', '重复创建'), /目标已存在/)
  const build = await buildProject(root, platform)
  assert.equal(build.directory, join(root, 'dist', platform))
  assert.deepEqual(await validateProject(root, platform), build)

  const entry = join(build.directory, build.client)
  await appendFile(entry, '\n-----BEGIN PRIVATE KEY-----\n')
  await assert.rejects(() => validateProject(root, platform), /私钥/)
  await rm(entry)
  await assert.rejects(() => validateProject(root, platform), /入口/)
  await writeFile(join(root, 'extension.json'), JSON.stringify({ ...JSON.parse(await readFile(join(root, 'extension.json'))), version: '1.2.3' }))
  await assert.rejects(() => validateProject(root, platform), /成品清单/)
})

test('拒绝非法 ID、平台、路径、SDK 版本与链接输出，校验期间不执行工程脚本', async t => {
  const { root, output } = await workspace(t)
  const { platform, sdkVersion } = await environment()
  for (const id of ['../demo', 'invalid/id', 'a\\b', 'con', 'UPPER'])
    await assert.rejects(() => createProject(root, id, id), /插件 ID/)
  await createProject(root, 'hello', '问候')
  await writeFile(join(root, 'build.mjs'), 'throw Error("不应执行构建")')
  for (const name of ['../win-x64', 'a\\b', 'prn', 'linux-X64'])
    await assert.rejects(() => buildProject(root, name), /目标平台/)
  await mkdir(output)
  await symlink(output, join(root, 'dist'), process.platform === 'win32' ? 'junction' : 'dir')
  await assert.rejects(() => buildProject(root, platform), /链接/)
  await assert.rejects(() => validateProject(root, platform), /链接/)
  const file = join(root, 'extension.json')
  const data = JSON.parse(await readFile(file))
  await writeFile(file, JSON.stringify({ ...data, client: { entry: 'client/../../other.js' } }))
  await assert.rejects(() => inspectProject(root), /入口/)
  await writeFile(file, JSON.stringify(data))
  const sdk = version => join(root, 'sdk', 'RoundTableMeeting.Scene.Sdk.' + version + '.nupkg')
  await rename(sdk(sdkVersion), sdk(sdkVersion === '1.0.0' ? '2.0.0' : '1.0.0'))
  await assert.rejects(() => inspectProject(root), /SDK.*不匹配/)
})

test('作者本地签名后校验实际 ZIP，拒绝把密钥放进工程，识别成品篡改', async t => {
  const { root, output, key } = await workspace(t)
  const { platform } = await environment()
  const project = await createProject(root, 'hello', '问候')
  await buildProject(root, platform)
  await assert.rejects(() => packageRelease(root, platform, output, join(root, 'key.pem')), /工程与发布目录之外/)
  await assert.rejects(() => packageRelease(root, platform, join(root, 'dist', 'release'), key), /发布目录/)
  const { fingerprint } = await generateKey(key)
  await assert.rejects(() => generateKey(key), /EEXIST/)
  const result = await packageRelease(root, platform, output, key, '样例', '测试插件')
  assert.ok(result.report.includes(fingerprint))
  assert.ok(!JSON.stringify(result).includes('PRIVATE KEY'))
  assert.deepEqual(await verifyRelease(output, project.id), result)
  const { plugins } = JSON.parse(await readFile(join(output, 'roundtable-market.json')))
  await appendFile(join(output, plugins[0].packages[0].asset), 'modified')
  await assert.rejects(() => verifyRelease(output, project.id), /SHA-256/)
})
