import { mkdir, writeFile } from 'node:fs/promises'
import { dirname, join } from 'node:path'
import { fileURLToPath, pathToFileURL } from 'node:url'
import { build } from '../../sdk/client/room-chat/node_modules/vite/dist/node/index.js'
import { rendererAssets } from '../../sdk/client/room-chat/renderer-assets.mjs'

// The scene iframe imports one module. Shared attachment viewers use their own assets.
export async function bundleClient(destination) {
  const root = fileURLToPath(new URL('../../sdk/client/room-chat', import.meta.url))
  const result = await build({
    configFile: false, logLevel: 'error', root,
    plugins: [rendererAssets()],
    define: { 'process.env.NODE_ENV': JSON.stringify('production') },
    resolve: {
      alias: { '@': join(root, 'src') },
      dedupe: ['react', 'react-dom', 'antd', '@ant-design/icons', '@roundtable/scene-sdk']
    },
    oxc: { jsx: { runtime: 'automatic' } },
    build: {
      write: false, rolldownOptions: { output: { codeSplitting: false } },
      lib: { entry: fileURLToPath(new URL('./client/index.js', import.meta.url)), formats: ['es'] }
    }
  })
  const output = result[0].output
  if (destination) {
    await mkdir(join(destination, 'assets'), { recursive: true })
    for (const file of output.filter(f => f.type === 'asset' && f.fileName.startsWith('assets/'))) {
      await writeFile(join(destination, file.fileName), file.source)
    }
  }
  const css = output.filter(f => f.type === 'asset' && f.fileName.endsWith('.css')).map(f => f.source).join('\n')
  return Buffer.from('document.head.appendChild(document.createElement("style")).textContent=' +
    JSON.stringify(css) + ';\n' + output.find(f => f.type === 'chunk' && f.isEntry).code)
}

if (process.argv[1] && import.meta.url === pathToFileURL(process.argv[1]).href)
  await writeFile(process.argv[2], await bundleClient(dirname(process.argv[2])))
