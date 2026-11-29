import { useMemo, useSyncExternalStore } from 'react'

function createPreview(file?: Blob) {
  let url: string | undefined
  return {
    read: () => url,
    subscribe: () => {
      if (!file) return () => {}
      const current = URL.createObjectURL(file)
      url = current
      return () => { URL.revokeObjectURL(current); url = undefined }
    },
  }
}

/** 为正在预览的本地文件创建临时地址，文件切换或预览卸载时释放它。 */
export function useObjectUrl(file?: Blob) {
  const preview = useMemo(() => createPreview(file), [file])
  return useSyncExternalStore(preview.subscribe, preview.read)
}
