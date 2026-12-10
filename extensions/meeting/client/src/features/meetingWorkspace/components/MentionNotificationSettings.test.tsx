import { feedback } from '@/feedbackTestTools'
import { cleanup, fireEvent, render, screen, waitFor } from '@testing-library/react'
import { afterEach, expect, it, vi } from 'vitest'
import type { SceneClient, ScenePermissionState } from '@roundtable/scene-sdk'
import { MeetingClient } from '../../../sceneClient'
import { MentionNotificationSettings } from './MentionNotificationSettings'

afterEach(cleanup)

function panel(grant: ScenePermissionState, enabled = false) {
  const request = vi.fn(async () => grant)
  const setEnabled = vi.fn(async (next: boolean) => next)
  const client = {feedback, permissions:{request}, notifications:{enabled:async () => enabled, setEnabled}} as unknown as SceneClient
  render(<MeetingClient.Provider value={client}><MentionNotificationSettings/></MeetingClient.Provider>)
  return {request, setEnabled, toggle:screen.getByRole('switch')}
}

it('requests permission only on enable, and saves the preference after a grant', async () => {
  const {request, setEnabled, toggle} = panel('granted')
  await waitFor(() => expect(toggle).toBeEnabled())
  expect(request).not.toHaveBeenCalled()
  fireEvent.click(toggle)
  await waitFor(() => expect(toggle).toBeChecked())
  expect(request).toHaveBeenCalledWith('notifications')
  expect(setEnabled).toHaveBeenCalledWith(true)
  fireEvent.click(toggle)
  await waitFor(() => expect(toggle).not.toBeChecked())
  expect(request).toHaveBeenCalledTimes(1)
  expect(setEnabled).toHaveBeenLastCalledWith(false)
})

it('leaves the notification preference off when the browser denies the request', async () => {
  const {setEnabled, toggle} = panel('denied')
  await waitFor(() => expect(toggle).toBeEnabled())
  fireEvent.click(toggle)
  await waitFor(() => expect(feedback.toast).toHaveBeenCalledWith(expect.objectContaining({text: expect.stringContaining('浏览器已阻止通知')})))
  expect(toggle).not.toBeChecked()
  expect(setEnabled).not.toHaveBeenCalled()
})
