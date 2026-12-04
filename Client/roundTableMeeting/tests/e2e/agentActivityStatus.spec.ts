import { mkdir } from 'node:fs/promises'
import path from 'node:path'
import { expect, test, type Locator, type Page, type WebSocketRoute } from '@playwright/test'

const meetingId = '11111111-1111-4111-8111-111111111111'
const selfId = '22222222-2222-4222-8222-222222222222'
const agent1Id = '33333333-3333-4333-8333-000000000001'
const agent2Id = '33333333-3333-4333-8333-000000000002'
const agent3Id = '33333333-3333-4333-8333-000000000003'
const agent4Id = '33333333-3333-4333-8333-000000000004'
const meetingName = 'Agent 活动状态效果测试会议'

type ActivityState = 'standby' | 'awaiting_wakeup' | 'processing' | 'working' | 'offline'

type MockParticipant = {
  participantId: string
  displayName: string
  type: 'human' | 'agent'
  isCurrentUser: boolean
  isCreator: boolean
  membershipState: 'joined' | 'left'
  avatarUrl?: string
  avatarColorSlot?: number
}

type MockActivityDto = {
  meetingId: string
  participantId: string
  state: ActivityState
  revision: number
  changedAt: string
  scope?: 'public' | 'private'
  peerParticipantId?: string
  activityText?: string
  expiresAt?: string
}

type MockMessageDto = {
  messageId: string
  meetingId: string
  sequence: number
  author: {
    participantId: string
    displayName: string
    kind: 'human' | 'agent'
    avatarUrl?: string
    avatarColorSlot?: number
  }
  content: string
  mentions: []
  attachments: []
  visibility: 'public' | 'private'
  recipient?: { participantId: string; displayName: string }
  createdAt: string
}

type SubmitBody = {
  content?: string
  clientSubmissionId?: string
  visibility?: 'public' | 'private'
  recipientParticipantId?: string
}

const allParticipants: MockParticipant[] = [
  {
    participantId: selfId,
    displayName: 'alice',
    type: 'human',
    isCurrentUser: true,
    isCreator: true,
    membershipState: 'joined',
  },
  {
    participantId: agent1Id,
    displayName: '哈基米',
    type: 'agent',
    isCurrentUser: false,
    isCreator: false,
    membershipState: 'joined',
    avatarUrl: '/mock-avatars/agent-1.svg',
    avatarColorSlot: 0,
  },
  {
    participantId: agent2Id,
    displayName: '审阅助手',
    type: 'agent',
    isCurrentUser: false,
    isCreator: false,
    membershipState: 'joined',
    avatarUrl: '/mock-avatars/agent-2.svg',
    avatarColorSlot: 2,
  },
  {
    participantId: agent3Id,
    displayName: '文档助手',
    type: 'agent',
    isCurrentUser: false,
    isCreator: false,
    membershipState: 'joined',
    avatarUrl: '/mock-avatars/agent-3.svg',
    avatarColorSlot: 5,
  },
  {
    participantId: agent4Id,
    displayName: '离线助手',
    type: 'agent',
    isCurrentUser: false,
    isCreator: false,
    membershipState: 'joined',
    avatarUrl: '/mock-avatars/agent-4.svg',
    avatarColorSlot: 7,
  },
]

function makeAvatarSvg(label: string) {
  return `<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 64 64"><circle cx="32" cy="32" r="24" fill="rgba(255,255,255,0.22)"/><text x="32" y="40" text-anchor="middle" font-family="sans-serif" font-size="24" font-weight="700" fill="#ffffff">${label}</text></svg>`
}

function makeMessageDto(
  sequence: number,
  author: MockParticipant,
  content: string,
  options?: {
    visibility?: 'public' | 'private'
    recipient?: { participantId: string; displayName: string }
  },
): MockMessageDto {
  const visibility = options?.visibility ?? 'public'
  return {
    messageId: `55555555-5555-4555-8555-${String(sequence).padStart(12, '0')}`,
    meetingId,
    sequence,
    author: {
      participantId: author.participantId,
      displayName: author.displayName,
      kind: author.type,
      avatarUrl: author.avatarUrl,
      avatarColorSlot: author.avatarColorSlot,
    },
    content,
    mentions: [],
    attachments: [],
    visibility,
    ...(visibility === 'private' && options?.recipient ? { recipient: options.recipient } : {}),
    createdAt: new Date(2026, 11, 3, 10, sequence).toISOString(),
  }
}

/** 仅在显式提供 AGENT_ACTIVITY_SHOTS_DIR 环境变量时导出效果截图，保持常规 e2e 运行无副作用。 */
async function saveEffectShot(page: Page, filename: string) {
  const outputDir = process.env.AGENT_ACTIVITY_SHOTS_DIR?.trim()
  if (!outputDir) return
  await mkdir(outputDir, { recursive: true })
  await page.screenshot({ path: path.join(outputDir, filename) })
}

/** 搭建支持 SignalR 活动状态与消息推送的 Mock 工作区，并在切换私聊标签页重新订阅时保持活动快照一致。 */
async function setupAgentActivityMocks(
  page: Page,
  options?: {
    onlineIds?: string[]
    initialActivities?: Array<{
      participantId: string
      state: ActivityState
      scope?: 'public' | 'private'
      peerParticipantId?: string
      activityText?: string
    }>
    initialMessages?: MockMessageDto[]
  },
) {
  const onlineIds = options?.onlineIds ?? [selfId, agent1Id, agent2Id, agent3Id]
  const storedMessages = [...(options?.initialMessages ?? [])]
  let sequence = (storedMessages.at(-1)?.sequence ?? 0) + 1
  const activities = new Map<string, MockActivityDto>()
  const revisions = new Map<string, number>()
  const sockets = new Set<WebSocketRoute>()

  for (const item of options?.initialActivities ?? []) {
    const nextRevision = (revisions.get(item.participantId) ?? 0) + 1
    revisions.set(item.participantId, nextRevision)
    activities.set(item.participantId, {
      meetingId,
      participantId: item.participantId,
      state: item.state,
      revision: nextRevision,
      changedAt: new Date().toISOString(),
      ...(item.scope ? { scope: item.scope } : {}),
      ...(item.peerParticipantId ? { peerParticipantId: item.peerParticipantId } : {}),
      ...(item.activityText !== undefined ? { activityText: item.activityText } : {}),
    })
  }

  await page.route(/^https?:\/\/[^/]+\/mock-avatars\/([^/]+)\.svg(?:\?.*)?$/, route => {
    const id = route.request().url()
    const label = id.includes('agent-1') ? '哈' : id.includes('agent-2') ? '审' : id.includes('agent-3') ? '文' : '离'
    return route.fulfill({
      status: 200,
      contentType: 'image/svg+xml',
      body: makeAvatarSvg(label),
    })
  })

  await page.route(/^https?:\/\/[^/]+\/hubs\/mention-notifications\/negotiate/, route => route.fulfill({
    status: 200,
    contentType: 'application/json',
    body: JSON.stringify({
      connectionId: 'mock-mention-conn-1',
      connectionToken: 'mock-mention-token-1',
      negotiateVersion: 1,
      availableTransports: [{ transport: 'WebSockets', transferFormats: ['Text', 'Binary'] }],
    }),
  }))

  await page.routeWebSocket(/\/hubs\/mention-notifications/, ws => {
    ws.onMessage(raw => {
      const text = typeof raw === 'string' ? raw : raw.toString('utf-8')
      for (const frame of text.split('\x1e').filter(Boolean)) {
        const msg = JSON.parse(frame) as { protocol?: string; type?: number; invocationId?: string; target?: string }
        if (msg.protocol === 'json') {
          ws.send('{}\x1e')
        } else if (msg.type === 1 && msg.target === 'SubscribeAccount' && msg.invocationId) {
          ws.send(JSON.stringify({ type: 3, invocationId: msg.invocationId, result: null }) + '\x1e')
        }
      }
    })
  })

  await page.routeWebSocket(/\/hubs\/meeting-chat/, ws => {
    sockets.add(ws)
    ws.onClose(() => {
      sockets.delete(ws)
    })
    ws.onMessage(raw => {
      const text = typeof raw === 'string' ? raw : raw.toString('utf-8')
      for (const frame of text.split('\x1e').filter(Boolean)) {
        const msg = JSON.parse(frame) as { protocol?: string; type?: number; invocationId?: string; target?: string }
        if (msg.protocol === 'json') {
          ws.send('{}\x1e')
        } else if (msg.type === 1 && msg.target === 'SubscribeMeeting' && msg.invocationId) {
          ws.send(JSON.stringify({
            type: 3,
            invocationId: msg.invocationId,
            result: {
              onlineParticipantIds: onlineIds,
              highWatermarkSequence: storedMessages.at(-1)?.sequence ?? 0,
              agentActivities: [...activities.values()],
            },
          }) + '\x1e')
        }
      }
    })
  })

  await page.route(/^https?:\/\/[^/]+\/hubs\/meeting-chat\/negotiate/, route => route.fulfill({
    status: 200,
    contentType: 'application/json',
    body: JSON.stringify({
      connectionId: 'mock-conn-1',
      connectionToken: 'mock-token-1',
      negotiateVersion: 1,
      availableTransports: [{ transport: 'WebSockets', transferFormats: ['Text', 'Binary'] }],
    }),
  }))

  await page.route(/^https?:\/\/[^/]+\/api\/auth\/me(?:\?.*)?$/, route => route.fulfill({
    status: 200,
    contentType: 'application/json',
    body: JSON.stringify({ userId: selfId, username: 'alice', nickname: 'alice', isAdmin: false }),
  }))

  await page.route(/^https?:\/\/[^/]+\/api\/system\/capabilities(?:\?.*)?$/, route => route.fulfill({
    status: 200,
    contentType: 'application/json',
    body: JSON.stringify({ maxFileBytes: 26214400 }),
  }))

  await page.route(/^https?:\/\/[^/]+\/api\/meetings(?:\/[^?]*)?(?:\?.*)?$/, async route => {
    const url = new URL(route.request().url())
    const method = route.request().method()
    const pathname = url.pathname
    const json = (body: unknown, status = 200) =>
      route.fulfill({ status, contentType: 'application/json', body: JSON.stringify(body) })

    if (pathname === '/api/meetings' && method === 'GET') {
      return json(url.searchParams.get('view') === 'history' ? [] : [
        { meetingId, name: meetingName, myDisplayName: 'alice', isCreator: true },
      ])
    }
    if (pathname === `/api/meetings/${meetingId}` && method === 'GET') {
      return json({
        meetingId,
        name: meetingName,
        description: '验证 FR-021 Agent 活动状态五态展示、胶囊聚合与作用域隔离',
        currentParticipant: allParticipants[0],
        membershipState: 'joined',
        freeDiscussion: true,
        permissions: { canLeave: false, canSend: true, canDelete: false, canInvite: false },
        participants: allParticipants,
      })
    }
    if (pathname === `/api/meetings/${meetingId}/messages` && method === 'GET') {
      const scope = url.searchParams.get('scope') ?? 'public'
      const peerId = url.searchParams.get('peerParticipantId')
      const items = storedMessages.filter(item => {
        if (scope === 'private') {
          return item.visibility === 'private' && (item.author.participantId === peerId || item.recipient?.participantId === peerId)
        }
        return item.visibility === 'public'
      })
      return json({
        items,
        hasMoreBefore: false,
        hasMoreAfter: false,
        firstSequence: items[0]?.sequence ?? 0,
        lastSequence: items.at(-1)?.sequence ?? 0,
      })
    }
    if (pathname === `/api/meetings/${meetingId}/messages` && method === 'POST') {
      const body = (route.request().postDataJSON() ?? {}) as SubmitBody
      const recipient = body.visibility === 'private' && body.recipientParticipantId
        ? allParticipants.find(p => p.participantId === body.recipientParticipantId)
        : undefined
      const dto = makeMessageDto(sequence++, allParticipants[0], body.content ?? '', {
        visibility: body.visibility ?? 'public',
        recipient: recipient ? { participantId: recipient.participantId, displayName: recipient.displayName } : undefined,
      })
      storedMessages.push(dto)
      return json({ replayed: false, message: dto })
    }
    if (pathname === `/api/meetings/${meetingId}/attachments` && method === 'GET') {
      return json({ items: [] })
    }
    if (pathname === `/api/meetings/${meetingId}/unread-activity` && method === 'GET') {
      return json({
        participantId: selfId,
        throughSequence: storedMessages.at(-1)?.sequence ?? 0,
        scopes: [],
      })
    }
    return json({ status: 404, code: 'not_found', title: 'not_found', detail: 'Mocked endpoint' }, 404)
  })

  function broadcast(target: string, arg: unknown) {
    if (sockets.size === 0) throw new Error('WebSocket not connected yet')
    const payload = JSON.stringify({ type: 1, target, arguments: [arg] }) + '\x1e'
    for (const ws of [...sockets]) {
      try {
        ws.send(payload)
      } catch {
        sockets.delete(ws)
      }
    }
  }

  return {
    pushActivity(
      participantId: string,
      state: ActivityState,
      extra?: {
        scope?: 'public' | 'private'
        peerParticipantId?: string
        activityText?: string
      },
    ) {
      const nextRevision = (revisions.get(participantId) ?? 0) + 1
      revisions.set(participantId, nextRevision)
      const dto: MockActivityDto = {
        meetingId,
        participantId,
        state,
        revision: nextRevision,
        changedAt: new Date().toISOString(),
        ...(extra?.scope ? { scope: extra.scope } : {}),
        ...(extra?.peerParticipantId ? { peerParticipantId: extra.peerParticipantId } : {}),
        ...(extra?.activityText !== undefined ? { activityText: extra.activityText } : {}),
      }
      activities.set(participantId, dto)
      broadcast('meetingEvent', { eventId: crypto.randomUUID(), meetingId, type: 'ShowAgentActivity', payload: dto })
      return dto
    },
    pushAgentMessage(
      agentId: string,
      content: string,
      extra?: { visibility?: 'public' | 'private'; recipientId?: string },
    ) {
      const author = allParticipants.find(p => p.participantId === agentId)
      if (!author) throw new Error(`Unknown participant: ${agentId}`)
      const recipient = extra?.visibility === 'private'
        ? allParticipants.find(p => p.participantId === (extra.recipientId ?? selfId))
        : undefined
      const dto = makeMessageDto(sequence++, author, content, {
        visibility: extra?.visibility ?? 'public',
        recipient: recipient ? { participantId: recipient.participantId, displayName: recipient.displayName } : undefined,
      })
      storedMessages.push(dto)
      broadcast('meetingEvent', { type: recipient ? 'AppendPrivateMessage' : 'AppendPublicMessage', eventId: crypto.randomUUID(), meetingId: dto.meetingId, visibleSequence: dto.sequence, payload: dto })
      return dto
    },
  }
}

async function openMembersPanel(page: Page): Promise<Locator> {
  const toggle = page.locator('.workspace-members-toggle')
  await expect(toggle).toBeVisible()
  if ((await toggle.getAttribute('aria-expanded')) !== 'true') {
    await toggle.click()
  }
  const panel = page.locator('.workspace-right-panel.is-open .participant-list')
  await expect(panel).toBeVisible()
  await page.waitForTimeout(260)
  return panel
}

function participantRow(panel: Locator, displayName: string): Locator {
  return panel.locator('.participant-list-item', { hasText: displayName })
}

test.describe('FR-021 Agent 活动状态真实浏览器效果测试（Mock SignalR）', () => {
  test('1. 参与者列表五态常驻展示与动态切换，无活跃态时不渲染胶囊', async ({ page }) => {
    const pageErrors: Error[] = []
    page.on('pageerror', error => pageErrors.push(error))

    const { pushActivity } = await setupAgentActivityMocks(page, {
      onlineIds: [selfId, agent1Id, agent2Id, agent3Id],
      initialActivities: [
        { participantId: agent1Id, state: 'standby' },
        { participantId: agent2Id, state: 'awaiting_wakeup' },
        { participantId: agent3Id, state: 'processing', scope: 'public' },
        { participantId: agent4Id, state: 'offline' },
      ],
      initialMessages: [
        makeMessageDto(1, allParticipants[0], '请各位 Agent 先确认各自待命状态，然后由文档助手先开始整理纪要。'),
      ],
    })

    await page.goto(`/meetings/${meetingId}`)
    const panel = await openMembersPanel(page)

    // 在线与离线分组统计准确，离线 Agent 默认折叠在离线分组内
    await expect(panel.getByText('在线 · 4')).toBeVisible()
    await expect(panel.getByText('离线 · 1')).toBeVisible()
    await expect(panel.getByText('离线助手')).toHaveCount(0)

    const row1 = participantRow(panel, '哈基米')
    await expect(row1.locator('.participant-activity-text')).toHaveText('正在待命')
    await expect(row1.locator('.participant-activity-dot.is-standby')).toBeVisible()

    const row2 = participantRow(panel, '审阅助手')
    await expect(row2.locator('.participant-activity-text')).toHaveText('等待唤醒')
    await expect(row2.locator('.participant-activity-dot.is-awaiting_wakeup')).toBeVisible()

    const row3 = participantRow(panel, '文档助手')
    await expect(row3.locator('.participant-activity-text')).toHaveText('正在处理…')
    await expect(row3.locator('.participant-activity-dot.is-processing')).toBeVisible()

    // 展开离线折叠分组，确认离线 Agent 位于其中
    await panel.getByText('离线 · 1').click()
    await expect(participantRow(panel, '离线助手')).toBeVisible()
    await expect(participantRow(panel, '离线助手').locator('.participant-role-agent')).toHaveText('AI')
    await panel.getByText('离线 · 1').click()
    await expect(participantRow(panel, '离线助手')).not.toBeVisible()

    // 动态切换到 working 自定义短描述，列表与主区单人胶囊同步更新
    pushActivity(agent3Id, 'working', {
      scope: 'public',
      activityText: '正在检索历史会议决议…',
    })
    await expect(row3.locator('.participant-activity-text')).toHaveText('正在检索历史会议决议…')
    await expect(row3.locator('.participant-activity-dot.is-working')).toBeVisible()
    await expect(page.locator('.agent-activity-pill')).toContainText('文档助手')
    await expect(page.locator('.agent-activity-pill')).toContainText('正在检索历史会议决议…')

    // 当所有在线 Agent 仅处于 standby / awaiting_wakeup 时，主聊天区不渲染 AgentActivityBar 胶囊（不占位）
    pushActivity(agent3Id, 'standby')
    await expect(row3.locator('.participant-activity-text')).toHaveText('正在待命')
    await expect(row3.locator('.participant-activity-dot.is-standby')).toBeVisible()
    await expect(page.locator('.agent-activity-bar')).toHaveCount(0)

    expect(pageErrors).toEqual([])
  })

  test('2. 单个 Agent 公屏完整流转（standby → processing → working → 回复后回到 standby）', async ({ page }) => {
    const pageErrors: Error[] = []
    page.on('pageerror', error => pageErrors.push(error))

    const { pushActivity, pushAgentMessage } = await setupAgentActivityMocks(page, {
      onlineIds: [selfId, agent1Id, agent2Id, agent3Id],
      initialActivities: [
        { participantId: agent1Id, state: 'standby' },
        { participantId: agent2Id, state: 'awaiting_wakeup' },
        { participantId: agent3Id, state: 'standby' },
        { participantId: agent4Id, state: 'offline' },
      ],
      initialMessages: [
        makeMessageDto(1, allParticipants[0], '@哈基米 请对比 A/B 两版方案并输出结论。'),
      ],
    })

    await page.goto(`/meetings/${meetingId}`)
    const panel = await openMembersPanel(page)
    await expect(page.locator('.agent-activity-bar')).toHaveCount(0)

    // 1) standby -> processing：公屏输入框正上方出现单人胶囊
    pushActivity(agent1Id, 'processing', { scope: 'public' })
    const bar = page.locator('.agent-activity-bar')
    const singlePill = page.locator('.agent-activity-pill:not(.agent-activity-pill-multi)')
    await expect(singlePill).toBeVisible()
    await expect(singlePill.locator('.agent-activity-name')).toHaveText('哈基米')
    await expect(singlePill.locator('.agent-activity-status')).toHaveText('正在处理中…')
    await expect(participantRow(panel, '哈基米').locator('.participant-activity-text')).toHaveText('正在处理…')

    // 2) processing -> working（自定义描述）：核对胶囊文案、头像与几何位置
    const workingText = '正在整理两版方案对比…'
    pushActivity(agent1Id, 'working', {
      scope: 'public',
      activityText: workingText,
    })
    await expect(singlePill.locator('.agent-activity-status')).toHaveText(workingText)
    await expect(singlePill.locator('.agent-activity-avatar img')).toBeVisible()
    await expect(participantRow(panel, '哈基米').locator('.participant-activity-text')).toHaveText(workingText)
    await expect(participantRow(panel, '哈基米').locator('.participant-activity-dot.is-working')).toBeVisible()

    // 等待入场淡入动画稳定后校验几何位置与无横向溢出
    await page.waitForTimeout(220)
    const timeline = page.locator('.message-timeline-scroll')
    const composer = page.locator('.message-composer')
    const chatRegion = page.locator('.realtime-chat-region')

    const [timelineBox, barBox, pillBox, composerBox, regionBox] = await Promise.all([
      timeline.boundingBox(),
      bar.boundingBox(),
      singlePill.boundingBox(),
      composer.boundingBox(),
      chatRegion.boundingBox(),
    ])
    expect(timelineBox).not.toBeNull()
    expect(barBox).not.toBeNull()
    expect(pillBox).not.toBeNull()
    expect(composerBox).not.toBeNull()
    expect(regionBox).not.toBeNull()

    // 位于消息列表下方、输入框上方，不遮挡消息
    expect(barBox!.y).toBeGreaterThanOrEqual(timelineBox!.y + timelineBox!.height - 1)
    expect(barBox!.y + barBox!.height).toBeLessThanOrEqual(composerBox!.y + 1)
    // 无横向溢出
    expect(pillBox!.x).toBeGreaterThanOrEqual(regionBox!.x - 1)
    expect(pillBox!.x + pillBox!.width).toBeLessThanOrEqual(regionBox!.x + regionBox!.width + 1)
    expect(await singlePill.evaluate(el => el.scrollWidth <= el.clientWidth)).toBe(true)
    expect(await page.evaluate(() => document.documentElement.scrollWidth <= window.innerWidth)).toBe(true)

    await saveEffectShot(page, '01-list-five-states-and-single-pill.png')

    // 3) 推送 Agent 回复并回到 standby：胶囊自动消失，列表回到“正在待命”
    pushAgentMessage(agent1Id, '已完成两版方案对比：方案 A 更稳妥，方案 B 延迟更低。')
    pushActivity(agent1Id, 'standby')

    await expect(page.getByText('已完成两版方案对比：方案 A 更稳妥，方案 B 延迟更低。')).toBeVisible()
    await expect(page.locator('.agent-activity-bar')).toHaveCount(0)
    await expect(participantRow(panel, '哈基米').locator('.participant-activity-text')).toHaveText('正在待命')
    await expect(participantRow(panel, '哈基米').locator('.participant-activity-dot.is-standby')).toBeVisible()

    expect(pageErrors).toEqual([])
  })

  test('3. 多个 Agent 同时更新状态：单行合并胶囊、Popover 明细与逐个回退收起', async ({ page }) => {
    const pageErrors: Error[] = []
    page.on('pageerror', error => pageErrors.push(error))

    const { pushActivity } = await setupAgentActivityMocks(page, {
      onlineIds: [selfId, agent1Id, agent2Id, agent3Id],
      initialActivities: [
        { participantId: agent1Id, state: 'standby' },
        { participantId: agent2Id, state: 'standby' },
        { participantId: agent3Id, state: 'standby' },
        { participantId: agent4Id, state: 'offline' },
      ],
      initialMessages: [
        makeMessageDto(1, allParticipants[0], '请三位 Agent 并行检查架构方案、接口契约与说明文档。'),
      ],
    })

    await page.goto(`/meetings/${meetingId}`)
    const panel = await openMembersPanel(page)
    const composer = page.locator('.message-composer')
    const composerHeightIdle = (await composer.boundingBox())!.height

    // 接连推送 3 名 Agent 进入公开工作状态
    pushActivity(agent1Id, 'working', { scope: 'public', activityText: '正在对比架构方案…' })
    pushActivity(agent2Id, 'working', { scope: 'public', activityText: '正在逐条核对接口字段…' })
    pushActivity(agent3Id, 'processing', { scope: 'public' })

    const multiPill = page.locator('.agent-activity-pill-multi')
    await expect(multiPill).toBeVisible()
    await expect(multiPill.locator('.agent-activity-avatars > *')).toHaveCount(2)
    await expect(multiPill.locator('.agent-activity-summary')).toHaveText('哈基米、审阅助手 等 3 位 Agent 正在处理…')

    await page.waitForTimeout(220)

    // 校验合并胶囊为单行展示、高度克制、不撑高输入区且无横向溢出
    const multiPillBox = (await multiPill.boundingBox())!
    const composerBoxActive = (await composer.boundingBox())!
    const chatRegionBox = (await page.locator('.realtime-chat-region').boundingBox())!
    expect(multiPillBox.height).toBeLessThanOrEqual(38)
    expect(Math.abs(composerBoxActive.height - composerHeightIdle)).toBeLessThanOrEqual(2)
    expect(multiPillBox.x + multiPillBox.width).toBeLessThanOrEqual(chatRegionBox.x + chatRegionBox.width + 1)
    expect(await page.evaluate(() => document.documentElement.scrollWidth <= window.innerWidth)).toBe(true)
    const summaryMetrics = await multiPill.locator('.agent-activity-summary').evaluate(el => ({
      scrollWidth: el.scrollWidth,
      clientWidth: el.clientWidth,
      lineRects: el.getClientRects().length,
    }))
    expect(summaryMetrics.lineRects).toBe(1)
    expect(summaryMetrics.scrollWidth).toBeLessThanOrEqual(summaryMetrics.clientWidth + 1)

    await saveEffectShot(page, '02-multi-agent-collapsed-pill.png')

    // 悬停合并胶囊，弹出 Popover 列出全部 3 名 Agent 的名称与状态文案
    await multiPill.hover()
    const popoverList = page.locator('.agent-activity-popover-list')
    await expect(popoverList).toBeVisible()
    await expect(popoverList.locator('.agent-activity-popover-item')).toHaveCount(3)
    await expect(popoverList).toContainText('哈基米')
    await expect(popoverList).toContainText('正在对比架构方案…')
    await expect(popoverList).toContainText('审阅助手')
    await expect(popoverList).toContainText('正在逐条核对接口字段…')
    await expect(popoverList).toContainText('文档助手')
    await expect(popoverList).toContainText('正在处理中…')

    // 等待 Popover 过渡动画稳定后再保存悬停截图
    await page.waitForTimeout(260)
    await saveEffectShot(page, '03-multi-agent-popover-details.png')

    // 移开鼠标后依次退回：3 人 → 2 人 → 1 人单人胶囊 → 全部收起
    await page.locator('.message-timeline-scroll').hover()

    pushActivity(agent1Id, 'standby')
    await expect(participantRow(panel, '哈基米').locator('.participant-activity-text')).toHaveText('正在待命')
    await expect(multiPill.locator('.agent-activity-summary')).toHaveText('审阅助手、文档助手 等 2 位 Agent 正在处理…')

    pushActivity(agent2Id, 'standby')
    await expect(participantRow(panel, '审阅助手').locator('.participant-activity-text')).toHaveText('正在待命')
    await expect(page.locator('.agent-activity-pill-multi')).toHaveCount(0)
    const singlePill = page.locator('.agent-activity-pill:not(.agent-activity-pill-multi)')
    await expect(singlePill).toBeVisible()
    await expect(singlePill.locator('.agent-activity-name')).toHaveText('文档助手')
    await expect(singlePill.locator('.agent-activity-status')).toHaveText('正在处理中…')

    pushActivity(agent3Id, 'standby')
    await expect(participantRow(panel, '文档助手').locator('.participant-activity-text')).toHaveText('正在待命')
    await expect(page.locator('.agent-activity-bar')).toHaveCount(0)

    expect(pageErrors).toEqual([])
  })

  test('4. 公聊/私聊作用域隔离：私聊活动仅在对应私聊标签页显示', async ({ page }) => {
    const pageErrors: Error[] = []
    page.on('pageerror', error => pageErrors.push(error))

    const { pushActivity } = await setupAgentActivityMocks(page, {
      onlineIds: [selfId, agent1Id, agent2Id],
      initialActivities: [
        { participantId: agent1Id, state: 'standby' },
        { participantId: agent2Id, state: 'standby' },
      ],
      initialMessages: [
        makeMessageDto(1, allParticipants[0], '公屏讨论继续保持同步。'),
      ],
    })

    await page.goto(`/meetings/${meetingId}`)
    const panel = await openMembersPanel(page)

    // 推送“哈基米”的私聊活动，公屏胶囊不得显示该私聊活动
    const privateActivityText = '正在私聊为你草拟逐条答复…'
    pushActivity(agent1Id, 'working', {
      scope: 'private',
      peerParticipantId: selfId,
      activityText: privateActivityText,
    })

    await expect(page.locator('.agent-activity-bar')).toHaveCount(0)
    await expect(page.getByText('公屏讨论继续保持同步。')).toBeVisible()

    // 切换到与“哈基米”的私聊标签页，验证私聊输入区上方正常展示该 Agent 的活动胶囊
    const row1 = participantRow(panel, '哈基米')
    await row1.hover()
    await row1.getByRole('button', { name: '私聊 哈基米' }).click()

    const privateRegion = page.locator('.realtime-chat-region.chat-private')
    await expect(privateRegion).toBeVisible()
    await expect(privateRegion.locator('.composer-context-toolbar')).toContainText('私聊 · 仅你与哈基米可见')

    const privatePill = privateRegion.locator('.agent-activity-pill')
    await expect(privatePill).toBeVisible()
    await expect(privatePill.locator('.agent-activity-name')).toHaveText('哈基米')
    await expect(privatePill.locator('.agent-activity-status')).toHaveText(privateActivityText)

    // 推送“审阅助手”的公屏活动：私聊标签页保持隔离不混入；切回公开讨论标签页后公屏胶囊仅展示“审阅助手”
    pushActivity(agent2Id, 'working', {
      scope: 'public',
      activityText: '正在公屏梳理评审要点…',
    })
    await expect(privatePill.locator('.agent-activity-name')).toHaveText('哈基米')
    await expect(privateRegion.getByText('正在公屏梳理评审要点…')).toHaveCount(0)

    await page.locator('.conversation-tabs').getByText('公开讨论').click()
    const publicRegion = page.locator('.realtime-chat-region:not(.chat-private)')
    await expect(publicRegion).toBeVisible()
    await expect(publicRegion.locator('.agent-activity-pill .agent-activity-name')).toHaveText('审阅助手')
    await expect(publicRegion.locator('.agent-activity-pill .agent-activity-status')).toHaveText('正在公屏梳理评审要点…')
    await expect(publicRegion.getByText(privateActivityText)).toHaveCount(0)

    expect(pageErrors).toEqual([])
  })
})
