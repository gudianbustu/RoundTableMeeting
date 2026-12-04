import { execFile } from 'node:child_process'
import { randomUUID } from 'node:crypto'
import { mkdtemp, readFile, rm, writeFile } from 'node:fs/promises'
import { tmpdir } from 'node:os'
import { join, resolve } from 'node:path'
import { promisify } from 'node:util'
import { expect, test } from '@playwright/test'

test('邀请页脚本领取同一点名，回复并按服务端指引退会', async ({ page, baseURL }) => {
  test.setTimeout(60_000)
  const directory = await mkdtemp(join(tmpdir(), 'rt-room-script-'))
  const config = join(directory, 'meeting.json')
  const script = resolve('public/agent/0.1.0/roundtable-mcp.mjs')
  const origin = new URL(baseURL!).origin
  const name = '脚本投递 ' + randomUUID()
  let path: string | undefined
  let started = false
  async function post(url: string, data: object) {
    const response = await page.request.post(url, { headers: { Origin: origin }, data })
    await expect(response).toBeOK()
    return response.json()
  }
  async function command(...args: string[]) {
    const { stdout } = await promisify(execFile)(process.execPath, [script, config, ...args], { timeout: 30_000, windowsHide: true })
    return JSON.parse(stdout)
  }
  try {
    const download = await page.request.get('/agent/0.1.0/roundtable-mcp.mjs')
    expect(await download.body()).toEqual(await readFile(script))
    const login = await page.request.post('/api/auth/login', { headers: { Origin: origin }, data: { username: 'alice', password: '123456' } })
    await expect(login).toBeOK()
    const created = await post('/api/meetings', { name, creationRequestId: randomUUID() })
    path = '/api/meetings/' + created.meeting.meetingId
    const invite = await post(path + '/agent-invitations', { displayName: '脚本助手', avatarId: '/Avatars/%E6%A8%A1%E5%9E%8B/Claude.png' })
    await writeFile(config, JSON.stringify({ link: 'http://localhost:5043/agent/invite?t=' + invite.signedTicket, stateDirectory: directory }), { mode: 0o600 })
    expect((await command('start')).event).toBe('ready')
    started = true
    await page.goto('/meetings/' + created.meeting.meetingId)
    const workspace = await (await page.request.get(path)).json()
    const target = workspace.participants.find((p: { displayName: string }) => p.displayName === '脚本助手').participantId
    const sent = await post(path + '/messages', { clientSubmissionId: randomUUID(), visibility: 'public',
      content: '@脚本助手 请确认', mentionCandidates: [{ participantId: target, startOffset: 0, length: 5 }] })
    const first = await command('next')
    expect(first).toMatchObject({ event: 'message', messageId: sent.message.messageId, type: 'SessionPromptDelivery' })
    expect((await command('next')).eventId).toBe(first.eventId)
    const content = '脚本回复 ' + randomUUID()
    expect((await command('reply', first.messageId, content)).event).toBe('handled')
    await expect(page.getByRole('log').getByText(content, { exact: false }).first()).toBeVisible()
    const waiting = command('next')
    await post(path + '/participants/' + target + '/control/leave', {})
    expect(await waiting).toMatchObject({ event: 'leave_requested', purpose: 'ActionRequired' })
    expect((await command('leave')).event).toBe('left')
    started = false
    expect((await command('leave')).event).toBe('left')
  } finally {
    if (started) await command('stop').catch(() => {})
    if (path) await page.request.post(path + '/deletion', { headers: { Origin: origin }, data: { confirmationName: name, operationId: randomUUID() } })
    await rm(directory, { recursive: true, force: true })
  }
})
