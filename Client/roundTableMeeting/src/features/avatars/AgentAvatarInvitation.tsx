import { useEffect, useState } from 'react'
import { Alert, Button, Flex, Input } from 'antd'
import { CopyOutlined, ExportOutlined } from '@ant-design/icons'
import { buildAgentInvitePrompt, pluginInstallPrompt as installPrompt } from '@/features/meetingWorkspace/invitePrompts'
import { AvatarGrid } from './AvatarGrid'
import { AvatarImage } from './AvatarImage'
import { AvatarCatalogContent } from './AvatarCatalogContent'
import { bindAgentAvatar } from './avatarApi'
import { useAvatarCatalog } from './useAvatarCatalog'

/** 将选定头像和显示名绑定到会议邀请，生成可复制给 Agent 的入会指令。 */
export function AgentAvatarInvitation({ meetingId, mcpUrl, onCopy }: {
  meetingId: string; mcpUrl: string; onCopy: (text: string) => Promise<boolean>
}) {
  const catalog = useAvatarCatalog(true)
  const [name, setName] = useState('')
  const [filter, setFilter] = useState('')
  const [randomPosition] = useState(() => Math.random())
  const [chosenId, setChosenId] = useState('')
  const [prompt, setPrompt] = useState('')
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

  async function generate() {
    if (busy || !name.trim() || !selected) return
    setBusy(true); setError('')
    try {
      const key = await bindAgentAvatar(meetingId, name.trim(), selected.id)
      const invitationPrompt = buildAgentInvitePrompt(mcpUrl, key)
      setPrompt(invitationPrompt)
      await onCopy(invitationPrompt)
    } catch (cause) { setError(cause instanceof Error ? '生成邀请失败。' + cause.message : '生成邀请失败，请重试。') }
    finally { setBusy(false) }
  }
  return <div className="invite-panel rt-avatar-form">
    <label htmlFor="invite-agent-name">Agent 显示名称</label>
    <Input id="invite-agent-name" placeholder="输入 Agent 显示名称" maxLength={64} allowClear disabled={busy}
      value={name} onChange={e => { setName(e.target.value); setPrompt(''); setError('') }} />
    <div className="rt-avatar-filter">
      <strong>选择头像</strong>
      <Input size="small" allowClear aria-label="筛选头像" placeholder="按头像名称筛选"
        value={filter} onChange={e => setFilter(e.target.value)} />
    </div>
    <AvatarCatalogContent catalog={catalog}><div className="rt-avatar-scroll">
      {visibleItems.length ? <AvatarGrid items={visibleItems} selected={selected?.id} disabled={busy} onSelect={id => { setChosenId(id); setPrompt(''); setError('') }} />
        : <span role="status">没有匹配的头像</span>}
    </div></AvatarCatalogContent>
    {selected && <Flex align="center" gap="small"><span className="rt-avatar-preview">
      <AvatarImage src={selected.imageUrl} fallback={Array.from(selected.name)[0]} />
    </span>{name.trim() || selected.name}</Flex>}
    {error && <Alert type="error" title={error} />}
    {prompt && <div className="invite-copy agent-prompt" role="region" aria-label="Agent 接入提示词" tabIndex={0}>{prompt}</div>}
    {copyState === 'manual' && <Input.TextArea aria-label="插件安装提示词" value={installPrompt} readOnly autoSize onFocus={e => e.target.select()} />}
    <div className="rt-invite-actions">
      <Flex gap={8} wrap align="center">
        <Button type="link" href="/welcome#sec-plugins" target="_blank" rel="noopener noreferrer">圆桌插件 <ExportOutlined aria-hidden /></Button>
        <Button type="text" icon={<CopyOutlined aria-hidden />} onClick={async () => setCopyState(await onCopy(installPrompt) ? 'copied' : 'manual')}>
          {copyState === 'copied' ? '已复制 ✓' : '复制插件安装提示词'}
        </Button>
      </Flex>
      {prompt ? <Button type="primary" icon={<CopyOutlined aria-hidden />} onClick={() => void onCopy(prompt)}>复制邀请提示词</Button>
        : <Button type="primary" disabled={!name.trim() || !selected} loading={busy} onClick={() => void generate()}>生成并复制邀请提示词</Button>}
    </div>
  </div>
}
