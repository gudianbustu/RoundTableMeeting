import { execFileSync } from 'node:child_process'
import { releaseFiles } from './release.mjs'

console.log('逐包执行 npm publish --dry-run，不向 npm 上传。')
for (const { archive } of releaseFiles) {
  execFileSync(process.execPath, [process.env.npm_execpath, 'publish', archive, '--dry-run',
    '--access=public', '--ignore-scripts', '--registry=https://registry.npmjs.org/', '--loglevel=warn'],
    { stdio: 'inherit' })
}
