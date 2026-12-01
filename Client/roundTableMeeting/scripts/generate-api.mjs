import { execFileSync } from 'node:child_process'
import { cpSync, existsSync, mkdtempSync, readFileSync, readdirSync, rmSync, writeFileSync } from 'node:fs'
import { fileURLToPath } from 'node:url'
import { tmpdir } from 'node:os'
import { dirname, join, resolve } from 'node:path'
import { replaceGeneratedDirectory } from './replace-generated-directory.mjs'
import { normalizeGeneratedContent } from './normalize-generated-output.mjs'

const root = resolve(dirname(fileURLToPath(import.meta.url)), '..')
const repositoryRoot = resolve(root, '..', '..')
const output = join(root, 'src', 'api', 'generated')
const staging = mkdtempSync(join(tmpdir(), 'roundtable-kiota-'))
const inputStaging = mkdtempSync(join(tmpdir(), 'roundtable-openapi-'))
const url = process.env.OPENAPI_URL || 'http://localhost:5043/openapi/v1.json'
const timeout = Number(process.env.OPENAPI_READY_TIMEOUT_MS || 30000)
const started = Date.now()

try {
  let document
  while (Date.now() - started < timeout) {
    try {
      const response = await fetch(url)
      if (response.ok) {
        document = await response.json()
        break
      }
    } catch {
      // 服务启动期间持续轮询
    }
    await new Promise((resolvePromise) => setTimeout(resolvePromise, 250))
  }

  if (!document || typeof document.openapi !== 'string' || !document.openapi.startsWith('3.0') || typeof document.paths !== 'object') {
    throw new Error('OpenAPI endpoint was not ready or returned an invalid 3.0 document: ' + url)
  }

  const normalizeSchema = (schema) => {
    if (!schema || typeof schema !== 'object') return
    if (!('type' in schema) && schema.format === 'int64') schema.type = 'integer'
    // Kiota 会把仅接受 null 的分支生成为能匹配任意对象的模型。
    if (schema.oneOf?.length === 2) {
      const nullBranch = schema.oneOf.find(item => item.nullable && item.enum?.length === 1 && item.enum[0] === null)
      const model = schema.oneOf.find(item => typeof item.$ref === 'string')
      if (nullBranch && model) {
        delete schema.oneOf
        schema.allOf = [model]
        schema.nullable = true
      }
    }
    for (const value of Object.values(schema)) {
      if (Array.isArray(value)) value.forEach(normalizeSchema)
      else normalizeSchema(value)
    }
  }
  normalizeSchema(document)
  const normalizedOpenApi = join(inputStaging, 'openapi.json')
  writeFileSync(normalizedOpenApi, JSON.stringify(document), { encoding: 'utf8' })

  execFileSync('dotnet', [
    'tool', 'run', 'kiota', 'generate',
    '--language', 'TypeScript',
    '--openapi', normalizedOpenApi,
    '--output', staging,
    '--class-name', 'RoundTableMeetingApiClient',
    '--clean-output',
    '--additional-data',
  ], { cwd: repositoryRoot, stdio: 'inherit' })

  rmSync(join(staging, '.kiota.log'), { force: true })

  const files = []
  /** 收集所有生成文件以执行校验和规范化 */
  const visit = (directory) => {
    for (const entry of readdirSync(directory, { withFileTypes: true })) {
      const file = join(directory, entry.name)
      if (entry.isDirectory()) visit(file)
      else if (entry.isFile()) files.push(file)
    }
  }
  visit(staging)
  if (!files.some((file) => file.toLowerCase().endsWith('roundtablemeetingapiclient.ts'))) {
    throw new Error('Kiota output did not contain the expected client entry point.')
  }
  for (const file of files) {
    let content = normalizeGeneratedContent(file, readFileSync(file, 'utf8'))
    content = content.replace(/\r?\n/g, '\r\n').replace(/[ \t]+\r?\n/g, '\r\n')
    writeFileSync(file, content, { encoding: 'utf8' })
  }

  // 仅在生成完全成功后替换已校验的暂存目录
  replaceGeneratedDirectory(staging, output, {
    failBeforeInstall: process.env.KIOTA_TEST_FAIL_SWAP === '1',
    failAfterBackup: process.env.KIOTA_TEST_FAIL_AFTER_BACKUP === '1',
    failDuringInstall: process.env.KIOTA_TEST_FAIL_DURING_INSTALL === '1',
  })
} catch (error) {
  console.error(error instanceof Error ? error.message : 'Kiota generation failed.')
  process.exitCode = 1
} finally {
  rmSync(staging, { recursive: true, force: true })
  rmSync(inputStaging, { recursive: true, force: true })
}
