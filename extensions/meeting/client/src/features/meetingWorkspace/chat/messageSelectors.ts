import type { ChatMessage, ChatState } from '../types/realtimeChat'
/** 按状态中维护的消息 ID 顺序读取实体，生成时间线使用的消息数组。 */
export function selectMessages(state: ChatState): ChatMessage[] { return state.orderedMessageIds.map(id => state.messagesById[id]) }
/** 检查实时基线之后是否出现跳号消息，供同步逻辑判断是否需要补拉缺失记录。 */
export function selectHasSequenceGap(state: ChatState): boolean { return selectMessages(state).some(message => message.sequence > state.liveBaselineSequence && message.sequence > state.lastAppliedSequence + 1) }
