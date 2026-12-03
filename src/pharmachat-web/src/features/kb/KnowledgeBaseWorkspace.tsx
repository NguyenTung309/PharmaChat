import { useEffect, useRef, useState } from 'react'
import { useBlocker, useSearchParams } from 'react-router-dom'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { ArrowUp, FileText } from 'lucide-react'
import { ApiError } from '../../lib/apiClient'
import { isKbId, kbApi, kbReadError } from '../../lib/kbApi'
import type { KbCompare, KbDocument, KbModuleDetail, KbPublishRequest } from '../../lib/types'
import { useAuthStore } from '../../stores/authStore'
import JobProgress, { jobErrors } from '../../components/JobProgress'
import { useLeaveAction } from '../../components/LeaveActionContext'
import { UnsavedChangesDialog } from './KnowledgeBaseDialogs'
import VersionDiff from './VersionDiff'

const tabs = [{ key: 'content', label: 'Nội dung' }, { key: 'documents', label: 'Tài liệu' }, { key: 'versions', label: 'Phiên bản' }] as const
const timestamp = (value: string | null | undefined) => value ? new Date(value).toLocaleString('vi-VN') : 'Không rõ thời gian'
const maxFileBytes = 10 * 1024 * 1024
const documentStatuses = { pending: 'Đang xử lý', ready: 'Sẵn sàng', failed: 'Thất bại' }
type PublishAction = 'deploy' | 'restore'
type PublishSelection = { moduleId: string; versionId: string; action: PublishAction; contentMd?: string; version?: number } & Omit<KbPublishRequest, 'expectedChecksum'> & { expectedChecksum?: string }
type PublishReview = { module: KbModuleDetail; versionId: string; action: PublishAction; baseVersionId: string | null; checksum: string; contentMd: string; version: number; key: number }
const documentError = (error: unknown) => error instanceof ApiError && error.code && jobErrors[error.code]
  ? jobErrors[error.code] : error instanceof ApiError && [403, 404].includes(error.status) ? kbReadError(error) : 'Chưa xác nhận upload. Hãy thử lại cùng tệp để đối chiếu yêu cầu, tránh tạo draft trùng.'

export default function KnowledgeBaseWorkspace({ module: moduleDetail, refreshModule }: { module: KbModuleDetail; refreshModule: () => void }) {
  const selectedModule = moduleDetail.id
  const archived = moduleDetail.status === 'archived'
  const queryClient = useQueryClient()
  const tenant = useAuthStore(s => s.user?.tenantId)
  const [params, setParams] = useSearchParams()
  const jobId = isKbId(params.get('jobId')) ? params.get('jobId') : null
  const versionId = isKbId(params.get('versionId')) ? params.get('versionId') : null
  const [tab, setTab] = useState<(typeof tabs)[number]['key']>('content')
  const tabButtons = useRef<(HTMLButtonElement | null)[]>([])
  const [selection, setSelection] = useState<{ moduleId: string; file: File; requestId: string; epoch: number } | null>(null)
  const [uploadError, setUploadError] = useState<string | null>(null)
  const [downloadError, setDownloadError] = useState<string | null>(null)
  const [downloading, setDownloading] = useState<string | null>(null)
  const [draft, setDraft] = useState<{ moduleId: string; versionId: string; content: string; savedContent: string; checksum: string } | null>(null)
  const [saving, setSaving] = useState(false)
  const [saveError, setSaveError] = useState<string | null>(null)
  const [saveStatus, setSaveStatus] = useState<string | null>(null)
  const [creatingDraft, setCreatingDraft] = useState(false)
  const [createError, setCreateError] = useState<string | null>(null)
  const [pendingAction, setPendingAction] = useState<(() => void) | null>(null)
  const readEpoch = useRef(0)
  const moduleEpoch = useRef({ id: selectedModule, value: 0 })
  if (moduleEpoch.current.id !== selectedModule) {
    moduleEpoch.current = { id: selectedModule, value: moduleEpoch.current.value + 1 }
    readEpoch.current++
  }
  const leave = useLeaveAction()
  const [publishSelection, setPublishSelection] = useState<PublishSelection | null>(null)
  const [publishReview, setPublishReview] = useState<PublishReview | null>(null)
  const [reviewing, setReviewing] = useState(false)
  const [reviewError, setReviewError] = useState<string | null>(null)
  const reviewEpoch = useRef(0)
  const reviewHeading = useRef<HTMLElement>(null)
  const restoring = publishSelection?.action === 'restore'
  const confirmationName = restoring ? 'Xác nhận khôi phục' : 'Xác nhận phát hành'
  const publishConfirmation = useRef<HTMLElement>(null)
  useEffect(() => { if (publishSelection) publishConfirmation.current?.focus() }, [publishSelection?.requestId])
  useEffect(() => { if (publishReview) reviewHeading.current?.focus() }, [publishReview?.key])

  const documents = useQuery({ queryKey: ['kb-documents', tenant, selectedModule], queryFn: ({ signal }) => kbApi.documents(selectedModule, signal), retry: false })
  // Confirm the version belongs to this group before requesting its content.
  const requestedVersion = publishSelection?.moduleId === selectedModule ? publishSelection.versionId : versionId ?? moduleDetail.activeVersionId
  const knownVersion = moduleDetail.versions.find(version => version.id === requestedVersion)
  const preview = useQuery({ queryKey: ['kb-version', tenant, selectedModule, requestedVersion], queryFn: ({ signal }) => kbApi.version(requestedVersion!, signal), enabled: !!knownVersion, retry: false })
  const documentsUnavailable = documents.isError && documents.error instanceof ApiError && [403, 404].includes(documents.error.status)
  const previewUnavailable = preview.isError && preview.error instanceof ApiError && [403, 404].includes(preview.error.status)
  useEffect(() => {
    if (documentsUnavailable) queryClient.getQueryCache().find({ queryKey: ['kb-documents', tenant, selectedModule], exact: true })?.setState({ data: undefined })
    if (previewUnavailable) {
      readEpoch.current++
      queryClient.getQueryCache().find({ queryKey: ['kb-version', tenant, selectedModule, requestedVersion], exact: true })?.setState({ data: undefined })
      setDraft(null); setSaveError(null); setSaveStatus(null)
      setPendingAction(null)
      setPublishSelection(current => current ? { ...current, contentMd: undefined, expectedChecksum: undefined } : null)
      setPublishReview(null); setReviewError(null); setReviewing(false); reviewEpoch.current++
    }
  }, [documentsUnavailable, previewUnavailable, queryClient, tenant, selectedModule, requestedVersion])
  const documentData = documentsUnavailable ? undefined : documents.data
  const previewData = previewUnavailable ? undefined : preview.data
  useEffect(() => {
    if (!previewData?.checksum) return
    setPublishSelection(current => current?.versionId === previewData.id && current.expectedChecksum === undefined
      ? { ...current, expectedChecksum: previewData.checksum!, contentMd: previewData.contentMd, version: previewData.version } : current)
  }, [previewData, publishSelection?.requestId])
  const currentDraft = draft?.moduleId === selectedModule && draft.versionId === requestedVersion ? draft : null
  const dirty = !!currentDraft && currentDraft.content !== currentDraft.savedContent
  const dirtyRef = useRef(dirty)
  dirtyRef.current = dirty
  const mounted = useRef(true)
  useEffect(() => { mounted.current = true; return () => { mounted.current = false } }, [])
  const currentSelection = useRef({ moduleId: selectedModule, versionId: requestedVersion, unavailable: previewUnavailable })
  currentSelection.current = { moduleId: selectedModule, versionId: requestedVersion, unavailable: previewUnavailable }
  const guardRequest = useRef(0)
  const canEdit = previewData?.canEdit === true && !['queued', 'running', 'pending', 'retry_wait'].includes(knownVersion?.publishState ?? '')
  const blocker = useBlocker(({ currentLocation, nextLocation }) => {
    const current = new URLSearchParams(currentLocation.search), next = new URLSearchParams(nextLocation.search)
    return dirtyRef.current && (currentLocation.pathname !== nextLocation.pathname || current.get('moduleId') !== next.get('moduleId') || current.get('versionId') !== next.get('versionId'))
  })
  useEffect(() => {
    if (!previewData?.checksum) return
    setDraft(current => {
      // A refetch must not replace local changes or advance their concurrency fence.
      if (current?.moduleId === selectedModule && current.versionId === requestedVersion && current.content !== current.savedContent) return current
      return { moduleId: selectedModule, versionId: requestedVersion!, content: previewData.contentMd, savedContent: previewData.contentMd, checksum: previewData.checksum! }
    })
  }, [selectedModule, requestedVersion, previewData])
  useEffect(() => {
    if (!dirty) return
    const warn = (event: BeforeUnloadEvent) => { event.preventDefault(); event.returnValue = '' }
    window.addEventListener('beforeunload', warn)
    return () => window.removeEventListener('beforeunload', warn)
  }, [dirty])
  const guardAction = (action: () => void) => dirtyRef.current ? setPendingAction(() => action) : action()
  useEffect(() => {
    leave.handler.current = action => dirtyRef.current ? setPendingAction(() => action) : action()
    return () => { leave.handler.current = null }
  }, [leave])

  const saveDraft = async () => {
    if (!currentDraft || !canEdit || saving) return false
    const input = { ...currentDraft }
    const epoch = readEpoch.current
    setSaving(true); setSaveError(null); setSaveStatus(null)
    const isCurrent = () => mounted.current && readEpoch.current === epoch && !currentSelection.current.unavailable && currentSelection.current.moduleId === input.moduleId && currentSelection.current.versionId === input.versionId
    try {
      const result = await kbApi.saveDraft(input.versionId, { contentMd: input.content, expectedChecksum: input.checksum })
      if (!isCurrent()) return false
      queryClient.setQueryData(['kb-version', tenant, input.moduleId, input.versionId], result)
      setDraft(current => current?.moduleId === input.moduleId && current.versionId === input.versionId && current.content === input.content
        ? { ...current, content: result.contentMd, savedContent: result.contentMd, checksum: result.checksum! } : current)
      if (isCurrent()) setSaveStatus('Đã lưu draft.')
      void queryClient.invalidateQueries({ queryKey: ['kb-module', tenant, input.moduleId], exact: true })
      void queryClient.invalidateQueries({ queryKey: ['kb-compare', tenant, input.moduleId] })
      return true
    } catch (error) {
      if (isCurrent() && error instanceof ApiError && [403, 404].includes(error.status)) {
        readEpoch.current++
        setDraft(null); setSaveError(null); setSaveStatus(null); setPendingAction(null)
        const queryKey = ['kb-version', tenant, input.moduleId, input.versionId]
        await queryClient.cancelQueries({ queryKey, exact: true })
        queryClient.getQueryCache().find({ queryKey, exact: true })?.setState({ data: undefined, error, status: 'error' })
        return false
      }
      if (isCurrent()) setSaveError(error instanceof ApiError && error.status === 409
        ? error.code === 'draft_conflict' ? 'Draft đã thay đổi ở nơi khác. Nội dung của bạn được giữ lại. Hãy sao chép nội dung và mở lại phiên bản trước khi lưu tiếp.'
          : 'Phiên bản đang bị khóa hoặc nhóm đã lưu trữ. Nội dung của bạn được giữ lại; hãy kiểm tra lại trạng thái.'
        : 'Không lưu được draft. Nội dung của bạn được giữ lại. Kiểm tra kết nối và thử lại.')
      if (error instanceof ApiError && error.status === 409) void preview.refetch()
      return false
    } finally { setSaving(false) }
  }
  const stay = () => { guardRequest.current++; setPendingAction(null); if (blocker.state === 'blocked') blocker.reset() }
  const continueLeaving = () => {
    const action = pendingAction
    setPendingAction(null)
    if (blocker.state === 'blocked') blocker.proceed()
    else action?.()
  }

  const showVersion = (id: string) => {
    setPublishSelection(null)
    setPublishReview(null); setReviewError(null); setReviewing(false); reviewEpoch.current++
    const next = new URLSearchParams(window.location.search)
    next.set('versionId', id); setParams(next); setTab('content')
  }
  const createDraft = async () => {
    if (archived || creatingDraft || (previewData && (!previewData.deployedAt || !previewData.checksum))) return
    const input = { moduleId: selectedModule, versionId: requestedVersion, epoch: moduleEpoch.current.value, source: previewData ? { sourceVersionId: previewData.id, expectedChecksum: previewData.checksum! } : undefined }
    setCreatingDraft(true); setCreateError(null)
    try {
      const result = await kbApi.createDraft(input.moduleId, input.source)
      await queryClient.invalidateQueries({ queryKey: ['kb-module', tenant, input.moduleId], exact: true })
      void queryClient.invalidateQueries({ queryKey: ['kb-modules', tenant] })
      const next = new URLSearchParams(window.location.search)
      if (!mounted.current || input.epoch !== moduleEpoch.current.value || next.get('moduleId') !== input.moduleId || currentSelection.current.versionId !== input.versionId) return
      next.set('versionId', result.id); setParams(next); setTab('content')
    } catch (error) {
      if (mounted.current && input.epoch === moduleEpoch.current.value && currentSelection.current.moduleId === input.moduleId && currentSelection.current.versionId === input.versionId && error instanceof ApiError && [403, 404].includes(error.status)) {
        readEpoch.current++
        setDraft(null); setSaveError(null); setSaveStatus(null); setPendingAction(null)
        const queryKey = ['kb-version', tenant, input.moduleId, input.versionId]
        await queryClient.cancelQueries({ queryKey, exact: true })
        queryClient.getQueryCache().find({ queryKey, exact: true })?.setState({ data: undefined, error, status: 'error' })
      }
      if (mounted.current && input.epoch === moduleEpoch.current.value && new URLSearchParams(window.location.search).get('moduleId') === input.moduleId && currentSelection.current.versionId === input.versionId)
        setCreateError(error instanceof ApiError && error.status === 409 ? 'Nguồn đã thay đổi hoặc đang bị khóa. Hãy làm mới và kiểm tra phiên bản trước khi tạo draft.' : 'Không tạo được draft. Kiểm tra kết nối và thử lại.')
    } finally { setCreatingDraft(false) }
  }
  useEffect(() => {
    setSelection(null)
    setUploadError(null)
    setDownloadError(null)
    setPublishSelection(null)
    setPublishReview(null); setReviewError(null); setReviewing(false); reviewEpoch.current++; deployVersion.reset()
    setSaveError(null)
    setSaveStatus(null)
    setCreateError(null)
  }, [selectedModule])

  const uploadDocument = useMutation({
    mutationFn: (input: NonNullable<typeof selection>) => kbApi.upload(input),
    onSuccess: (result, input) => {
      void queryClient.invalidateQueries({ queryKey: ['kb-modules', tenant] })
      void queryClient.invalidateQueries({ queryKey: ['kb-module', tenant, input.moduleId], exact: true })
      void queryClient.invalidateQueries({ queryKey: ['kb-documents', tenant, input.moduleId], exact: true })
      // The user can select another group before this upload response arrives.
      const next = new URLSearchParams(window.location.search)
      if (!mounted.current || input.epoch !== moduleEpoch.current.value || next.get('moduleId') !== input.moduleId) return
      next.set('jobId', result.jobId)
      setParams(next)
      setUploadError(null)
    },
    onError: (error, input) => {
      if (mounted.current && input.epoch === moduleEpoch.current.value && new URLSearchParams(window.location.search).get('moduleId') === input.moduleId) setUploadError(documentError(error))
    },
  })

  const chooseFile = (files: FileList | null) => {
    setSelection(null)
    setUploadError(null)
    if (!files?.length || !selectedModule) return
    const file = files[0]
    if (files.length !== 1 || !/\.(txt|md|docx|xlsx|csv|pdf)$/i.test(file.name)) setUploadError('Chỉ hỗ trợ một tệp TXT, MD, DOCX, XLSX, CSV hoặc PDF.')
    else if (file.size > maxFileBytes) setUploadError('Tệp vượt quá giới hạn 10 MiB.')
    else if (file.size === 0) setUploadError('Tệp không có nội dung.')
    else setSelection({ moduleId: selectedModule, file, requestId: crypto.randomUUID(), epoch: moduleEpoch.current.value })
  }

  const downloadOriginal = async (document: KbDocument) => {
    setDownloading(document.id)
    setDownloadError(null)
    try {
      const blob = await kbApi.download(document)
      const url = URL.createObjectURL(blob)
      const link = window.document.createElement('a')
      link.href = url
      link.download = document.originalName
      link.click()
      URL.revokeObjectURL(url)
    } catch (error) {
      if (error instanceof ApiError && [403, 404].includes(error.status)) {
        const queryKey = ['kb-documents', tenant, document.moduleId]
        await queryClient.cancelQueries({ queryKey, exact: true })
        queryClient.getQueryCache().find({ queryKey, exact: true })?.setState({ data: undefined, error, status: 'error' })
      }
      if (new URLSearchParams(window.location.search).get('moduleId') === document.moduleId) setDownloadError('Không tải được bản gốc. Hãy thử lại hoặc kiểm tra quyền truy cập.')
    } finally { setDownloading(current => current === document.id ? null : current) }
  }

  const deployVersion = useMutation({
    mutationFn: (input: { moduleId: string; versionId: string; action: PublishAction; request: KbPublishRequest; epoch: number }) =>
      kbApi.publish(input.versionId, input.action, input.request),
    onSuccess: (result, input) => {
      void queryClient.invalidateQueries({ queryKey: ['kb-module', tenant, input.moduleId], exact: true })
      const next = new URLSearchParams(window.location.search)
      if (!mounted.current || input.epoch !== moduleEpoch.current.value || next.get('moduleId') !== input.moduleId) return
      next.set('jobId', result.jobId)
      setParams(next)
      setPublishSelection(null)
    },
    onError: (error, input) => {
      if (mounted.current && input.epoch === moduleEpoch.current.value && error instanceof ApiError && [403, 404].includes(error.status)) {
        setPublishSelection(null); setPublishReview(null); setDraft(null)
        const queryKey = ['kb-module', tenant, input.moduleId]
        void queryClient.cancelQueries({ queryKey, exact: true }).then(() => {
          queryClient.getQueryCache().find({ queryKey, exact: true })?.setState({ data: undefined, error, status: 'error' })
        })
      }
      if (error instanceof ApiError && error.status === 409)
        void queryClient.invalidateQueries({ queryKey: ['kb-module', tenant, input.moduleId], exact: true })
    },
  })

  const preparePublish = (versionId: string, action: PublishAction = 'deploy') => {
    if (archived) return
    guardAction(() => {
      deployVersion.reset(); setPublishReview(null); setReviewError(null); setReviewing(false); reviewEpoch.current++
      setPublishSelection({ moduleId: selectedModule, versionId, action, requestId: crypto.randomUUID(), expectedActiveVersionId: moduleDetail.activeVersionId })
    })
  }

  const confirmPublish = () => {
    if (archived || !publishSelection || publishSelection.moduleId !== selectedModule || !publishSelection.expectedChecksum) return
    const input = { ...publishSelection, expectedChecksum: publishSelection.expectedChecksum }
    deployVersion.mutate({ moduleId: input.moduleId, versionId: input.versionId, action: input.action, epoch: moduleEpoch.current.value,
      request: { requestId: input.requestId, expectedActiveVersionId: input.expectedActiveVersionId, expectedChecksum: input.expectedChecksum } })
  }

  const reviewPublish = async (versionId: string, action: PublishAction, reviewed?: KbCompare | PublishReview) => {
    const epoch = ++reviewEpoch.current
    const groupEpoch = moduleEpoch.current.value
    setReviewing(true); setReviewError(null)
    const isCurrent = () => mounted.current && epoch === reviewEpoch.current && groupEpoch === moduleEpoch.current.value
    try {
      const group = await kbApi.module(selectedModule)
      if (!isCurrent()) return
      if (!group.versions.some(version => version.id === versionId)) throw new ApiError('Version unavailable', 404, 'not_found')
      const target = await kbApi.version(versionId)
      if (!isCurrent()) return
      if (dirtyRef.current) { setReviewError('Có thay đổi chưa lưu. Hãy lưu hoặc bỏ thay đổi rồi xem lại.'); return }
      queryClient.setQueryData(['kb-module', tenant, selectedModule], group)
      queryClient.setQueryData(['kb-version', tenant, selectedModule, versionId], target)
      if (group.status === 'archived' || !target.checksum || !target.contentMd.trim() || (action === 'restore' && (!target.canRestore || !target.deployedAt))
        || (action === 'deploy' && (target.status !== 'draft' || ['queued', 'running', 'pending', 'retry_wait'].includes(target.publishState ?? '')))) {
        setReviewError('Phiên bản đang bị khóa hoặc không còn cho phép phát hành/khôi phục. Hãy kiểm tra trạng thái.'); return
      }
      const base = reviewed && ('from' in reviewed ? reviewed.from.id : reviewed.baseVersionId)
      const checksum = reviewed && ('to' in reviewed ? reviewed.to.checksum : reviewed.checksum)
      const content = reviewed && ('to' in reviewed ? reviewed.to.contentMd : reviewed.contentMd)
      setPublishSelection(null); deployVersion.reset()
      if (reviewed && base === group.activeVersionId && checksum === target.checksum && content === target.contentMd) {
        setPublishReview(null)
        setPublishSelection({ moduleId: selectedModule, versionId, action, requestId: crypto.randomUUID(), expectedActiveVersionId: group.activeVersionId,
          expectedChecksum: target.checksum, contentMd: target.contentMd, version: target.version })
      } else {
        if (reviewed) setReviewError('Bản đang dùng hoặc nội dung lại thay đổi. Hãy xem lại nội dung mới trước khi xác nhận.')
        void queryClient.invalidateQueries({ queryKey: ['kb-compare', tenant, selectedModule] })
        setPublishReview({ module: group, versionId, action, baseVersionId: group.activeVersionId, checksum: target.checksum, contentMd: target.contentMd, version: target.version, key: epoch })
      }
    } catch (error) {
      if (!isCurrent()) return
      if (error instanceof ApiError && [403, 404].includes(error.status)) {
        setPublishSelection(null); setPublishReview(null); setDraft(null)
        queryClient.getQueryCache().find({ queryKey: ['kb-module', tenant, selectedModule], exact: true })?.setState({ data: undefined, error, status: 'error' })
      } else setReviewError('Không tải được nội dung để xem lại. Kiểm tra kết nối và thử lại; chưa tạo yêu cầu mới.')
    } finally { if (isCurrent()) setReviewing(false) }
  }

  return <div className='min-w-0 space-y-4'>
    {(blocker.state === 'blocked' || pendingAction) && <UnsavedChangesDialog saving={saving} canSave={canEdit && !deployVersion.isPending} error={saveError}
      onStay={stay} onDiscard={() => { guardRequest.current++; setDraft(current => current ? { ...current, content: current.savedContent } : current); dirtyRef.current = false; continueLeaving() }}
      onSave={() => { const request = ++guardRequest.current; void saveDraft().then(saved => { if (saved && request === guardRequest.current) { dirtyRef.current = false; continueLeaving() } }) }} />}
    {jobId && <JobProgress key={jobId} jobId={jobId} onSettled={refreshModule} />}
    <div role='tablist' aria-label='Chi tiết nhóm' className='flex gap-1 border-b border-pharma-border'>
      {tabs.map((item, index) => <button key={item.key} type='button' role='tab' id={`kb-tab-${item.key}`} aria-controls={`kb-panel-${item.key}`} aria-selected={tab === item.key} tabIndex={tab === item.key ? 0 : -1}
        ref={node => { tabButtons.current[index] = node }} onClick={() => setTab(item.key)} onKeyDown={event => {
          const next = event.key === 'Home' ? 0 : event.key === 'End' ? tabs.length - 1 : event.key === 'ArrowRight' ? (index + 1) % tabs.length : event.key === 'ArrowLeft' ? (index + tabs.length - 1) % tabs.length : null
          if (next === null) return
          event.preventDefault(); setTab(tabs[next].key); tabButtons.current[next]?.focus()
        }} className={`min-h-11 border-b-2 px-4 text-sm font-medium ${tab === item.key ? 'border-pharma-primary text-pharma-primary' : 'border-transparent text-pharma-secondary'}`}>{item.label}</button>)}
    </div>
    {tab === 'content' && <div role='tabpanel' id='kb-panel-content' aria-labelledby='kb-tab-content' className='min-w-0 rounded-xl border border-pharma-border bg-white p-4'>
      {!requestedVersion && <p className='text-sm text-pharma-secondary'>Nhóm chưa có phiên bản đang dùng.</p>}
      {!archived && (!requestedVersion || !!previewData?.deployedAt) && <button type='button' disabled={creatingDraft || (!!requestedVersion && !previewData?.checksum)} onClick={() => guardAction(() => { void createDraft() })}
        className='mb-3 min-h-11 rounded-md border border-pharma-primary px-3 text-sm text-pharma-primary disabled:opacity-50'>{creatingDraft ? 'Đang tạo draft…' : requestedVersion ? 'Tạo draft từ phiên bản này' : 'Tạo draft trống'}</button>}
      {createError && <p role='alert' className='mb-3 text-sm text-red-800'>{createError}</p>}
      {requestedVersion && !knownVersion && <p role='alert' className='text-sm text-red-800'>Phiên bản không thuộc nhóm đã chọn hoặc không còn truy cập được.</p>}
      {knownVersion && <section aria-label={knownVersion.status === 'draft' ? 'Nội dung draft' : 'Nội dung phiên bản'} className='space-y-3'>
        <div className='flex flex-wrap items-center justify-between gap-2'><h4 className='font-semibold'>{requestedVersion === moduleDetail.activeVersionId ? 'Đang dùng' : knownVersion.status === 'draft' ? 'Nội dung draft' : 'Phiên bản lịch sử'} — Version {knownVersion.version}</h4><span className='rounded bg-slate-100 px-2 py-1 text-xs text-pharma-secondary'>{canEdit ? 'Draft có thể chỉnh sửa' : 'Chỉ đọc'}</span></div>
        {versionId && versionId !== moduleDetail.activeVersionId && <button type='button' onClick={() => { const next = new URLSearchParams(params); next.delete('versionId'); setParams(next) }} className='min-h-11 text-sm text-pharma-primary underline'>Xem bản đang dùng</button>}
        {preview.isPending && <p role='status' className='text-sm'>Đang tải nội dung…</p>}
        {preview.isError && <p role='alert' className='text-sm text-red-800'>{kbReadError(preview.error, 'nội dung phiên bản')}</p>}
        {previewData && <><p className='text-xs text-pharma-secondary'>Người tạo: {previewData.createdBy || 'Không rõ người tạo'} · {timestamp(previewData.createdAt)}</p>
          <p className='text-xs text-pharma-secondary'>Cập nhật: {previewData.updatedBy || 'Chưa ghi nhận người sửa'} · {timestamp(previewData.updatedAt)}</p>
          <p className='break-all text-xs'>Checksum: {currentDraft?.checksum ?? previewData.checksum ?? 'Chưa có'}</p>
          <p className='break-all text-xs'>Nguồn: {previewData.sourceVersionId ? `Version ${previewData.sourceVersionNumber ?? '?'} · ${previewData.sourceVersionId} · ${previewData.sourceChecksum ?? ''}` : 'Draft gốc'} · Bản nền: {previewData.baseVersionId ?? 'Chưa có bản phát hành'}</p>
          {canEdit || dirty ? <div className='space-y-3'>
            <label htmlFor='kb-markdown' className='block text-sm font-medium'>Nội dung Markdown</label>
            <textarea id='kb-markdown' value={currentDraft?.content ?? previewData.contentMd} readOnly={!canEdit} disabled={saving || deployVersion.isPending} rows={16}
              onChange={event => { setDraft(current => current ? { ...current, content: event.target.value } : current); setSaveError(null); setSaveStatus(null) }}
              className='w-full rounded-md border border-pharma-border p-3 font-mono text-sm read-only:bg-slate-100 disabled:opacity-70' />
            {!canEdit && <p role='status' className='text-sm text-amber-800'>Phiên bản hiện chỉ đọc. Nội dung chưa lưu của bạn được giữ lại.</p>}
            {saveError && <p role='alert' className='text-sm text-red-800'>{saveError}</p>}
            <p role='status' className='text-sm text-pharma-secondary'>{saving ? 'Đang lưu draft…' : dirty ? 'Có thay đổi chưa lưu.' : saveStatus ?? 'Nội dung đã được lưu.'}</p>
            <button type='button' disabled={!dirty || !canEdit || saving || deployVersion.isPending} onClick={() => { void saveDraft() }} className='min-h-11 rounded-md bg-pharma-primary px-4 text-sm text-white disabled:opacity-50'>Lưu draft</button>
          </div> : <pre className='max-h-[65vh] overflow-auto whitespace-pre-wrap break-words rounded-md bg-slate-50 p-3 text-sm'>{previewData.contentMd || 'Phiên bản chưa có nội dung.'}</pre>}</>}
      </section>}
    </div>}
      {tab === 'documents' && <section role='tabpanel' id='kb-panel-documents' aria-labelledby='kb-tab-documents' className='space-y-4 rounded-lg border border-pharma-border bg-white p-4'>
        {!archived && documentData && <section aria-label='Upload tài liệu' className='space-y-3'><div><h3 className='font-semibold'>Thêm tài liệu — {moduleDetail.name}</h3>
          <p className='mt-1 text-sm text-gray-700'>Tạo draft mới chứa toàn bộ tệp cho nhóm <strong>{moduleDetail.name}</strong>. Bản đang dùng được giữ nguyên. Phiên bản mới thay toàn bộ nội dung đang dùng của nhóm khi publish.</p>
        </div>
        <label className='block text-sm font-medium' htmlFor='kb-document-file'>Tệp tri thức</label>
        <input key={selectedModule} id='kb-document-file' type='file' accept='.txt,.md,.docx,.xlsx,.csv,.pdf,text/plain,text/markdown,text/csv,application/pdf,application/vnd.openxmlformats-officedocument.wordprocessingml.document,application/vnd.openxmlformats-officedocument.spreadsheetml.sheet' disabled={uploadDocument.isPending}
          onChange={event => chooseFile(event.target.files)} aria-describedby='kb-file-help' className='block w-full min-w-0 text-sm file:mr-3 file:min-h-11 file:rounded file:border file:border-gray-300 file:bg-white file:px-3' />
        <p id='kb-file-help' className='text-xs text-pharma-secondary'>Một tệp TXT, MD, DOCX, XLSX, CSV hoặc PDF, tối đa 10 MiB (10.485.760 bytes). TXT/MD/CSV dùng UTF-8. CSV dùng dấu phẩy, chấm phẩy hoặc tab nhất quán. PDF cần có văn bản ở mọi trang có nội dung; chưa hỗ trợ OCR. Bản gốc được giữ nguyên để tải lại. Với XLSX, hãy tính toán và lưu trước khi tải lên; draft dùng kết quả công thức đã lưu.</p>
        {selection?.moduleId === selectedModule && <p className='break-all text-sm'>{selection.file.name} · {selection.file.size.toLocaleString('vi-VN')} bytes</p>}
        {uploadError && <p role='alert' className='text-sm text-red-800'>{uploadError}</p>}
        <div className='flex flex-wrap gap-3'>
          <button type='button' disabled={!selection || selection.moduleId !== selectedModule || uploadDocument.isPending}
            onClick={() => { if (selection) guardAction(() => { setUploadError(null); uploadDocument.mutate(selection) }) }}
            className='min-h-11 rounded-lg bg-pharma-primary px-4 text-sm font-medium text-white hover:bg-pharma-primary disabled:bg-gray-300'>
            {uploadDocument.isPending ? 'Đang gửi tệp…' : 'Tạo draft từ tệp'}
          </button>

        </div>
        </section>}
          <button type='button' onClick={refreshModule} className='min-h-11 rounded px-3 text-sm text-pharma-primary underline'>Làm mới tài liệu</button>
        {documents.isPending && <p role='status' className='text-sm'>Đang tải tài liệu…</p>}
        {documents.isError && <p role='alert' className='text-sm text-red-800'>{kbReadError(documents.error, 'danh sách tài liệu')}</p>}
        {downloadError && <p role='alert' className='text-sm text-red-800'>{downloadError}</p>}
        {documentData?.length === 0 && <p className='text-sm text-pharma-secondary'>Nhóm chưa có tài liệu được tải lên.</p>}
        {documentData?.map(document => <article key={document.id} data-testid={`document-${document.id}`} className='min-w-0 space-y-2 rounded-lg border border-pharma-border p-3 text-sm'>
          <h4 className='break-all font-semibold'>{document.originalName} · Version {document.version}</h4>
          <p>{documentStatuses[document.status] ?? 'Đang cập nhật'} · {document.sizeBytes.toLocaleString('vi-VN')} bytes · {document.extension} · {document.contentType || 'Không rõ MIME'}</p>
          <p className='break-all text-xs'>SHA256: {document.sha256}</p>
          <p className='text-xs text-pharma-secondary'>Tải lên: {document.createdBy || 'Không rõ người tải lên'} · {timestamp(document.createdAt)}</p>
          {document.errorCode && <p className='text-red-800'>{jobErrors[document.errorCode] ?? 'Chưa tạo được draft. Liên hệ dev để kiểm tra.'}</p>}
          <div className='flex flex-wrap gap-2'>
            <button type='button' disabled={downloading === document.id} onClick={() => { void downloadOriginal(document) }} className='min-h-11 rounded border border-gray-300 px-3 disabled:opacity-50'>Tải bản gốc</button>
            <button type='button' disabled={document.status !== 'ready'} onClick={() => showVersion(document.versionId)} className='min-h-11 rounded border border-gray-300 px-3 disabled:opacity-50'>Xem draft</button>
          </div>
        </article>)}
      </section>}
      {previewUnavailable && tab !== 'content' && <p role='alert' className='text-sm text-red-800'>{kbReadError(preview.error, 'nội dung phiên bản')}</p>}
      {reviewError && <p role='alert' className='text-sm text-red-800'>{reviewError}</p>}
      {publishReview && <section ref={reviewHeading} tabIndex={-1} aria-label='Xem lại trước khi phát hành' className='min-w-0 space-y-3 rounded-lg border border-amber-300 bg-amber-50 p-4'>
        <h3 className='font-semibold'>Xem lại — {moduleDetail.name} · Version {publishReview.version}</h3>
        <p className='text-sm'>Phiên bản mới thay toàn bộ nội dung đang dùng của nhóm. Xem nội dung đã lưu trước khi mở xác nhận mới.</p>
        {publishReview.baseVersionId ? <VersionDiff key={publishReview.key} module={publishReview.module} confirmRead={guardAction} review={{ from: publishReview.baseVersionId, to: publishReview.versionId, disabled: reviewing,
          onReviewed: data => guardAction(() => { void reviewPublish(publishReview.versionId, publishReview.action, data) }) }} />
          : <><p>Chưa phát hành — xem toàn bộ nội dung trước lần phát hành đầu tiên.</p><pre className='max-h-96 overflow-auto whitespace-pre-wrap break-words rounded bg-white p-3 text-sm'>{publishReview.contentMd}</pre>
            <button type='button' disabled={reviewing} onClick={() => guardAction(() => { void reviewPublish(publishReview.versionId, publishReview.action, publishReview) })} className='min-h-11 rounded bg-pharma-primary px-4 text-sm text-white disabled:opacity-50'>Đã xem, mở xác nhận mới</button></>}
        <button type='button' disabled={reviewing} onClick={() => { reviewEpoch.current++; setPublishReview(null); setReviewError(null); setReviewing(false) }} className='min-h-11 rounded border border-gray-400 px-3 text-sm'>Đóng xem lại</button>
      </section>}
      {publishSelection?.moduleId === selectedModule && moduleDetail && <section ref={publishConfirmation} tabIndex={-1} aria-label={confirmationName} className='space-y-3 rounded-lg border border-amber-300 bg-amber-50 p-4 text-sm'>
        <h3 className='font-semibold'>{restoring ? 'Khôi phục' : 'Phát hành'} toàn bộ nhóm — {moduleDetail.name}</h3>
        <p>Phiên bản mới thay toàn bộ nội dung đang dùng của nhóm. Bản đang dùng chỉ đổi sau khi kiểm tra và lưu thành công.</p>
        <p>Version {publishSelection.version ?? '…'} · Bản đang dùng lúc xác nhận: {moduleDetail.versions.find(v => v.id === publishSelection.expectedActiveVersionId)?.version ?? 'Chưa phát hành'}</p>
        <p className='break-all text-xs'>Mã bản đang dùng: {publishSelection.expectedActiveVersionId ?? 'Không có'}</p>
        {preview.isPending && <p role='status'>Đang tải nội dung…</p>}
        {preview.isError && <p role='alert'>Không tải được nội dung. Hãy mở lại phiên bản để thử lại.</p>}
        {publishSelection.contentMd !== undefined && <pre className='max-h-96 overflow-auto whitespace-pre-wrap break-words rounded bg-white p-3'>{publishSelection.contentMd}</pre>}
        {deployVersion.isError && <p role='alert' className='text-red-800'>{restoring && deployVersion.error instanceof ApiError && deployVersion.error.status === 409
          ? 'Bản đang dùng hoặc nội dung đã thay đổi. Phiên bản lịch sử được giữ nguyên; hãy đóng, làm mới và xem lại trước khi tạo yêu cầu mới.'
          : deployVersion.error instanceof ApiError && deployVersion.error.code && jobErrors[deployVersion.error.code]
            ? jobErrors[deployVersion.error.code] : `Chưa xác nhận ${restoring ? 'khôi phục' : 'phát hành'}. Thử lại giữ nguyên yêu cầu để đối chiếu kết quả.`}</p>}
        <div className='flex flex-wrap gap-3'>
          <button type='button' disabled={archived || deployVersion.isPending || reviewing || !publishSelection.expectedChecksum || !publishSelection.contentMd?.trim() || previewUnavailable || (deployVersion.error instanceof ApiError && deployVersion.error.status === 409)}
            onClick={() => guardAction(confirmPublish)} className='min-h-11 rounded-lg bg-pharma-primary px-4 font-medium text-white disabled:bg-gray-400'>
            {deployVersion.isPending ? 'Đang gửi yêu cầu…' : confirmationName}
          </button>
          {deployVersion.error instanceof ApiError && deployVersion.error.status === 409 && <button type='button' disabled={reviewing} onClick={() => guardAction(() => { void reviewPublish(publishSelection.versionId, publishSelection.action) })} className='min-h-11 rounded border border-pharma-primary px-3 text-pharma-primary disabled:opacity-50'>Xem lại với bản đang dùng</button>}
          <button type='button' disabled={deployVersion.isPending} onClick={() => { setPublishSelection(null); refreshModule() }} className='min-h-11 rounded border border-gray-400 px-3'>Đóng và làm mới</button>
        </div>
      </section>}

      {tab === 'versions' && (
        <div role='tabpanel' id='kb-panel-versions' aria-labelledby='kb-tab-versions' className='bg-white rounded-lg border border-pharma-border p-4'>
          <h3 className='font-semibold text-pharma-text mb-3'>Versions — {moduleDetail.name}</h3>
          {!publishReview && <VersionDiff key={selectedModule} module={moduleDetail} confirmRead={guardAction} />}
          <div className='space-y-2'>
            {moduleDetail.versions.length === 0 && <p className='text-sm text-pharma-secondary'>Nhóm chưa có phiên bản.</p>}
            {moduleDetail.versions.map(v => (
              <div key={v.id} data-testid={`kb-version-${v.id}`} className='flex flex-wrap items-center justify-between gap-3 p-3 bg-gray-50 rounded-lg'>
                <div className='flex flex-wrap items-center gap-3'>
                  <FileText size={16} className='text-gray-400' />
                  <div>
                    <span className='text-sm font-medium text-pharma-text'>Version {v.version}</span>
                    <span className={'ml-2 text-xs px-2 py-0.5 rounded-full font-medium ' +
                      (v.status === 'deployed' ? 'bg-green-100 text-green-700' : 'bg-gray-100 text-pharma-secondary')
                    }>{moduleDetail.activeVersionId === v.id ? 'Đang dùng' : v.status}</span>
                  </div>
                  <p className='break-all text-xs text-pharma-secondary'>{v.createdBy || 'Không rõ người tạo'} · {timestamp(v.createdAt)}{v.deployedAt ? ` · Phát hành: ${timestamp(v.deployedAt)}` : ''}</p>
                  {v.publishJobId && <button type='button' onClick={() => {
                    const next = new URLSearchParams(window.location.search); next.set('jobId', v.publishJobId!); setParams(next)
                  }} className='min-h-11 px-3 text-xs text-pharma-primary underline'>Xem tiến trình phát hành</button>}
                </div>
                <div className='flex flex-wrap gap-1'>
                  <button type='button' onClick={() => showVersion(v.id)} className='min-h-11 rounded-md border border-pharma-border px-3 text-xs'>Xem nội dung</button>
                  {!archived && v.canRestore && v.deployedAt && <button type='button' disabled={deployVersion.isPending || reviewing} onClick={() => ['failed', 'needs_review'].includes(v.publishState ?? '') ? guardAction(() => { void reviewPublish(v.id, 'restore') }) : preparePublish(v.id, 'restore')}
                    className='min-h-11 rounded-lg border border-green-700 px-3 py-1 text-xs text-pharma-primary hover:bg-green-50'>Khôi phục</button>}
                  {!archived && v.status === 'draft' && ['failed', 'needs_review'].includes(v.publishState ?? '') && (!v.ingestionStatus || v.ingestionStatus === 'ready') && <button type='button' disabled={deployVersion.isPending || reviewing}
                    onClick={() => guardAction(() => { void reviewPublish(v.id, 'deploy') })} className='min-h-11 rounded border border-pharma-primary px-3 text-xs text-pharma-primary disabled:opacity-50'>Xem lại để phát hành</button>}
                  {!archived && v.status === 'draft' && !['queued', 'running', 'pending', 'retry_wait', 'failed', 'needs_review'].includes(v.publishState ?? '') && (!v.ingestionStatus || v.ingestionStatus === 'ready') && (
                    <button
                      type='button' disabled={deployVersion.isPending} onClick={() => preparePublish(v.id)}
                      className='flex min-h-11 items-center gap-1 px-3 py-1 bg-pharma-primary text-white text-xs rounded-lg hover:bg-pharma-primary'
                    >
                      <ArrowUp size={12} /> Deploy
                    </button>
                  )}
                </div>
              </div>
            ))}
          </div>
        </div>
      )}
  </div>
}
