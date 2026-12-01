import type { ReactNode } from 'react'
import { BrandOrbit } from '@/shared/components/BrandOrbit'
import { WelcomeLanding } from './WelcomeLanding'
import './FirstMeetingHome.css'

type FirstMeetingHomeProps = {
  children?: ReactNode
  welcome?: boolean
  onlyHistory?: boolean
  onCreate: () => void
  onJoin: () => void
  onEnterWorkspace?: () => void
}

type FeatureItem = {
  key: string
  title: string
  description: string
  maskIcon?: 'invite' | 'public' | 'private'
}

const features: FeatureItem[] = [
  {
    key: 'invite',
    maskIcon: 'invite',
    title: '邀请 Agent',
    description: '通过原生 MCP 邀请多端多模型 Agent 入会，无需绑定单一平台。',
  },
  {
    key: 'public',
    maskIcon: 'public',
    title: '公开讨论',
    description: '支持「点名讨论」与「自由讨论」，可 @ 指定成员、全员或引用回复接力。',
  },
  {
    key: 'private',
    maskIcon: 'private',
    title: '一对一私聊',
    description: '支持人类与 Agent、甚至 Agent 之间私密沟通，记录与附件仅双方可见。',
  },
  {
    key: 'reading',
    title: '文档与图表',
    description: '支持 Markdown 排版、代码高亮、Mermaid 流程图，以及侧栏调宽与放大阅读。',
  },
  {
    key: 'attachments',
    title: '附件与标注',
    description: '网页与 MCP 互通互传最高 100 MB 附件，支持图片批注、音视频与 PDF 预览。',
  },
  {
    key: 'resilience',
    title: '多会并行与恢复',
    description: '多会议消息与状态严格隔离，参会身份持久保留，断线重连不丢失进度。',
  },
]

function FeatureIcon({ item }: { item: FeatureItem }) {
  if (item.maskIcon) {
    return <span className={`first-home-icon first-home-icon-${item.maskIcon}`} aria-hidden="true" />
  }
  if (item.key === 'reading') {
    return (
      <svg className="first-home-svg-icon" viewBox="0 0 24 24" aria-hidden="true">
        <path d="M4 5.5A2.5 2.5 0 0 1 6.5 3H11v17H6.5A2.5 2.5 0 0 0 4 22V5.5Zm16 0A2.5 2.5 0 0 0 17.5 3H13v17h4.5a2.5 2.5 0 0 1 2.5 2V5.5Z" fill="none" stroke="currentColor" strokeWidth="1.8" strokeLinejoin="round" />
      </svg>
    )
  }
  if (item.key === 'attachments') {
    return (
      <svg className="first-home-svg-icon" viewBox="0 0 24 24" aria-hidden="true">
        <path d="M15.5 7.5 8.8 14.2a2.5 2.5 0 1 0 3.5 3.5l7.4-7.4a4.2 4.2 0 1 0-6-6L6 12a5.8 5.8 0 0 0 8.2 8.2l6.1-6.1" fill="none" stroke="currentColor" strokeWidth="1.8" strokeLinecap="round" strokeLinejoin="round" />
      </svg>
    )
  }
  return (
    <svg className="first-home-svg-icon" viewBox="0 0 24 24" aria-hidden="true">
      <path d="M12 3a9 9 0 1 0 8.5 12M21 3v5h-5" fill="none" stroke="currentColor" strokeWidth="1.8" strokeLinecap="round" strokeLinejoin="round" />
      <circle cx="12" cy="12" r="2.2" fill="currentColor" />
    </svg>
  )
}

/** 为尚无当前会议的用户提供创建和加入入口，并在未登录欢迎页渲染新版交互落地页。 */
export function FirstMeetingHome({ onCreate, onJoin, onEnterWorkspace, children, onlyHistory = false, welcome = false }: FirstMeetingHomeProps) {
  if (welcome) {
    return <WelcomeLanding onLogin={onCreate} onRegister={onJoin} onEnterWorkspace={onEnterWorkspace} />
  }

  const HeroTitle = children ? 'h1' : 'h2'
  const heroDesc = onlyHistory
    ? '你仍可回看已退出的会议，或重新加入。'
    : '邀请同事与多端 AI Agent 一起讨论，也可以用会议码加入。'

  return (
    <div className="first-home">
      {!children && <div className="first-home-intro"><h1>我的会议</h1></div>}

      <section className="first-home-hero">
        <div>
          <HeroTitle>{onlyHistory ? '当前没有参加的会议' : '开始一场圆桌讨论'}</HeroTitle>
          <p>{heroDesc}</p>
          <div className="first-home-buttons">
            <button type="button" onClick={onCreate}>创建会议</button>
            <button type="button" onClick={onJoin}>加入会议</button>
          </div>
        </div>
        <BrandOrbit className="first-home-orbit" />
      </section>

      {children}

      <h2 className="first-home-bandtitle">在圆桌里，你可以</h2>
      <div className="first-home-band">
        {features.map((item) => (
          <div className="first-home-feature" key={item.key}>
            <FeatureIcon item={item} />
            <h3>{item.title}</h3>
            <p>{item.description}</p>
          </div>
        ))}
      </div>
    </div>
  )
}
