import { AbortRequestOption } from '@/api/client/requestOptions'
import { toApiError } from '@/api/errors/toApiError'
import type { MeetingWorkspaceApiError } from '../types/meetingWorkspace'

/** 将可选的取消信号封装成 Kiota 请求选项，便于页面卸载时中止请求。 */
export const options = (signal?: AbortSignal) => signal ? { options: [new AbortRequestOption(signal)] } : undefined
/** 将接口返回的字符串或可转为字符串的标识统一为文本，无法转换时抛错。 */
export function guid(value: unknown): string {
  if (typeof value === 'string') return value
  if (value && typeof value === 'object' && 'toString' in value) return String(value)
  throw new Error('Invalid meeting identifier')
}
/** 将请求异常转换为工作区错误，并提取服务端指定的重试等待时间供界面倒计时。 */
export function meetingError(error: unknown): MeetingWorkspaceApiError {
  const result = toApiError(error) as MeetingWorkspaceApiError
  const headers = (error && typeof error === 'object' && 'responseHeaders' in error) ? (error as { responseHeaders?: Record<string, string> }).responseHeaders : undefined
  const retry = headers?.['Retry-After'] ?? headers?.['retry-after']
  if (retry) {
    const seconds = Number(retry)
    if (Number.isFinite(seconds) && seconds >= 0) result.retryAfterSeconds = Math.ceil(seconds)
    else {
      const date = Date.parse(retry)
      if (Number.isFinite(date)) result.retryAfterSeconds = Math.max(0, Math.ceil((date - Date.now()) / 1000))
    }
  }
  return result
}
