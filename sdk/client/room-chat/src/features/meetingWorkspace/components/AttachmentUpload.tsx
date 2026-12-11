import { FeedbackNotice } from '@/FeedbackNotice'
import { useEffect, useImperativeHandle, useLayoutEffect, useRef, useState, type Ref } from 'react'
import { Button, Tooltip, Typography } from 'antd'
import { PaperClipOutlined } from '@ant-design/icons'
import { createUuid } from '@/shared/utils/createUuid'
import { useMeetingClient } from '@/sceneClient'
import type { ChatAttachment } from '../types/realtimeChat'
import { sizeLabel } from './attachmentSize'

export type AttachmentUploadHandle = { addFiles: (files: File[]) => boolean }
/** 按服务端单文件字节上限筛选本地文件并加入草稿，实际上传发生在发送消息时。 */
export function AttachmentUpload({ uploadRef, attachments, disabled, onChange, iconOnly = false }: { uploadRef?: Ref<AttachmentUploadHandle>; attachments: ChatAttachment[]; disabled?: boolean; onChange: (files: ChatAttachment[]) => void; iconOnly?: boolean }) {
  const client = useMeetingClient()
  const input = useRef<HTMLInputElement>(null)
  const currentAttachments = useRef(attachments)
  useLayoutEffect(() => { currentAttachments.current = attachments }, [attachments])
  const [limit, setLimit] = useState<number>()
  const [error, setError] = useState('')
  useEffect(() => {
    const current = new AbortController()
    void client.action<{maxFileBytes:number}>('attachmentLimits').then(value => { if (!current.signal.aborted) setLimit(value.maxFileBytes) }).catch(() => { if (!current.signal.aborted) setError('无法读取附件大小限制，请重新打开此交流区域后重试。') })
    return () => current.abort()
  }, [client])
  const addFiles = (files: File[]) => {
    if (disabled || !files.length) return false
    if (!limit) { setError('附件大小限制尚未就绪，请稍后重新添加。'); return false }
    const slots = Math.max(0, 20 - currentAttachments.current.length)
    const accepted: ChatAttachment[] = []; const rejected: string[] = []
    for (const file of files) {
      if (file.size > limit) { rejected.push(`${file.name} 超过附件大小限制 ${sizeLabel(limit)}`); continue }
      if (accepted.length >= slots) { rejected.push('每条消息最多附带 20 个文件'); break }
      const id = createUuid()
      const mediaType = ['image/png', 'image/jpeg', 'image/gif', 'image/webp', 'application/pdf'].includes(file.type) ? file.type : 'application/octet-stream'
      accepted.push({ attachmentId: id, uploadRequestId: id, name: file.name, sizeBytes: file.size, mediaType, state: 'local', localPreviewFile: file })
    }
    setError(rejected.join('；'))
    if (accepted.length) { const next = [...currentAttachments.current, ...accepted]; currentAttachments.current = next; onChange(next) }
    return accepted.length === files.length
  }
  useImperativeHandle(uploadRef, () => ({ addFiles }))
  return <div className={iconOnly ? 'attachment-upload attachment-upload-icon' : 'attachment-upload'}>
    <Tooltip title={limit ? `添加附件 · 单文件上限 ${sizeLabel(limit)} · 发送时上传` : '正在读取附件大小限制'}><Button type="text" aria-label="添加附件" icon={<PaperClipOutlined />} disabled={disabled || !limit} onClick={() => input.current?.click()}>{iconOnly ? null : '附件'}</Button></Tooltip>
    <input ref={input} type="file" multiple hidden aria-label="选择附件" disabled={disabled || !limit} onChange={event => { const files = Array.from(event.target.files ?? []); event.target.value = ''; addFiles(files) }} />
    {error && <FeedbackNotice title={error}/>}
  </div>
}
