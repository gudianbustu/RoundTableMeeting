import { FeedbackNotice } from '@/FeedbackNotice'
import { useEffect, useState } from 'react'
import { Alert, Button } from 'antd'
import type { ConnectionState, HistoryState } from '../types/realtimeChat'
function ConnectingNotice() {
  const [visible, setVisible] = useState(false)
  useEffect(() => {
    const timer = window.setTimeout(() => setVisible(true), 300)
    return () => window.clearTimeout(timer)
  }, [])
  return visible ? <Alert type="info" showIcon title="正在连接会议" /> : null
}

/** 将连接和历史同步状态转换为聊天提示，并在断开或请求失败时提供重试入口。 */
export function ChatConnectionStatus({ connection, history, error, onRetry }: { connection: ConnectionState; history: HistoryState; error?: string; onRetry: () => void }) {
  if (error) return <FeedbackNotice type="error" title="消息暂时不可用" description={error} action={<Button size="small" onClick={onRetry}>重试</Button>} />
  if (connection === 'rejected') return <FeedbackNotice type="error" title="会议已不可访问" />
  if (connection === 'reconnecting') return <FeedbackNotice type="warning" title="连接正在恢复" />
  if (connection === 'disconnected') return <FeedbackNotice type="warning" title="连接已断开" action={<Button size="small" onClick={onRetry}>重新连接</Button>} />
  if (connection === 'connecting' || history === 'loading') return <ConnectingNotice />
  if (history === 'appending') return <Alert type="info" showIcon title="正在同步新消息" />
  return null
}
