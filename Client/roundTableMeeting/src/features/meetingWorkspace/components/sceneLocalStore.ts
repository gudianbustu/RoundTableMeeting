type StorageInput = {expected?: unknown; value?: unknown}

export function accessSceneStorage(key: string, operation: string, input: StorageInput) {
  return new Promise<{changed: boolean; value?: boolean | string | null}>((resolve, reject) => {
    const open = indexedDB.open('roundtable.scene.storage', 1)
    open.onupgradeneeded = () => {
      const store = open.result.createObjectStore('values')
      for (let index = 0; index < localStorage.length; index++) {
        const key = localStorage.key(index)
        if (key?.startsWith('roundtable.scene.')) {
          const existing = localStorage.getItem(key)
          if (existing !== null) store.put(existing, key)
        }
      }
    }
    open.onerror = () => reject(open.error)
    open.onsuccess = () => {
      const db = open.result
      const tx = db.transaction('values', operation === 'getItem' ? 'readonly' : 'readwrite')
      const store = tx.objectStore('values')
      let value: boolean | string | null | undefined
      let changed = false
      tx.oncomplete = () => { db.close(); resolve({changed, value}) }
      tx.onabort = () => { db.close(); reject(tx.error ?? new Error('本地存储操作中断。')) }
      const read = store.get(key)
      read.onsuccess = () => {
        const previous: string | null = read.result ?? null
        if (operation === 'getItem') { value = previous; return }
        if (operation === 'removeItem') {
          changed = previous !== null
          if (changed) store.delete(key)
          return
        }
        if ((operation !== 'compareExchange' && operation !== 'setItem') || typeof input.value !== 'string') {
          reject(new Error('本地存储操作无效。'))
          tx.abort()
          return
        }
        if (operation === 'compareExchange') {
          if (input.expected !== null && typeof input.expected !== 'string') {
            reject(new Error('本地存储期望值无效。'))
            tx.abort()
            return
          }
          value = previous === input.expected
          if (!value) return
        }
        changed = input.value !== previous
        if (changed) store.put(input.value, key)
      }
    }
  })
}
