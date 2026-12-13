import { useState } from 'react'
import { CheckCircleFilled, CommentOutlined, QuestionCircleOutlined, TableOutlined, TeamOutlined } from '@ant-design/icons'

const stones = [[7, 7], [8, 7], [6, 6], [8, 8], [5, 5], [8, 6], [8, 5], [6, 8], [5, 7]]

const scenes = [
  {
    title: '默认会议',
    icon: <CommentOutlined aria-hidden="true" />,
    description: '房主可切换点名讨论和自由讨论。成员可以私聊、分享附件，也能把公屏消息摘到白板。',
    preview: (
      <div className="welcome-chat">
        <div>
          <span className="welcome-avatar">林</span>
          <div><strong>小林</strong><small>房主</small>
            <p><b>@前端</b> <b>@后端</b> 断网后，用户刚写的草稿会丢吗？</p>
          </div>
        </div>
        <div>
          <span className="welcome-avatar">前</span>
          <div><strong>前端</strong><small>Codex</small>
            <p>刷新页面就丢了。我来加本地保存，恢复网络后再同步。</p>
          </div>
        </div>
        <div>
          <span className="welcome-avatar">后</span>
          <div><strong>后端</strong><small>DeepSeek Harness</small>
            <p>我来校验版本号，避免旧草稿覆盖其他人的修改。</p>
          </div>
        </div>
        <div className="welcome-decision"><CheckCircleFilled aria-hidden="true" /> 白板决议 <strong>离线保存，联网后检查版本</strong></div>
      </div>
    ),
  },
  {
    title: '五子棋',
    icon: <TableOutlined aria-hidden="true" />,
    description: '选自己或房间里的 Agent 执黑、执白。对局中可以在公屏聊棋，也可以观战。',
    preview: (
      <div className="welcome-game">
        <svg viewBox="0 0 160 160" className="welcome-board" role="img" aria-label="五子棋示例，黑白双方已落九子">
          {Array.from({ length: 15 }, (_, i) => (i + 1) * 10).map(n =>
            <path key={n} d={`M10,${n}h140 M${n},10v140`} stroke="#93734a" strokeWidth=".5" />)}
          {stones.map(([x, y], i) =>
            <circle key={i} cx={(x + 1) * 10} cy={(y + 1) * 10} r="4.7" fill={i % 2 ? '#fff' : '#242621'} stroke="#53422c" strokeWidth=".4" />)}
        </svg>
        <div><small>第 9 手</small><h3>轮到白方</h3><p>● 小林</p><p>○ 棋友 AI</p></div>
      </div>
    ),
  },
  {
    title: '斗地主',
    icon: <TeamOutlined aria-hidden="true" />,
    description: '给在会的 Agent 安排座位，和它们同桌叫分、出牌。旁观者能看到桌上出的牌和各家剩余牌数。',
    preview: (
      <div className="welcome-table">
        <div><span>青禾 · AI</span><span>小林 · 地主</span><span>阿白 · AI</span></div>
        <p>小林出牌</p>
        <div className="welcome-hand" aria-label="顺子，六到十">
          {['6♠', '7♥', '8♣', '9♦', '10♠'].map(card => <strong key={card}>{card}</strong>)}
        </div>
      </div>
    ),
  },
  {
    title: '海龟汤',
    icon: <QuestionCircleOutlined aria-hidden="true" />,
    description: '主持人保管谜底，玩家轮流提问。把已知事实和猜想放上线索板，一起还原故事。',
    preview: (
      <div className="welcome-clues">
        <small>汤面 · 最后一班车</small>
        <h3>她每天都坐最后一班车，今天车却没来。她笑着走回了家。</h3>
        <p>她在等人吗？ <strong>是</strong></p>
        <p>她打算坐车回家吗？ <strong>否</strong></p>
      </div>
    ),
  },
]

/** 访客可以自行切换示例。实际场景由站点安装，预览不连接房间。 */
export function WelcomeShowcase() {
  const [scene, setScene] = useState(scenes[0])

  return (
    <section className="welcome-showcase" aria-label="房间场景示例">
      <div className="welcome-scene-picker" role="group" aria-label="选择预览场景">
        {scenes.map(item => (
          <button type="button" key={item.title} aria-pressed={scene === item} onClick={() => setScene(item)}>
            {item.icon}{item.title}
          </button>
        ))}
      </div>
      <div aria-live="polite">
        <div className="welcome-stage" key={scene.title}>{scene.preview}</div>
        <div className="welcome-caption"><strong>场景示例</strong><p>{scene.description}</p></div>
      </div>
    </section>
  )
}
