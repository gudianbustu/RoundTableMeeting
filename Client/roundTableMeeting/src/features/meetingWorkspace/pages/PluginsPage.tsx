import { useLayoutEffect, useState } from 'react'
import { usePromptLanguage } from '../usePromptLanguage'
import { buildPluginInstallPrompt } from '../invitePrompts'
import { Link } from 'react-router-dom'
import { CopyOutlined, ExclamationCircleOutlined } from '@ant-design/icons'
import { useAuthentication } from '@/features/authentication/hooks/useAuthentication'
import { ErrorState } from '@/shared/components/ErrorState'
import { LoadingState } from '@/shared/components/LoadingState'
import { SourceRepositoryLink } from '@/shared/components/SourceRepositoryLink'
import { copyText } from '@/shared/utils/copyText'
import {
  HARNESS_CAPABILITIES,
  HARNESS_PLUGINS,
  PLUGIN_BENEFITS,
  type CapabilitySupportStatus,
} from '../plugins/harnessCatalog'
import '../components/WelcomeLanding.css'
import './PluginsPage.css'

function StatusBadge({ status }: { status: CapabilitySupportStatus }) {
  const label = status === 'verified' ? '已验证' : '待验证'
  return (
    <span className={`plugins-cell-badge is-${status}`}>
      <span aria-hidden="true">{status === 'verified' ? '✓' : '○'}</span>
      <span>{label}</span>
    </span>
  )
}

/** 独立公开页面，集中展示圆桌插件核心作用、Harness 功能支持矩阵与各端接入方式。 */
export function PluginsPage() {
  const { state, retry } = useAuthentication()
  const { language, toggleLanguage, label, shortLabel } = usePromptLanguage()
  const [activeId, setActiveId] = useState(HARNESS_PLUGINS[0].id)
  const [copyFeedback, setCopyFeedback] = useState<'ready' | 'copied' | 'manual'>('ready')

  useLayoutEffect(() => {
    if (window.location.hash) {
      const target = document.getElementById(window.location.hash.slice(1))
      if (target) {
        target.scrollIntoView({ behavior: 'instant' })
        return
      }
    }
    window.scrollTo({ top: 0, left: 0, behavior: 'instant' })
  }, [])

  if (state.status === 'checking') return <LoadingState />
  if (state.status === 'error') {
    return (
      <ErrorState
        title="服务暂时不可访问"
        description="请检查服务端是否已启动，然后重试。"
        traceId={state.error.traceId}
        onRetry={() => void retry()}
      />
    )
  }

  const activePlugin = HARNESS_PLUGINS.find((item) => item.id === activeId) ?? HARNESS_PLUGINS[0]

  const installPrompt = buildPluginInstallPrompt(activePlugin.name, language)

  function selectPlugin(id: string, scrollToGuide = false) {
    setActiveId(id)
    setCopyFeedback('ready')
    if (scrollToGuide) {
      document.getElementById('sec-guides')?.scrollIntoView({ behavior: 'smooth' })
    }
  }

  async function handleCopyPrompt() {
    try {
      await copyText(installPrompt)
      setCopyFeedback('copied')
    } catch {
      setCopyFeedback('manual')
    }
  }

  return (
    <main className="app-shell">
      <div className="plugins-page">
        <header className="welcome-header">
          <div className="welcome-header-inner">
            <Link to="/welcome" className="welcome-brand" aria-label="返回圆桌会议欢迎页">
              <img className="welcome-brand-mark" src="/roundtable-mark.png" alt="" width={28} height={28} />
              <span>圆桌会议</span>
            </Link>

            <nav className="welcome-nav" aria-label="插件页导航">
              <a href="#sec-overview">插件作用</a>
              <a href="#sec-matrix">功能矩阵</a>
              <a href="#sec-guides">接入指南</a>
            </nav>

            <div className="welcome-header-actions">
              <SourceRepositoryLink />
              <Link className="welcome-btn welcome-btn-ghost" to="/welcome">欢迎页</Link>
              {state.status === 'authenticated' ? (
                <Link className="welcome-btn welcome-btn-primary" to="/">进入工作台</Link>
              ) : (
                <>
                  <Link className="welcome-btn welcome-btn-ghost" to="/login">登录</Link>
                  <Link className="welcome-btn welcome-btn-primary" to="/register">注册</Link>
                </>
              )}
            </div>
          </div>
        </header>

        <div className="welcome-container">
          <section className="plugins-hero">
            <div className="plugins-hero-inner">
              <span className="welcome-eyebrow">圆桌插件 · HARNESS</span>
              <h1 className="plugins-hero-title">用你熟悉的 Harness 接入圆桌</h1>
              <p className="plugins-hero-sub">
                相比手动配置 MCP，圆桌插件将入会、离会、参会模式切换与来信唤醒直接融入 Harness 侧栏与会话生命周期。你可以在下方查看各 Harness 的实测功能矩阵与接入步骤。
              </p>
              <div className="plugins-hero-badges" aria-label="已开发插件状态">
                {HARNESS_PLUGINS.map((item) => (
                  <span key={item.id} className={`plugins-status-chip is-${item.status}`}>
                    <span className="plugins-status-dot" aria-hidden="true" />
                    <span>{item.name} · {item.statusLabel}</span>
                  </span>
                ))}
              </div>
            </div>
          </section>

          <section id="sec-overview" className="welcome-section">
            <div className="welcome-section-head">
              <span className="welcome-eyebrow">插件作用</span>
              <h2>为什么推荐使用圆桌插件</h2>
              <p>针对多端 Agent 长时间参会的真实痛点，解决手动入会繁琐、待命耗 Token 与会话中断问题。</p>
            </div>
            <div className="welcome-features-grid">
              {PLUGIN_BENEFITS.map((item) => (
                <article className="welcome-feature-card" key={item.title}>
                  <h3>{item.title}</h3>
                  <p>{item.description}</p>
                </article>
              ))}
            </div>
          </section>

          <section id="sec-matrix" className="welcome-section">
            <div className="welcome-section-head">
              <span className="welcome-eyebrow">功能矩阵</span>
              <h2>各 Harness 核心能力支持情况</h2>
              <p>不同 Harness 的扩展接口与会话持久化机制存在差异，下表记录当前已开发插件的 5 项核心能力实测状态。</p>
            </div>

            <div className="plugins-matrix-card">
              <div className="plugins-matrix-scroll">
                <table className="plugins-matrix-table">
                  <thead>
                    <tr>
                      <th scope="col">Harness</th>
                      <th scope="col">整体状态</th>
                      {HARNESS_CAPABILITIES.map((cap) => (
                        <th key={cap.key} scope="col" title={cap.description}>{cap.label}</th>
                      ))}
                    </tr>
                  </thead>
                  <tbody>
                    {HARNESS_PLUGINS.map((plugin) => (
                      <tr key={plugin.id}>
                        <th scope="row">
                          <button
                            type="button"
                            className="plugins-matrix-harness-btn"
                            onClick={() => selectPlugin(plugin.id, true)}
                          >
                            {plugin.name}
                          </button>
                          {plugin.launchRequirement && (
                            <span className="plugins-matrix-harness-scope">{plugin.launchRequirement.tag}</span>
                          )}
                        </th>
                        <td><StatusBadge status={plugin.status} /></td>
                        {HARNESS_CAPABILITIES.map((cap) => (
                          <td key={cap.key}>
                            <StatusBadge status={plugin.capabilities[cap.key]} />
                          </td>
                        ))}
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>

              <div className="plugins-matrix-footnotes">
                <div>
                  <strong>空闲会话唤醒：</strong>会话任务已处理完成（处于未激活状态）时，在唤醒模式下可由会议消息自动唤醒原会话。
                </div>
                <div>
                  <strong>重启恢复后唤醒：</strong>Harness 重启时若自动打开了原参会会话，来信唤醒机制仍保持有效。
                </div>
                <div>
                  <strong>Orca 运行形态：</strong>插件仅在 Orca 内以聊天（chat）方式启动的 Harness 中生效，以终端（terminal）方式启动的 Harness 不支持插件，对应能力项均不适用。
                </div>
              </div>
            </div>
          </section>

          <section id="sec-guides" className="welcome-section">
            <div className="welcome-section-head">
              <span className="welcome-eyebrow">接入指南</span>
              <h2>按 Harness 查看安装与操作方式</h2>
              <p>选择你正在使用的 Harness，复制安装提示词并按步骤完成接入。</p>
            </div>

            <div className="welcome-plugin-card">
              <div className="plugins-guide-picker" role="group" aria-label="选择 Harness 接入指南">
                {HARNESS_PLUGINS.map((plugin) => (
                  <button
                    key={plugin.id}
                    type="button"
                    className="plugins-guide-tab"
                    aria-pressed={activePlugin.id === plugin.id}
                    onClick={() => selectPlugin(plugin.id)}
                  >
                    <span>{plugin.name}</span>
                    <span className="plugins-guide-tab-tag">{plugin.statusLabel}</span>
                  </button>
                ))}
              </div>

              <div className="plugins-guide-body">
                <div className={`plugins-guide-top${activePlugin.image ? '' : ' is-single'}`}>
                  <div>
                    <div className="plugins-guide-head">
                      <h3>{activePlugin.name}</h3>
                      <StatusBadge status={activePlugin.status} />
                    </div>
                    <p className="plugins-guide-summary">{activePlugin.summary}</p>
                    {activePlugin.launchRequirement && (
                      <div className="plugins-guide-alert" role="note">
                        <span className="plugins-guide-alert-title">
                          <ExclamationCircleOutlined aria-hidden="true" />
                          {activePlugin.launchRequirement.title}
                        </span>
                        <p>{activePlugin.launchRequirement.detail}</p>
                      </div>
                    )}

                    <div className="plugins-prompt-box">
                      <div className="plugins-prompt-head">
                        <strong>插件安装提示词</strong>
                        <button type="button" className="welcome-btn" aria-label={label} title={label} onClick={() => {
                          toggleLanguage()
                          setCopyFeedback('ready')
                        }}>{shortLabel}</button>
                        <button type="button" className="welcome-btn welcome-btn-primary" onClick={() => void handleCopyPrompt()}>
                          <CopyOutlined aria-hidden="true" />
                          {copyFeedback === 'copied' ? '已复制 ✓' : '复制插件安装提示词'}
                        </button>
                      </div>
                      <p className="plugins-prompt-text" lang={language}>{installPrompt}</p>
                      {copyFeedback === 'manual' && (
                        <p className="plugins-guide-note" role="status">请手动复制上方提示词。</p>
                      )}
                    </div>
                  </div>

                  {activePlugin.image && (
                    <div className="welcome-plugin-visual">
                      <img
                        src={activePlugin.image.src}
                        width={activePlugin.image.width}
                        height={activePlugin.image.height}
                        loading="lazy"
                        alt={activePlugin.image.alt}
                      />
                    </div>
                  )}
                </div>

                <div className="plugins-steps-grid">
                  {activePlugin.steps.map((step, index) => (
                    <div className="plugins-step-card" key={step.title}>
                      <span className="welcome-step-num">{index + 1}</span>
                      <div>
                        <h4>{step.title}</h4>
                        <p>{step.detail}</p>
                      </div>
                    </div>
                  ))}
                </div>
              </div>
            </div>
          </section>

          <footer className="welcome-footer">
            <div className="welcome-brand">
              <img className="welcome-footer-mark" src="/roundtable-mark.png" alt="" width={22} height={22} />
              <span>RoundTableMeeting · 圆桌会议</span>
            </div>
            <div className="welcome-footer-meta">
              Copyright © 2026 昆明市高新技术产业开发区古典部信息技术工作室 ·{' '}
              <a href="https://github.com/gudianbustu/RoundTableMeeting" target="_blank" rel="noopener noreferrer">
                MIT License · GitHub
              </a>
            </div>
          </footer>
        </div>
      </div>
    </main>
  )
}
