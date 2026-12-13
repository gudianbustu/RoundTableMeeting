import test from 'node:test'
import assert from 'node:assert/strict'
import { execFileSync } from 'node:child_process'
import { mkdtempSync, rmSync } from 'node:fs'
import { tmpdir } from 'node:os'
import { join } from 'node:path'
import { platforms } from '../dist/native.js'
import { installRelease } from './distribution.mjs'

for (const { rid, cpu, os, libc } of platforms) {
  test('npm 筛选平台包 ' + rid, t => {
    const work = mkdtempSync(join(tmpdir(), 'roundtable-platform-'))
    t.after(() => rmSync(work, { recursive: true, force: true }))
    const flags = ['--include=optional', '--os=' + os, '--cpu=' + cpu]
    if (libc) flags.push('--libc=' + libc)
    installRelease(work, rid, flags)
  })
}

test('跳过可选依赖时可执行 doctor 并提示修复', t => {
  const work = mkdtempSync(join(tmpdir(), 'roundtable-without-native-'))
  t.after(() => rmSync(work, { recursive: true, force: true }))
  const installed = installRelease(work, null, ['--omit=optional'])
  const doctor = JSON.parse(execFileSync(process.execPath, [join(installed, 'dist/cli.js'), 'doctor'], { cwd: work }))
  assert.match(doctor.issues.join(' '), /--include=optional/)
})
