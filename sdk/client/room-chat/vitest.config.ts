import { defineConfig } from 'vitest/config'
import react from '@vitejs/plugin-react'
import { rendererAssets } from './renderer-assets.mjs'
import { fileURLToPath } from 'node:url'

export default defineConfig({
  plugins: [react(), rendererAssets()],
  resolve: { dedupe: ['react','react-dom','antd','@ant-design/icons','@roundtable/scene-sdk'], alias: { '@': fileURLToPath(new URL('./src',import.meta.url)) } },
  test: { environment:'jsdom', setupFiles:['./testSetup.ts'] },
})
