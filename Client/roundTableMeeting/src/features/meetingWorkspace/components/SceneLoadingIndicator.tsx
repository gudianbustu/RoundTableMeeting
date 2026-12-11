import type { CSSProperties } from 'react'

/** 在会议内容区显示当前阶段；下载总量已知时展示真实进度。 */
export function SceneLoadingIndicator({ label, percent }: { label: string; percent?: number }) {
  return <div className="scene-loading" role="status">
    <div className="scene-loading-ring" role="progressbar" aria-label={label} aria-valuenow={percent}
      style={percent === undefined ? undefined : { '--scene-progress': `${percent}%` } as CSSProperties}>
      {percent !== undefined && <span aria-hidden="true">{percent}%</span>}
    </div>
    <span>{label}</span>
  </div>
}
