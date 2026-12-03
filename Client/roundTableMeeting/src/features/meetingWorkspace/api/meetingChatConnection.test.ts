import { describe, expect, it, vi } from 'vitest'
import { dispatchMeetingEvent, mapAgentActivity, mapDeliveredMessage } from './meetingChatConnection'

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

describe('网页消息事件', () => {
  const payload = {
    meetingId: data.meetingId, messageId: data.participantId, sequence: 3, content: 'hello',
    author: { participantId: data.participantId, kind: 'human', displayName: 'Alice' },
    mentions: [], visibility: 'public', createdAt: data.changedAt,
  }
  const delivery = { meetingId: data.meetingId, eventId: '33333333-3333-4333-8333-333333333333', visibleSequence: 3, type: 'AppendPublicMessage', payload }

  it('将公屏和私聊派生载荷交给同一个消息模型', () => {
    expect(mapDeliveredMessage(delivery)).toMatchObject({ content: 'hello', visibility: 'public', sequence: 3 })
    const recipient = { participantId: data.meetingId, displayName: 'Bob' }
    expect(mapDeliveredMessage({ ...delivery, type: 'AppendPrivateMessage', payload: { ...payload, visibility: 'private', recipient } })).toMatchObject({ visibility: 'private', recipient })
  })

  it.each([{ type: 'AppendPrivateMessage' }, { visibleSequence: 4 }, { meetingId: data.participantId }, { eventId: '' }])('拒绝与授权载荷不一致的事件 %j', patch => {
    expect(() => mapDeliveredMessage({ ...delivery, ...patch })).toThrow('invalid_message_delivery')
  })
})

describe('退会控制事件', () => {
  it('待处理与名单变更刷新详情，确认本人退会后关闭参会状态', () => {
    const callbacks = { onState: vi.fn(), onMessage: vi.fn(), onPresence: vi.fn(), onAgentActivity: vi.fn(), onDeleted: vi.fn(), onMembershipLeft: vi.fn(), onMembershipChanged: vi.fn() }
    const event = { meetingId: data.meetingId, eventId: '33333333-3333-4333-8333-333333333333', payload: { participantId: data.participantId } }
    for (const type of ['ShowRequestPending', 'UpdateParticipant', 'CloseParticipation']) dispatchMeetingEvent({ ...event, type }, callbacks)
    expect(callbacks.onMembershipChanged).toHaveBeenCalledTimes(2)
    expect(callbacks.onMembershipLeft).toHaveBeenCalledExactlyOnceWith(data.participantId)
    expect(() => dispatchMeetingEvent({ ...event, type: 'CloseParticipation', payload: {} }, callbacks)).toThrow('invalid_participant_delivery')
    expect(callbacks.onMembershipLeft).toHaveBeenCalledTimes(1)
    expect(callbacks.onMessage).not.toHaveBeenCalled()
  })
})
