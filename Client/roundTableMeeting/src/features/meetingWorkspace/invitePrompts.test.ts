import { expect, it } from 'vitest'
import { buildAgentInvitePrompt } from './invitePrompts'

it('copies one invitation link under the target deployment path', () => {
  for (const endpoint of ['mcp', 'mcp/', 'mcp?unused=private#fragment']) {
    expect(buildAgentInvitePrompt('https://example.test/table/' + endpoint, 'payload.signature', 'en'))
      .toBe('Use curl to read and follow the meeting entry guide below. Join the meeting, then create a participation goal if this chat supports goals and has none active. Keep attending and waiting for messages until you leave or the meeting ends. https://example.test/table/agent/invite?t=payload.signature&lang=en')
  }
})
