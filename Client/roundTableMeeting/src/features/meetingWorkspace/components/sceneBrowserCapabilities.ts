import type { ScenePermissionState } from '@roundtable/scene-sdk'

/** Owns browser resources for exactly one mounted scene port. */
export function sceneBrowserCapabilities() {
  let disposed = false
  let version = 0
  let stream: MediaStream | undefined
  let recorder: MediaRecorder | undefined
  let recording: Promise<Blob> | undefined
  let microphoneRequest: Promise<ScenePermissionState> | undefined
  let notificationsGranted = false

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

  async function invoke(kind: string, name: string, input?: {title?: string; body?: string}) {
    if (disposed) throw Error('场景已关闭。')
    if (kind === 'permissions') {
      if (name === 'microphone') return microphone()
      if (name !== 'notifications' || !window.isSecureContext || !('Notification' in window)) return 'unavailable'
      const result = Notification.permission === 'default' ? await Notification.requestPermission() : Notification.permission
      notificationsGranted = !disposed && result === 'granted'
      return result
    }
    if (kind === 'notifications' && name === 'show') {
      if (!notificationsGranted || Notification.permission !== 'granted') throw Error('通知尚未授权。')
      if (typeof input?.title !== 'string' || !input.title.trim()) throw Error('缺少通知标题。')
      new Notification(input.title, {body: typeof input.body === 'string' ? input.body : undefined})
      return
    }
    if (kind !== 'recording') throw Error('未知浏览器操作。')
    if (name === 'cancel') { release(); return }
    if (name === 'start') {
      if (!stream?.active || recorder) throw Error('请先申请麦克风，或结束当前录音。')
      const atStart = version
      try {
        const active = new MediaRecorder(stream)
        const chunks: Blob[] = []
        recording = new Promise<Blob>((resolve,reject) => {
          active.ondataavailable = event => { if (event.data.size) chunks.push(event.data) }
          active.onerror = () => { reject(Error('录音中断。')); if (version === atStart) release() }
          active.onstop = () => {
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
      const result = recording
      recorder.stop()
      return await result
    }
    throw Error('录音操作无效。')
  }

  return { invoke, dispose() { disposed = true; release() } }
}
