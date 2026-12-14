import { useEffect, useRef, useState } from 'react'
import { Link, useLocation } from 'react-router-dom'
import { Alert, Button, Spin, Tabs, Tag } from 'antd'
import { GithubOutlined, PlusOutlined, ReloadOutlined } from '@ant-design/icons'
import { useAuthentication } from '@/features/authentication'
import { ErrorState } from '@/shared/components/ErrorState'
import { marketApi, MarketError, type MarketView, type Source } from './marketApi'
import { MarketDialog, type Dialog } from './MarketDialog'
import { PluginList } from './PluginList'
import './MarketPage.css'

const officialId = 1495963388
const officialRepository = 'gudianbustu/RoundTableMeeting.Extensions'
const officialUrl = 'https://github.com/' + officialRepository

const actions = { install: '安装', update: '更新', uninstall: '卸载' }
const feedback = {
  subscribe: '已订阅插件源，可在「发现」中选择插件。', refresh: '已刷新插件源。', remove: '已取消订阅，已安装的插件将继续保留。',
  stage: '安装包已通过签名校验并暂存。', uninstall: '已登记卸载计划。', cancel: '已撤销待执行的操作。', apply: '操作已生效。',
  publish: '插件已在本站社区公开展示。', unpublish: '插件已停止公开展示。',
}
type Command = Parameters<typeof marketApi.apply>[1]

function errorText(error: unknown) {
  return error instanceof MarketError ? error.message : '请求失败，请检查网络并刷新页面确认当前状态。'
}

function SourceRow({ source, pending, manage, busy, open, apply }: {
  source: Source; pending: boolean; manage: boolean; busy: boolean
  open: (dialog: Dialog) => void; apply: (command: Command) => void
}) {
  return <article className="market-row" aria-label={source.name}>
    <span className="market-icon" aria-hidden="true"><GithubOutlined /></span>
    <div className="market-info">
      <h2>{source.repositoryId === officialId && <Tag color="blue">官方</Tag>}{source.name}</h2>
      <p>{source.description}</p>
      <div className="market-meta">{source.repository} · 已订阅 · {source.plugins.length} 个插件</div>
      {manage && pending && <div className="market-meta">待执行的操作生效或撤销后可取消订阅</div>}
    </div>
    <div className="market-actions">
      <Button disabled={busy} onClick={() => open({ kind: 'details', source })}>{manage ? '查看与发布' : '查看'}</Button>
      {manage && <>
        <Button disabled={busy} onClick={() => apply({ action: 'refresh', repositoryId: source.repositoryId })}>刷新</Button>
        <Button disabled={busy || pending} onClick={() => open({ kind: 'remove', source })}>取消订阅</Button>
      </>}
    </div>
  </article>
}

function Market({ admin }: { admin: boolean }) {
  const { refreshCurrentUser } = useAuthentication()
  const { state } = useLocation()
  const [view, setView] = useState<MarketView>()
  const [dialog, setDialog] = useState<Dialog>()
  const [tab, setTab] = useState('discover')
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState('')
  const [notice, setNotice] = useState('')
  const request = useRef<AbortController | null>(null)

  useEffect(() => {
    const controller = new AbortController()
    request.current = controller
    void marketApi.read(controller.signal).then(data => {
      if (!controller.signal.aborted) setView(data)
    }).catch(reason => {
      if (!controller.signal.aborted) setError(errorText(reason))
    }).finally(() => { if (request.current === controller) request.current = null })
    return () => request.current?.abort()
  }, [])

  const manage = !!view?.canManage && admin
  function open(next?: Dialog) {
    if (request.current) return
    setError('')
    setNotice('')
    setDialog(next)
  }
  async function run(command?: Command | { action: 'preview'; repository: string; official?: boolean }) {
    if (request.current || command && !manage) return
    const controller = new AbortController()
    request.current = controller
    setBusy(true)
    setNotice('')
    setError('')
    try {
      if (command?.action === 'preview') {
        const source = await marketApi.preview(controller.signal, command.repository)
        if (controller.signal.aborted) return
        if (command.official && (source.repositoryId !== officialId ||
          source.repository.toLowerCase() !== officialRepository.toLowerCase())) {
          setError('仓库身份与官方插件源不符，已中止预览。')
          return
        }
        setDialog({ kind: 'preview', source })
        return
      }
      const snapshot = command ? await marketApi.apply(controller.signal, command) : await marketApi.read(controller.signal)
      if (controller.signal.aborted) return
      setView(snapshot)
      setDialog(undefined)
      if (command) {
        const failed = command.action === 'apply' && snapshot.issues.some(issue => issue.id === command.id)
        if (!failed) setNotice(feedback[command.action])
        if (command.action === 'subscribe') setTab('discover')
      }
    } catch (reason) {
      if (controller.signal.aborted) return
      if (reason instanceof MarketError && reason.status === 403) {
        setView(previous => previous && { ...previous, canManage: false })
        setDialog(undefined)
        void refreshCurrentUser().catch(() => undefined)
      }
      setError(errorText(reason))
    } finally {
      if (request.current === controller) request.current = null
      if (!controller.signal.aborted) setBusy(false)
    }
  }

  if (!view) return error
    ? <ErrorState title="无法加载插件市场" description={error} onRetry={() => void run()} />
    : <div className="page-state"><Spin aria-label="加载插件市场" /></div>
  const showOfficialEntry = !view.sources.some(source => source.repositoryId === officialId)
  const sourceCount = view.sources.length + Number(showOfficialEntry)
  return <section className="market-page" aria-label="插件市场" aria-busy={busy}>
    <header className="market-head">
      <div><h1>插件市场</h1><span className="market-meta">{view.platform} · SDK {view.sdkVersion}</span></div>
      <div className="market-actions">
        <Link to="/community" state={{ settingsReturnTo: state?.settingsReturnTo }}>插件社区</Link>
        <Button disabled={busy} icon={<ReloadOutlined aria-hidden />} onClick={() => void run()}>刷新状态</Button>
        {manage && <Button disabled={busy} type="primary" icon={<PlusOutlined aria-hidden />} onClick={() => open({ kind: 'add' })}>添加 GitHub 源</Button>}
      </div>
    </header>
    {notice && <div role="status" className="market-enabled">{notice}</div>}
    {error && !dialog && <Alert type="error" showIcon title={error} />}
    {view.pending.length > 0 && <section className="market-pending" aria-label="待执行的操作">
      <b>待生效</b>
      <span>{manage ? '可立即应用，或等待圆桌服务重启。' : '管理员应用操作或圆桌服务重启后生效。'}</span>
      {view.pending.map(item => <div key={item.id}>
        <div>
          <strong>{actions[item.operation]} {item.name} · v{item.version}</strong>
          <div className="market-meta">{item.repository} · {item.id}</div>
          <details className="market-key"><summary>签名公钥指纹</summary><code>{item.fingerprint}</code></details>
        </div>
        {manage && item.ticket && <div className="market-actions">
          <Button disabled={busy} type="primary" onClick={() => open({ kind: 'apply', plan: item })}>立即应用</Button>
          <Button disabled={busy} onClick={() => void run({ action: 'cancel', id: item.id, ticket: item.ticket })}>撤销</Button>
        </div>}
      </div>)}
    </section>}
    {view.issues.map((issue, index) => <Alert key={issue.id + index} type="error" showIcon title={issue.id} description={issue.message} />)}
    <div className="market-catalog">
      <Tabs activeKey={tab} onChange={setTab} destroyOnHidden items={[
        { key: 'discover', label: '发现', children: <PluginList view={view} manage={manage} busy={busy} installedOnly={false} open={open} /> },
        { key: 'installed', label: '已安装 ' + view.installed.length, children: <PluginList view={view} manage={manage} busy={busy} installedOnly open={open} /> },
        { key: 'sources', label: '插件源 ' + sourceCount, children: <>
          {showOfficialEntry && <article className="market-row" aria-label="圆桌官方插件源">
            <span className="market-icon" aria-hidden="true"><GithubOutlined /></span>
            <div className="market-info">
              <h2><Tag color="blue">官方</Tag>圆桌扩展</h2>
              <p>{officialUrl}</p>
              <div className="market-meta">未订阅</div>
            </div>
            {manage && <div className="market-actions">
              <Button disabled={busy} onClick={() => void run({ action: 'preview', repository: officialUrl, official: true })}>
                预览官方源
              </Button>
            </div>}
          </article>}
          {view.sources.map(source => <SourceRow key={source.repositoryId} source={source} manage={manage}
            pending={view.pending.some(item => item.repositoryId === source.repositoryId)} busy={busy} open={open} apply={run} />)}
        </> },
      ]} />
    </div>
    {dialog && <MarketDialog dialog={dialog} view={view} manage={manage} open={open} busy={busy} error={error}
      close={() => open()} back={() => open({ kind: 'add' })} preview={repository => run({ action: 'preview', repository })} apply={run} />}
  </section>
}

/** 市场允许所有登录用户浏览。切换身份时清除尚未确认的操作与旧身份的站点快照。 */
export function MarketPage() {
  const { state, identityRevision } = useAuthentication()
  return state.status === 'authenticated'
    ? <Market key={state.user.userId + ':' + identityRevision + ':' + state.user.isAdmin} admin={state.user.isAdmin} />
    : null
}
