import { useCallback, useEffect, useRef, useState } from 'react'
import { Link, useSearchParams } from 'react-router-dom'
import { useQuery, useQueryClient } from '@tanstack/react-query'
import { ArrowLeft, Plus, Search } from 'lucide-react'
import { ApiError } from '../../lib/apiClient'
import { isKbId, kbApi, kbReadError } from '../../lib/kbApi'
import { useAuthStore } from '../../stores/authStore'
import KnowledgeBaseWorkspace from './KnowledgeBaseWorkspace'
import KnowledgeBaseDialogs, { type GroupDialog } from './KnowledgeBaseDialogs'
import { useLeaveAction } from '../../components/LeaveActionContext'

export default function KnowledgeBasePage() {
  const tenant = useAuthStore(s => s.user?.tenantId)
  const queryClient = useQueryClient()
  const leave = useLeaveAction()
  const [params, setParams] = useSearchParams()
  const moduleId = isKbId(params.get('moduleId')) ? params.get('moduleId')! : null
  const [search, setSearch] = useState('')
  const [dialog, setDialog] = useState<GroupDialog | null>(null)
  const currentDialog = useRef(dialog)
  currentDialog.current = dialog
  const workspaceHeading = useRef<HTMLHeadingElement>(null)
  const listHeading = useRef<HTMLHeadingElement>(null)
  const modules = useQuery({ queryKey: ['kb-modules', tenant], queryFn: ({ signal }) => kbApi.modules(signal), retry: false })
  const detail = useQuery({ queryKey: ['kb-module', tenant, moduleId], queryFn: ({ signal }) => kbApi.module(moduleId!, signal), enabled: !!moduleId, retry: false })
  const modulesUnavailable = modules.isError && modules.error instanceof ApiError && [403, 404].includes(modules.error.status)
  const detailUnavailable = detail.isError && detail.error instanceof ApiError && [403, 404].includes(detail.error.status)
  const moduleData = detailUnavailable ? undefined : detail.data
  useEffect(() => {
    if (modulesUnavailable) queryClient.getQueryCache().find({ queryKey: ['kb-modules', tenant], exact: true })?.setState({ data: undefined })
    if (!detailUnavailable) return
    queryClient.getQueryCache().find({ queryKey: ['kb-module', tenant, moduleId], exact: true })?.setState({ data: undefined })
    queryClient.getQueryCache().find({ queryKey: ['kb-documents', tenant, moduleId], exact: true })?.setState({ data: undefined })
    queryClient.getQueryCache().findAll({ queryKey: ['kb-version', tenant, moduleId] }).forEach(query => query.setState({ data: undefined }))
    const comparisonKey = ['kb-compare', tenant, moduleId]
    void queryClient.cancelQueries({ queryKey: comparisonKey }).then(() => {
      queryClient.getQueryCache().findAll({ queryKey: comparisonKey }).forEach(query => query.setState({ data: undefined }))
    })
    setDialog(current => current?.module?.id === moduleId ? null : current)
  }, [modulesUnavailable, detailUnavailable, queryClient, tenant, moduleId])
  const refresh = useCallback(() => {
    void queryClient.invalidateQueries({ queryKey: ['kb-modules', tenant] })
    if (moduleId) {
      void queryClient.invalidateQueries({ queryKey: ['kb-module', tenant, moduleId], exact: true })
      void queryClient.invalidateQueries({ queryKey: ['kb-documents', tenant, moduleId], exact: true })
      void queryClient.invalidateQueries({ queryKey: ['kb-version', tenant, moduleId] })
      void queryClient.invalidateQueries({ queryKey: ['kb-compare', tenant, moduleId] })
    }
  }, [queryClient, tenant, moduleId])
  const selectModule = (id: string | null) => {
    const next = new URLSearchParams()
    if (id) next.set('moduleId', id)
    setParams(next)
  }
  useEffect(() => { setDialog(null); if (!moduleId) listHeading.current?.focus() }, [moduleId])
  useEffect(() => { if (moduleData?.id === moduleId) workspaceHeading.current?.focus() }, [moduleId, moduleData?.id])
  const filtered = modulesUnavailable ? undefined : modules.data?.filter(group => `${group.name} ${group.code}`.toLocaleLowerCase('vi').includes(search.trim().toLocaleLowerCase('vi')))

  return <div className='flex h-full min-w-0 flex-col overflow-y-auto p-3 md:p-6'>
    <div className='mb-5 flex shrink-0 flex-wrap items-center justify-between gap-3'>
      <div><h2 className='text-lg font-semibold'>Quản lý tri thức</h2><p className='text-sm text-pharma-secondary'>Tổ chức tài liệu và theo dõi phiên bản theo từng nhóm.</p></div>
      <div className='flex flex-wrap items-center gap-3'>
        <Link to='/admin?tab=self-learning' className='flex min-h-11 items-center rounded-md px-3 text-sm text-pharma-primary underline'>Tự học</Link>
        {!modulesUnavailable && <button type='button' onClick={() => leave.confirm(() => setDialog({ key: crypto.randomUUID(), kind: 'create' }))} className='flex min-h-11 items-center gap-2 rounded-md bg-pharma-primary px-4 text-sm font-medium text-white hover:bg-pharma-pressed'><Plus size={16} aria-hidden='true' />Tạo nhóm</button>}
      </div>
    </div>
    <div className='grid min-h-0 min-w-0 flex-1 gap-4 md:grid-cols-[minmax(220px,280px)_minmax(0,1fr)]'>
      <section aria-label='Danh sách nhóm' className={`min-w-0 space-y-3 ${moduleId ? 'hidden md:block' : ''}`}>
        <h3 ref={listHeading} tabIndex={-1} className='font-semibold'>Nhóm tri thức</h3>
        <label className='relative block'><span className='sr-only'>Tìm tên hoặc mã nhóm</span><Search size={16} aria-hidden='true' className='absolute left-3 top-3.5 text-pharma-secondary' /><input type='search' value={search} onChange={e => setSearch(e.target.value)} placeholder='Tìm tên hoặc mã nhóm' className='min-h-11 w-full rounded-md border border-pharma-border bg-white pl-9 pr-3 text-sm' /></label>
        <button type='button' onClick={refresh} disabled={modules.isFetching} className='min-h-11 text-sm text-pharma-primary underline disabled:opacity-50'>Làm mới nhóm</button>
        {modules.isPending && <p role='status' className='text-sm text-pharma-secondary'>Đang tải nhóm…</p>}
        {modules.isError && <p role='alert' className='text-sm text-red-800'>{kbReadError(modules.error, 'danh sách nhóm')}</p>}
        {modules.data?.length === 0 && <p className='text-sm text-pharma-secondary'>Chưa có nhóm tri thức.</p>}
        {!!modules.data?.length && filtered?.length === 0 && <p className='text-sm text-pharma-secondary'>Không có nhóm phù hợp.</p>}
        <ul className='space-y-2'>{filtered?.map(group => <li key={group.id}>
          <button type='button' data-testid={`module-${group.id}`} aria-label={`Chọn nhóm ${group.name}`} aria-pressed={moduleId === group.id} onClick={() => selectModule(group.id)}
            className={`w-full rounded-lg border p-3 text-left text-sm transition-colors ${moduleId === group.id ? 'border-pharma-primary bg-pharma-tint' : 'border-pharma-border bg-white hover:border-pharma-primary'}`}>
            <span className='block break-words font-semibold'>{group.name}</span><span className='mt-1 block break-all font-mono text-xs text-pharma-secondary'>{group.code}</span>
            <span className='mt-2 block text-xs'>{group.activeVersionId ? `Đang dùng · Version ${group.activeVersionNumber ?? 'không rõ'}` : 'Chưa phát hành'} · {group.versionCount} phiên bản</span>
            {group.status === 'archived' && <span className='mt-1 block text-xs text-pharma-secondary'>Đã lưu trữ</span>}
          </button>
        </li>)}</ul>
      </section>
      <section aria-label='Không gian nhóm' className={`min-w-0 space-y-4 ${moduleId ? '' : 'hidden md:block'}`}>
        {!moduleId && <div className='rounded-xl border border-dashed border-pharma-border bg-white p-8 text-sm text-pharma-secondary'>Chọn một nhóm để xem nội dung, tài liệu và phiên bản.</div>}
        {moduleId && <>
          <button type='button' onClick={() => selectModule(null)} className='flex min-h-11 items-center gap-2 text-sm text-pharma-primary md:hidden'><ArrowLeft size={16} aria-hidden='true' />Trở lại danh sách nhóm</button>
          {detail.isPending && <p role='status'>Đang tải nhóm…</p>}
          {detail.isError && <div className='space-y-2'><p role='alert' className='text-sm text-red-800'>{kbReadError(detail.error)}</p><button type='button' onClick={() => { void detail.refetch() }} className='min-h-11 text-sm text-pharma-primary underline'>Thử lại</button></div>}
          {moduleData && <>
            <div className='flex flex-wrap justify-between gap-3 rounded-xl border border-pharma-border bg-white p-4'>
              <div className='min-w-0'><h3 ref={workspaceHeading} tabIndex={-1} className='break-words text-lg font-semibold'>{moduleData.name}</h3><p className='break-all font-mono text-xs text-pharma-secondary'>{moduleData.code}</p><p className='mt-2 whitespace-pre-wrap break-words text-sm'>{moduleData.description || 'Chưa có mô tả.'}</p><p className='mt-2 text-xs text-pharma-secondary'>{moduleData.versionCount} phiên bản · {moduleData.activeVersionId ? `Đang dùng · Version ${moduleData.versions.find(v => v.id === moduleData.activeVersionId)?.version ?? 'không rõ'}` : 'Chưa phát hành'}</p></div>
              {moduleData.status !== 'archived' ? <div className='flex flex-wrap gap-2 self-start'>
                <button type='button' onClick={() => setDialog({ key: crypto.randomUUID(), kind: 'edit', module: moduleData })} className='min-h-11 rounded-md border border-pharma-border px-3 text-sm'>Sửa nhóm</button>
                <button type='button' onClick={() => leave.confirm(() => setDialog({ key: crypto.randomUUID(), kind: 'archive', module: moduleData }))} className='min-h-11 rounded-md border border-red-200 px-3 text-sm text-red-800'>Lưu trữ nhóm</button>
              </div> : <p className='text-sm font-medium text-pharma-secondary'>Đã lưu trữ · Chỉ xem</p>}
            </div>
            <KnowledgeBaseWorkspace module={moduleData} refreshModule={refresh} />
          </>}
        </>}
      </section>
    </div>
    {dialog && <KnowledgeBaseDialogs key={dialog.key} dialog={dialog} onClose={() => setDialog(null)} onSaved={id => {
      void queryClient.invalidateQueries({ queryKey: ['kb-modules', tenant] })
      if (dialog.module) void queryClient.invalidateQueries({ queryKey: ['kb-module', tenant, dialog.module.id], exact: true })
      if (currentDialog.current?.key !== dialog.key) return
      setDialog(null)
      if (dialog.kind === 'create' && id) selectModule(id)
      if (dialog.kind === 'archive' && new URLSearchParams(window.location.search).get('moduleId') === dialog.module?.id) selectModule(null)
    }} />}
  </div>
}
