import { message, notification } from 'antd'
import type { SceneFeedback } from '@roundtable/scene-sdk'

export function showFeedback(channel: 'notify' | 'toast', input: SceneFeedback) {
  const type = input.type ?? 'info'
  if (!['info', 'success', 'warning', 'error'].includes(type) || typeof input.title !== 'string' || !input.title.trim() ||
      (input.description !== undefined && typeof input.description !== 'string')) throw Error('提示内容无效。')
  if (channel === 'notify') {
    notification.open({type, title: input.title, description: input.description, placement: 'topRight'})
  } else {
    void message.open({type, content: [input.title, input.description].filter(Boolean).join(' · ')})
  }
}
