import { VoiceRecorder } from './VoiceRecorder'
import './VoiceRecorder.css'
import { useImperativeHandle, useLayoutEffect, useRef, useState, type ReactNode, type Ref } from 'react'
import type { MentionsRef } from 'antd/es/mentions'
import { Button, Mentions, Tag } from 'antd'
import { SendOutlined } from '@ant-design/icons'
import type { MentionCandidate, SendState } from '../types/realtimeChat'
import type { Participant } from '../types/meetingWorkspace'
import { getMentionCandidates, groupMentionNames, mentionableParticipants } from '../chat/mentionCandidates'
export interface MessageComposerHandle { mention: (displayName: string, participantId?: string) => void; focus?: () => void; privateChat?: (participantId: string) => void }
/** 编辑当前会话的消息草稿，处理提及、录音和文件选择，并在发送时提交匹配的提及信息。 */
export function MessageComposer({ publicChat = false, placeholder = '输入消息', composerRef, attachments, onCancelReply, onFiles, tools, value, send, participants, onChange, onSend, hasAttachments = false, disabled = false }: { publicChat?: boolean; placeholder?: string; composerRef?: Ref<MessageComposerHandle>; attachments?: ReactNode; onCancelReply?: () => void; onFiles?: (files: File[]) => void; tools?: ReactNode; hasAttachments?: boolean; disabled?: boolean; value: string; send: SendState; participants: Participant[]; onChange: (value: string) => void; onSend: (candidates: MentionCandidate[]) => void }) {
  const selectedMembers = useRef(new Set<string>())
  useLayoutEffect(() => { if (!value) selectedMembers.current.clear() }, [value])
  const [recording, setRecording] = useState(false)
  const inputRef = useRef<MentionsRef>(null)
  const composer = useRef<HTMLDivElement>(null)
  useLayoutEffect(() => {
    const node = composer.current
    const shell = node?.closest<HTMLElement>('.authenticated-shell')
    const viewport = window.visualViewport
    if (!node || !shell || !viewport) return
    const update = () => {
      const keyboard = viewport.scale === 1 && node.contains(document.activeElement)
        && window.innerHeight - viewport.height > 100
      if (keyboard) {
        shell.style.setProperty('--composer-viewport-height', viewport.height + viewport.offsetTop + 'px')
        node.style.setProperty('--composer-bottom-inset', '0px')
      } else {
        shell.style.removeProperty('--composer-viewport-height')
        node.style.removeProperty('--composer-bottom-inset')
      }
    }
    update()
    viewport.addEventListener('resize', update)
    viewport.addEventListener('scroll', update)
    node.addEventListener('focusin', update)
    node.addEventListener('focusout', update)
    return () => {
      viewport.removeEventListener('resize', update)
      viewport.removeEventListener('scroll', update)
      node.removeEventListener('focusin', update)
      node.removeEventListener('focusout', update)
      shell.style.removeProperty('--composer-viewport-height')
      node.style.removeProperty('--composer-bottom-inset')
    }
  }, [])
  const focusPending = useRef(false)
  const previousSend = useRef(send)
  const mentionPopupRef = useRef<HTMLDivElement>(null)
  const pendingSearch = useRef<number | undefined>(undefined)
  function cancelSearch() {
    if (pendingSearch.current !== undefined) cancelAnimationFrame(pendingSearch.current)
    pendingSearch.current = undefined
  }
  useLayoutEffect(() => cancelSearch, [])
  function refreshMentions(target: EventTarget) {
    cancelSearch()
    if (!(target instanceof HTMLTextAreaElement) || target.disabled || target.readOnly) return
    const before = target.value.slice(0, target.selectionStart)
    if (!/@[^@\s]*$/u.test(before) && !mentionPopupRef.current) return
    // Mentions measures at keyup. Soft keyboards may commit text without that event.
    // Wait for the controlled textarea to commit before measuring its caret.
    pendingSearch.current = requestAnimationFrame(() => {
      pendingSearch.current = undefined
      if (target !== document.activeElement || target.disabled || target.readOnly) return
      target.dispatchEvent(new KeyboardEvent('keyup', { key: '@', bubbles: true }))
    })
  }
  useImperativeHandle(composerRef, () => ({
    focus() { inputRef.current?.nativeElement.querySelector('textarea')?.focus({ preventScroll: true }) },
    mention(displayName, participantId) {
      if (disabled || send === 'sending' || send === 'pending_confirmation') return
      const member = participants.find(person => participantId ? person.participantId === participantId : person.displayName === displayName)
      if (member) selectedMembers.current.add(member.participantId)
      const separator = value && !/\s$/u.test(value) ? ' ' : ''
      focusPending.current = true
      onChange(value + separator + '@' + displayName.normalize('NFC') + ' ')
    },
  }), [disabled, send, value, onChange, participants])
  useLayoutEffect(() => {
    if (!focusPending.current) return
    focusPending.current = false
    const textarea = inputRef.current?.nativeElement.querySelector('textarea')
    textarea?.focus({ preventScroll: true })
    textarea?.setSelectionRange(value.length, value.length)
  }, [value])
  useLayoutEffect(() => {
    const wasSending = previousSend.current === 'sending' || previousSend.current === 'pending_confirmation'
    previousSend.current = send
    if (wasSending && send === 'idle' && !value) {
      inputRef.current?.nativeElement.querySelector('textarea')?.focus({ preventScroll: true })
    }
  }, [send, value])
  const sending = send === 'sending' || send === 'pending_confirmation'
  const canSend = !disabled && !sending && !recording && Boolean(value.trim() || hasAttachments)
  const submit = () => {
    if (!canSend) return
    inputRef.current?.nativeElement.querySelector('textarea')?.focus({ preventScroll: true })
    onSend(getMentionCandidates(value, participants.filter(person => selectedMembers.current.has(person.participantId)), publicChat))
  }
  return <div ref={composer} className="message-composer"
    onPaste={event => {
      const images = Array.from(event.clipboardData.files).filter(file => file.type.startsWith('image/'))
      if (!images.length) return
      event.preventDefault()
      if (!disabled && send !== 'sending' && send !== 'pending_confirmation') onFiles?.(images)
    }}
    onDragOver={event => {
      if (!Array.from(event.dataTransfer.types).includes('Files')) return
      event.preventDefault()
      event.dataTransfer.dropEffect = disabled || send === 'sending' || send === 'pending_confirmation' ? 'none' : 'copy'
    }}
    onDrop={event => {
      if (!Array.from(event.dataTransfer.types).includes('Files')) return
      event.preventDefault()
      if (!disabled && send !== 'sending' && send !== 'pending_confirmation') onFiles?.(Array.from(event.dataTransfer.files))
    }}>
    {attachments}
    <div className="message-composer-row">
      {tools && <div className="message-composer-leading">{tools}</div>}
      <Mentions
        placement="top"
        onInput={event => {
          if ((event.nativeEvent as InputEvent).isComposing) cancelSearch()
          else refreshMentions(event.target)
        }}
        onCompositionEnd={event => refreshMentions(event.target)}
        onBlur={cancelSearch}
        onKeyUpCapture={event => {
          if (event.key !== 'Unidentified' && event.keyCode !== 229 && !event.nativeEvent.isComposing) cancelSearch()
        }}
        onSelect={option => {
          if ('participantId' in option && typeof option.participantId === 'string')
            selectedMembers.current.add(option.participantId)
        }}
        popupRender={menu => <div ref={mentionPopupRef}>{menu}</div>}
        options={[
          ...(publicChat ? groupMentionNames.map(name => ({
            key: 'group:' + name, value: name,
            label: <span className="mention-option"><span>{name}</span><Tag>群体</Tag></span>,
          })) : []),
          ...mentionableParticipants(participants, publicChat).map(participant => ({
            key: participant.participantId, participantId: participant.participantId,
            value: participant.displayName.normalize('NFC'),
            label: <span className="mention-option"><span>{participant.displayName}</span><Tag color={participant.type === 'agent' ? 'cyan' : 'blue'}>{participant.type === 'agent' ? 'Agent' : '人类'}</Tag></span>,
          })),
        ]}
        filterOption={(query, option) => (option.value ?? '').normalize('NFC').toLocaleLowerCase().includes(query.normalize('NFC').toLocaleLowerCase())}
        notFoundContent="没有匹配的参与者"
        className="composer-mentions"
        onKeyDownCapture={event => {
          if (event.nativeEvent.isComposing || event.keyCode === 229 || (event.key === 'Enter' && event.shiftKey)) {
            event.stopPropagation()
            return
          }
          if (event.key === 'Backspace' && !value.length && onCancelReply && !disabled && send !== 'sending' && send !== 'pending_confirmation') {
            event.preventDefault()
            onCancelReply()
            return
          }
          if (event.key === 'Tab' && !event.shiftKey) {
            // Scope the lookup to this composer's mounted popup and reuse its selection handler.
            const activeOption = mentionPopupRef.current?.querySelector<HTMLElement>('.ant-mentions-dropdown-menu-item-active:not(.ant-mentions-dropdown-menu-item-disabled)')
            if (activeOption) {
              event.preventDefault()
              event.stopPropagation()
              activeOption.click()
            }
          }
        }}
        ref={inputRef} variant="borderless" value={value} disabled={disabled} readOnly={sending} autoSize={{ minRows: 1, maxRows: 6 }} placeholder={placeholder} onChange={draft => { if (!sending && !disabled) onChange(draft) }} onPressEnter={event => { if (!event.shiftKey && !event.nativeEvent.isComposing) { event.preventDefault(); submit() } }} />
      <div className="message-composer-actions">
        {onFiles && <VoiceRecorder onActiveChange={setRecording} disabled={disabled || send === 'sending' || send === 'pending_confirmation'} onFile={file => onFiles([file])} />}
        {!recording && <Button type="primary" aria-label="发送" title="发送" icon={<SendOutlined />} loading={send === 'sending'} disabled={!canSend} onClick={submit} />}
      </div>
    </div>
  </div>
}
