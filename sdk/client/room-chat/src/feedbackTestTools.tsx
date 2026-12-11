import { render as renderComponent } from '@testing-library/react'
import { vi } from 'vitest'
import type { ReactElement } from 'react'
import type { SceneClient } from '@roundtable/scene-sdk'
import { MeetingClient } from './sceneClient'

export const feedback = {
  toast: vi.fn(async () => {}),
  notify: vi.fn(async () => {}),
  system: vi.fn(async () => true),
}
const client = {feedback, readAsset: async () => new Blob()} as unknown as SceneClient
export function render(ui: ReactElement) {
  return renderComponent(ui, {wrapper: ({children}) => <MeetingClient.Provider value={client}>{children}</MeetingClient.Provider>})
}
