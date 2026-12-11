import { useCallback, useEffect, useMemo, useState } from 'react'
import type { SceneClient } from '@roundtable/scene-sdk'
import type { ChatMessage, ChatScrollPosition } from '../types/realtimeChat'
import { readCursorPrefix } from '../../../publicUnread'

async function advanceCursor(store: SceneClient['localStore'], key: string, sequence: number) {
  let current = await store.getItem(key)
  while (current === null || !Number.isSafeInteger(Number(current)) || Number(current) < sequence) {
    if (await store.compareExchange(key, current, String(sequence))) return
    current = await store.getItem(key)
  }
}

export function useConversationUnread(client: SceneClient, messages: Omit<ChatMessage,'content'>[], scope: string, initialSequence: number | undefined, onError: (reason: string) => void) {
  const {participantId} = client.context
  const prefix = readCursorPrefix(client)
  const sequences = useMemo(() => {
    const result = new Map<string, number[]>()
    for (const message of messages) {
      if (message.author.kind === 'system' || message.author.participantId === participantId) continue
      const key = message.visibility === 'private' ? message.author.participantId : 'public'
      if (!key) continue
      const list = result.get(key) ?? []
      list.push(message.sequence)
      result.set(key, list)
    }
    return result
  }, [messages, participantId])
  const keys = JSON.stringify([...sequences.keys()].sort())
  const [read, setRead] = useState<Record<string, number>>({})
  const [baseline, setBaseline] = useState<number>()
  useEffect(() => {
    if (initialSequence === undefined) return
    let active = true
    async function initialize(through: number) {
      const key = prefix + 'baseline'
      let saved = await client.localStore.getItem(key)
      while (saved === null && active) {
        if (await client.localStore.compareExchange(key, null, String(through))) break
        saved = await client.localStore.getItem(key)
      }
      if (!active) return
      const sequence = saved === null ? through : Number(saved)
      if (active) setBaseline(Number.isSafeInteger(sequence) ? sequence : through)
    }
    void initialize(initialSequence).catch(reason => { if (active) onError(String(reason)) })
    return () => { active = false }
  }, [client, initialSequence, onError, prefix])
  const [focused, setFocused] = useState(() => document.hasFocus() && !document.hidden)
  const [bottom, setBottom] = useState(true)
  const positionChanged = useCallback((position: ChatScrollPosition) => setBottom(position.atBottom), [])
  useEffect(() => {
    const update = () => setFocused(document.hasFocus() && !document.hidden)
    window.addEventListener('focus', update)
    window.addEventListener('blur', update)
    document.addEventListener('visibilitychange', update)
    return () => {
      window.removeEventListener('focus', update)
      window.removeEventListener('blur', update)
      document.removeEventListener('visibilitychange', update)
    }
  }, [])
  useEffect(() => {
    let active = true
    if (baseline === undefined) return
    const scopes: string[] = JSON.parse(keys)
    const versions = new Map<string, number>()
    const load = async (key: string) => {
      const version = (versions.get(key) ?? 0) + 1
      versions.set(key, version)
      try {
        const value = Number(await client.localStore.getItem(prefix + key))
        if (active && versions.get(key) === version) setRead(old => ({...old, [key]: Number.isSafeInteger(value) && value > baseline ? value : baseline}))
      } catch (reason) { if (active) onError(String(reason)) }
    }
    const stop = client.localStore.subscribe(key => {
      if (key === null) scopes.forEach(scope => void load(scope))
      else if (key.startsWith(prefix) && scopes.includes(key.slice(prefix.length))) void load(key.slice(prefix.length))
    })
    scopes.forEach(key => void load(key))
    return () => { active = false; stop() }
  }, [baseline, client, keys, onError, prefix])
  const latest = sequences.get(scope)?.at(-1) ?? 0
  const seen = read[scope]
  useEffect(() => {
    if (focused && bottom && seen !== undefined && latest > seen) {
      void advanceCursor(client.localStore, prefix + scope, latest).catch(reason => onError(String(reason)))
    }
  }, [bottom, client, focused, latest, onError, prefix, scope, seen])
  const count = (key: string) => read[key] === undefined ? 0 : sequences.get(key)?.filter(n => n > read[key]).length ?? 0
  return {count, positionChanged, bottom}
}
