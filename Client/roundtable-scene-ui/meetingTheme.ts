import { theme } from 'antd'
import type { SceneAppearance } from '@roundtable/scene-sdk'

export function meetingTheme({colors: c, mode}: SceneAppearance) {
  return {
    algorithm: mode === 'dark' ? theme.darkAlgorithm : theme.defaultAlgorithm,
    token: {
      colorPrimary: c.primary, colorPrimaryHover: c.hover, colorInfo: c.accent, colorLink: c.accent,
      colorText: c.text, colorTextSecondary: c.secondary, colorTextPlaceholder: c.muted,
      colorBgBase: c.surface, colorBgContainer: c.surface, colorBgElevated: c.surface, colorBgLayout: c.page,
      colorFillAlter: c.subtle, colorBorder: c.border, colorBorderSecondary: c.border,
      colorSuccess: c.success, colorWarning: c.warning, colorError: c.danger,
      colorTextLightSolid: mode === 'dark' ? c.page : '#ffffff', borderRadius: 8,
      fontFamily: '-apple-system, BlinkMacSystemFont, "PingFang SC", "Microsoft YaHei", sans-serif',
    },
  }
}
