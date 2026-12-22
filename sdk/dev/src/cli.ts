#!/usr/bin/env node
import { resolve } from 'node:path'
import { parseArgs } from 'node:util'
import { DevSession } from './session.js'
import { startDeveloperMcp } from './mcp.js'
import { environment, generateKey, packageRelease, verifyRelease } from './project.js'

const usage = `圆桌插件开发工具
  roundtable-dev mcp [--workspace <工作区>]
  roundtable-dev doctor | guide | sdk [符号] | example
  roundtable-dev create <新目录> --id <标识> --name <显示名>
  roundtable-dev inspect [工程]
  roundtable-dev build | validate | check [工程] [--platform <RID>]
  roundtable-dev start [主工程] [--with-project <其他可信工程>]…
  roundtable-dev keygen <仓库外的新私钥文件>
  roundtable-dev pack [工程] --output <发行目录> [--platform <RID>] [--market-name <目录名称>] [--description <插件简介>]
  roundtable-dev verify <发行目录> --id <标识>
工程路径相对工作区。start 会执行工程并保持运行，Ctrl+C 清理本次测试数据。请仅在可信工程中运行。打包无需私钥。`

async function runDevCli() {
  const { values, positionals } = parseArgs({ allowPositionals: true, options: {
    'with-project': {type:'string', multiple:true}, workspace: {type:'string'}, id: {type:'string'}, name: {type:'string'}, platform: {type:'string'},
    output: {type:'string'}, 'market-name': {type:'string'}, description: {type:'string'},
    help: {type:'boolean', short:'h'},
  } })
  const [command, arg] = positionals
  if (values.help || !command) { console.log(usage); return }
  if ((values['with-project'] && command !== 'start') || positionals.length > 2 || (command === 'mcp' && arg)) throw Error(usage)
  const workspace = resolve(values.workspace || '.')
  const session = new DevSession(workspace)
  const project = arg ?? '.'
  const platform = values.platform
  const required = (value?: string) => {
    if (!value) throw Error(usage)
    return value
  }
  const output = (result: unknown) => console.log(JSON.stringify(result, null, 2))
  if (command === 'mcp' || command === 'start') {
    let closing = false
    const shutdown = async () => {
      if (closing) return
      closing = true
      try { await session.execute('dev_stop', {}) }
      catch { process.stderr.write('测试站点清理失败，请检查临时目录。\n'); process.exitCode = 1 }
      finally { process.stdin.pause() }
    }
    for (const signal of ['SIGINT','SIGTERM','SIGHUP'] as const) process.once(signal, shutdown)
    if (command === 'mcp') {
      process.stdin.once('end', shutdown)
      await startDeveloperMcp(session)
    } else output(await session.execute('dev_start', { project, additionalProjects: values['with-project'] }))
    return
  }

  switch (command) {
    case 'keygen': output(await generateKey(resolve(required(arg)))); return
    case 'pack': output(await packageRelease(resolve(workspace, project), platform ?? (await environment()).platform,
      resolve(required(values.output)), values['market-name'], values.description)); return
    case 'verify': output(await verifyRelease(resolve(required(arg)), required(values.id))); return
    case 'doctor': output(await session.execute('dev_diagnose', {})); return
    case 'guide': output(await session.execute('dev_get_guide', {})); return
    case 'example': output(await session.execute('dev_get_example', {})); return
    case 'sdk': output(await session.execute('dev_get_sdk', {symbol:arg})); return
    case 'create': output(await session.execute('dev_create', {project:required(arg),id:required(values.id),name:required(values.name)})); return
    case 'inspect': output(await session.execute('dev_inspect', {project})); return
    case 'build': case 'validate': case 'check':
      output(await session.execute(command === 'check' ? 'dev_check_release' : 'dev_' + command, {project,platform})); return
    default: throw Error(usage)
  }
}
runDevCli().catch(error => { console.error(error instanceof Error ? error.message : '开发命令失败。'); process.exitCode = 1 })
