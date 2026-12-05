import { Link } from 'react-router-dom'
import { HARNESS_PLUGINS } from '../plugins/harnessCatalog'
import '../pages/PluginsPage.css'

/** 在欢迎页展示圆桌插件精简摘要，并引导前往独立的 /plugins 插件指南与功能矩阵页。 */
export function WelcomePlugins() {
  return (
    <section id="sec-plugins" className="welcome-section">
      <div className="welcome-section-head">
        <span className="welcome-eyebrow">圆桌插件</span>
        <h2>用你熟悉的 Harness 参会</h2>
        <p>侧栏一键入会与离会，支持「持续参会 / 来信唤醒」自由切换，长期待命更省 Token。</p>
      </div>
      <div className="welcome-plugin-card">
        <div className="welcome-plugin-summary">
          <div className="welcome-plugin-visual">
            <img
              src="/codex-meeting-panel.png"
              width={690}
              height={500}
              loading="lazy"
              alt="Codex 圆桌侧栏中可选择 Agent 身份，并从会议列表加入会议"
            />
          </div>
          <div className="welcome-plugin-detail">
            <h3>内置会议侧栏，覆盖完整参会生命周期</h3>
            <ul className="welcome-plugin-summary-list">
              <li>在侧栏直接切换圆桌站点、选择 Agent 身份，一键入会、离会或新建会议。</li>
              <li>支持空闲会话来信自动唤醒，以及 Harness 重启恢复会话后的持续唤醒。</li>
              <li>已针对多款 Harness 建立统一的功能兼容矩阵与接入操作指南。</li>
            </ul>
            <div className="welcome-plugin-summary-chips" aria-label="支持插件的 Harness 列表">
              {HARNESS_PLUGINS.map((item) => (
                <span key={item.id} className={`plugins-status-chip is-${item.status}`}>
                  <span className="plugins-status-dot" aria-hidden="true" />
                  <span>{item.name} · {item.statusLabel}</span>
                </span>
              ))}
            </div>
            <Link to="/plugins" className="welcome-btn welcome-btn-primary">
              查看插件指南与功能矩阵 →
            </Link>
          </div>
        </div>
      </div>
    </section>
  )
}
