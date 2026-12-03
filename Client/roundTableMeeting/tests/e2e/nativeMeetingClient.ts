import { randomUUID } from 'node:crypto'
import { expect, type APIRequestContext } from '@playwright/test'

export async function nativeMeetingClient(request: APIRequestContext) {
  const backend = 'http://localhost:5043'
  let session: string | undefined
  async function rpc(method: string, params: object) {
    const response = await request.post(backend + '/mcp', {
      headers: {
        Accept: 'application/json, text/event-stream',
        'X-RoundTable-Mode': 'rooms',
        ...(session ? { 'Mcp-Session-Id': session } : {}),
      },
      data: { jsonrpc: '2.0', id: randomUUID(), method, params },
    })
    expect(response.ok(), method).toBe(true)
    session ??= response.headers()['mcp-session-id']
    const text = await response.text()
    const data = text.trimStart().startsWith('{') ? text : text.split('\n').find(line => line.startsWith('data:'))?.slice(5)
    const packet = JSON.parse(data!)
    expect(packet.error, method).toBeUndefined()
    return packet.result
  }
  async function tool(name: string, args: object) {
    const result = await rpc('tools/call', { name, arguments: args })
    expect(result.isError, name + (result.isError ? " " + result.content[0]?.text : "")).not.toBe(true)
    return result.content[0].text as string
  }

  await rpc('initialize', { protocolVersion: '2025-11-25', capabilities: {}, clientInfo: { name: 'roundtable-e2e', version: '1' } })
  async function attend(ticket: string): Promise<string> {
    const admission = await tool('attend', { link: backend + '/agent/invite?t=' + encodeURIComponent(ticket) })
    return JSON.parse(admission).room
  }
  return { tool, attend }
}
