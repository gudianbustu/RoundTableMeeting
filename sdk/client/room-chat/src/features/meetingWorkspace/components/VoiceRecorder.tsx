import { FeedbackNotice } from '@/FeedbackNotice'
import { useMeetingClient } from '../../../sceneClient'
import { useEffect, useRef, useState } from 'react'
import { AudioOutlined } from '@ant-design/icons'
import { Button } from 'antd'
import { clock } from './voiceClock'

/** 请求麦克风权限并录音，结束后将录音文件交给 onFile 作为待发送附件。 */
export function VoiceRecorder({ disabled, onFile, onActiveChange }: { onActiveChange?: (active: boolean) => void; disabled: boolean; onFile: (file: File) => void }) {
  const client = useMeetingClient()
  const [phase, setPhase] = useState<'idle' | 'requesting' | 'recording' | 'finishing'>('idle')
  const active = phase !== 'idle'
  useEffect(() => { onActiveChange?.(active) }, [active, onActiveChange])
  const [elapsed, setElapsed] = useState(0)
  const [error, setError] = useState('')
  const session = useRef<{ started: number } | null>(null)
  const release = () => {
    const current = session.current
    session.current = null
    if (current) void client.recording.cancel().catch(() => {})
  }
  useEffect(() => client.recording.onInterrupted(() => {
    if (!session.current) return
    session.current = null
    setPhase('idle')
    setError('录音中断，请重新录制。')
  }), [client])
  useEffect(() => release, [])
  if (disabled && phase !== 'idle') setPhase('idle')
  useEffect(() => {
    if (disabled) release()
  }, [disabled])
  useEffect(() => {
    if (phase !== 'recording') return
    const timer = window.setInterval(() => {
      if (session.current) setElapsed(Math.floor((performance.now() - session.current.started) / 1000))
    }, 250)
    return () => window.clearInterval(timer)
  }, [phase])
  const start = async () => {
    if (disabled || session.current) return
    setError('')
    const current = { started: 0 }
    session.current = current
    setPhase('requesting')
    try {
      const status = await client.permissions.request('microphone')
      if (session.current !== current) return
      if (status !== 'granted') throw Error('麦克风未授权或不可用。')
      await client.recording.start()
      if (session.current !== current) return
      current.started = performance.now()
      setElapsed(0); setPhase('recording')
    } catch {
      if (session.current !== current) return
      release(); setPhase('idle'); setError('无法使用麦克风，请检查设备和录音权限。')
    }
  }
  return <span className="voice-recorder" data-active={active || undefined}>
    {phase === 'idle' ? <Button aria-label="录音" title="录音" icon={<AudioOutlined />} disabled={disabled} onClick={() => void start()} /> : <>
      <span className="voice-recorder-time">{phase === 'requesting' ? '等待麦克风' : clock(elapsed)}</span>
      <Button size="small" aria-label="取消" onClick={() => { release(); setPhase('idle') }}>取消</Button>
      {phase === 'recording' && <Button type="primary" aria-label="完成" size="small" onClick={() => {
        const current = session.current
        if (!current) return
        setPhase('finishing')
        void client.recording.stop().then(blob => {
          if (session.current !== current) return
          const duration = Math.max(1, Math.round((performance.now() - current.started) / 1000))
          const ext = blob.type.includes('mp4') ? 'm4a' : blob.type.includes('ogg') ? 'ogg' : 'webm'
          session.current = null
          setPhase('idle')
          onFile(new File([blob], `录音-${Date.now()}-${duration}s.${ext}`, { type: blob.type }))
        }).catch(() => {
          if (session.current !== current) return
          release(); setPhase('idle'); setError('未取得完整录音，请重新录制。')
        })
      }}>完成</Button>}
    </>}
    {error && <FeedbackNotice title={error} />}
  </span>
}
