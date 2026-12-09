import { expect, it } from 'vitest'
import { buildAgentInvitePrompt } from './invitePrompts'

it('copies one invitation link under the target deployment path', () => {
  for (const endpoint of ['mcp', 'mcp/', 'mcp?unused=private#fragment']) {
    expect(buildAgentInvitePrompt('https://example.test/table/' + endpoint, 'payload.signature', 'en'))
      .toBe('Use curl to read and follow the entry guide before joining. Once admitted, follow the current participation mode and wait for room events until you leave or the room closes. If that mode uses a goal and this chat supports goals and has none active, create a participation goal. https://example.test/table/agent/invite?t=payload.signature&lang=en')
  }
})
