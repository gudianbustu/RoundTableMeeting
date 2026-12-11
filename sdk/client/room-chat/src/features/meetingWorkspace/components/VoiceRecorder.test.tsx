import { feedback } from '@/feedbackTestTools'
import { act, cleanup, fireEvent, render, screen, waitFor } from '@testing-library/react'
import { afterEach, expect, it, vi } from 'vitest'
import type { SceneClient } from '@roundtable/scene-sdk'
import { MeetingClient } from '../../../sceneClient'
import { VoiceRecorder } from './VoiceRecorder'

afterEach(cleanup)
function setup(request = vi.fn().mockResolvedValue('granted')) {
  const listeners = new Set<() => void>()
  const recording = { onInterrupted(listener: () => void) {
    listeners.add(listener)
    return () => listeners.delete(listener)
  }, start: vi.fn().mockResolvedValue(undefined), cancel: vi.fn().mockResolvedValue(undefined),
    stop: vi.fn().mockResolvedValue(new Blob(['clip'], {type:'audio/webm'})) }
  const onFile = vi.fn()
  const view = render(<MeetingClient.Provider value={{feedback, permissions:{request}, recording} as unknown as SceneClient}>
    <VoiceRecorder disabled={false} onFile={onFile}/></MeetingClient.Provider>)
  return { ...view, onFile, recording, interrupt: () => listeners.forEach(listener => listener()) }
}
it('delivers completed recordings and discards canceled recordings', async () => {
  const { onFile, recording } = setup()
  for (const action of ['完成','取消','完成']) {
    fireEvent.click(screen.getByRole('button',{name:'录音'}))
    await screen.findByRole('button',{name:'完成'})
    fireEvent.click(screen.getByRole('button',{name:action}))
    await screen.findByRole('button',{name:'录音'})
  }
  expect(onFile).toHaveBeenCalledTimes(2)
  expect(onFile.mock.calls[0][0]).toMatchObject({type:'audio/webm',size:4})
  expect(recording.cancel).toHaveBeenCalledOnce()
})
it('cancels a pending request on unmount', () => {
  const {unmount,recording} = setup(vi.fn(() => new Promise(() => {})))
  fireEvent.click(screen.getByRole('button',{name:'录音'}))
  unmount()
  expect(recording.cancel).toHaveBeenCalledOnce()
  expect(recording.start).not.toHaveBeenCalled()
})
it('allows retry after denial', async () => {
  const {recording} = setup(vi.fn().mockResolvedValueOnce('denied').mockResolvedValue('granted'))
  fireEvent.click(screen.getByRole('button',{name:'录音'}))
  await waitFor(() => expect(feedback.toast).toHaveBeenCalledWith(expect.objectContaining({text:expect.stringContaining('麦克风')})))
  fireEvent.click(screen.getByRole('button',{name:'录音'}))
  await waitFor(() => expect(recording.start).toHaveBeenCalledOnce())
})

it('discards an interrupted recording and allows another recording', async () => {
  const { onFile, interrupt } = setup()
  fireEvent.click(screen.getByRole('button', {name:'录音'}))
  await screen.findByRole('button', {name:'完成'})
  act(interrupt)
  await waitFor(() => expect(feedback.toast).toHaveBeenCalledWith(expect.objectContaining({text:expect.stringContaining('录音中断')})))
  expect(onFile).not.toHaveBeenCalled()
  fireEvent.click(screen.getByRole('button', {name:'录音'}))
  await screen.findByRole('button', {name:'完成'})
  expect(screen.queryByRole('alert')).not.toBeInTheDocument()
})
