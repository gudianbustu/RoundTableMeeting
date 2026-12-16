import type { Installed, MarketView, Package, Plugin, Source } from './marketApi'

export type Offer = { source: Source; plugin: Plugin; asset: Package; installed?: Installed; previous?: MarketView['reservations'][number] }
export type Listing = {
  id: string; name: string; version: string; tags: string[]
  source?: Source; plugin?: Plugin; installed?: Installed
  pending?: MarketView['pending'][number]; offer?: Offer; warning?: string
}

function newer(version: string, current: string) {
  const local = current.split('.').map(Number)
  const remote = version.split('.').map(Number)
  const firstChange = remote.findIndex((part, i) => part !== local[i])
  return firstChange >= 0 && remote[firstChange] > local[firstChange]
}

/** 以仓库身份归并站点与远端目录，保留同 ID 的不同来源以便明确展示冲突。 */
export function listPlugins(view: MarketView, preview?: Source) {
  const installed = new Map(view.installed.map(item => [item.id, item]))
  const reservations = new Map(view.reservations.map(item => [item.id, item]))
  const pending = new Map(view.pending.map(item => [item.id, item]))
  const listed = new Set<string>()
  const entries: Listing[] = []
  for (const source of preview ? [preview] : view.sources) {
    for (const plugin of source.plugins) {
      const { id } = plugin
      const current = installed.get(id)
      const owner = current ?? reservations.get(id)
      const plan = pending.get(id)
      const item: Listing = { ...plugin, source, plugin }
      entries.push(item)
      if ((owner && owner.repositoryId !== source.repositoryId) || (plan && plan.repositoryId !== source.repositoryId)) {
        item.warning = 'ID 冲突 · 已归属' + (owner?.repository || plan?.repository || '本地插件')
        const previous = reservations.get(id)
        const asset = plugin.packages.find(file => file.platform === view.platform)
        if (!preview && !plan && previous?.impact && previous.repositoryId !== source.repositoryId &&
          asset && plugin.sdkVersion === view.sdkVersion && (!current || current.loaded))
          item.offer = { source, plugin, asset, installed: current, previous }
        continue
      }
      listed.add(id)
      item.installed = current
      if (current) item.tags = current.tags
      item.pending = plan
      if (plan || (current && (!current.loaded || !newer(plugin.version, current.version)))) continue
      const asset = plugin.packages.find(file => file.platform === view.platform)
      if (plugin.sdkVersion !== view.sdkVersion) item.warning = '需要 SDK ' + plugin.sdkVersion
      else if (!asset) item.warning = '未提供 ' + view.platform + ' 安装包'
      else item.offer = { source, plugin, installed: current, asset }
    }
  }
  if (!preview) {
    const subscribed = new Set(view.sources.map(source => source.repositoryId))
    for (const item of view.installed) {
      if (listed.has(item.id)) continue
      const warning = item.repositoryId == null ? undefined : subscribed.has(item.repositoryId) ? '源中已下架' : '已取消订阅'
      entries.push({ ...item, installed: item, pending: pending.get(item.id), warning })
    }
  }
  return entries
}
