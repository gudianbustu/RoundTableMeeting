import type { ScenePermissionState } from '@roundtable/scene-sdk'

/** Owns browser resources for exactly one mounted scene port. */
export function sceneBrowserCapabilities(onInterrupted: () => void) {
  let disposed = false
  let version = 0
  let stream: MediaStream | undefined
  let recorder: MediaRecorder | undefined
  let stopping = false
  let recording: Promise<Blob> | undefined
  let microphoneRequest: Promise<ScenePermissionState> | undefined


  function release() {
    ++version
    microphoneRequest = undefined
    if (recorder && recorder.state !== 'inactive') recorder.stop()
    stream?.getTracks().forEach(track => track.stop())
    stream = undefined
    recorder = undefined
    recording = undefined
  }

  async function microphone(): Promise<ScenePermissionState> {
    if (!navigator.mediaDevices?.getUserMedia || typeof MediaRecorder === 'undefined') return 'unavailable'
    if (stream?.active) return 'granted'
    if (microphoneRequest) return microphoneRequest
    const atRequest = ++version
    microphoneRequest = navigator.mediaDevices.getUserMedia({audio:true}).then((input): ScenePermissionState => {
      if (disposed || atRequest !== version) {
        input.getTracks().forEach(track => track.stop())
        return 'unavailable'
      }
      stream = input
      return 'granted'
    }).catch((error): ScenePermissionState => error?.name === 'NotAllowedError' ? 'denied' : 'unavailable')
      .finally(() => { if (atRequest === version) microphoneRequest = undefined })
    return microphoneRequest
  }

  async function invoke(kind: string, name: string) {
    if (disposed) throw Error('场景已关闭。')
    if (kind === 'permissions') {
      if (name === 'microphone') return microphone()
      if (name !== 'notifications' || !window.isSecureContext || !('Notification' in window)) return 'unavailable'
      const result = Notification.permission === 'default' ? await Notification.requestPermission() : Notification.permission

      return result
    }

    if (kind !== 'recording') throw Error('未知浏览器操作。')
    if (name === 'cancel') { release(); return }
    if (name === 'start') {
      if (!stream?.active || recorder) throw Error('请先申请麦克风，或结束当前录音。')
      const atStart = version
      stopping = false
      try {
        const active = new MediaRecorder(stream)
        const chunks: Blob[] = []
        recording = new Promise<Blob>((resolve,reject) => {
          active.ondataavailable = event => { if (event.data.size) chunks.push(event.data) }
          const interrupt = () => {
            reject(Error('录音中断。'))
            if (version !== atStart) return
            const unexpected = !stopping
            release()
            if (unexpected) onInterrupted()
          }
          active.onerror = interrupt
          active.onstop = () => {
            if (!stopping || version !== atStart) { interrupt(); return }
            if (chunks.length) resolve(new Blob(chunks, {type: active.mimeType || chunks[0].type}))
            else reject(Error('录音为空。'))
            if (version === atStart) release()
          }
        })
        void recording.catch(() => {})
        recorder = active
        active.start()
      } catch (error) { release(); throw error }
      return
    }
    if (name === 'stop' && recorder?.state === 'recording') {
      stopping = true
      const result = recording
      recorder.stop()
      return await result
    }
    throw Error('录音操作无效。')
  }

  return { invoke, dispose() { disposed = true; release() } }
}
