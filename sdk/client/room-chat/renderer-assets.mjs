import { createHash } from 'node:crypto'
import { readFile } from 'node:fs/promises'
import { basename } from 'node:path'
import { fileURLToPath } from 'node:url'

/** Emit renderer dependencies beside the scene entry and embed only their filenames. */
export function rendererAssets() {
  const suffix = '?scene-asset'
  let building = false
  return {
    name: 'room-chat-renderer-assets',
    enforce: 'pre',
    configResolved(config) {
      building = config.command === 'build'
    },
    resolveId(id) {
      if (id.endsWith(suffix)) return '\0scene-asset:' + id.slice(0, -suffix.length)
    },
    async load(id) {
      if (!id.startsWith('\0scene-asset:')) return
      const path = fileURLToPath(import.meta.resolve(id.slice('\0scene-asset:'.length)))
      this.addWatchFile(path)
      const source = await readFile(path)
      const name = createHash('sha256').update(source).digest('hex') + '-' + basename(path)
      if (building) this.emitFile({ type: 'asset', fileName: 'assets/' + name, source })
      return 'export default ' + JSON.stringify(name)
    },
  }
}
