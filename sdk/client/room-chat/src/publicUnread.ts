import type { SceneClient } from '@roundtable/scene-sdk'

export function readCursorPrefix(client: SceneClient) {
  return 'read/' + client.context.meetingId + '/' + client.context.participantId + '/'
}

type Row = {id: string; sequence: number; authorKind: string; authorParticipantId?: string}
type Page = {items: Row[]; hasMore: boolean}

/** 在聊天面板关闭时继续观察公屏；只有聊天视图可以推进已读位置。 */
export function observePublicUnread(client: SceneClient, notify: (count: number) => void, onError: (message: string) => void) {
  const prefix = readCursorPrefix(client)
  let cursor: string | undefined
  let baseline: number | undefined
  let active = true
  let running = false
  let dirty = false
  const pending = new Set<number>()
  const page = (input: {after?: string; before?: string}) => client.action<Page>('chat_historyPage', input)
  async function refresh() {
    dirty = true
    if (running) return
    running = true
    try {
      while (active && dirty) {
        dirty = false
        let batch = await page({after: cursor})
        if (!active) return
        if (baseline === undefined) {
          const latest = batch.items.at(-1)?.sequence ?? 0
          await client.localStore.compareExchange(prefix + 'baseline', null, String(latest))
          baseline = Number(await client.localStore.getItem(prefix + 'baseline'))
        }
        const read = Math.max(baseline, Number(await client.localStore.getItem(prefix + 'public')))
        const remember = (rows: Row[]) => {
          for (const row of rows) {
            if (row.sequence > read && row.authorKind !== 'system' && row.authorParticipantId !== client.context.participantId)
              pending.add(row.sequence)
          }
        }
        remember(batch.items)
        if (!cursor) {
          const newest = batch.items.at(-1)?.id
          while (active && batch.hasMore && batch.items.length && batch.items[0].sequence > read) {
            batch = await page({before: batch.items[0].id})
            remember(batch.items)
          }
          cursor = newest
        } else {
          while (active && batch.items.length) {
            cursor = batch.items.at(-1)!.id
            if (!batch.hasMore) break
            batch = await page({after: cursor})
            remember(batch.items)
          }
        }
        for (const sequence of pending) if (sequence <= read) pending.delete(sequence)
        if (active) notify(pending.size)
      }
    } catch (reason) { if (active) onError(String(reason)) }
    finally { running = false }
  }
  const stops = [
    client.onEvent(event => { if (event.name === 'message.appended') void refresh() }),
    client.onConnectionStateChanged(state => { if (state === 'connected') void refresh() }),
    client.localStore.subscribe(key => { if (key === null || key === prefix + 'public') void refresh() }),
  ]
  void refresh()
  return () => { active = false; stops.forEach(stop => stop()) }
}
