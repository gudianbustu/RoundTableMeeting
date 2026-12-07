import { useEffect, useState } from 'react'
import type { InviteLanguage } from './invitePrompts'

const languageKey = 'roundtable.invitePromptLanguage'

function readLanguage(): InviteLanguage {
  try { return window.localStorage.getItem(languageKey) === 'en' ? 'en' : 'zh' }
  catch { return 'zh' }
}

export function usePromptLanguage() {
  const [language, setLanguage] = useState(readLanguage)
  useEffect(() => {
    function sync(event: StorageEvent) {
      if (event.key === languageKey || event.key === null) setLanguage(readLanguage())
    }
    window.addEventListener('storage', sync)
    return () => window.removeEventListener('storage', sync)
  }, [])
  function toggleLanguage() {
    const next = language === 'zh' ? 'en' : 'zh'
    setLanguage(next)
    try { window.localStorage.setItem(languageKey, next) }
    catch { /* 当前页面仍可切换语言。 */ }
  }
  const label = language === 'zh' ? '切换为英文提示词' : '切换为中文提示词'
  return { language, toggleLanguage, label, shortLabel: language === 'zh' ? '中' : 'En' }
}
