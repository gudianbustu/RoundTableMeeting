import { JsonParseNode } from '@microsoft/kiota-serialization-json'
import { createMeetingDetailsDtoFromDiscriminatorValue, type MeetingDetailsDto } from '@/api/generated/models'
import { describe, expect, it } from 'vitest'
import { mapMeetingDetails } from './mappers'

describe('mapMeetingDetails', () => {
  it('decodes the current participant from meeting details returned over HTTP', () => {
    const participant = { participantId: '22222222-2222-2222-2222-222222222222', displayName: 'Alice' }
    const node = new JsonParseNode({
      meetingId: '11111111-1111-1111-1111-111111111111',
      name: 'Review',
      currentParticipant: participant,
      participants: [participant],
    })
    const details = node.getObjectValue<MeetingDetailsDto>(createMeetingDetailsDtoFromDiscriminatorValue)
    expect(mapMeetingDetails(details!).currentParticipant).toMatchObject(participant)
  })
})
