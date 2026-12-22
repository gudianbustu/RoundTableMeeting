import { useCallback, useEffect, useEffectEvent, useLayoutEffect, useRef, useState } from 'react'
import { useNavigate, useParams } from 'react-router-dom'
import { createUuid } from '@/shared/utils/createUuid'
import { updateMeetingHistory } from '../api/updateMeetingHistory'
import { leaveMeeting } from '../api/leaveMeeting'
import { createMeeting } from '../api/createMeeting'
import { deleteMeeting } from '../api/deleteMeeting'
import { getMeetingDetails } from '../api/getMeetingDetails'
import { getMeetingInvitation } from '../api/getMeetingInvitation'
import { joinMeeting } from '../api/joinMeeting'
import { listMeetings } from '../api/listMeetings'
import { previewJoinMeeting } from '../api/previewJoinMeeting'
import type { CreateMeetingInput, JoinPreview, MeetingDetails, MeetingInvitation, MeetingListItem, MeetingWorkspaceApiError } from '../types/meetingWorkspace'

/** 协调路由选中的会议、当前与历史目录以及入会和离会操作，为工作区提供一致的页面状态。 */
export function useMeetingWorkspace() {
  const { meetingId: routeId } = useParams()
  const activeRoute = useRef(routeId)
  useLayoutEffect(() => { activeRoute.current = routeId }, [routeId])
  const navigate = useNavigate()
  const [view, setView] = useState<'active' | 'history'>('active')
  const deleteOperations = useRef(new Map<string, string>())
  const leaveOperations = useRef(new Map<string, string>())
  const [lists, setLists] = useState<{ active: MeetingListItem[]; history: MeetingListItem[] }>({ active: [], history: [] })
  const [listReady, setListReady] = useState(false)
  const [listError, setListError] = useState<MeetingWorkspaceApiError>()
  const meetings = lists[view]
  const [detailsCache, setDetailsCache] = useState<Record<string, MeetingDetails>>({})
  const [details, setDetails] = useState<MeetingDetails>()
  const [invitation, setInvitation] = useState<MeetingInvitation>()
  const [loading, setLoading] = useState(true)
  const [detailLoading, setDetailLoading] = useState(Boolean(routeId))
  const [error, setError] = useState<MeetingWorkspaceApiError>()
  const [preview, setPreview] = useState<JoinPreview>()
  const [previewLoading, setPreviewLoading] = useState(false)
  const [operationLoading, setOperationLoading] = useState(false)
  const [createSucceeded, setCreateSucceeded] = useState(false)
  const [joinSucceeded, setJoinSucceeded] = useState(false)
  const listVersion = useRef(0)
  const detailVersion = useRef(0)
  const listController = useRef<AbortController | undefined>(undefined)
  const detailController = useRef<AbortController | undefined>(undefined)
  const [createdInvitation, setCreatedInvitation] = useState<MeetingInvitation>()
  const requestList = useCallback(() => {
    listController.current?.abort()
    const controller = new AbortController()
    listController.current = controller
    const version = ++listVersion.current
    return Promise.all([listMeetings(controller.signal, 'active'), listMeetings(controller.signal, 'history')]).then(([active, history]) => {
      if (controller.signal.aborted || version !== listVersion.current) return
      setLists({ active, history })
      setListError(undefined)
    }).catch(value => {
      if (!controller.signal.aborted && version === listVersion.current) setListError(value as MeetingWorkspaceApiError)
    }).finally(() => {
      if (listController.current === controller && !controller.signal.aborted) { listController.current = undefined; setLoading(false); setListReady(true) }
    })
  }, [])

  const loadList = useCallback(() => { setLoading(true); return requestList() }, [requestList])

  const requestDetails = useCallback((id: string) => {
    detailController.current?.abort()
    const controller = new AbortController()
    detailController.current = controller
    const version = ++detailVersion.current
    return getMeetingDetails(id, controller.signal).then(result => {
      if (!controller.signal.aborted && version === detailVersion.current) {
        setDetails(result)
        setDetailsCache(previous => ({ ...previous, [id]: result }))
        setError(undefined)
        setLists(previous => {
          if (!previous.active.some(item => item.meetingId === id && item.name !== result.name)) return previous
          return { ...previous, active: previous.active.map(item => item.meetingId === id ? { ...item, name: result.name } : item) }
        })
        return true
      }
      return false
    }).catch(value => {
      if (!controller.signal.aborted && version === detailVersion.current) {
        const apiError = value as MeetingWorkspaceApiError
        setError(apiError)
        if (apiError.code === 'meeting_not_found' || apiError.status === 404) {
          setDetailsCache(previous => {
            if (!(id in previous)) return previous
            const next = { ...previous }
            delete next[id]
            return next
          })
          navigate('/', { replace: true })
          void loadList()
        }
      }
      return false
    }).finally(() => {
      if (detailController.current === controller) { detailController.current = undefined; setDetailLoading(false) }
    })
  }, [navigate, loadList])

  const loadDetails = useCallback((id: string, preserveCurrent = false) => {
    if (!preserveCurrent) { setDetails(undefined); setDetailLoading(true) }
    return requestDetails(id)
  }, [requestDetails])

  // 重连时读取最新路由和详情回调，避免路由变化重新触发目录初始化。
  const reconnected = useEffectEvent(() => {
    void requestList()
    if (routeId) void requestDetails(routeId)
  })
  useEffect(() => {
    const reload = () => { void requestList() }
    reload()
    window.addEventListener('roundtable:directory-connected', reconnected)
    window.addEventListener('roundtable:member-tasks-changed', reload)
    window.addEventListener('focus', reload)
    return () => { window.removeEventListener('roundtable:directory-connected', reconnected); window.removeEventListener('roundtable:member-tasks-changed', reload); window.removeEventListener('focus', reload); listController.current?.abort() }
  }, [requestList])
  const detailKey = JSON.stringify([routeId, view])
  const [lastDetailKey, setLastDetailKey] = useState(detailKey)
  if (lastDetailKey !== detailKey) {
    setLastDetailKey(detailKey)
    const cached = routeId ? detailsCache[routeId] : undefined
    setDetails(cached)
    setDetailLoading(Boolean(routeId) && !cached)
    setInvitation(createdInvitation?.meetingId === routeId ? createdInvitation : undefined)
  }
  useEffect(() => {
    if (!routeId) return
    void requestDetails(routeId)
    return () => detailController.current?.abort()
  }, [requestDetails, routeId, view])
  const select = (id: string) => { setCreatedInvitation(undefined); setInvitation(undefined); navigate(`/meetings/${id}`) }
  const refresh = () => { void loadList(); if (routeId) void loadDetails(routeId) }
  const refreshDetails = useCallback(() => {
    if (routeId && activeRoute.current === routeId) return loadDetails(routeId, true)
  }, [loadDetails, routeId])
  useEffect(() => {
    if (!routeId || details?.meetingId !== routeId || !details.canManageInvitation || invitation?.meetingId === routeId) return
    const controller = new AbortController()
    void getMeetingInvitation(routeId, controller.signal).then(value => {
      if (!controller.signal.aborted) setInvitation(value)
    }).catch(value => {
      if (!controller.signal.aborted) setError(value as MeetingWorkspaceApiError)
    })
    return () => controller.abort()
  }, [routeId, details, invitation])
  const create = async (input: CreateMeetingInput) => {
    setCreateSucceeded(false); setOperationLoading(true)
    try {
      const result = await createMeeting(input)
      setCreatedInvitation(result.invitation)
      setView('active'); await loadList(); setCreateSucceeded(true); navigate(`/meetings/${result.meeting.meetingId}`)
    } catch (value) { setError(value as MeetingWorkspaceApiError); await loadList() } finally { setOperationLoading(false) }
  }
  const previewRequest = useRef<AbortController | undefined>(undefined)
  const [joinError, setJoinError] = useState<MeetingWorkspaceApiError>()
  const clearJoin = useCallback(() => {
    previewRequest.current?.abort()
    setPreviewLoading(false)
    setPreview(undefined)
    setJoinSucceeded(false)
    setJoinError(undefined)
  }, [])
  const [previewRoute, setPreviewRoute] = useState(routeId)
  if (previewRoute !== routeId) {
    setPreviewRoute(routeId)
    setPreviewLoading(false); setPreview(undefined); setJoinSucceeded(false); setJoinError(undefined)
  }
  useEffect(() => () => previewRequest.current?.abort(), [routeId])
  const previewCode = useCallback(async (code: string) => {
    clearJoin()
    const controller = new AbortController()
    previewRequest.current = controller
    setPreviewLoading(true)
    try {
      const next = await previewJoinMeeting(code.trim(), controller.signal)
      if (!controller.signal.aborted) setPreview(next)
    } catch (value) {
      if (!controller.signal.aborted) setJoinError(value as MeetingWorkspaceApiError)
    } finally {
      if (!controller.signal.aborted) setPreviewLoading(false)
    }
  }, [clearJoin])
  const join = async (code: string, displayName: string) => {
    setJoinError(undefined); setJoinSucceeded(false); setOperationLoading(true)
    try {
      if (preview?.alreadyJoined) { const meetingId = preview.meetingId; setPreview(undefined); setView('active'); setJoinSucceeded(true); if (meetingId === routeId) await loadDetails(meetingId); else navigate(`/meetings/${meetingId}`); return }
      let result: MeetingDetails
      try { result = await joinMeeting(code.trim(), displayName) } catch (value) {
        const apiError = value as MeetingWorkspaceApiError
        if (apiError.code !== 'meeting_join_conflict') throw value
        result = await joinMeeting(code.trim(), displayName)
      }
      setPreview(undefined); setView('active'); await loadList(); setJoinSucceeded(true); if (result.meetingId === routeId) await loadDetails(result.meetingId); else navigate(`/meetings/${result.meetingId}`)
    } catch (value) { setJoinError(value as MeetingWorkspaceApiError) } finally { setOperationLoading(false) }
  }
  const remove = async (id: string, name: string) => {
    setOperationLoading(true)
    const operationId = deleteOperations.current.get(id) ?? createUuid()
    deleteOperations.current.set(id, operationId)
    try { await deleteMeeting(id, name, operationId); deleteOperations.current.delete(id) } catch (value) {
      const apiError = value as MeetingWorkspaceApiError
      if (apiError.code !== 'meeting_not_found' && apiError.status !== 404) { setError(apiError); setOperationLoading(false); return false }
    }
    setLists(items => ({ active: items.active.filter(item => item.meetingId !== id), history: items.history.filter(item => item.meetingId !== id) })); setDetails(undefined); setDetailsCache(previous => {
      if (!(id in previous)) return previous
      const next = { ...previous }
      delete next[id]
      return next
    }); setInvitation(undefined); setCreatedInvitation(undefined)
    navigate('/', { replace: true }); setOperationLoading(false); return true
  }

  const membershipChanged = useCallback(() => { void requestList(); if (routeId) void loadDetails(routeId, true) }, [loadDetails, requestList, routeId])
  const leave = async () => {
    if (!routeId) return false
    const id = routeId
    const operationId = leaveOperations.current.get(id) ?? createUuid()
    leaveOperations.current.set(id, operationId)
    setOperationLoading(true)
    try {
      await leaveMeeting(id, operationId)
      leaveOperations.current.delete(id)
      setInvitation(undefined); setCreatedInvitation(undefined)
      await loadDetails(id, true); setView('history'); await loadList()
      return true
    } catch (value) { setError(value as MeetingWorkspaceApiError); return false }
    finally { setOperationLoading(false) }
  }

  const updateHistory = async (id: string, action: 'rejoin' | 'hide') => {
    setOperationLoading(true)
    try {
      await updateMeetingHistory(id, action)
      if (activeRoute.current !== id) {
        await loadList()
        if (!activeRoute.current && action === 'rejoin') { setView('active'); navigate('/meetings/' + id) }
        return true
      }
      setError(undefined)
      if (action === 'rejoin') {
        setView('active')
        await loadList()
        await loadDetails(id, true)
      } else {
        setLists(items => ({ active: items.active.filter(item => item.meetingId !== id), history: items.history.filter(item => item.meetingId !== id) }))
        navigate('/', { replace: true })
      }
      return true
    } catch (value) { setError(value as MeetingWorkspaceApiError); return false }
    finally { setOperationLoading(false) }
  }

  const handleMeetingUnavailable = useCallback(() => {
    const unavailableId = activeRoute.current
    if (unavailableId) {
      setDetailsCache(previous => {
        if (!(unavailableId in previous)) return previous
        const next = { ...previous }
        delete next[unavailableId]
        return next
      })
    }
    setDetails(undefined)
    setInvitation(undefined)
    setError(undefined)
    navigate('/', { replace: true })
    void requestList()
  }, [navigate, requestList])

  useEffect(() => {
    const availability = (event: Event) => {
      const id = (event as CustomEvent<string>).detail
      if (id === activeRoute.current) handleMeetingUnavailable()
      else {
        setDetailsCache(previous => {
          if (!(id in previous)) return previous
          const next = { ...previous }
          delete next[id]
          return next
        })
        void requestList()
      }
    }
    const info = (event: Event) => {
      const { meetingId, name, description } = (event as CustomEvent<{ meetingId: string; name: string; description?: string | null }>).detail
      if (!meetingId || typeof name !== 'string') return
      const changes = description === undefined ? { name } : { name, description: description ?? undefined }
      setDetails(previous => previous?.meetingId === meetingId ? { ...previous, ...changes } : previous)
      setDetailsCache(previous => previous[meetingId]
        ? { ...previous, [meetingId]: { ...previous[meetingId], ...changes } }
        : previous)
      setLists(previous => {
        const update = (items: typeof previous.active) => items.map(item => item.meetingId === meetingId ? { ...item, name } : item)
        return { active: update(previous.active), history: update(previous.history) }
      })
      // 变更前发出的请求可能带回旧资料，只替换仍在进行的相关读取。
      if (listController.current) void requestList()
      if (detailController.current && activeRoute.current === meetingId) void requestDetails(meetingId)
    }
    window.addEventListener('roundtable:meeting-info', info)
    window.addEventListener('roundtable:availability', availability)
    return () => {
      window.removeEventListener('roundtable:availability', availability)
      window.removeEventListener('roundtable:meeting-info', info)
    }
  }, [handleMeetingUnavailable, requestDetails, requestList])

  return { lists, listReady, listError, view, setView, updateHistory, leave, membershipChanged, meetings, selectedId: routeId, details, invitation, loading, detailLoading, error, joinError, preview, previewLoading, operationLoading, createSucceeded, joinSucceeded, select, refresh, refreshList: requestList, refreshDetails, create, previewCode, clearJoin, join, remove, handleMeetingUnavailable, clearError: () => setError(undefined) }
}
