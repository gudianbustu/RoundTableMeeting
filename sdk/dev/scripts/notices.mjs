import { copyFileSync, existsSync, mkdirSync, readFileSync, readdirSync, renameSync, rmSync } from 'node:fs'
import { join } from 'node:path'

// 读取本次还原和发布的实际依赖。原包没有许可证时保留原始元数据，不推定授权。
export function collectDevNotices(target, projectAssets) {
  const notices = join(target, 'notices')
  mkdirSync(notices)
  const vite = join(target, 'host', 'wwwroot', '.vite')
  renameSync(join(vite, 'license.md'), join(notices, 'web.md'))
  rmSync(vite, { recursive: true })

  const { packageFolders } = JSON.parse(readFileSync(projectAssets, 'utf8'))
  const { libraries } = JSON.parse(readFileSync(join(target, 'host', 'RoundTableMeeting.deps.json'), 'utf8'))
  for (const dependency of Object.values(libraries)) {
    if (dependency.type !== 'package') continue
    const path = dependency.path
    if (!/^[a-z0-9._-]+\/[a-z0-9.+-]+$/i.test(path) || path.split('/').some(s => s === '..' || s === '.'))
      throw Error('无效的 NuGet 依赖路径 ' + path)
    const source = Object.keys(packageFolders).map(folder => join(folder, path)).find(existsSync)
    if (!source) throw Error('未找到已还原的依赖 ' + path)
    const output = join(notices, 'nuget', path)
    mkdirSync(output, { recursive: true })
    for (const file of readdirSync(source, { withFileTypes: true })) {
      if (file.isFile() && /\.nuspec$|^(?:licen[cs]e|notice|third[-_ ]?party[-_ ]?notices?|copying|copyright)(?:[._ -].*)?$/i.test(file.name))
        copyFileSync(join(source, file.name), join(output, file.name))
    }
  }
}
