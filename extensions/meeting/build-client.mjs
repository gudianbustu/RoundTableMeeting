import { build } from '../../sdk/client/room-chat/node_modules/vite/dist/node/index.js'
import { fileURLToPath } from 'node:url'

const root = fileURLToPath(new URL('../../sdk/client/room-chat/', import.meta.url))
await build({
  root,
  configFile: fileURLToPath(new URL('../../sdk/client/room-chat/vite.config.ts', import.meta.url)),
  build: { lib: { entry: fileURLToPath(new URL('./client/src/index.tsx', import.meta.url)) } },
})
