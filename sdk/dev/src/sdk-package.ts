import { lstatSync, readdirSync, readFileSync } from 'node:fs'
import { join } from 'node:path'
import { unzipSync } from 'fflate'

const id = 'RoundTableMeeting.Scene.Sdk'
const dll = 'lib/net10.0/' + id + '.dll'
const guidance = '请用当前开发工具新建临时工程，对比 sdk 目录后再重新构建。'

export function sdkPackage(directory: string) {
  if (!lstatSync(directory, { throwIfNoEntry: false })?.isDirectory()) throw Error('本地 sdk 必须是普通目录，不能使用链接。')
  const files = readdirSync(directory).filter(name => /^RoundTableMeeting\.Scene\.Sdk\..*\.nupkg$/i.test(name))
  if (files.length > 1) throw Error('发现多个场景 SDK 包，请仅保留配套版本。')
  const name = files[0]
  const sdkVersion = /^RoundTableMeeting\.Scene\.Sdk\.(\d+\.\d+\.\d+)\.nupkg$/.exec(name)?.[1]
  if (!sdkVersion) throw Error('缺少 RoundTableMeeting.Scene.Sdk 的本地 NuGet 包。')
  const path = join(directory, name)
  if (!lstatSync(path).isFile()) throw Error('SDK 包必须是普通文件，不能使用链接。')
  return { name, sdkVersion, path }
}

function check(valid: boolean) {
  if (!valid) throw Error('SDK 包结构异常。')
}

// 仅接受本工具随附的 PE32 纯 IL 类库布局。比较 CLI 头、方法体和完整元数据，
// 不把外围 PE 时间戳、调试目录（含绝对 PDB 路径）或 Win32 版本资源当作契约。
function managedContent(bytes: Buffer, version: string, commit?: string) {
  const pe = bytes.readUInt32LE(0x3c)
  const u32 = (offset: number) => bytes.readUInt32LE(offset)
  const section = pe + 24 + bytes.readUInt16LE(pe + 20)
  const raw = u32(section + 20)
  const rva = u32(section + 12)
  const cli = raw + 8
  check(bytes.toString('ascii', 0, 2) === 'MZ' && u32(pe) === 0x4550 && bytes.readUInt16LE(pe + 24) === 0x10b &&
    bytes.toString('ascii', section, section + 5) === '.text' && raw + u32(section + 16) <= bytes.length &&
    u32(pe + 232) === rva + 8 && u32(pe + 236) === 72 && u32(cli) === 72 && u32(cli + 16) === 1)
  const start = raw + u32(cli + 8) - rva
  const end = start + u32(cli + 12)
  check(start >= cli + 72 && u32(start) === 0x424a5342 && end <= raw + u32(section + 16) &&
    end === raw + u32(pe + 168) - rva && bytes.readUInt16LE(start + 30) === 5)

  let next = start + 108
  for (const [offset, name] of [[32, '#~'], [44, '#Strings'], [64, '#US'], [76, '#GUID'], [92, '#Blob']] as const) {
    const header = start + offset
    const size = u32(header + 4)
    check(start + u32(header) === next && bytes.toString('ascii', header + 8, header + 9 + name.length) === name + '\0')
    if (name === '#GUID') {
      check(size === 16) // 仅此 SDK 的单个模块标识 MVID
      bytes.fill(0, next, next + size)
    }
    if (name === '#Blob' && commit) {
      // 仅规范化与 nuspec 仓库提交一致的 InformationalVersion 特性。
      const value = Buffer.from(version + '+' + commit)
      const blob = Buffer.concat([Buffer.from([value.length + 5, 1, 0, value.length]), value, Buffer.alloc(2)])
      const position = bytes.indexOf(blob, next)
      check(position >= next && position + blob.length <= end && bytes.lastIndexOf(blob, end) === position)
      bytes.fill(0, position + 4 + version.length + 1, position + 4 + value.length)
    }
    next += size
  }
  check(next === end)
  return bytes.subarray(cli, end)
}

function contents(file: ReturnType<typeof sdkPackage>) {
  try {
    const archive = readFileSync(file.path)
    check(archive.readUInt32LE(0) === 0x04034b50)
    const names = new Set<string>()
    const files = unzipSync(archive, { filter({ name }) {
      check(!names.has(name.toLowerCase()))
      names.add(name.toLowerCase())
      return true
    } })
    const spec = id + '.nuspec'
    const xml = dll.slice(0, -3) + 'xml'
    const metadata = Object.keys(files).filter(name => /^package\/services\/metadata\/core-properties\/(?:[a-f0-9]{32}|nuget)\.psmdcp$/.test(name))
    const expected = [spec, dll, xml, '_rels/.rels', '[Content_Types].xml', ...metadata]
    check(metadata.length === 1 && names.size === expected.length && expected.every(name => files[name]?.length > 0))
    const manifest = new TextDecoder('utf-8', { fatal: true }).decode(files[spec])
    check(manifest.includes('<id>' + id + '</id>') && manifest.includes('<version>' + file.sdkVersion + '</version>'))
    const repository = /<repository type="git" commit="([0-9a-f]{40})" \/>/
    const commit = repository.exec(manifest)?.[1]
    return {
      nuspec: files[spec], dll: files[dll], xml: Buffer.from(files[xml]),
      spec: manifest.replace(repository, '<repository type="git" />'),
      managed: managedContent(Buffer.from(files[dll]), file.sdkVersion, commit),
    }
  } catch {
    throw Error('SDK 包损坏或不符合配套包结构。' + guidance)
  }
}

function equivalent(a: ReturnType<typeof contents>, b: ReturnType<typeof contents>) {
  return a.spec === b.spec && a.managed.equals(b.managed) && a.xml.equals(b.xml)
}

export function checkSdk(root: string, assets: string) {
  const local = sdkPackage(join(root, 'sdk'))
  const supported = sdkPackage(join(assets, 'scene-sdk'))
  if (local.sdkVersion !== supported.sdkVersion)
    throw Error('当前工程 SDK ' + local.sdkVersion + ' 与开发工具 SDK ' + supported.sdkVersion + ' 不匹配。' + guidance)
  const project = contents(local)
  const tool = contents(supported)
  if (!equivalent(project, tool))
    throw Error('SDK ' + local.sdkVersion + ' 同版但内容不同，编译器差异也可能导致此结果。' + guidance)

  // NuGet 会复用已解压的文件，仅检查缓存中的包名或 .sha512 无法发现 DLL 被替换。
  try {
    let path = root
    for (const part of ['server', 'obj', 'packages', id.toLowerCase(), local.sdkVersion]) {
      path = join(path, part)
      const stat = lstatSync(path, { throwIfNoEntry: false })
      if (!stat) return local.sdkVersion
      check(stat.isDirectory())
    }
    const cached = join(path, local.name.toLowerCase())
    check(lstatSync(cached).isFile())
    const restored = contents({ ...local, path: cached })
    check(equivalent(restored, project))
    const spec = join(path, id.toLowerCase() + '.nuspec')
    check(lstatSync(spec).isFile() && readFileSync(spec).equals(restored.nuspec))
    for (const part of ['lib', 'net10.0']) {
      path = join(path, part)
      check(lstatSync(path).isDirectory())
    }
    const library = join(path, id + '.dll')
    check(lstatSync(library).isFile() && readFileSync(library).equals(restored.dll))
  } catch {
    throw Error('工程 SDK 缓存与本地包不一致、损坏或含链接，请检查 server/obj/packages，清理工程缓存后重新还原。')
  }
  return local.sdkVersion
}
