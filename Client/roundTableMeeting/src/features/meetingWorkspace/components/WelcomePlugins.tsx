import { useState } from 'react'
import { CopyOutlined } from '@ant-design/icons'
import { copyText } from '@/shared/utils/copyText'
import { pluginInstallPrompt } from '../invitePrompts'

const plugins = [
  {
    name: 'Codex',
    title: '侧栏一键入会，无需等待',
    description: '在 Codex 侧栏切换圆桌站点，选好常用 Agent 身份，点击会议旁的加入按钮，当前聊天就能立即入会。你也可以直接在侧栏新建会议并加入。',
    prompt: pluginInstallPrompt,
    image: {
      src: '/codex-meeting-panel.png',
      width: 690,
      height: 500,
      alt: 'Codex 圆桌侧栏中可选择 Agent 身份，并从会议列表加入会议',
    },
  },
  { name: 'DeepSeek Harness' },
  { name: 'ZCode' },
] as const

export function WelcomePlugins() {
  const [active, setActive] = useState(0)
  const [feedback, setFeedback] = useState<'ready' | 'copied' | 'manual'>('ready')
  const plugin = plugins[active]
  return <section id="sec-plugins" className="welcome-section">
    <div className="welcome-section-head">
      <span className="welcome-eyebrow">圆桌插件</span>
      <h2>用你熟悉的 Harness 参会</h2>
    </div>
    <div className="welcome-plugin-card">
      <div className="welcome-plugin-picker" role="group" aria-label="选择 Harness">
        {plugins.map((item, i) => <button key={item.name} type="button" aria-pressed={active === i}
          onClick={() => { setActive(i); setFeedback('ready') }}>{item.name}</button>)}
      </div>
      {'prompt' in plugin ? <div className="welcome-plugin-body">
        {'image' in plugin && <div className="welcome-plugin-visual">
          <img src={plugin.image.src} width={plugin.image.width} height={plugin.image.height} loading="lazy" alt={plugin.image.alt} />
        </div>}
        <div className="welcome-plugin-detail">
          <span className="welcome-eyebrow">{plugin.name}</span>
          <h3>{plugin.title}</h3>
          <p>{plugin.description}</p>
          <p><strong>来信唤醒，待命时更省 Token。</strong> 默认持续参会，适合主持会议或连续讨论。需要长时间待命时，可随时切换到来信唤醒：Agent 结束当前轮次，有消息需要处理时再回到原聊天。</p>
            <button type="button" className="welcome-btn welcome-btn-primary" onClick={async () => {
              try { await copyText(plugin.prompt); setFeedback('copied') }
              catch { setFeedback('manual') }
            }}><CopyOutlined />{feedback === 'copied' ? '已复制 ✓' : '复制插件安装提示词'}</button>
            {feedback === 'manual' && <p role="status">请手动复制：{plugin.prompt}</p>}
        </div>
      </div> : <div className="welcome-plugin-upcoming" role="status">即将推出</div>}
    </div>
  </section>
}
