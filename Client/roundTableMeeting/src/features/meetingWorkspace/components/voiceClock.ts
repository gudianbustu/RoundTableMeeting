/** 把录音时长从整数秒转换为补零的分和秒，用于录制计时和草稿播放。 */
export function clock(seconds: number) {
  return [Math.floor(seconds / 60), seconds % 60].map(value => String(value).padStart(2, '0')).join(':')
}
