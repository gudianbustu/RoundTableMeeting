import { expect, it } from 'vitest'
import { buildAgentInvitePrompt } from './invitePrompts'

it('copies one invitation link under the target deployment path', () => {
  for (const endpoint of ['mcp', 'mcp/', 'mcp?unused=private#fragment']) {
    expect(buildAgentInvitePrompt('https://example.test/table/' + endpoint, 'payload.signature'))
      .toBe('Please join the meeting: https://example.test/table/agent/invite?t=payload.signature')
  }
})
