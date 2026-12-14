import { useState } from 'react'
import { AppstoreOutlined, CheckCircleOutlined, GithubOutlined, SearchOutlined } from '@ant-design/icons'
import { Button, Empty, Input, Select } from 'antd'
import { listPlugins, type Listing } from './catalog'
import type { Dialog } from './MarketDialog'
import type { MarketView } from './marketApi'

type Props = {
  view: MarketView; manage: boolean; busy: boolean; installedOnly: boolean
  open: (dialog: Dialog) => void
}

function PluginRow({ item, manage, busy, open }: Pick<Props, 'manage' | 'busy' | 'open'> & { item: Listing }) {
  const { installed, offer, pending, warning, source, plugin } = item
  const repository = source?.repository ?? installed?.repository
  const removable = manage && installed?.repositoryId != null && installed.loaded && !pending
  const inUse = !!installed && (installed.roomCount > 0 || installed.eventCount > 0)
  const name = installed?.name ?? item.name
  const version = installed?.version ?? item.version
  return <article className="market-row" aria-label={name}>
    <span className="market-icon" aria-hidden="true"><AppstoreOutlined /></span>
    <div className="market-info">
      <div className="market-title">
        <h2>{name}</h2>
        {version && <span>v{version}{installed && offer && ' → ' + item.version}</span>}
        {Array.from(new Set(item.tags)).map(tag => <span className="market-tag" key={tag}>{tag}</span>)}
      </div>
      {plugin && <p>{plugin.description}</p>}
      <div className="market-meta">{repository ? <><GithubOutlined /> {repository}</> : '本地安装'} · {item.id}</div>
      {installed?.fingerprint && <details className="market-key">
        <summary>已安装版本的签名公钥指纹</summary><code>{installed.fingerprint}</code>
      </details>}
      {manage && installed && inUse && <div className="market-meta">
        {installed.roomCount} 个房间使用中 · {installed.eventCount} 条事件待交付{removable && ' · 处理完成后可卸载'}
      </div>}
    </div>
    <div className="market-actions">
      {warning && <span className="market-warning">{warning}</span>}
      {pending ? <span className="market-warning">待生效</span>
        : installed && (installed.loaded ? <span className="market-enabled"><CheckCircleOutlined /> 已启用</span> : <span className="market-error">加载失败</span>)}
      {offer && (manage
        ? <Button disabled={busy} onClick={() => open({ kind: 'stage', offer })}>{installed ? '更新' : '安装'}</Button>
        : <span>{installed ? '有可用更新' : '可由管理员安装'}</span>)}
      {removable && <Button disabled={busy || inUse} danger onClick={() => open({ kind: 'uninstall', plugin: installed })}>卸载</Button>}
    </div>
  </article>
}

/** 发现和已安装共用筛选与来源校验结果，已安装只展示站点当前的实际版本。 */
export function PluginList({ view, manage, busy, installedOnly, open }: Props) {
  const [search, setSearch] = useState('')
  const [tag, setTag] = useState<string>()
  const entries = listPlugins(view).filter(item => !installedOnly || item.installed)
  const tags = new Set(entries.flatMap(item => item.tags))
  const activeTag = tag && tags.has(tag) ? tag : undefined
  const keyword = search.trim().toLowerCase()
  const visible = entries.filter(item => (!activeTag || item.tags.includes(activeTag)) &&
    [item.name, item.id, item.plugin?.description, item.source?.name, item.source?.repository, item.installed?.name, item.installed?.repository, ...item.tags]
      .some(text => text?.toLowerCase().includes(keyword)))
  return <>
    <div className="market-search">
      <Input allowClear aria-label="搜索插件" placeholder="搜索名称、描述或来源" prefix={<SearchOutlined />} value={search} onChange={e => setSearch(e.target.value)} />
      <Select id="market-tag" allowClear aria-label="按标签筛选" placeholder="全部标签" value={activeTag} onChange={setTag}
        options={Array.from(tags).sort().map(value => ({ value, label: value }))} />
    </div>
    {visible.map(item => <PluginRow key={(item.source?.repositoryId ?? 'local') + '/' + item.id} item={item} manage={manage} busy={busy} open={open} />)}
    {!visible.length && <Empty image={Empty.PRESENTED_IMAGE_SIMPLE}
      description={keyword || activeTag ? '没有符合条件的插件' : installedOnly ? '当前站点没有已安装的插件' : '尚无插件，管理员可在「插件源」中预览官方源或添加 GitHub 源'} />}
  </>
}
