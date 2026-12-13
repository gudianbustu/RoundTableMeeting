import { lstatSync, readdirSync, readFileSync } from 'node:fs'
import { join, resolve } from 'node:path'

export function checkAssets(root) {
  for (const file of ['client-sdk/index.d.ts', 'contracts/ISceneExtension.cs', 'scaffold.mjs', 'pack/MarketPack.dll',
    'host/RoundTableMeeting.dll', 'host/RoundTableMeeting.deps.json', 'host/wwwroot/index.html', 'host/wwwroot/roundtable-mark.png',
    'template/build.mjs', 'template/server/StarterScene.cs',
    'notices/web.md']) {
    if (!lstatSync(join(root, file), { throwIfNoEntry: false })?.isFile())
      throw Error('缺少 ' + file + '，请在仓库内运行 npm run assets。')
  }
  if (!readdirSync(join(root, 'scene-sdk')).some(file => /^RoundTableMeeting\.Scene\.Sdk\.[\d.]+\.nupkg$/.test(file)))
    throw Error('缺少配套的场景 SDK。')
  for (const item of readdirSync(root, { recursive: true, withFileTypes: true })) {
    if (item.isSymbolicLink() || item.name === 'AvatarSeed' || /^PinYinConverterCore\.dll$/i.test(item.name) ||
      (item.isFile() && /\.(db(-.*)?|sqlite|key|pem|pfx|pdb|env)$|^appsettings\..+\.json$|^\.env/i.test(item.name)))
      throw Error('发行物中存在不应分发的文件 ' + item.name)
  }
  // NuGet 裁剪按版本生效，升级间接依赖时也要检查最终宿主的依赖表。
  const { libraries } = JSON.parse(readFileSync(join(root, 'host/RoundTableMeeting.deps.json'), 'utf8'))
  if (Object.keys(libraries).some(id => /^PinYinConverterCore\//i.test(id)))
    throw Error('测试宿主包含未确认跨平台再分发授权的 PinYinConverterCore，请检查 NuGet 依赖。')
}
if (import.meta.filename === resolve(process.argv[1])) checkAssets(resolve(import.meta.dirname, '../assets'))
