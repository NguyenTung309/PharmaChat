import { useCallback, useEffect, useLayoutEffect, useRef, useState } from 'react'
import { useQuery, useQueryClient } from '@tanstack/react-query'
import { Link, useSearchParams } from 'react-router-dom'
import { RefreshCw } from 'lucide-react'
import { useAuthStore } from '../../stores/authStore'
import { aiUsageSearch, dateRangeError, defaultAiUsageFilters, formatUsd, getAiUsageReport, readAiUsageFilters, type AiUsageBreakdown, type AiUsageFilters, type AiUsageReport } from '../../lib/aiUsageApi'
import AiCostFilters from './AiCostFilters'
import AiUsageTable from './AiUsageTable'
import JobProgress from '../../components/JobProgress'
import { subscribeAiUsage } from '../../lib/aiUsageSubscription'
import { onConnectionStateChange, startConnection } from '../../lib/signalRClient'

function DailyChart({ series }: { series: AiUsageReport['series'] }) {
  // Floating point is only used for drawing; all money labels retain the server decimal strings.
  const heights = series.map(day => [Number(day.knownUsd), Number(day.estimatedUsd), Number(day.legacyUsd)])
  const maximum = Math.max(1e-12, ...heights.map(values => values.reduce((sum, value) => sum + value, 0)))
  const slot = 680 / Math.max(series.length, 1)
  return <>
    <p id='cost-trend-description' className='mt-2 text-xs text-pharma-secondary'>Theo usage (xanh), ước tính (nâu), lịch sử cũ (xám). Chấm vàng: có lượt chưa rõ chi phí. Số liệu đầy đủ trong bảng bên dưới.</p>
    <svg role='img' aria-label='Biểu đồ chi phí theo ngày VN' aria-describedby='cost-trend-description' tabIndex={0}
      viewBox='0 0 720 208' className='mt-3 w-full rounded focus-visible:outline-2 focus-visible:outline-pharma-primary'>
      <line x1='20' x2='700' y1='174' y2='174' stroke='#E5E7EB' />
      {series.map((day, index) => {
        const values = heights[index]
        const x = 20 + index * slot + slot * 0.15
        const width = slot * 0.7
        return <g key={day.date}>
          <title>{day.date}: theo usage {formatUsd(day.knownUsd)}, ước tính {formatUsd(day.estimatedUsd)}, lịch sử cũ {formatUsd(day.legacyUsd)}, {day.unknownCostCount} lượt chưa rõ chi phí</title>
          {values.map((value, part) => <rect key={part} x={x} width={width} height={value / maximum * 145}
            y={174 - values.slice(0, part + 1).reduce((sum, item) => sum + item, 0) / maximum * 145}
            fill={['#16805B', '#B45309', '#64748B'][part]} />)}
          {day.unknownCostCount > 0 && <circle cx={x + width / 2} cy='12' r='4' fill='#B45309' />}
        </g>
      })}
      <text x='20' y='198' fontSize='12' fill='#64748B'>{series[0]?.date}</text>
      {series.length > 1 && <text x='700' y='198' textAnchor='end' fontSize='12' fill='#64748B'>{series.at(-1)?.date}</text>}
    </svg>
  </>
}

function Breakdown({ title, rows }: { title: string; rows: AiUsageBreakdown[] }) {
  return <section aria-label={title} className='min-w-0 rounded-lg border border-pharma-border bg-white p-4'>
    <h2 className='mb-3 text-base font-semibold'>{title}</h2>
    {rows.length === 0 ? <p className='text-sm text-pharma-secondary'>Chưa có dữ liệu.</p> : <ul className='divide-y divide-slate-100'>
      {rows.map(row => <li key={row.key} className='space-y-1 py-3 text-sm'>
        <h3 className='break-words font-medium'>{row.label}</h3>
        <p className='text-pharma-secondary'>Theo usage: {formatUsd(row.knownUsd)} · Ước tính: {formatUsd(row.estimatedUsd)} · Lịch sử cũ: {formatUsd(row.legacyUsd)}</p>
        <p className='text-xs text-pharma-secondary'>{row.externalCallCount.toLocaleString('vi-VN')} lượt gọi · {row.unknownCostCount} lượt chưa rõ chi phí</p>
      </li>)}
    </ul>}
  </section>
}

export default function AiCostDashboardPage() {
  const tenantId = useAuthStore(state => state.user?.tenantId)
  const queries = useQueryClient()
  const [connected, setConnected] = useState(false)
  const [unavailable, setUnavailable] = useState<ReadonlySet<string>>(() => new Set())
  const markUnavailable = useCallback((key: string) => {
    setUnavailable(previous => previous.has(key) ? previous : new Set([...previous, key]))
    void queries.invalidateQueries({ queryKey: ['ai-usage', tenantId] })
  }, [queries, tenantId])
  const jobUnavailable = useCallback((id: string) => markUnavailable('job:' + id), [markUnavailable])
  const [params, setParams] = useSearchParams()
  const requestedJob = params.get('jobId')
  const jobId = requestedJob && /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i.test(requestedJob) ? requestedJob : null
  const jobPanel = useRef<HTMLDivElement>(null)
  useEffect(() => { if (jobId) { jobPanel.current?.focus(); jobPanel.current?.scrollIntoView({ block: 'start' }) } }, [jobId])
  const filters = readAiUsageFilters(params)
  const dateError = dateRangeError(filters)
  const search = aiUsageSearch(filters, params).toString()
  useLayoutEffect(() => { if (params.toString() !== search) setParams(search, { replace: true }) }, [params, search, setParams])
  const updateFilters = (patch: Partial<AiUsageFilters>) => {
    // Browser history updates before React renders; rapid changes must merge with that latest URL.
    const current = new URLSearchParams(window.location.search)
    setParams(aiUsageSearch({ ...readAiUsageFilters(current), ...patch }, current))
  }
  const changeFilters = (patch: Partial<AiUsageFilters>) => updateFilters({ ...patch, page: 1 })
  useEffect(() => {
    if (!tenantId) return
    const offUsage = subscribeAiUsage(queries, tenantId)
    const offState = onConnectionStateChange(state => setConnected(state === 'Connected'))
    void startConnection()
    return () => { offUsage(); offState() }
  }, [queries, tenantId])
  const report = useQuery({
    queryKey: ['ai-usage', tenantId, filters],
    queryFn: ({ signal }) => getAiUsageReport(filters, signal), enabled: !!tenantId && !dateError, retry: false,
    staleTime: 30_000, refetchOnMount: 'always', refetchOnWindowFocus: 'always', refetchOnReconnect: false,
  })
  const data = report.data
  return <div className='h-full overflow-y-auto p-3 md:p-6'>
    <div className='mx-auto max-w-7xl space-y-5'>
      <div className='flex flex-wrap items-start justify-between gap-3'>
        <div><h2 className='text-xl font-semibold'>Tổng quan chi phí AI</h2>
          <p className='mt-1 text-sm text-pharma-secondary'>Chi phí tính theo usage và đơn giá cấu hình · USD · Chưa đối soát hóa đơn nhà cung cấp.</p>
          {data && <p className='mt-2 text-xs text-pharma-secondary'>Dữ liệu lúc {new Date(data.asOf).toLocaleString('vi-VN', { timeZone: 'Asia/Ho_Chi_Minh' })} (giờ VN)</p>}
        </div>
        <button type='button' disabled={report.isFetching || !!dateError} onClick={() => void report.refetch()}
          className='flex min-h-11 items-center gap-2 rounded-md border border-pharma-border bg-white px-4 text-sm font-medium hover:bg-slate-50 disabled:opacity-60'>
          <RefreshCw size={16} aria-hidden='true' className={report.isFetching ? 'animate-spin' : ''} />Làm mới
        </button>
      </div>
      {!connected && <p role='status' className='rounded-lg border border-amber-200 bg-amber-50 p-3 text-sm text-amber-900'>Đang kết nối lại, dữ liệu có thể chưa mới. Bạn vẫn có thể bấm Làm mới.</p>}
      <AiCostFilters filters={filters} options={data?.filterOptions} onChange={changeFilters}
        onReset={() => setParams(aiUsageSearch(defaultAiUsageFilters(), params))} />
      {dateError && <p role='alert' className='rounded-lg border border-red-200 bg-red-50 p-4 text-sm text-red-800'>{dateError} Chọn lại khoảng ngày hoặc xóa bộ lọc.</p>}
      <div className='flex flex-wrap gap-4 text-sm'>
        <Link className='text-pharma-primary underline' to='/settings?tab=llm'>Trạng thái LLM</Link>
        <Link className='text-pharma-primary underline' to='/settings?tab=embedding'>Trạng thái embedding</Link>
      </div>
      {report.isPending && !dateError && <div role='status' className='animate-pulse rounded-lg border border-pharma-border bg-white p-6'>Đang tải chi phí AI…</div>}
      {report.isError && <div role='alert' className='rounded-lg border border-red-200 bg-red-50 p-4 text-sm text-red-800'>
        Không thể tải chi phí AI. {data ? 'Dữ liệu đang hiển thị có thể đã cũ. ' : ''}
        <button type='button' className='min-h-11 underline' onClick={() => void report.refetch()}>Thử lại</button>
      </div>}
      {jobId && <div ref={jobPanel} tabIndex={-1} className='space-y-2 rounded focus-visible:outline-2 focus-visible:outline-pharma-primary'>
        <button type='button' className='min-h-11 text-sm text-pharma-primary underline' onClick={() => { const next = new URLSearchParams(params); next.delete('jobId'); setParams(next) }}>Đóng công việc</button>
        <JobProgress key={jobId} jobId={jobId} onUnavailable={jobUnavailable} />
      </div>}
      {data && <>
        {data.total === 0 && <p role='status' className='rounded-lg border border-pharma-border bg-white p-4 text-sm'>Không có dữ liệu trong khoảng lọc đã chọn.</p>}
        <section aria-label='Tổng quan chi phí AI' className='grid gap-4 sm:grid-cols-2 xl:grid-cols-4'>
          <article className='rounded-lg border border-pharma-border bg-white p-4'>
            <h2 className='text-sm text-pharma-secondary'>Tổng chi phí đã ghi nhận</h2>
            <p className='my-3 break-words text-2xl font-semibold tabular-nums'>{formatUsd(data.summary.totalRecordedUsd)}</p>
            <dl className='space-y-1 text-xs text-pharma-secondary'>
              <div><dt className='inline'>Theo usage: </dt><dd className='inline tabular-nums'>{formatUsd(data.summary.knownUsd)}</dd></div>
              <div><dt className='inline'>Ước tính: </dt><dd className='inline tabular-nums'>{formatUsd(data.summary.estimatedUsd)}</dd></div>
              <div><dt className='inline'>Lịch sử cũ: </dt><dd className='inline tabular-nums'>{formatUsd(data.summary.legacyUsd)}</dd></div>
            </dl>
          </article>
          <article className='rounded-lg border border-pharma-border bg-white p-4'>
            <h2 className='text-sm text-pharma-secondary'>Lượt gọi provider thực tế</h2>
            <p className='my-3 text-2xl font-semibold tabular-nums'>{data.summary.externalCallCount.toLocaleString('vi-VN')}</p>
            <p className='text-xs text-pharma-secondary'>Chưa rõ chi phí: {data.summary.unknownCostCount} · Đang xử lý: {data.summary.pendingCallCount}</p>
            <p className='mt-2 text-xs text-pharma-secondary'>{data.summary.legacyRowCount} bản ghi cũ, {data.summary.legacyUnknownCostCount} chưa rõ tiền; không tính vào lượt gọi.</p>
          </article>
          <article className='rounded-lg border border-pharma-border bg-white p-4'>
            <h2 className='text-sm text-pharma-secondary'>Tokens đã ghi nhận</h2>
            <p className='my-3 text-sm tabular-nums'>Input: {data.summary.inputTokens.toLocaleString('vi-VN')}<br />Output: {data.summary.outputTokens.toLocaleString('vi-VN')}</p>
            <p className='text-xs text-pharma-secondary'>{data.summary.unknownTokenCallCount} lượt thiếu usage; tổng tokens có thể chưa đầy đủ.</p>
          </article>
          <article className='rounded-lg border border-pharma-border bg-white p-4'>
            <h2 className='text-sm text-pharma-secondary'>Trung bình lượt có giá</h2>
            <p className='my-3 break-words text-2xl font-semibold tabular-nums'>{formatUsd(data.summary.averagePricedCallUsd)}</p>
            <p className='text-xs text-pharma-secondary'>{data.summary.pricedCallCount} lượt có giá; không gồm lịch sử cũ, unknown hoặc dự phòng.</p>
          </article>
        </section>
        <section aria-label='Ngân sách LLM' className='rounded-lg border border-emerald-100 bg-pharma-tint p-4'>
          <h2 className='font-semibold'>Ngân sách LLM · Tháng UTC {data.budget.monthUtc}</h2>
          <p className='mt-1 text-xs text-pharma-secondary'>Chỉ xem · Phạm vi: LLM · Kỳ độc lập với bộ lọc báo cáo, không gồm embedding.</p>
          <dl className='mt-4 grid gap-4 sm:grid-cols-2 xl:grid-cols-4'>
            {([['Đã sử dụng', data.budget.spentUsd], ['Đang giữ', data.budget.reservedUsd], ['Hạn mức', data.budget.capUsd], ['Còn lại khả dụng', data.budget.remainingUsd]] as const).map(([label, value]) =>
              <div key={label}><dt className='text-xs text-pharma-secondary'>{label}</dt><dd className='mt-1 break-words font-semibold tabular-nums'>{formatUsd(value)}</dd></div>)}
          </dl>
          <p className='mt-3 text-xs text-pharma-secondary'>Khoản đang giữ không được cộng vào tổng chi phí AI đã ghi nhận.</p>
        </section>
        <section aria-label='Chi phí theo ngày VN' className='rounded-lg border border-pharma-border bg-white p-4'>
          <h2 className='font-semibold'>Chi phí theo ngày VN</h2>
          <DailyChart series={data.series} />
          <div className='mt-4 max-h-64 overflow-auto'>
            <table className='w-full text-left text-xs tabular-nums'>
              <caption className='mb-3 text-left text-pharma-secondary'>Chi phí USD và số lượt chưa rõ chi phí theo ngày (Asia/Ho_Chi_Minh)</caption>
              <thead><tr>{['Ngày', 'Theo usage', 'Ước tính', 'Lịch sử cũ', 'Chưa rõ chi phí'].map(label => <th key={label} scope='col' className='whitespace-nowrap p-2'>{label}</th>)}</tr></thead>
              <tbody>{data.series.map(day => <tr key={day.date} className='border-t border-slate-100'>
                <th scope='row' className='whitespace-nowrap p-2 font-normal'>{day.date}</th>
                <td className='p-2'>{formatUsd(day.knownUsd)}</td><td className='p-2'>{formatUsd(day.estimatedUsd)}</td>
                <td className='p-2'>{formatUsd(day.legacyUsd)}</td><td className='p-2'>{day.unknownCostCount}</td>
              </tr>)}</tbody>
            </table>
          </div>
        </section>
        <div className='grid gap-4 lg:grid-cols-2'><Breakdown title='Theo chức năng' rows={data.byPurpose} /><Breakdown title='Theo provider / model' rows={data.byModel} /></div>
        <AiUsageTable report={data} filters={filters} onPage={page => updateFilters({ page })}
          onPageSize={pageSize => changeFilters({ pageSize })} unavailable={unavailable} onUnavailable={markUnavailable} />
      </>}
    </div>
  </div>
}
