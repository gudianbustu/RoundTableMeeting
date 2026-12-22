import assert from 'node:assert/strict'
import { execFileSync } from 'node:child_process'
import { cp, link, mkdir, mkdtemp, readFile, rename, rm, symlink, writeFile } from 'node:fs/promises'
import { tmpdir } from 'node:os'
import { join, resolve } from 'node:path'
import { test } from 'node:test'
import { unzipSync, zipSync } from 'fflate'
import { buildProject, createProject, environment, inspectProject, packageRelease, validateProject } from '../dist/project.js'

const id = 'RoundTableMeeting.Scene.Sdk'
const dll = 'lib/net10.0/' + id + '.dll'

async function fixture(t) {
  const dir = await mkdtemp(join(tmpdir(), '圆桌 开发-'))
  t.after(() => rm(dir, { force: true, recursive: true }))
  const root = join(dir, '插件 工程')
  const { platform, sdkVersion } = await environment()
  const name = id + '.' + sdkVersion + '.nupkg'
  const project = await createProject(root, 'hello', '问候')
  const sdk = join(root, 'sdk', name)
  const cache = join(root, 'server/obj/packages', id.toLowerCase(), sdkVersion)
  return { root, dir, platform, project, sdk, sdkVersion, cache, name }
}

test('只读预检检查指定平台成品的 ESM、别名和提醒模块，不执行任何代码或触及签名输出', async t => {
  const { root, dir, platform, project } = await fixture(t)
  const manifest = join(root, 'extension.json')
  const data = JSON.parse(await readFile(manifest))
  data.reminder = { entry: 'client/reminder.js' }
  await writeFile(manifest, JSON.stringify(data))
  const reminder = join(root, data.reminder.entry)
  await writeFile(reminder, 'export function getNotification() { return null }')
  const source = join(root, project.client)
  await writeFile(source, 'export function mount( {')
  await assert.rejects(buildProject(root, platform), /网页入口预检 client\/index.js 第 1 行第 \d+ 列.*语法/)
  const valid = 'throw Error("不可执行"); const render = async () => {}; export { render as mount }'
  await writeFile(source, valid)
  const { directory } = await buildProject(root, platform)
  const entry = join(directory, project.client)
  await writeFile(join(root, 'build.mjs'), 'throw Error("不可执行")')
  const check = () => validateProject(root, platform)
  for (const js of [
    'export function mount(){}', 'export const mount = () => {}',
    '#!/usr/bin/env node\nconst undefined = () => {}; export const mount = undefined',
    'function NaN() {}; export { NaN as mount }',
    'const { Infinity } = handlers; export const mount = Infinity',
    '{ var undefined = () => {} } export const mount = undefined',
    'export let mount; for (mount of handlers) {}',
    'export const mount = (setup(), () => {})',
    'export let mount = undefined; mount = () => {}',
    'export function* mount() {}; mount = () => {}',
    'export { f as "mount" }; function f(){}', 'export const { mount } = factory()',
    'export let mount; mount = () => {}', 'let f = null; if (ready) f = action; export { f as mount }', 'export default function mount(){}; export { mount }',
  ]) {
    await writeFile(entry, js)
    await check()
  }
  for (const [js, reason] of [
    ['export const broken = ; // SECRET', /语法/],
    ['export const other = 1', /缺少具名导出 mount/],
    ['/* export function mount(){} */ const s = "export { mount }"', /缺少具名导出 mount/],
    ['export default function mount(){}', /缺少具名导出 mount/],
    ['const bad = 42; export {bad as mount}', /可调用/],
    ['export class mount {}', /可调用/],
    ['export let mount;', /可调用/],
    ['let f = false; export { f as mount }', /可调用/],
    ['export const mount = null', /可调用/],
    ['export const mount = undefined', /第 1 行第 22 列.*mount.*可调用/],
    ['const fn=NaN;export {fn as mount}', /第 1 行第 10 列.*mount.*可调用/],
    ['const n = Infinity; export const mount = n', /第 1 行第 11 列.*mount.*可调用/],
    ['export function* mount(){}', /第 1 行第 8 列.*mount.*生成器/],
    ['export function* mount(){ for (const item of items) yield item }', /生成器/],
    ['function f(undefined){}; export const mount = (setup(), undefined)', /可调用/],
    ['const f = async function* () {}; export { f as mount }', /第 1 行第 11 列.*mount.*生成器/],
    ['function* f(){}; const view = f; export { view as mount }', /第 1 行第 1 列.*mount.*生成器/],
    ['export { mount } from "./SECRET.js"', /单文件/],
    ['import "./SECRET.js"; export function mount(){}', /单文件/],
  ]) {
    await writeFile(entry, js)
    await assert.rejects(check, error => {
      assert.match(error.message, /网页入口预检 client\/index.js/)
      assert.match(error.message, reason)
      assert.doesNotMatch(error.message, /SECRET|不可执行/)
      return true
    })
  }

  const output = join(dir, 'release')
  const key = join(dir, 'unused')
  await mkdir(output)
  await writeFile(join(output, 'roundtable-market.json'), 'original')
  await writeFile(key, 'not a key')
  await assert.rejects(packageRelease(root, platform, output, key), /网页入口预检/)
  assert.equal(await readFile(key, 'utf8'), 'not a key')
  assert.equal(await readFile(join(output, 'roundtable-market.json'), 'utf8'), 'original')
  await writeFile(entry, valid)
  const builtReminder = join(directory, data.reminder.entry)
  for (const js of [
    'throw Error("不可执行"); const getNotification = () => null; export { getNotification }',
    'export { getNotification as "getNotification" }; function getNotification() {}',
    'const f = () => null; export { f as getNotification }; const getNotification = f',
    'const { getNotification } = handlers; export { getNotification }',
  ]) {
    await writeFile(builtReminder, js)
    await check()
  }
  for (const js of [
    'const f = () => null; export { f as getNotification }',
    'function f() { const getNotification = "SECRET" }\nexport { f as "getNotification" }',
  ]) {
    await writeFile(builtReminder, js)
    await assert.rejects(check, error => {
      assert.match(error.message, /client\/reminder.js 第 \d+ 行第 \d+ 列.*本地.*getNotification.*声明.*导出/)
      assert.doesNotMatch(error.message, /SECRET/)
      return true
    })
  }
  await writeFile(builtReminder, 'const getNotification = 0, f = () => null; export { f as getNotification }')
  await assert.rejects(check, /本地.*getNotification.*可调用/)
  await writeFile(builtReminder, 'function getNotification() {}')
  await assert.rejects(check, /client\/reminder.js.*getNotification/)
  await rm(entry)
  await link(source, entry)
  await assert.rejects(check, /client\/index.js.*链接/)
  await rename(join(directory, 'client'), join(directory, 'previous'))
  await symlink(join(root, 'client'), join(directory, 'client'), process.platform === 'win32' ? 'junction' : 'dir')
  await assert.rejects(check, /client\/index.js.*链接/)
})

test('SDK 按包内实际内容比对，忽略重压缩和归档时间，拒绝损坏、同名条目、错包和多版本', async t => {
  const { root, platform, sdk } = await fixture(t)
  const original = await readFile(sdk)
  const files = unzipSync(original)
  const repacked = zipSync(files, { level: 0, mtime: new Date(2000, 0, 1) })
  assert.notDeepEqual(original, repacked)
  await writeFile(sdk, repacked)
  await inspectProject(root)
  const other = join(root, 'sdk', id + '.9.9.9.nupkg')
  await cp(sdk, other)
  await assert.rejects(inspectProject(root), /多个场景 SDK/)
  await rm(other)
  await writeFile(sdk, 'broken')
  await assert.rejects(inspectProject(root), /SDK 包损坏/)
  // 构造重复的中央目录项（对象键本身不能重名）。
  const duplicate = Buffer.from(zipSync({ ...files, [dll.toLowerCase()]: files[dll] }))
  for (let index = duplicate.indexOf(dll.toLowerCase()); index >= 0; index = duplicate.indexOf(dll.toLowerCase(), index + 1))
    duplicate.write(dll, index)
  await writeFile(sdk, duplicate)
  await assert.rejects(inspectProject(root), /SDK 包损坏/)
  const bad = files[dll].slice()
  bad[0] = 0
  await writeFile(sdk, zipSync({ ...files, [dll]: bad }))
  await assert.rejects(inspectProject(root), /SDK 包损坏/)
  const changed = files[dll].slice()
  const label = Buffer.from(changed).indexOf('ISceneExtension')
  assert.ok(label > 0)
  changed[label] ^= 1
  await writeFile(sdk, zipSync({ ...files, [dll]: changed }))
  await assert.rejects(inspectProject(root), /同版但内容不同.*临时工程/)
  await writeFile(join(root, 'build.mjs'), 'throw Error("不可执行")')
  await assert.rejects(buildProject(root, platform), /同版但内容不同/)
})

test('同版 SDK 只改变方法体的返回常量，保留全部元数据也应拒绝', async t => {
  const { root, sdk } = await fixture(t)
  const files = unzipSync(await readFile(sdk))
  const image = Buffer.from(files[dll])
  // 随包 IL 中连续两个 tiny 方法，指令分别为 ldc.i4.1 / ldc.i4.0 后接 ret。
  const pair = Buffer.from([0x0a, 0x17, 0x2a, 0x0a, 0x16, 0x2a])
  const text = image.indexOf('.text\0')
  const metadata = image.indexOf('BSJB')
  const first = image.indexOf(pair)
  assert.ok(text > 0 && first > text && first + pair.length <= metadata)
  assert.equal(image.lastIndexOf(pair), first)
  // 用 .text 节的虚拟地址和文件位置换算 RVA，再核对元数据中的相邻 MethodDef 行。
  const rva = first - image.readUInt32LE(text + 20) + image.readUInt32LE(text + 12)
  const address = Buffer.alloc(4)
  address.writeUInt32LE(rva)
  const row = image.indexOf(address, metadata)
  assert.ok(row >= metadata)
  assert.equal(image.readUInt32LE(row + 14), rva + 3)
  image[first + 4] = 0x17
  assert.deepEqual(image.subarray(metadata), Buffer.from(files[dll]).subarray(metadata))
  await writeFile(sdk, zipSync({ ...files, [dll]: image }))
  await assert.rejects(inspectProject(root), /同版但内容不同/)
})

test('独立测试工程与模板直接还原和脚本构建均使用工程 SDK，拒绝已污染的工程缓存', async t => {
  const { root, dir, sdk, sdkVersion, cache, name, platform } = await fixture(t)
  const global = join(dir, '模拟全局缓存')
  const local = await readFile(sdk)
  const files = unzipSync(local)
  const old = files[dll].slice()
  old[Buffer.from(old).indexOf('ISceneExtension')] ^= 1
  const wrong = Buffer.from(zipSync({ ...files, [dll]: old }))
  const cached = name.toLowerCase()
  const stale = join(global, id.toLowerCase(), sdkVersion)
  const options = { cwd: root, env: { ...process.env, NUGET_PACKAGES: global }, encoding: 'utf8' }
  // 用真实还原在临时 NUGET_PACKAGES 中填入同名、同版、不同契约的包。
  await writeFile(join(dir, name), wrong)
  const seed = join(dir, 'Seed.csproj')
  await writeFile(seed, '<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><TargetFramework>net10.0</TargetFramework>' +
    '</PropertyGroup><ItemGroup><PackageReference Include="' + id + '" Version="' + sdkVersion + '" /></ItemGroup></Project>')
  execFileSync('dotnet', ['restore', seed, '--source', dir], options)
  const tests = join(root, 'tests')
  await mkdir(tests)
  await writeFile(join(tests, 'Probe.csproj'), [
    '<Project Sdk="Microsoft.NET.Sdk">',
    '  <PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup>',
    '  <ItemGroup><ProjectReference Include="../server/Starter.csproj" /></ItemGroup>',
    '</Project>',
  ].join('\r\n'))
  await writeFile(join(tests, 'Probe.cs'), 'public class Probe { public RoundTableMeeting.Scene.Sdk.ISceneExtension Scene => new StarterScene(); }')
  async function verify(folder) {
    const assets = JSON.parse(await readFile(join(root, folder, 'obj/project.assets.json')))
    assert.deepEqual(Object.keys(assets.packageFolders).map(path => resolve(path)), [join(root, 'server/obj/packages')])
    assert.equal(assets.libraries[id + '/' + sdkVersion].path, id.toLowerCase() + '/' + sdkVersion)
    assert.deepEqual(await readFile(join(cache, cached)), local)
    assert.deepEqual(await readFile(join(cache, dll)), Buffer.from(files[dll]))
    assert.deepEqual(await readFile(join(stale, cached)), wrong)
    assert.deepEqual(await readFile(join(stale, dll)), Buffer.from(old))
  }
  execFileSync('dotnet', ['restore', 'server/Starter.csproj'], options)
  await verify('server')
  await rm(join(root, 'server/obj'), { recursive: true })
  execFileSync('dotnet', ['test', 'tests/Probe.csproj'], options)
  execFileSync('dotnet', ['build', 'tests/Probe.csproj', '--no-restore'], options)
  await verify('tests')
  await rm(join(root, 'server/obj'), { recursive: true })
  execFileSync(process.execPath, ['build.mjs', platform], options)
  await verify('server')
  await inspectProject(root)
  await writeFile(sdk, zipSync(files, { level: 0 }))
  await inspectProject(root)
  await writeFile(sdk, local)
  await writeFile(join(cache, dll), old)
  execFileSync('dotnet', ['restore', 'server/Starter.csproj'], options)
  await assert.rejects(inspectProject(root), /工程 SDK 缓存/)
  assert.deepEqual(await readFile(join(cache, dll)), Buffer.from(old))
  await writeFile(join(cache, dll), files[dll])
  await writeFile(join(cache, cached), wrong)
  await assert.rejects(buildProject(root, platform), /工程 SDK 缓存/)
  assert.deepEqual(await readFile(join(cache, cached)), wrong)
})
