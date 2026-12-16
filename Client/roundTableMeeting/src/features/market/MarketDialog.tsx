import { useState } from 'react'
import { Alert, Button, Empty, Input, Modal } from 'antd'
import { GithubOutlined } from '@ant-design/icons'
import { listPlugins, type Offer } from './catalog'
import type { Installed, MarketView, Plan, Plugin, Publication, Source, marketApi } from './marketApi'

export type Dialog =
  | { kind: 'add' }
  | { kind: 'preview' | 'details'; source: Source }
  | { kind: 'remove'; source: Source }
  | { kind: 'stage'; offer: Offer }
  | { kind: 'uninstall'; plugin: Installed }
  | { kind: 'apply'; plan: Plan }
  | { kind: 'publish'; source: Source; plugin: Plugin; published?: Publication }
  | { kind: 'unpublish'; source: Source; published: Publication }

type Props = {
  dialog: Dialog; view: MarketView; busy: boolean; error: string
  manage: boolean; open: (dialog: Dialog) => void
  close: () => void; back: () => void; preview: (repository: string) => void
  apply: (command: Parameters<typeof marketApi.apply>[1]) => void
}

/** 管理员先核对仓库、插件和具体版本，明确确认后才会暂存或移除。 */
export function MarketDialog({ dialog, view, manage, open, busy, error, close, back, preview, apply }: Props) {
  const [repository, setRepository] = useState('')
  const [reason, setReason] = useState('')
  function content() {
    switch (dialog.kind) {
      case 'add':
        return {
          title: '添加 GitHub 插件源', ok: '预览插件', disabled: !repository.trim(), submit: () => preview(repository.trim()),
          body: <>
            <label htmlFor="market-repository">公开仓库地址</label>
            <Input id="market-repository" prefix={<GithubOutlined />} value={repository} disabled={busy}
              placeholder="https://github.com/owner/repo" onChange={event => setRepository(event.target.value)}
              onPressEnter={() => { if (repository.trim() && !busy) preview(repository.trim()) }} />
            <p>本站将读取仓库根目录的 roundtable-market.json，预览不会安装插件。</p>
          </>,
        }
      case 'details':
      case 'preview': {
        const { source } = dialog
        const subscribed = view.sources.find(item => item.repositoryId === source.repositoryId)
        const publications = view.published.filter(item => item.repositoryId === source.repositoryId)
        const canPublish = manage && dialog.kind === 'details'
        const withdrawn = publications.filter(item => !source.plugins.some(plugin => plugin.id === item.id))
        return {
          title: dialog.kind === 'details' ? '插件源详情' : '预览插件源', ok: subscribed ? '已订阅' : '确认仓库并订阅', disabled: !!subscribed,
          submit: () => apply({ action: 'subscribe', repository: source.repository, repositoryId: source.repositoryId }),
          body: <>
            <strong>{source.name}</strong>
            <p><GithubOutlined /> {source.repository}</p>
            <p>{source.description}</p>
            <p>GitHub 仓库 ID <code>{source.repositoryId}</code></p>
            {!subscribed && <Alert type="warning" showIcon title="请核对仓库身份"
              description="订阅表示信任此仓库的发布权限。仓库易主或被入侵时，目录和安装包可能同时变化。" />}
            {!source.plugins.length && <Empty image={Empty.PRESENTED_IMAGE_SIMPLE} description="此来源尚未发布插件" />}
            {listPlugins(view, source).map(item => {
              const plugin = item.plugin!
              const published = publications.find(post => post.id === plugin.id)
              return <div className="market-preview-row" key={plugin.id}>
                <b>{plugin.name}</b> · {plugin.id} · v{plugin.version}
                <div>{plugin.description}</div>
                <div className="market-meta">SDK {plugin.sdkVersion} · {plugin.packages.map(asset => asset.platform).join('、')}</div>
                {plugin.tags.length > 0 && <div className="market-meta">标签 · {plugin.tags.join('、')}</div>}
                {item.warning && <div className="market-warning">{item.warning}</div>}
                {canPublish && <div className="market-publication">
                  {published && <span>社区 v{published.version}{published.reason && ' · 站点推荐'}</span>}
                  <Button onClick={() => {
                    setReason(published?.reason ?? '')
                    open({ kind: 'publish', source, plugin, published })
                  }}>{published ? '更新公开信息' : '发布到社区'}</Button>
                  {published && <Button danger onClick={() => open({ kind: 'unpublish', source, published })}>停止公开</Button>}
                </div>}
              </div>
            })}
            {canPublish && withdrawn.map(published => <div key={published.id} className="market-publication">
              <span>{published.id} · 社区 v{published.version} · 已从插件源移除</span>
              <Button danger onClick={() => open({ kind: 'unpublish', source, published })}>停止公开</Button>
            </div>)}
            {dialog.kind === 'preview' && <p>订阅后所有用户都能浏览此来源，插件需由管理员逐个确认安装。</p>}
          </>,
        }
      }
      case 'publish': {
        const { source, plugin, published } = dialog
        return {
          title: (published ? '更新公开信息' : '发布到社区') + ' · ' + plugin.name, ok: published ? '确认更新' : '确认公开',
          submit: () => apply({
            action: 'publish', repositoryId: source.repositoryId, id: plugin.id, version: plugin.version,
            reason: reason.trim(),
          }),
          body: <>
            <p>{source.repository} · {plugin.id} · {published && 'v' + published.version + ' → '}v{plugin.version}</p>
            <p>{plugin.description}</p>
            <Alert type="info" showIcon title="所有访客均可查看"
              description="社区将展示当前版本的插件介绍、代码仓库和仓库 ID。后续刷新插件源不会自动更新公开信息。" />
            <label htmlFor="market-recommendation">站点推荐理由（选填）</label>
            <Input.TextArea id="market-recommendation" rows={3} value={reason} disabled={busy} onChange={event => setReason(event.target.value)} />
            <p>填写理由后标为站点推荐，留空则仅公开展示。不影响本站安装状态。</p>
          </>,
        }
      }
      case 'unpublish':
        return {
          title: '停止公开展示', danger: true, ok: '确认停止公开',
          submit: () => apply({ action: 'unpublish', repositoryId: dialog.source.repositoryId, id: dialog.published.id }),
          body: <p>{dialog.source.repository} 中的 {dialog.published.id} 将从本站社区移除。已订阅的插件源和已安装版本会保留。</p>,
        }
      case 'remove':
        return {
          title: '取消订阅插件源', ok: '确认取消订阅', danger: true,
          submit: () => apply({ action: 'remove', repositoryId: dialog.source.repositoryId }),
          body: <p>取消订阅 {dialog.source.repository} 后，本站社区将停止展示此来源的插件。已安装的插件和数据会保留，本站将无法获取此来源的更新。</p>,
        }
      case 'uninstall': {
        const { id, version, repositoryId, instance } = dialog.plugin
        return {
          disabled: !repositoryId || !instance,
          title: '卸载「' + dialog.plugin.name + '」', ok: '确认卸载', danger: true,
          submit: () => {
            if (repositoryId && instance) return apply({ action: 'uninstall', id, version, repositoryId, instance })
          },
          body: <>
            <p>{dialog.plugin.repository} · 仓库 ID {repositoryId} · {id} · v{version}</p>
            <p>卸载生效后，所有房间都将无法选择此插件。业务数据和插件来源会保留。</p>
          </>,
        }
      }
      case 'apply': {
        const { plan } = dialog
        const current = view.installed.find(item => item.id === plan.id)
        const operation = { replace: '换源', install: '安装', update: '更新', uninstall: '卸载' }[plan.operation]
        return {
          title: '立即' + operation + '「' + plan.name + '」', ok: '确认应用', danger: plan.operation === 'uninstall' || plan.operation === 'replace',
          submit: () => apply({ action: 'apply', id: plan.id, ticket: plan.ticket }),
          body: <>
            <dl>
              <dt>发布仓库</dt><dd>{plan.repository}</dd>
              <dt>插件</dt><dd>{plan.id} · v{plan.version}</dd>
              <dt>目标仓库 ID</dt><dd>{plan.repositoryId}</dd>
              {current && <><dt>当前影响</dt><dd>{current.roomCount} 个房间使用中，{current.eventCount} 条事件待交付。</dd></>}
              {plan.operation === 'replace' && current &&
                <><dt>原仓库</dt><dd>{current.repository} · {current.repositoryId} · v{current.version}</dd></>}
              {plan.sha256 && <><dt>SHA-256</dt><dd><code>{plan.sha256}</code></dd></>}
            </dl>
            <Alert type="warning" showIcon title="无需重启圆桌服务"
              description={plan.operation === 'replace'
                ? '换源会清空使用旧插件的场景并撤销旧待办，隔离数据与授权。保留聊天，房主需重新选择场景。'
                : '正在使用此插件的场景可能短暂中断，会议会保留。应用失败时将尝试恢复至操作前的状态。'} />
          </>,
        }
      }
      case 'stage': {
        const { source, plugin, asset, installed, previous } = dialog.offer
        const action = previous ? '换源' : installed ? '更新' : '安装'
        return {
          title: action + '「' + plugin.name + '」', ok: '信任并' + action,
          submit: () => apply({
            action: previous ? 'replace' : 'stage', id: plugin.id, version: plugin.version, sha256: asset.sha256,
            repositoryId: source.repositoryId, impact: previous?.impact,
          }),
          body: <>
            <dl>
              <dt>发布仓库</dt><dd>{source.repository}</dd>
              <dt>插件 ID</dt><dd>{plugin.id}</dd>
              <dt>版本</dt><dd>{installed && 'v' + installed.version + ' → '}v{plugin.version}</dd>
              <dt>发布标签</dt><dd>{plugin.release}</dd>
              <dt>安装包</dt><dd>{asset.asset} · {asset.platform} · SDK {plugin.sdkVersion}</dd>
              <dt>目标仓库 ID</dt><dd>{source.repositoryId}</dd>
              {previous && <><dt>原仓库</dt><dd>{previous.repository} · {previous.repositoryId} · v{previous.version}</dd></>}
              <dt>包 SHA-256</dt><dd><code>{asset.sha256}</code></dd>
              <dt>影响范围</dt><dd>{installed ? '正在使用的房间 ' + installed.roomCount + ' 个，待交付事件 ' + installed.eventCount + ' 条。' : '全站可用，不会自动切换当前房间。'}</dd>
            </dl>
            {previous && <Alert type="error" showIcon title="换源按全新安装处理"
              description="生效时清空仍在使用原插件的场景并撤销旧待办。保留聊天，隔离旧数据和授权，房主须重新选择场景。" />}
            <Alert type="warning" showIcon title="此插件包含第三方服务端代码"
              description="插件以圆桌服务的系统账号运行。摘要只能核对字节，不能保证代码安全。请确认信任此仓库。" />
            <p>通过校验后可立即应用，也可等圆桌服务重启后生效。</p>
          </>,
        }
      }
    }
  }
  const options = content()
  return <Modal open title={options.title} onCancel={close} closable={!busy} keyboard={!busy}
    footer={<div className="market-dialog-actions">
      {dialog.kind === 'preview' && <Button disabled={busy} onClick={back}>上一步</Button>}
      {(dialog.kind === 'publish' || dialog.kind === 'unpublish') &&
        <Button disabled={busy} onClick={() => open({ kind: 'details', source: dialog.source })}>上一步</Button>}
      <Button disabled={busy} onClick={close}>{dialog.kind === 'details' ? '关闭' : '取消'}</Button>
      {dialog.kind !== 'details' && <Button key={dialog.kind} type="primary" danger={options.danger}
        aria-label={options.ok} disabled={options.disabled} loading={busy} onClick={options.submit}>{options.ok}</Button>}
    </div>}>
    <div className="market-dialog">
      {options.body}
      {error && <div role="alert" className="market-error">{error}</div>}
    </div>
  </Modal>
}
