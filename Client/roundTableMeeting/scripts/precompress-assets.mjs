import { globSync, readFileSync, writeFileSync } from 'node:fs'
import { join } from 'node:path'
import { fileURLToPath } from 'node:url'
import { brotliCompressSync, constants, gzipSync } from 'node:zlib'

const assets = fileURLToPath(new URL('../dist/assets/', import.meta.url))
for (const name of globSync('**/*.{js,css}', { cwd: assets })) {
  const path = join(assets, name)
  const source = readFileSync(path)
  writeFileSync(path + '.br', brotliCompressSync(source, {
    params: { [constants.BROTLI_PARAM_QUALITY]: 11, [constants.BROTLI_PARAM_MODE]: constants.BROTLI_MODE_TEXT },
  }))
  writeFileSync(path + '.gz', gzipSync(source, { level: 9 }))
}
