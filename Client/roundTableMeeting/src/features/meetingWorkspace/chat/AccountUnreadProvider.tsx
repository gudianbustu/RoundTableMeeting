import { createContext, useContext, useMemo, useSyncExternalStore, type ReactNode } from 'react'
import { useAuthentication } from '@/features/authentication'
import { subscribeAccountActivity } from '../api/accountActivityConnection'
import { AccountUnreadStore } from './accountUnreadStore'

const UnreadContext = createContext<{ store: AccountUnreadStore; revision: number } | null | undefined>(undefined)
/** 从最近的账号未读提供器读取共享状态，供会议导航等组件显示跨会议未读数。 */
export const useAccountUnread = () => useContext(UnreadContext)

function createUnreadSubscription(account?: string) {
  let snapshot: { store: AccountUnreadStore; revision: number } | null = null
  const subscribe = (notify: () => void) => {
    if (!account) return () => {}
    const instance = new AccountUnreadStore(account, () => {
      snapshot = { store: instance, revision: (snapshot?.revision ?? 0) + 1 }
      notify()
    })
    snapshot = { store: instance, revision: 0 }
    const unsubscribe = subscribeAccountActivity(account, {
      connected: () => instance.refreshAll(),
      meetingActivityChanged: value => { if (typeof value?.meetingId === 'string') instance.refresh(value.meetingId) },
    })
    const storage = (event: StorageEvent) => instance.changedInOtherTab(event.key)
    const refresh = () => instance.refreshAll()
    window.addEventListener('storage', storage)
    window.addEventListener('focus', refresh)
    return () => {
      instance.dispose(); unsubscribe()
      window.removeEventListener('storage', storage); window.removeEventListener('focus', refresh)
    }
  }
  return { subscribe, read: () => snapshot }
}

/** 为登录账号建立未读状态和活动订阅，在账号切换或组件卸载时清理旧订阅。 */
export function AccountUnreadProvider({ children }: { children: ReactNode }) {
  const { state } = useAuthentication()
  const account = state.status === 'authenticated' ? state.user.userId : undefined
  const subscription = useMemo(() => createUnreadSubscription(account), [account])
  const value = useSyncExternalStore(subscription.subscribe, subscription.read)
  return <UnreadContext.Provider value={value}>{children}</UnreadContext.Provider>
}
