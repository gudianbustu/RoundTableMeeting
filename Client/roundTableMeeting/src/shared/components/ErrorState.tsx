import { Button, Result } from 'antd'

/** 带可选追踪标识的共用可重试错误状态 */
export function ErrorState({ title, description, traceId, onRetry }: { title: string; description: string; traceId?: string; onRetry: () => void }) {
  return <Result status="error" title={title} subTitle={<>{description}{traceId && <><br />关联标识：{traceId}</>}</>} extra={<Button type="primary" onClick={onRetry}>重试</Button>} />
}
