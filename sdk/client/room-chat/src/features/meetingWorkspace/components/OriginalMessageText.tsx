import { FeedbackNotice } from '@/FeedbackNotice'
import { type Ref, useImperativeHandle, useEffect, useRef, useState } from 'react'
import { Button, Modal, Spin } from 'antd'
import { copyText } from '@/shared/utils/copyText'
import { useMeetingClient } from '@/sceneClient'
import type { ChatAttachment } from '../types/realtimeChat'

type Props = { copyRef?: Ref<() => void>; meetingId: string; source: ChatAttachment }

/** 按需读取长消息的原文附件，用于查看或复制全文；组件卸载时中止未完成的请求。 */
export function OriginalMessageText({ copyRef, meetingId, source }: Props) {
  const client = useMeetingClient()
  const [open, setOpen] = useState(false)
  const [text, setText] = useState<string>()
  const [busy, setBusy] = useState(false)
  const [feedback, setFeedback] = useState('')
  const controller = useRef<AbortController | undefined>(undefined)
  useEffect(() => () => controller.current?.abort(), [])
  function close() {
    controller.current?.abort()
    setBusy(false); setOpen(false); setText(undefined); setFeedback('')
  }
  async function load(action: 'read' | 'copy') {
    controller.current?.abort()
    const request = new AbortController()
    controller.current = request
    setBusy(true); setFeedback(''); setText(undefined)
    if (action === 'read') setOpen(true)
    try {
      if (meetingId !== client.context.meetingId) throw new Error()
      const response = await client.binary('download', {parameters: {attachmentId:source.attachmentId}})
      if (response.status !== 200 || !response.body) throw new Error()
      const body = response.body.pipeThrough(new TransformStream(), {signal:request.signal})
      const bytes = await new Response(body).arrayBuffer()
      if (bytes.byteLength !== source.sizeBytes) throw new Error()
      const original = new TextDecoder('utf-8', { fatal: true, ignoreBOM: true }).decode(bytes)
      if (request.signal.aborted) return
      if (action === 'read') setText(original)
      else {
        try { await copyText(original); if (!request.signal.aborted) setFeedback('已复制全文') }
        catch {
          if (request.signal.aborted) return
          setText(original); setOpen(true); setFeedback('复制失败，请选择正文后手动复制。')
        }
      }
    } catch {
      if (!request.signal.aborted) setFeedback('无法读取完整原文，请重新读取。')
    } finally { if (!request.signal.aborted) setBusy(false) }
  }
  useImperativeHandle(copyRef, () => () => { if (!busy) void load('copy') })
  async function copyVisible() {
    if (text === undefined) return
    try { await copyText(text); setFeedback('已复制全文') }
    catch { setFeedback('复制失败，请选择正文后手动复制。') }
  }
  return <>
    <div className="original-message-actions">
      <Button type="link" size="small" disabled={busy} onClick={() => void load('read')}>阅读全文</Button>
      <Button type="link" size="small" disabled={busy} onClick={() => void load('copy')}>复制全文</Button>
      {!open && feedback && <FeedbackNotice type={feedback === '已复制全文' ? 'success' : 'error'} title={feedback}/>}
    </div>
    <Modal className="original-message-modal" centered open={open} title="消息全文" onCancel={close} destroyOnHidden width="min(960px, 96vw)"
      footer={<Button disabled={text === undefined} onClick={() => void copyVisible()}>复制全文</Button>}>
      {busy && <Spin aria-label="正在读取全文" />}
      {text !== undefined && <pre className="original-message-text" aria-label="消息原文" tabIndex={0}>{text}</pre>}
      {feedback && (text === undefined && !busy
        ? <FeedbackNotice type="error" title={feedback} action={<Button onClick={() => void load('read')}>重试</Button>} />
        : <FeedbackNotice type={feedback === '已复制全文' ? 'success' : 'error'} title={feedback}/>)}
    </Modal>
  </>
}
