import { describe, expect, it } from 'vitest'
import { mapAgentActivity } from './meetingChatConnection'

const data = { meetingId: '11111111-1111-4111-8111-111111111111', participantId: '22222222-2222-4222-8222-222222222222', state: 'blocked', changedAt: '2026-09-09T00:00:00Z' }

describe('Agent activity protocol mapping', () => {
  it('requires a revision and maps versioned recovery facts without coercing revisions', () => {
    expect(() => mapAgentActivity(data)).toThrow('invalid_agent_activity_revision')
    const mapped = mapAgentActivity({ ...data, revision: 12, reason: 'retry_pending', retryExhausted: false, nextRetryAt: '2026-09-09T00:00:02Z', connectionDisposition: 'taken_over' })
    expect(mapped).toMatchObject({ revision: 12, reason: 'retry_pending', retryExhausted: false, connectionDisposition: 'taken_over' })
    expect(mapped.nextRetryAt?.toISOString()).toBe('2026-09-09T00:00:02.000Z')
  })
  it.each([-1, 1.5, Number.MAX_SAFE_INTEGER + 1, '12', null])('rejects an invalid revision %s', revision => {
    expect(() => mapAgentActivity({ ...data, revision })).toThrow('invalid_agent_activity_revision')
  })
  it('maps FR-021 activity states, scope, peerParticipantId, activityText and expiresAt', () => {
    const peerId = '33333333-3333-4333-8333-333333333333'
    const mapped = mapAgentActivity({
      ...data,
      state: 'working',
      revision: 15,
      scope: 'private',
      peerParticipantId: peerId,
      activityText: '  正在整理对比  ',
      expiresAt: '2026-09-09T00:05:00Z',
    })
    expect(mapped).toMatchObject({
      state: 'working',
      revision: 15,
      scope: 'private',
      peerParticipantId: peerId,
      activityText: '正在整理对比',
    })
    expect(mapped.expiresAt?.toISOString()).toBe('2026-09-09T00:05:00.000Z')
    expect(mapAgentActivity({ ...data, state: 'standby', revision: 16, activityText: '   ' }).activityText).toBeUndefined()
    expect(mapAgentActivity({ ...data, state: 'awaiting_wakeup', revision: 17 }).state).toBe('awaiting_wakeup')
    expect(mapAgentActivity({ ...data, state: 'offline', revision: 18 }).state).toBe('offline')
    expect(() => mapAgentActivity({ ...data, revision: 19, expiresAt: 'invalid-date' })).toThrow('invalid_agent_activity_expires_at')
  })
})
