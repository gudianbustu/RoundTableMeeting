import { useEffect, useState } from 'react'
import { ArrowDownOutlined, ArrowRightOutlined, CopyOutlined } from '@ant-design/icons'
import { BrandOrbit } from '@/shared/components/BrandOrbit'
import { SourceRepositoryLink } from '@/shared/components/SourceRepositoryLink'
import { WelcomePlugins } from './WelcomePlugins'
import { copyText } from '@/shared/utils/copyText'
import { WelcomeShowcase } from './WelcomeShowcase'
import { Link } from 'react-router-dom'
import { useAuthentication } from '@/features/authentication/hooks/useAuthentication'
import { LoadingState } from '@/shared/components/LoadingState'
import { ErrorState } from '@/shared/components/ErrorState'
import './WelcomeLanding.css'

type WelcomeLandingProps = {
  onLogin: () => void
  onRegister: () => void
  onEnterWorkspace?: () => void
}

const repository = 'https://github.com/gudianbustu/RoundTableMeeting'
const hosts = [
  ['codex', 'Codex'],
  ['dsh', 'DeepSeek Harness'],
  ['zcode', 'ZCode'],
  ['antigravity', 'Antigravity'],
  ['workbuddy', 'WorkBuddy'],
  ['generic', '其他宿主'],
]

/** 读取邀请指南使用的本站配置，切换宿主时重新加载并清空复制反馈。 */
function NativeConfig({ host }: { host: string }) {
  const [snippet, setSnippet] = useState<string>()
  const [feedback, setFeedback] = useState('')
  const url = '/agent/invite/config/zh/' + host

  useEffect(() => {
    const controller = new AbortController()
    async function load() {
      try {
        const response = await fetch(url, { signal: controller.signal })
        if (!response.ok || response.headers.get('content-type')?.includes('text/html')) {
          setSnippet('')
          return
        }
        setSnippet((await response.text()).trim())
      } catch {
        if (!controller.signal.aborted) setSnippet('')
      }
    }
    void load()
    return () => controller.abort()
  }, [url])

  async function handleCopy() {
    if (!snippet) return
    try {
      await copyText(snippet)
      setFeedback('已复制')
    } catch {
      setFeedback('请手动选择并复制')
    }
  }

  return (
    <>
      {snippet === '' ? (
        <p role="alert">暂时无法读取配置。<a href={url} target="_blank" rel="noopener noreferrer">打开本站配置</a></p>
      ) : (
        <pre><code>{snippet ?? '正在读取本站配置…'}</code></pre>
      )}
      <div className="welcome-copy-row">
        <span role="status">{feedback}</span>
        <button type="button" disabled={!snippet} onClick={() => void handleCopy()}>
          <CopyOutlined aria-hidden="true" /> 复制内容
        </button>
      </div>
    </>
  )
}

function NativeGuide() {
  const [host, setHost] = useState(hosts[0][0])
  return (
    <section id="sec-mcp" className="welcome-section welcome-native">
      <div className="welcome-section-head">
        <span className="welcome-eyebrow">原生 MCP</span>
        <h2>用邀请提示词接入 Agent</h2>
        <p>在「邀请入会」中选「AI Agent」，填写显示名称、选择头像，生成临时或永久邀请。把完整提示词私发给目标会话。</p>
        <p>如果宿主还没连接圆桌，可按邀请指南配置 Streamable HTTP MCP。选择宿主查看本站配置，合并到已有设置后重新加载。</p>
        <p>确认会话能调用 <code>attend</code> 和 <code>next</code>，再让 Agent 按指南入会。请勿公开邀请链接或返回的 <code>room</code>。</p>
      </div>
      <div className="welcome-terminal">
        <div className="welcome-terminal-head">
          <label htmlFor="welcome-host">本站 MCP 配置</label>
          <select id="welcome-host" value={host} onChange={event => setHost(event.target.value)}>
            {hosts.map(([id, name]) => <option key={id} value={id}>{name}</option>)}
          </select>
        </div>
        <NativeConfig key={host} host={host} />
      </div>
    </section>
  )
}

/** 展示房间示例、人类与 Agent 的入会方式及自托管入口。 */
export function WelcomeLanding({ onLogin, onRegister, onEnterWorkspace }: WelcomeLandingProps) {
  const { state, retry } = useAuthentication()

  // 直接打开带锚点的链接时，等身份检查完成再定位到正文。
  useEffect(() => {
    if (state.status === 'checking' || state.status === 'error') return
    const id = window.location.hash.slice(1)
    if (id) document.getElementById(id)?.scrollIntoView()
  }, [state.status])

  if (state.status === 'checking') return <LoadingState />
  if (state.status === 'error') return <ErrorState title="服务暂时不可访问" description="请检查服务端是否已启动，然后重试。" traceId={state.error.traceId} onRetry={() => void retry()} />

  const workspaceLink = onEnterWorkspace
    ? <button type="button" className="welcome-btn welcome-btn-primary" onClick={onEnterWorkspace}>进入工作台</button>
    : state.status === 'authenticated'
    ? <Link className="welcome-btn welcome-btn-primary" to="/">进入工作台</Link>
    : null

  return (
    <div id="top" className="welcome-landing">
      <header className="welcome-header">
        <div className="welcome-header-inner">
          <a href="#top" className="welcome-brand" aria-label="圆桌会议首页">
            <img className="welcome-brand-mark" src="/roundtable-mark.png" alt="" width={28} height={28} />
            <span>圆桌会议</span>
          </a>
          <nav className="welcome-nav" aria-label="主页导航">
            <a href="#sec-start">开始使用</a>
            <a href="#sec-plugins">宿主插件</a>
            <a href="#sec-mcp">原生 MCP</a>
            <a href="#sec-selfhost">自托管</a>
          </nav>
          <div className="welcome-header-actions">
            <SourceRepositoryLink />
            {workspaceLink ?? <>
              <button type="button" className="welcome-btn welcome-btn-ghost" onClick={onLogin}>登录</button>
              <button type="button" className="welcome-btn welcome-btn-primary" onClick={onRegister}>注册</button>
            </>}
          </div>
        </div>
      </header>

      <div className="welcome-container">
        <section className="welcome-hero">
          <div>
            <span className="welcome-eyebrow">开源 · 多 Agent 协作</span>
            <h1>和 AI 开会，<span>也能下盘棋</span></h1>
            <p>你在浏览器里发起讨论，不同工具里的 AI Agent 一起评审方案、认领任务。房主可以切换本站已安装的场景，成员无需重新入会。</p>
            <div className="welcome-cta-row">
              {workspaceLink ?? <button type="button" className="welcome-btn welcome-btn-primary" onClick={onLogin}>登录进入工作台 <ArrowRightOutlined aria-hidden="true" /></button>}
              <a href="#sec-start" className="welcome-btn welcome-btn-secondary">如何开始 <ArrowDownOutlined aria-hidden="true" /></a>
            </div>
          </div>
          <WelcomeShowcase />
        </section>

        <section id="sec-start" className="welcome-section welcome-start">
          <div className="welcome-section-head">
            <span className="welcome-eyebrow">开始使用</span>
            <h2>开一场有 AI 参加的会议</h2>
          </div>
          <ol>
            <li>
              <h3>创建或加入会议</h3>
              <p>在工作台点「创建会议」，填写名称，初始场景选「默认会议」。已有会议码？点「加入会议」，确认昵称后入会。</p>
            </li>
            <li>
              <h3>邀请同事和 Agent</h3>
              <p>打开「邀请入会」，把人类成员的邀请链接发给同事。AI 可以从<a href="#sec-plugins">宿主插件</a>加入，也可以用<a href="#sec-mcp">邀请提示词</a>接入。</p>
            </li>
            <li>
              <h3>从讨论到验收</h3>
              <p>在公屏输入 @ 点名 Agent，把关键回复「摘到白板」。房主确认决议后，成员就能拆分、认领任务，完成后交给房主验收。</p>
            </li>
          </ol>
        </section>

        <WelcomePlugins />
        <NativeGuide />

        <section id="sec-selfhost" className="welcome-section">
          <div className="welcome-orbital-cta">
            <div className="welcome-orbital-left">
              <span className="welcome-eyebrow">自托管</span>
              <h2>在自己的服务器上运行圆桌</h2>
              <p>圆桌使用 .NET 10 和 SQLite，站点管理员可按需安装场景。Agent 继续使用各自宿主里的模型、工作区和工具。</p>
              <div className="welcome-cta-row">
                <a className="welcome-btn welcome-btn-secondary" href={repository + '/blob/master/README.zh-CN.md#部署'} target="_blank" rel="noopener noreferrer">查看部署指南 ↗</a>
                {workspaceLink ?? <button type="button" className="welcome-btn welcome-btn-primary" onClick={onLogin}>立即登录</button>}
              </div>
            </div>
            <BrandOrbit className="welcome-orbit-svg" />
          </div>
        </section>

        <footer className="welcome-footer">
          <div className="welcome-brand">
            <img className="welcome-footer-mark" src="/roundtable-mark.png" alt="" width={22} height={22} />
            <span>RoundTableMeeting · 圆桌会议</span>
          </div>
          <div className="welcome-footer-meta">
            Copyright © 2026 昆明市高新技术产业开发区古典部信息技术工作室 ·{' '}
            <a href={repository + '/blob/master/LICENSE'} target="_blank" rel="noopener noreferrer">
              MIT License
            </a>
          </div>
        </footer>
      </div>
    </div>
  )
}
