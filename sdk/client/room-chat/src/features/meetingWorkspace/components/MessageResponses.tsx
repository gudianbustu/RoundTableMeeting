import { createContext, useCallback, useContext, useEffect, useRef, useState, type ReactNode } from 'react'
import { useMeetingClient } from '@/sceneClient'

type Response = { blockId: string; participantId: string; revision: number; value: string }
type Choice = { blockId: string; value: string }
type Submission = Choice & { operationId: string; expectedRevision: number; messageId: string }
type ResponseState = {
  rows: Response[]
  actor: string
  disabled: boolean
  choose: (choice: Choice) => void
}

const Responses = createContext<ResponseState | null>(null)

export function ResponseButton({ blockId, value, children }: Choice & { children: ReactNode }) {
  const context = useContext(Responses)
  if (!context) return null
  const selected = context.rows.filter(r => r.blockId === blockId && r.value === value)
  const mine = selected.some(r => r.participantId === context.actor)
  return <button className="message-choice" type="button" disabled={context.disabled || mine}
    aria-pressed={mine} onClick={() => context.choose({blockId, value})}>
    {children}<span>{mine ? '已选 · ' : ''}{selected.length}</span>
  </button>
}

export function MessageResponses({ messageId, children }: { messageId: string; children: ReactNode }) {
  const client = useMeetingClient()
  const actor = client.context.participantId
  const [rows, setRows] = useState<Response[]>([])
  const [ready, setReady] = useState(false)
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState('')
  const [notice, setNotice] = useState('')
  const serial = useRef(0)
  const pending = useRef<Submission | null>(null)
  const refresh = useCallback(async () => {
    const request = ++serial.current
    try {
      const data = await client.action<{ responses: Response[] }>('historyMessage', {id: messageId})
      if (request !== serial.current) return
      setRows(data.responses)
      setReady(true)
      setError('')
    } catch {
      if (request !== serial.current) return
      setReady(false)
      setError('无法读取最新表态。')
    }
  }, [client,messageId])

  useEffect(() => {
    const stop = client.onEvent(e => {
      if (e.name === 'message.responded' && (e.payload as {messageId?:string})?.messageId === messageId)
        void refresh()
    })
    const reconnect = client.onConnectionStateChanged(state => { if (state === 'connected') void refresh() })
    void refresh()
    return () => { ++serial.current; stop(); reconnect() }
  }, [client,messageId,refresh])

  async function choose({blockId,value}: Choice) {
    if (!ready || busy) return
    const expectedRevision = rows.find(r => r.blockId === blockId && r.participantId === actor)?.revision ?? 0
    const retry = pending.current
    const input = retry && retry.blockId === blockId && retry.value === value && retry.expectedRevision === expectedRevision
      ? retry : { messageId, blockId, value, expectedRevision, operationId:crypto.randomUUID() }
    pending.current = input
    setBusy(true)
    setNotice('')
    try {
      const result = await client.action<{accepted:boolean}>('respond',input)
      pending.current = null
      if (!result.accepted) setNotice('其他设备已修改你的选择，请核对最新结果。')
    } catch {
      setNotice('提交未确认，请核对结果后重试。')
    } finally {
      await refresh()
      setBusy(false)
    }
  }

  return <Responses.Provider value={{rows, actor, disabled:busy || !ready, choose}}>
    {children}
    <div className="message-choice-status" role="status">
      {error ? <>{error} <button type="button" onClick={()=>void refresh()}>重新读取</button></> :
        notice || (busy ? '正在提交…' : '按会议身份记录，能看到消息的成员也能查看选择。')}
    </div>
  </Responses.Provider>
}
