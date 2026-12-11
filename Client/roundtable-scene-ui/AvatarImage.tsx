import { avatarBackgroundColor } from '@roundtable/scene-sdk'
import { useState, type ReactNode } from 'react'
import './AvatarImage.css'

const pageVersion = Math.random().toString(36).slice(2)

/** 加载头像图片；地址缺失或图片请求失败时显示调用方提供的替代内容。 */
export function AvatarImage({ src, fallback, colorSlot }: { src?: string; fallback: ReactNode; colorSlot?: number }) {
  const [failed, setFailed] = useState<string>()
  const image = src && src !== failed
    ? <img className="rt-avatar-image" src={src.startsWith('/Avatars/') ? `${src}?v=${pageVersion}` : src} alt="" decoding="async" onError={() => setFailed(src)} />
    : fallback
  if (!src || colorSlot === undefined) return <>{image}</>
  return <span className="rt-meeting-avatar" title={`头像席位 ${colorSlot + 1}`} style={{ backgroundColor: avatarBackgroundColor(colorSlot) }}>{image}</span>
}
