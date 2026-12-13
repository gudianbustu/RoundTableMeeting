import { readFileSync } from 'node:fs'
import { join, resolve } from 'node:path'
import { platforms } from '../dist/native.js'

export const dev = resolve(import.meta.dirname, '..')
export const source = JSON.parse(readFileSync(join(dev, 'package.json'), 'utf8'))
export const scratch = resolve(dev, '../../.local')
export const output = join(scratch, 'roundtablemeeting-dev-' + source.version)

// 平台包必须先于引用它们的主包发布。
export const releaseFiles = [...platforms.map(item => source.name + '-' + item.rid), source.name].map(name => ({
  name,
  archive: join(output, name.slice(1).replace('/', '-') + '-' + source.version + '.tgz'),
}))
