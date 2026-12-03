import { useCallback, useEffect, useRef } from 'react'
import { useSearchParams } from 'react-router-dom'
import { useQuery } from '@tanstack/react-query'
import { RefreshCw, LockKeyhole } from 'lucide-react'
import { apiClient } from '../../lib/apiClient'
import { useAuthStore } from '../../stores/authStore'
import AiRuntimeStatus, { type RuntimeResponse } from './AiRuntimeStatus'
import JobProgress from '../../components/JobProgress'
import BankSettings from './BankSettings'

const tabs = [{ key: 'llm', label: 'LLM' }, { key: 'embedding', label: 'Embedding' }, { key: 'bank', label: 'Ngân hàng' }] as const

export default function SettingsPage() {
  const [params, setParams] = useSearchParams()
  const tab = params.get('tab') === 'bank' ? 'bank' : params.get('tab') === 'embedding' ? 'embedding' : 'llm'
  const user = useAuthStore(s => s.user)
  const tabButtons = useRef<(HTMLButtonElement | null)[]>([])
  const { data, isPending, isFetching, isError, refetch, dataUpdatedAt } = useQuery({
    queryKey: ['ai-runtime', user?.tenantId],
    queryFn: ({ signal }) => apiClient.get<RuntimeResponse>('/settings/ai-runtime', { signal }),
    enabled: !!user && tab !== 'bank',
    staleTime: 30_000, retry: false,
  })
  useEffect(() => {
    if (!tabs.some(item => item.key === params.get('tab'))) {
      const normalized = new URLSearchParams(params)
      normalized.set('tab', 'llm')
      setParams(normalized, { replace: true })
    }
  }, [params, setParams])
  const selectTab = (key: string) => {
    const next = new URLSearchParams(params)
    next.set('tab', key)
    setParams(next)
  }
  const refreshRuntime = useCallback(() => { void refetch() }, [refetch])
  const requestedJob = params.get('jobId') ?? data?.jobId
  const jobId = requestedJob && /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i.test(requestedJob) ? requestedJob : null
  useEffect(() => {
    if (tab === 'embedding' && jobId && !params.has('jobId')) {
      const next = new URLSearchParams(params); next.set('jobId', jobId); setParams(next, { replace: true })
    }
  }, [tab, jobId, params, setParams])

  return (
    <div className='h-full overflow-y-auto p-4 md:p-6'>
      <div className='mx-auto max-w-6xl space-y-5'>
        <div className='flex flex-wrap items-start justify-between gap-3'>
          <div>
            <h2 className='text-xl font-semibold'>Cấu hình</h2>
            <p className='mt-1 text-sm text-pharma-secondary'>{tab === 'bank' ? 'Thông tin ngân hàng của doanh nghiệp' : 'Thông tin vận hành LLM và embedding'}</p>
          </div>
          {tab !== 'bank' && <button type='button' disabled={isFetching} onClick={() => { void refetch() }}
            className='flex min-h-11 items-center gap-2 rounded-md border border-pharma-border bg-white px-4 text-sm font-medium hover:bg-slate-50 disabled:opacity-60'>
            <RefreshCw size={16} className={isFetching ? 'animate-spin' : ''} aria-hidden='true' />Làm mới
          </button>}
        </div>
        {tab !== 'bank' && <div className='flex items-start gap-3 rounded-lg border border-emerald-100 bg-pharma-tint p-4 text-sm text-pharma-pressed'>
          <LockKeyhole size={18} className='mt-0.5 shrink-0' aria-hidden='true' />
          <p>Chỉ xem · Dev quản lý provider, khóa, đơn giá và ngân sách bằng cấu hình môi trường. Thay đổi cần khởi động lại dịch vụ.</p>
        </div>}
        <div role='tablist' aria-label='Cấu hình' className='flex gap-1 border-b border-pharma-border'>
          {tabs.map((item, index) => (
            <button key={item.key} type='button' role='tab' id={`tab-${item.key}`} aria-controls={`settings-panel-${item.key}`}
              aria-selected={tab === item.key} tabIndex={tab === item.key ? 0 : -1}
              ref={node => { tabButtons.current[index] = node }} onClick={() => selectTab(item.key)}
              onKeyDown={event => {
                const next = event.key === 'Home' ? 0 : event.key === 'End' ? tabs.length - 1
                  : event.key === 'ArrowRight' ? (index + 1) % tabs.length
                    : event.key === 'ArrowLeft' ? (index + tabs.length - 1) % tabs.length : null
                if (next === null) return
                event.preventDefault(); selectTab(tabs[next].key); tabButtons.current[next]?.focus()
              }}
              className={`min-h-11 border-b-2 px-5 text-sm font-medium ${tab === item.key ? 'border-pharma-primary text-pharma-primary' : 'border-transparent text-pharma-secondary hover:text-pharma-text'}`}>
              {item.label}
            </button>
          ))}
        </div>
        <section id={`settings-panel-${tab}`} role='tabpanel' aria-labelledby={`tab-${tab}`} tabIndex={0} aria-busy={tab !== 'bank' && isFetching} className='space-y-5'>
          {tab === 'bank' ? <BankSettings key={`${user?.tenantId}:${user?.id}`} /> : <>
          {isPending && <p role='status' className='p-6 text-pharma-secondary'>Đang tải trạng thái cấu hình…</p>}
          {isError && <p role='alert' className='rounded-lg border border-red-200 bg-red-50 p-4 text-sm text-red-800'>
            Không thể tải trạng thái. {data ? 'Dữ liệu đang hiển thị có thể đã cũ. ' : ''}Bấm Làm mới để thử lại.
          </p>}
          {data && <AiRuntimeStatus data={data} tab={tab} job={jobId ? <JobProgress key={jobId} jobId={jobId} onSettled={refreshRuntime} /> : undefined} />}
          </>}
        </section>
        {tab !== 'bank' && data && <p className='text-xs text-pharma-secondary'>Cập nhật lúc {new Date(dataUpdatedAt).toLocaleTimeString('vi-VN')} · Làm mới chỉ đọc trạng thái, không gọi thử provider.</p>}
      </div>
    </div>
  )
}
