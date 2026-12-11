import { defineConfig } from 'vite'
import react from '@vitejs/plugin-react'
import { rendererAssets } from './renderer-assets.mjs'
import { fileURLToPath } from 'node:url'

export default defineConfig({
  plugins: [react(), rendererAssets(), {
    name: 'scene-inline-styles',
    enforce: 'post',
    generateBundle(_, bundle) {
      const entry = Object.values(bundle).find(file => file.type === 'chunk' && file.isEntry)
      if (!entry || entry.type !== 'chunk') throw new Error('缺少场景入口')
      for (const [key, file] of Object.entries(bundle)) {
        if (file.type !== 'asset' || !key.endsWith('.css')) continue
        entry.code = 'document.head.appendChild(document.createElement("style")).textContent=' + JSON.stringify(String(file.source)) + ';\n' + entry.code
        delete bundle[key]
      }
    }
  }],
  define: { 'process.env.NODE_ENV': JSON.stringify('production') },
  resolve: { dedupe: ['react','react-dom','antd','@ant-design/icons','@roundtable/scene-sdk'], alias: { '@': fileURLToPath(new URL('./src', import.meta.url)) } },
  build: { lib: { entry: fileURLToPath(new URL('./src/index.tsx', import.meta.url)), formats: ['es'], fileName: () => 'index.js' },
    rolldownOptions: { output: { codeSplitting: false } } }
})
