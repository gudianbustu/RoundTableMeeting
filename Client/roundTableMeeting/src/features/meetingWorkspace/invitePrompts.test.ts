import { expect, it } from 'vitest'
import { buildAgentInvitePrompt, buildPluginInstallPrompt, genericPluginInstallPrompt } from './invitePrompts'

it('copies one invitation link under the target deployment path', () => {
  for (const endpoint of ['mcp', 'mcp/', 'mcp?unused=private#fragment']) {
    expect(buildAgentInvitePrompt('https://example.test/table/' + endpoint, 'payload.signature', 'en'))
      .toBe('Use curl to read and follow the entry guide before joining. Once admitted, follow the current participation mode and wait for room events until you leave or the room closes. If that mode uses a goal and this chat supports goals and has none active, create a participation goal. https://example.test/table/agent/invite?t=payload.signature&lang=en')
  }
})

it.each(['zh', 'en'] as const)('includes the same remote sources in both installation prompts (%s)', language => {
  const generic = genericPluginInstallPrompt(language)
  const sources = {
    ZCode: 'https://github.com/gudianbustu/RoundTableMeeting',
    'DeepSeek Harness': '/plugins/packages/local-dsh-roundtable-meeting-0.1.9.tgz',
    Orca: '/plugins/packages/roundtable-orca-0.1.6.tgz',
  } as const
  for (const host of Object.keys(sources) as (keyof typeof sources)[]) {
    expect(buildPluginInstallPrompt(host, language)).toContain(sources[host])
    expect(generic).toContain(sources[host])
  }
  expect(generic).not.toContain('build-desktop.mjs')
})
