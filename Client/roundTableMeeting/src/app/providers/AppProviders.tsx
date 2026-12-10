import { useLayoutEffect, type PropsWithChildren } from 'react'
import { ConfigProvider } from 'antd'
import { appearanceTheme, useAppearance } from '../theme/appearance'
import { AuthenticationProvider } from '@/features/authentication'

/** 根据当前外观设置更新根元素的颜色变量和配色模式，使页面与 Ant Design 组件使用一致的主题。 */
export function AppProviders({ children }: PropsWithChildren) {
  const { colors, mode } = useAppearance()
  useLayoutEffect(() => {
    const root = document.documentElement
    ConfigProvider.config({holderRender: children => <ConfigProvider theme={appearanceTheme(colors, mode)}>{children}</ConfigProvider>})
    root.dataset.appearanceMode = mode
    root.style.colorScheme = mode
    for (const [name, value] of Object.entries(colors)) root.style.setProperty('--rt-' + name, value)
  }, [colors, mode])
  return <ConfigProvider theme={appearanceTheme(colors, mode)}><AuthenticationProvider>{children}</AuthenticationProvider></ConfigProvider>
}
