import { defineConfig } from 'vitest/config'
import react from '@vitejs/plugin-react'
import { fileURLToPath } from 'node:url'

export default defineConfig({
  plugins: [react()],
  resolve: { dedupe: ['react','react-dom','antd','@ant-design/icons','@roundtable/scene-sdk'], alias: { '@': fileURLToPath(new URL('./src',import.meta.url)) } },
  test: { environment:'jsdom', setupFiles:['./testSetup.ts'] },
})
