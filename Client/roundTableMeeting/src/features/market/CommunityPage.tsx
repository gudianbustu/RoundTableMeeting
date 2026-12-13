import { useEffect, useRef, useState } from 'react'
import { Link, useLocation } from 'react-router-dom'
import { Button, Empty, Input, Modal, Radio, Spin } from 'antd'
import { GithubOutlined, LikeOutlined, SearchOutlined, StarFilled } from '@ant-design/icons'
import { useAuthentication } from '@/features/authentication'
import { ErrorState } from '@/shared/components/ErrorState'
import { communityApi, MarketError, type Community, type CommunityItem } from './marketApi'
import './MarketPage.css'
import './CommunityPage.css'

type ReviewCommand = Parameters<typeof communityApi.review>[1]
const login = { returnTo: { pathname: '/community', search: '', hash: '' } }

function ReviewDialog({ item, busy, error, close, submit }: {
  item: CommunityItem; busy: boolean; error: string; close: () => void; submit: (command: ReviewCommand) => void
}) {
  const own = item.reviews.find(review => review.mine)
  const [recommended, setRecommended] = useState(own?.recommended)
  const [comment, setComment] = useState(own?.comment ?? '')
  const target = { repositoryId: item.repositoryId, id: item.id }
  return <Modal open title={'评价「' + item.name + '」'} onCancel={close} keyboard={!busy} closable={!busy}
    footer={<div className="market-dialog-actions">
      {own && <Button danger disabled={busy} onClick={() => submit({ ...target, action: 'withdraw' })}>撤回评价</Button>}
      <Button disabled={busy} onClick={close}>取消</Button>
      <Button type="primary" disabled={recommended === undefined} loading={busy}
        onClick={() => submit({ ...target, action: 'review', recommended: !!recommended, comment: comment.trim() })}>
        {own ? '更新评价' : '公开评价'}
      </Button>
    </div>}>
    <div className="market-dialog">
      <p>{item.repository} · {item.id} · v{item.version}</p>
      <Radio.Group aria-label="是否推荐" value={recommended} disabled={busy} onChange={event => setRecommended(event.target.value)}>
        <Radio value={true}>推荐</Radio><Radio value={false}>不推荐</Radio>
      </Radio.Group>
      <label htmlFor="community-review">使用体验（选填）</label>
      <Input.TextArea id="community-review" rows={4} value={comment} disabled={busy} onChange={event => setComment(event.target.value)} />
      <p>昵称和评价对所有人公开。请勿填写会议内容、个人信息或密钥。</p>
      {error && <span role="alert" className="market-error">{error}</span>}
    </div>
  </Modal>
}

function CommunityCard({ item, votes, signedIn, edit }: {
  item: CommunityItem; votes: number; signedIn: boolean; edit: () => void
}) {
  const mine = item.reviews.some(review => review.mine)
  return <article className="community-card" aria-label={item.name}>
    <div className="market-title">
      <h2>{item.name}</h2><span>v{item.version}</span>
      {item.featured && <span className="community-featured"><StarFilled aria-hidden /> 站点推荐</span>}
    </div>
    <div className="market-meta">
      <a href={'https://github.com/' + item.repository} rel="noreferrer" target="_blank"><GithubOutlined aria-hidden /> {item.repository}</a> · {item.id}
    </div>
    <p>{item.description}</p>
    {item.tags.length > 0 && <div className="market-title">
      {Array.from(new Set(item.tags)).map(tag => <span key={tag} className="market-tag">{tag}</span>)}
    </div>}
    {item.featured && <p className="community-reason"><strong>推荐理由</strong>　{item.reason}</p>}
    <details className="market-key"><summary>签名公钥指纹</summary><code>{item.fingerprint}</code></details>
    <footer>
      <span className="market-meta"><LikeOutlined aria-hidden /> {votes} 人推荐 · {item.reviews.length - votes} 人不推荐</span>
      {signedIn ? <Button onClick={edit}>{mine ? '修改评价' : '写评价'}</Button>
        : <Link to="/login" state={login}>登录后评价</Link>}
    </footer>
    {item.reviews.length > 0 && <details className="community-reviews">
      <summary>查看评价（{item.reviews.length}）</summary>
      {item.reviews.map((review, index) => <div key={index}>
        <b>{review.nickname}{review.mine && '（我）'}</b>
        <span className={review.recommended ? 'market-enabled' : 'market-meta'}>{review.recommended ? '推荐' : '不推荐'}</span>
        {review.comment && <p>{review.comment}</p>}
      </div>)}
    </details>}
  </article>
}

function CommunityDirectory({ authenticated }: { authenticated: boolean }) {
  const location = useLocation()
  const [data, setData] = useState<Community>()
  const [error, setError] = useState('')
  const [query, setQuery] = useState('')
  const [editing, setEditing] = useState<CommunityItem>()
  const [busy, setBusy] = useState(false)
  const [attempt, setAttempt] = useState(0)
  const active = useRef<AbortController | null>(null)
  useEffect(() => {
    const controller = new AbortController()
    active.current = controller
    void communityApi.read(controller.signal).then(value => {
      if (!controller.signal.aborted) setData(value)
    }).catch(() => {
      if (!controller.signal.aborted) setError('请检查网络连接后重试。')
    }).finally(() => { if (active.current === controller) active.current = null })
    return () => active.current?.abort()
  }, [attempt])

  const signedIn = authenticated && !!data?.signedIn
  async function submit(command: ReviewCommand) {
    if (!signedIn || active.current) return
    const controller = new AbortController()
    active.current = controller
    setBusy(true)
    setError('')
    try {
      const next = await communityApi.review(controller.signal, command)
      if (controller.signal.aborted) return
      setData(next)
      setEditing(undefined)
    } catch (reason) {
      if (!controller.signal.aborted) setError(reason instanceof MarketError ? reason.message : '评价提交失败，请检查网络。')
    } finally {
      if (active.current === controller) active.current = null
      if (!controller.signal.aborted) setBusy(false)
    }
  }
  if (!data) return error
    ? <ErrorState title="无法打开插件社区" description={error} onRetry={() => { setError(''); setAttempt(attempt + 1) }} />
    : <div className="page-state"><Spin aria-label="加载插件社区" /></div>
  const keyword = query.trim().toLowerCase()
  const items = data.items.filter(item => [item.name, item.id, item.description, item.repository, ...item.tags]
    .some(value => value.toLowerCase().includes(keyword)))
    .map(item => ({ item, votes: item.reviews.filter(review => review.recommended).length }))
    .sort((a, b) => Number(b.item.featured) - Number(a.item.featured) || b.votes - a.votes || a.item.name.localeCompare(b.item.name, 'zh-CN'))

  return <main className="app-shell community-shell">
    <header className="app-header">
      <Link to="/" className="app-brand"><img className="brand-mark" alt="" src="/roundtable-mark.png" />圆桌会议</Link>
      {signedIn ? <Link to="/market" state={{ settingsReturnTo: location.state?.settingsReturnTo }}>插件市场</Link>
        : <Link to="/login" state={login}>登录</Link>}
    </header>
    <section className="market-page" aria-label="插件社区">
      <div className="market-head">
        <h1>插件社区</h1>
        <Input allowClear aria-label="搜索社区插件" placeholder="搜索名称、标签或仓库" prefix={<SearchOutlined aria-hidden />}
          value={query} onChange={event => setQuery(event.target.value)} />
      </div>
      <div className="market-meta">本站精选排在前面，各组按推荐人数从多到少排列。公开展示和评价不代表安全认证。</div>
      {items.length === 0 && <Empty image={Empty.PRESENTED_IMAGE_SIMPLE} description={keyword ? '没有符合条件的插件' : '本站尚未公开展示插件'} />}
      <div className="community-items">
        {items.map(({ item, votes }) => <CommunityCard key={item.repositoryId + '/' + item.id} item={item} votes={votes}
          signedIn={signedIn} edit={() => { setError(''); setEditing(item) }} />)}
      </div>
    </section>
    {editing && <ReviewDialog item={editing} busy={busy} error={error} close={() => { if (!active.current) setEditing(undefined) }} submit={submit} />}
  </main>
}

/** 社区入口允许访客直接访问，身份切换后重新读取本人可操作的评价。 */
export function CommunityPage() {
  const { state, identityRevision } = useAuthentication()
  if (state.status === 'checking') return <div className="page-state"><Spin /></div>
  return <CommunityDirectory key={identityRevision + ':' + state.status} authenticated={state.status === 'authenticated'} />
}
