import type { MentionCandidate } from '../types/realtimeChat'
import type { Participant } from '../types/meetingWorkspace'
export const groupMentionNames = ['所有人', '所有人类', '所有Agent'] as const

/** 排除已离会成员；在公聊中还排除显示名与群体提及词冲突的成员。 */
export function mentionableParticipants(participants: Participant[], publicChat: boolean) {
  return participants.filter(person => person.membershipState !== 'left' &&
    !(publicChat && groupMentionNames.some(name => name.toUpperCase() === person.displayName.normalize('NFC').toUpperCase())))
}

/** 在规范化并去除首尾空白的正文中匹配 @成员，返回参与者标识和按 UTF-16 代码单元计算的位置与长度。 */
export function getMentionCandidates(value: string, participants: Participant[], publicChat = false): MentionCandidate[] {
  const normalizedContent = value.normalize('NFC').trim()
  const result: MentionCandidate[] = []
  const ordered = mentionableParticipants(participants, publicChat).sort((a, b) => b.displayName.length - a.displayName.length)
  for (let index = 0; index < normalizedContent.length; index++) {
    if (normalizedContent[index] !== '@') continue
    for (const participant of ordered) {
      const name = participant.displayName.normalize('NFC')
      const candidate = normalizedContent.slice(index + 1, index + 1 + name.length)
      const end = index + 1 + name.length
      const boundary = normalizedContent[end]
      if (candidate.toLocaleUpperCase('en-US') !== name.toLocaleUpperCase('en-US') || (boundary && !/[\s\p{P}\p{S}]/u.test(boundary))) continue
      result.push({ participantId: participant.participantId, displayName: participant.displayName, startOffset: index, length: name.length + 1 })
      index = end - 1
      break
    }
  }
  return result
}
/** 滤除超出规范化正文范围或长度不足的提及，避免提交无效位置。 */
export function normalizeCandidates(content: string, candidates: MentionCandidate[]): MentionCandidate[] {
  const normalized = content.normalize('NFC').trim(); return candidates.filter(c => c.startOffset >= 0 && c.length > 1 && c.startOffset + c.length <= normalized.length)
}

/** 回复他人消息时确定应补入草稿的提及名称；作者已离会、名称匹配到其他成员或草稿已有该提及时跳过。 */
export function replyMentionName(authorId: string | undefined, draft: string, participants: Participant[], publicChat: boolean) {
  const author = participants.find(person => person.participantId === authorId)
  if (!author || author.isCurrentUser || author.membershipState === 'left') return
  const name = author.displayName.normalize('NFC')
  if (getMentionCandidates('@' + name, participants, publicChat)[0]?.participantId !== authorId) return
  if (getMentionCandidates(draft, participants, publicChat).some(item => item.participantId === authorId)) return
  return name
}
