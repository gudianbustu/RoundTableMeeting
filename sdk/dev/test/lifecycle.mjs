import { readFileSync, writeFileSync } from 'node:fs'
import { join } from 'node:path'

// Exercise both host error paths through a real plugin. The rejection reason must never reach replay output.
export function addRejection(root, project) {
  const file = join(root, project, 'server/StarterScene.cs')
  const source = readFileSync(file, 'utf8')
  const modified = source.replace('if (action != "greet")', 'if (input.TryGetProperty("deny", out _)) throw new ArgumentException("not_creator: private-fixture");\r\n        if (action != "greet")')
  if (source === modified) throw Error('示例入口已改变，请更新真实场景测试。')
  writeFileSync(file, modified)
  return file
}

export function rejectionSteps(actor) {
  return [
    { actor, name: 'greet', input: { deny: true }, expectRejection: 'not_creator' },
    { actor, name: 'greet', input: {} },
  ]
}
