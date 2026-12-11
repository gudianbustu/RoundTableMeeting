import { FeedbackNotice } from '@/FeedbackNotice'
import { useEffect, useRef, useState } from 'react'
import { PauseOutlined, CaretRightOutlined } from '@ant-design/icons'
import { clock } from './voiceClock'

/** 播放或暂停尚未发送的本地录音，并从录音文件名中读取秒数用于显示时长。 */
export function DraftVoice({ file }: { file: File }) {
  const audio = useRef<HTMLAudioElement>(null)
  const [playing, setPlaying] = useState(false)
  const [error, setError] = useState(false)
  const duration = Number(/-(\d+)s\./.exec(file.name)?.[1] ?? 0)
  useEffect(() => {
    const element = audio.current!
    const url = URL.createObjectURL(file)
    element.src = url
    return () => { element.removeAttribute('src'); element.load(); URL.revokeObjectURL(url) }
  }, [file])
  return <><audio ref={audio} preload="none" onPlaying={() => setPlaying(true)} onPause={() => setPlaying(false)} onEnded={() => setPlaying(false)} />
    <button type="button" className="draft-attachment-preview" aria-label={`${playing ? '暂停' : '试听'} ${file.name}`} onClick={() => {
      if (playing) audio.current?.pause()
      else void audio.current?.play().catch(() => setError(true))
    }}>{playing ? <PauseOutlined /> : <CaretRightOutlined />} {clock(duration)}</button>
    {error && <FeedbackNotice title="无法播放" />}</>
}
