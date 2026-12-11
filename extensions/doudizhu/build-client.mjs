import { build } from '../../sdk/client/room-chat/node_modules/vite/dist/node/index.js'
import { fileURLToPath, pathToFileURL } from 'node:url'
import { writeFile } from 'node:fs/promises'

// The scene iframe loads one module, including its shared UI components.
export async function bundleClient() {
  const result=await build({configFile:false,logLevel:'error',
    root:fileURLToPath(new URL('../../sdk/client/room-chat',import.meta.url)),
    define:{'process.env.NODE_ENV':JSON.stringify('production')},
    resolve:{alias:{'@':fileURLToPath(new URL('../../sdk/client/room-chat/src',import.meta.url))},dedupe:['react','react-dom','antd','@ant-design/icons','@roundtable/scene-sdk']},
    oxc:{jsx:{runtime:'automatic'}},
    build:{write:false,rolldownOptions:{output:{codeSplitting:false}},lib:{entry:fileURLToPath(new URL('./client/index.js',import.meta.url)),formats:['es']}}})
  const output=result[0].output
  const css=output.filter(file=>file.type==='asset' && file.fileName.endsWith('.css')).map(file=>file.source).join('\n')
  return Buffer.from('document.head.appendChild(document.createElement("style")).textContent='+JSON.stringify(css)+';\n'+
    output.find(file=>file.type==='chunk' && file.isEntry).code)
}

if (process.argv[1] && import.meta.url===pathToFileURL(process.argv[1]).href)
  await writeFile(process.argv[2],await bundleClient())
