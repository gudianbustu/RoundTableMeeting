import { Form, Input, Modal, Select } from 'antd'
import { useEffect, useRef, useState } from 'react'
import { createUuid } from '@/shared/utils/createUuid'
import type { CreateMeetingInput } from '../types/meetingWorkspace'

/** 收集会议资料并为一次创建操作保留请求标识，提交时一并交给上层处理。 */
export function CreateMeetingDialog({ open, loading, onCancel, onSubmit }: { open: boolean; loading?: boolean; onCancel: () => void; onSubmit: (value: CreateMeetingInput) => void }) {
  const [form] = Form.useForm<Omit<CreateMeetingInput, 'creationRequestId'>>()
  const requestId = useRef<string | undefined>(undefined)
  useEffect(() => {
    if (open && !requestId.current) { requestId.current = createUuid(); form.resetFields() }
    if (!open) requestId.current = undefined
  }, [form, open])
  const [scenes, setScenes] = useState<{ id: string; name: string }[]>([])
  const [catalogState, setCatalogState] = useState<'loading' | 'ready' | 'failed'>('loading')
  useEffect(() => {
    if (!open) return
    const abort = new AbortController()
    setCatalogState('loading')
    setScenes([])
    void fetch('/api/scenes', { signal: abort.signal, cache: 'no-store' })
      .then(async response => {
        if (!response.ok) throw Error()
        const options: { id: string; name: string }[] = await response.json()
        if (abort.signal.aborted) return
        setScenes(options)
        form.setFieldValue('sceneId', options.find(scene => scene.id === 'meeting')?.id ?? options[0]?.id)
        setCatalogState('ready')
      })
      .catch(() => { if (!abort.signal.aborted) setCatalogState('failed') })
    return () => abort.abort()
  }, [form, open])
  const cancel = () => { requestId.current = undefined; form.resetFields(); onCancel() }
  const submit = async () => { const values = await form.validateFields(); onSubmit({ ...values, creationRequestId: requestId.current ?? createUuid() }) }
  return <Modal width={600} open={open} title="创建会议" okText="创建会议" centered className="meeting-form-modal" cancelText="取消" okButtonProps={{ disabled: catalogState !== 'ready' || !scenes.length }} confirmLoading={loading} onCancel={cancel} onOk={() => void submit()}>
    <Form form={form} layout="vertical"><Form.Item name="name" label="会议名称" rules={[{ required: true, message: '请输入会议名称' }]}><Input maxLength={128} /></Form.Item>
      <Form.Item name="sceneId" label="初始场景" rules={[{ required: true, message: '请选择初始场景' }]} extra={catalogState === 'failed' ? '场景列表加载失败，请重新打开窗口重试。' : catalogState === 'ready' && !scenes.length ? '没有可用场景，无法创建会议。' : undefined}>
        <Select loading={catalogState === 'loading'} disabled={!scenes.length}
          options={scenes.map(scene => ({ value: scene.id, label: scene.name }))} />
      </Form.Item>
      <Form.Item name="description" label={<>讨论主题或背景 <small className="field-optional">选填</small></>}><Input.TextArea maxLength={2000} rows={2} /></Form.Item>
    </Form>
  </Modal>
}
