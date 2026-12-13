import { lstatSync, readdirSync } from 'node:fs'
import { join, resolve } from 'node:path'

export function checkAssets(root) {
  for (const file of ['client-sdk/index.d.ts', 'contracts/ISceneExtension.cs', 'scaffold.mjs', 'pack/MarketPack.dll',
    'host/RoundTableMeeting.dll', 'host/wwwroot/index.html', 'template/build.mjs', 'template/server/StarterScene.cs']) {
    if (!lstatSync(join(root, file), { throwIfNoEntry: false })?.isFile())
      throw Error('缺少 ' + file + '，请在仓库内运行 npm run assets。')
  }
  if (!readdirSync(join(root, 'scene-sdk')).some(file => /^RoundTableMeeting\.Scene\.Sdk\.[\d.]+\.nupkg$/.test(file)))
    throw Error('缺少配套的场景 SDK。')
  for (const item of readdirSync(root, { recursive: true, withFileTypes: true })) {
    if (item.isSymbolicLink() || /\.(db(-.*)?|sqlite|key|pem|pfx|pdb|env)$|^appsettings\..+\.json$|^\.env/i.test(item.name))
      throw Error('发行物中存在不应分发的文件 ' + item.name)
  }
}
if (import.meta.filename === resolve(process.argv[1])) checkAssets(resolve(import.meta.dirname, '../assets'))
