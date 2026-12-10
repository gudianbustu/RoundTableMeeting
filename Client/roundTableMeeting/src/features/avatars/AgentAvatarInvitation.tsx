import { FeedbackNotice } from '@/shared/FeedbackNotice'
import { useEffect, useState } from 'react'
import { Button, Flex, Input, Tooltip } from 'antd'
import { CheckOutlined, CopyOutlined, ExportOutlined } from '@ant-design/icons'
import { buildAgentInvitePrompt, genericPluginInstallPrompt } from '@/features/meetingWorkspace/invitePrompts'
import { AvatarGrid } from './AvatarGrid'
import { AvatarImage } from './AvatarImage'
import { AvatarCatalogContent } from './AvatarCatalogContent'
import { bindAgentAvatar } from './avatarApi'
import { useAvatarCatalog } from './useAvatarCatalog'

import { usePromptLanguage } from '@/features/meetingWorkspace/usePromptLanguage'

/** 将选定头像和显示名绑定到会议邀请，生成可复制给 Agent 的入会指令。 */
export function AgentAvatarInvitation({ meetingId, mcpUrl, onCopy }: {
  meetingId: string; mcpUrl: string; onCopy: (text: string) => Promise<boolean>
}) {
  const catalog = useAvatarCatalog(true)
  const [name, setName] = useState('')
  const [filter, setFilter] = useState('')
  const [randomPosition] = useState(() => Math.random())
  const [chosenId, setChosenId] = useState('')
  const [ticket, setTicket] = useState('')
  const { language, toggleLanguage, label, shortLabel } = usePromptLanguage()
  const installPrompt = genericPluginInstallPrompt(language)
  const prompt = ticket && buildAgentInvitePrompt(mcpUrl, ticket, language)
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState('')
  const [copyState, setCopyState] = useState<'ready' | 'copied' | 'manual'>('ready')
  useEffect(() => {
    if (copyState !== 'copied') return
    const timer = window.setTimeout(() => setCopyState('ready'), 2000)
    return () => window.clearTimeout(timer)
  }, [copyState])
  const selected = catalog.items.find(item => item.id === chosenId)
    ?? catalog.items[Math.floor(randomPosition * catalog.items.length)]
  const query = filter.trim().toLowerCase()
  const visibleItems = query ? catalog.items.filter(item => item.name.toLowerCase().includes(query)) : catalog.items

  async function generate(temporary: boolean) {
    if (busy || !name.trim() || !selected) return
    setBusy(true); setTicket(''); setError('')
    try {
      const key = await bindAgentAvatar(meetingId, name.trim(), selected.id, temporary)
      setTicket(key)
      await onCopy(buildAgentInvitePrompt(mcpUrl, key, language))
    } catch (cause) { setError(cause instanceof Error ? '生成邀请失败。' + cause.message : '生成邀请失败，请重试。') }
    finally { setBusy(false) }
  }
  const languageButton = <Tooltip title={label}>
    <Button type="text" size="small" className="rt-invite-lang-button" disabled={busy} aria-label={label}
      onClick={() => { toggleLanguage(); setCopyState('ready') }}>{shortLabel}</Button>
  </Tooltip>
  return <div className="invite-panel rt-avatar-form">
    <label htmlFor="invite-agent-name">Agent 显示名称</label>
    <Input id="invite-agent-name" placeholder="输入 Agent 显示名称" maxLength={64} allowClear disabled={busy}
      value={name} onChange={e => { setName(e.target.value); setTicket(''); setError('') }} />
    <div className="rt-avatar-filter">
      <strong>选择头像</strong>
      <Input size="small" allowClear aria-label="筛选头像" placeholder="按头像名称筛选"
        value={filter} onChange={e => setFilter(e.target.value)} />
    </div>
    <AvatarCatalogContent catalog={catalog}><div className="rt-avatar-scroll">
      {visibleItems.length ? <AvatarGrid items={visibleItems} selected={selected?.id} disabled={busy} onSelect={id => { setChosenId(id); setTicket(''); setError('') }} />
        : <span role="status">没有匹配的头像</span>}
    </div></AvatarCatalogContent>
    {selected && <Flex align="center" gap="small"><span className="rt-avatar-preview">
      <AvatarImage src={selected.imageUrl} fallback={Array.from(selected.name)[0]} />
    </span>{name.trim() || selected.name}</Flex>}
    {error && <FeedbackNotice type="error" title={error} />}
    {prompt && <div className="invite-copy agent-prompt" role="region" aria-label="Agent 接入提示词" tabIndex={0}>
      <span lang={language}>{prompt}</span>
      <Flex vertical align="center" gap={4} className="rt-invite-tools">
        <Tooltip title="复制邀请提示词">
          <Button type="text" size="small" aria-label="复制邀请提示词" icon={<CopyOutlined />} onClick={() => void onCopy(prompt)} />
        </Tooltip>
        {languageButton}
      </Flex>
    </div>}
    {copyState === 'manual' && <Input.TextArea aria-label="插件安装提示词" value={installPrompt} readOnly autoSize onFocus={e => e.target.select()} />}
    <div className="rt-invite-actions">
      <Flex align="center">
        <Button type="link" href="/plugins" target="_blank" rel="noopener noreferrer">圆桌插件 <ExportOutlined aria-hidden /></Button>
        <Tooltip title={copyState === 'copied' ? '已复制' : '复制插件安装提示词'}>
          <Button type="text" size="small" aria-label="复制插件安装提示词"
            icon={copyState === 'copied' ? <CheckOutlined /> : <CopyOutlined />}
            onClick={async () => setCopyState(await onCopy(installPrompt) ? 'copied' : 'manual')} />
        </Tooltip>
        {!prompt && languageButton}
      </Flex>
      <Flex gap={8} wrap>
        <Tooltip title="15 分钟内有效，每次读取指南或使用邀请入会都会续期 15 分钟。">
          <Button type="primary" disabled={busy || !name.trim() || !selected} onClick={() => void generate(true)}>生成临时邀请</Button>
        </Tooltip>
        <Tooltip title="永久有效。">
          <Button disabled={busy || !name.trim() || !selected} onClick={() => void generate(false)}>生成永久邀请</Button>
        </Tooltip>
      </Flex>
    </div>
  </div>
}
