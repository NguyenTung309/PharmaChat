import { Fragment, useEffect, useRef, useState } from 'react'
import { Link, useNavigate, useSearchParams } from 'react-router-dom'
import { apiClient, ApiError } from '../../lib/apiClient'
import { aiUsageChoices, formatUsd, type AiUsageFilters, type AiUsageItem, type AiUsageReport, type AiUsageSourceLink } from '../../lib/aiUsageApi'

const usageLabel = (group: keyof typeof aiUsageChoices, value: string | null) =>
  value ? (aiUsageChoices[group] as Record<string, string>)[value] ?? 'Chưa rõ' : '—'
const usageTime = (value: string | null) => value ? new Date(value).toLocaleString('vi-VN', { timeZone: 'Asia/Ho_Chi_Minh' }) : '—'
const tokens = (value: number | null) => value === null ? '—' : value.toLocaleString('vi-VN')
const sources: Record<string, string> = { none: 'Không gắn nguồn', available: 'Có nguồn', partial: 'Một phần nguồn không còn truy cập được', unavailable: 'Nguồn không còn truy cập được' }
const reasons: Record<string, string> = {
  preflight_cancelled: 'Đã hủy trước khi gửi yêu cầu provider.', provider_error: 'Provider trả lỗi.',
  provider_timeout: 'Quá thời gian chờ provider.', provider_cancelled: 'Đã hủy trong lúc gọi provider.',
  usage_missing: 'Provider không trả usage.', usage_invalid: 'Usage nhận được không hợp lệ.',
}
function AttemptDetail({ item }: { item: AiUsageItem }) {
  const rate = (value: string | null) => value === null ? '—' : `$${value} / token`
  const fields = [
    ['Attempt ID', item.attemptId], ['Operation ID', item.logicalOperationId], ['Lần thử', item.attemptNumber],
    ['Runtime host', item.runtimeHost], ['Provider', item.provider], ['Model', item.model],
    ['Input tokens', tokens(item.inputTokens)], ['Output tokens', tokens(item.outputTokens)], ['Cached input tokens (nằm trong input)', tokens(item.cachedInputTokens)],
    ['Đơn giá input snapshot', rate(item.inputRateUsd)], ['Đơn giá output snapshot', rate(item.outputRateUsd)], ['Đơn giá cached input snapshot', rate(item.cachedInputRateUsd)],
    ['Config revision', item.configRevision], ['Pricing revision', item.pricingRevision], ['Chi phí USD', formatUsd(item.calculatedUsd, 8)],
    ['Bắt đầu (giờ VN)', usageTime(item.startedAt)], ['Bắt đầu dispatch (giờ VN)', usageTime(item.dispatchStartedAt)],
    ['Hoàn tất (giờ VN)', usageTime(item.completedAt)], ['Cập nhật (giờ VN)', usageTime(item.updatedAt)],
    ['Lý do được ghi nhận', item.errorCode && reasons[item.errorCode] ||
      (item.costQuality === 'estimated' && item.kind === 'llm' && (item.cachedInputTokens ?? 0) > 0 && item.cachedInputRateUsd === null
        ? 'Có cached tokens nhưng chưa cấu hình đơn giá cache; chi phí ước tính dùng đơn giá input chuẩn.'
        : 'Không có lý do chi tiết được ghi nhận.')],
  ]
  return <section id={'detail-' + item.attemptId} aria-label='Chi tiết attempt' className='space-y-3 rounded bg-slate-50 p-4'>
    <h3 className='font-semibold'>Chi tiết attempt</h3>
    <p>{usageLabel('outcome', item.outcome)} · {usageLabel('costQuality', item.costQuality)}{item.legacyIsEstimated === true ? ' · Bản ghi cũ có nhãn ước tính' : ''}</p>
    <dl className='grid gap-3 sm:grid-cols-2 xl:grid-cols-3'>{fields.map(([label, value]) => <div key={label} className='min-w-0'>
      <dt className='text-pharma-secondary'>{label}</dt><dd className='mt-1 break-all tabular-nums'>{value ?? '—'}</dd>
    </div>)}</dl>
  </section>
}

function SourceLinks({ item, unavailable, onUnavailable }: { item: AiUsageItem; unavailable: ReadonlySet<string>; onUnavailable: (key: string) => void }) {
  const navigate = useNavigate()
  const [params] = useSearchParams()
  const search = params.toString()
  const request = useRef<AbortController | null>(null)
  const [pending, setPending] = useState(false)
  const [failed, setFailed] = useState(false)
  useEffect(() => {
    setPending(false); setFailed(false)
    return () => { request.current?.abort(); request.current = null }
  }, [search])
  const links = item.sourceLinks.filter(link => !unavailable.has(link.kind + ':' + link.id))
  const status = links.length === item.sourceLinks.length ? item.sourceStatus : links.length ? 'partial' : 'unavailable'
  const sourceHref = (href: string) => {
    if (!href.startsWith('/ai-costs?')) return href
    const next = new URLSearchParams(params)
    const jobId = new URLSearchParams(href.slice('/ai-costs?'.length)).get('jobId')
    if (jobId) next.set('jobId', jobId)
    return '/ai-costs?' + next.toString()
  }
  const open = async (link: AiUsageSourceLink) => {
    if (request.current) return
    const controller = new AbortController()
    request.current = controller
    setPending(true); setFailed(false)
    try {
      await apiClient.get(`/${link.kind === 'conversation' ? 'chat/conversations' : 'jobs'}/${encodeURIComponent(link.id)}`, { signal: controller.signal })
      if (!controller.signal.aborted && window.location.search.slice(1) === search) navigate(sourceHref(link.href))
    } catch (error) {
      if (controller.signal.aborted) return
      if (error instanceof ApiError && [403, 404].includes(error.status)) onUnavailable(link.kind + ':' + link.id)
      else setFailed(true)
    } finally {
      if (!controller.signal.aborted) { request.current = null; setPending(false) }
    }
  }
  return <><p>{sources[status] ?? 'Chưa rõ nguồn'}</p>
    <div className='flex flex-col items-start'>{links.map(link => <Link key={link.kind + link.id} to={sourceHref(link.href)} aria-disabled={pending}
      onClick={event => { event.preventDefault(); void open(link) }} className='inline-flex min-h-11 items-center text-pharma-primary underline aria-disabled:opacity-50'>{link.kind === 'conversation' ? 'Mở hội thoại' : 'Mở công việc'}</Link>)}</div>
    {pending && <p role='status'>Đang kiểm tra nguồn…</p>}
    {failed && <p role='alert' className='text-red-800'>Chưa kiểm tra được nguồn. Bấm lại liên kết để thử lại.</p>}
  </>
}

export default function AiUsageTable({ report, filters, onPage, onPageSize, unavailable, onUnavailable }: {
  report: AiUsageReport; filters: AiUsageFilters; onPage: (page: number) => void; onPageSize: (size: 25 | 50) => void
  unavailable: ReadonlySet<string>; onUnavailable: (key: string) => void
}) {
  const [expanded, setExpanded] = useState<string | null>(null)
  const pages = Math.max(1, Math.ceil(report.total / filters.pageSize))
  return <section aria-label='Lịch sử sử dụng AI' className='min-w-0 rounded-lg border border-pharma-border bg-white p-4'>
    <h2 className='font-semibold'>Lịch sử sử dụng AI</h2>
    <p className='my-2 text-xs text-pharma-secondary'>Mới nhất trước · Giờ VN · Kết quả gọi AI độc lập với kết quả gửi tin nhắn.</p>
    {report.items.length === 0 && report.total > 0 && <p role='status' className='my-3 text-sm'>Trang này ngoài phạm vi dữ liệu. <button type='button' className='min-h-11 text-pharma-primary underline' onClick={() => onPage(pages)}>Đến trang cuối</button></p>}
    <div role='region' aria-label='Cuộn bảng lịch sử' tabIndex={0} className='max-w-full overflow-x-auto rounded focus-visible:outline-2 focus-visible:outline-pharma-primary'>
      <table className='w-full min-w-[1080px] text-left text-xs'>
        <caption className='sr-only'>Lịch sử sử dụng AI</caption>
        <thead><tr>{['Thời gian VN', 'Chức năng / loại', 'Provider / model', 'Input / output tokens', 'Chi phí USD', 'Kết quả gọi AI', 'Chất lượng chi phí', 'Nguồn'].map(label => <th key={label} scope='col' className='p-3'>{label}</th>)}</tr></thead>
        <tbody>{report.items.map(item => <Fragment key={item.attemptId}><tr id={'usage-' + item.attemptId} className='border-t border-slate-100 align-top'>
          <th scope='row' className='whitespace-nowrap p-3 font-normal'>{usageTime(item.startedAt)}<br />
            <button type='button' aria-expanded={expanded === item.attemptId} aria-controls={'detail-' + item.attemptId} onClick={() => setExpanded(expanded === item.attemptId ? null : item.attemptId)} className='min-h-11 text-pharma-primary underline'>Chi tiết</button>
          </th>
          <td className='p-3'>{usageLabel('purpose', item.origin === 'legacy' ? 'legacy' : item.purpose)}<br />{usageLabel('kind', item.kind)}</td>
          <td className='max-w-48 break-words p-3'>{item.provider ?? '—'}<br />{item.model ?? '—'}</td>
          <td className='p-3 tabular-nums'>{tokens(item.inputTokens)} / {tokens(item.outputTokens)}</td>
          <td className='whitespace-nowrap p-3 tabular-nums'>{formatUsd(item.calculatedUsd, 8)}</td>
          <td className='p-3'>{usageLabel('outcome', item.outcome)}</td>
          <td className='p-3'>{usageLabel('costQuality', item.costQuality)}</td>
          <td className='max-w-48 p-3'><SourceLinks item={item} unavailable={unavailable} onUnavailable={onUnavailable} /></td>
        </tr>{expanded === item.attemptId && <tr><td colSpan={8} className='p-2'><AttemptDetail item={item} /></td></tr>}</Fragment>)}</tbody>
      </table>
    </div>
    <div className='mt-4 flex flex-wrap items-center justify-between gap-3 text-sm'>
      <p aria-live='polite'>{report.total.toLocaleString('vi-VN')} bản ghi · Trang {filters.page}/{pages}</p>
      <label className='flex items-center gap-2'>Số dòng mỗi trang<select aria-label='Số dòng mỗi trang' value={filters.pageSize} onChange={event => onPageSize(Number(event.target.value) as 25 | 50)} className='min-h-11 rounded border border-pharma-border bg-white px-3'><option value='25'>25</option><option value='50'>50</option></select></label>
      <div className='flex gap-2'>
        <button type='button' disabled={filters.page <= 1} onClick={() => onPage(filters.page - 1)} className='min-h-11 rounded border border-pharma-border px-3 disabled:opacity-50'>Trang trước</button>
        <button type='button' disabled={filters.page >= pages} onClick={() => onPage(filters.page + 1)} className='min-h-11 rounded border border-pharma-border px-3 disabled:opacity-50'>Trang sau</button>
      </div>
    </div>
  </section>
}
