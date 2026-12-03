import { useEffect, useState } from 'react'
import { useQuery, useQueryClient } from '@tanstack/react-query'
import { ApiError } from '../../lib/apiClient'
import { kbApi, kbReadError } from '../../lib/kbApi'
import type { KbCompare, KbModuleDetail } from '../../lib/types'
import { useAuthStore } from '../../stores/authStore'

const pageSize = 200
const lineLabels = { unchanged: 'Không đổi', removed: 'Đã xóa', added: 'Đã thêm' }
const lineStyles = { unchanged: 'bg-slate-50', removed: 'bg-red-50 text-red-900', added: 'bg-green-50 text-green-900' }
const lineRange = (start: number | null, count: number) => start === null ? '—' : count > 1 ? `${start}–${start + count - 1}` : start

export default function VersionDiff({ module, confirmRead, review }: { module: KbModuleDetail; confirmRead: (action: () => void) => void;
  review?: { from: string; to: string; onReviewed: (data: KbCompare) => void; disabled: boolean } }) {
  const tenant = useAuthStore(s => s.user?.tenantId)
  const queryClient = useQueryClient()
  const [from, setFrom] = useState(review?.from ?? module.activeVersionId ?? module.versions[0]?.id ?? '')
  const [to, setTo] = useState(review?.to ?? module.versions.find(v => v.id !== module.activeVersionId)?.id ?? module.versions[0]?.id ?? '')
  const [request, setRequest] = useState<{ from: string; to: string } | null>(null)
  useEffect(() => { if (review) setRequest({ from: review.from, to: review.to }) }, [review?.from, review?.to])
  const valid = !!from && !!to && [from, to].every(id => module.versions.some(v => v.id === id))
  const selected = valid && request?.from === from && request.to === to
  const comparison = useQuery({
    queryKey: ['kb-compare', tenant, module.id, request?.from, request?.to],
    queryFn: ({ signal }) => kbApi.compare(module.id, request!.from, request!.to, signal),
    enabled: !!selected, retry: false,
  })
  const unavailable = comparison.error instanceof ApiError && [403, 404].includes(comparison.error.status)
  useEffect(() => {
    if (!unavailable) return
    const queryKey = ['kb-compare', tenant, module.id]
    void queryClient.cancelQueries({ queryKey }).then(() => {
      queryClient.getQueryCache().findAll({ queryKey }).forEach(query => query.setState({ data: undefined }))
    })
  }, [unavailable, queryClient, tenant, module.id])
  const start = (nextFrom: string, nextTo: string) => confirmRead(() => {
    setFrom(nextFrom); setTo(nextTo)
    if (request?.from === nextFrom && request.to === nextTo) void comparison.refetch()
    else setRequest({ from: nextFrom, to: nextTo })
  })
  const data = selected && !comparison.isFetching && !comparison.isError ? comparison.data : undefined

  return <section aria-label='So sánh phiên bản' className='mb-5 min-w-0 space-y-3 rounded-lg border border-pharma-border p-3'>
    <h4 className='font-semibold'>So sánh phiên bản — {module.name}</h4>
    <p className='text-sm text-pharma-secondary'>So sánh toàn bộ nội dung đã lưu. Từ là bản gốc, Đến là bản đối chiếu.</p>
    <div className='grid gap-3 sm:grid-cols-2'>
      {[{ label: 'Từ phiên bản', value: from, set: setFrom }, { label: 'Đến phiên bản', value: to, set: setTo }].map(field => <label key={field.label} className='min-w-0 text-sm font-medium'>
        {field.label}
        <select aria-label={field.label} disabled={!!review} value={field.value} onChange={e => field.set(e.target.value)} className='mt-1 min-h-11 w-full min-w-0 rounded border border-pharma-border bg-white px-2'>
          <option value=''>Chọn phiên bản</option>
          {module.versions.map(v => <option key={v.id} value={v.id}>Version {v.version} · {module.activeVersionId === v.id ? 'Đang dùng' : v.deployedAt ? 'Đã từng phát hành' : v.status}</option>)}
        </select>
      </label>)}
    </div>
    {!review && <div className='flex flex-wrap gap-2'>
      <button type='button' disabled={!valid || comparison.isFetching} onClick={() => start(from, to)} className='min-h-11 rounded bg-pharma-primary px-4 text-sm text-white disabled:opacity-50'>So sánh</button>
      <button type='button' disabled={!valid || comparison.isFetching} onClick={() => start(to, from)} className='min-h-11 rounded border border-pharma-border px-3 text-sm disabled:opacity-50'>Đảo chiều so sánh</button>
    </div>}
    {!valid && <p role='status' className='text-sm'>Chọn hai phiên bản có trong nhóm. Phiên bản bị xóa hoặc không còn trong nhóm cần được chọn lại.</p>}
    {selected && comparison.isFetching && <p role='status' className='text-sm'>Đang so sánh…</p>}
    {selected && comparison.isError && <div className='space-y-2'><p role='alert' className='text-sm text-red-800'>{kbReadError(comparison.error, 'kết quả so sánh')}</p><button type='button' onClick={() => start(from, to)} className='min-h-11 text-sm text-pharma-primary underline'>Thử lại so sánh</button></div>}
    {data && <DiffContent key={`${data.from.id}/${data.to.id}/${data.from.checksum}/${data.to.checksum}`} data={data} />}
    {review && <button type='button' disabled={!data || review.disabled} onClick={() => { if (data) review.onReviewed(data) }} className='min-h-11 rounded bg-pharma-primary px-4 text-sm text-white disabled:opacity-50'>Đã xem, mở xác nhận mới</button>}
  </section>
}

function DiffContent({ data }: { data: KbCompare }) {
  const [page, setPage] = useState(0)
  const lastPage = Math.max(0, Math.ceil(data.lines.length / pageSize) - 1)
  const currentPage = Math.min(page, lastPage)
  return <section aria-label='Kết quả so sánh' className='min-w-0 space-y-3 text-sm'>
    <p role='status' className='font-medium'>{data.hasChanges ? 'Có thay đổi' : 'Không có thay đổi'}</p>
    <div className='grid min-w-0 gap-3 sm:grid-cols-2'>
      {[{ label: 'Từ', version: data.from }, { label: 'Đến', version: data.to }].map(source => <details key={source.label} className='min-w-0 rounded border border-pharma-border p-2'>
        <summary className='cursor-pointer'>{source.label}: Version {source.version.version} · Xem toàn bộ nội dung</summary>
        <p className='mt-2 break-all text-xs'>ID: {source.version.id}</p>
        <pre className='mt-2 max-h-96 overflow-auto whitespace-pre-wrap break-words'>{source.version.contentMd || 'Nội dung trống.'}</pre>
      </details>)}
    </div>
    <p className='break-all text-xs'>Từ · Version {data.from.version} · SHA256: {data.from.checksum}</p>
    <p className='break-all text-xs'>Đến · Version {data.to.version} · SHA256: {data.to.checksum}</p>
    {data.lines.some(line => line.lineCount > 1) && <p className='text-sm text-pharma-secondary'>Nội dung nhiều dòng: các dòng liên tiếp được gộp để hiển thị. Toàn bộ nội dung vẫn được giữ trong mỗi khối và hai nguồn.</p>}
    <p className='text-xs text-pharma-secondary'>Số dòng: Từ → Đến. CRLF/LF/CR là kiểu xuống dòng cuối mỗi dòng hoặc khối; ∅ là không xuống dòng cuối.</p>
    {!data.lines.length && <p>Hai nội dung đều trống.</p>}
    <ol aria-label='Các dòng so sánh' className='min-w-0 space-y-1'>
      {data.lines.slice(currentPage * pageSize, (currentPage + 1) * pageSize).map((line, index) => <li key={index} className={`min-w-0 rounded p-2 ${lineStyles[line.kind]}`}>
        <span className='text-xs font-medium'>{lineLabels[line.kind]} · {lineRange(line.fromLine, line.lineCount)} → {lineRange(line.toLine, line.lineCount)} · {line.text.endsWith('\r\n') ? 'CRLF' : line.text.endsWith('\n') ? 'LF' : line.text.endsWith('\r') ? 'CR' : '∅'}</span>
        {line.lineCount > 1 ? <details><summary className='min-h-11 cursor-pointer py-2'>Xem toàn bộ khối ({line.lineCount} dòng)</summary><pre className='max-h-96 overflow-auto whitespace-pre-wrap break-words font-mono'>{line.text}</pre></details>
          : <pre className='whitespace-pre-wrap break-words font-mono'>{line.text}</pre>}
      </li>)}
    </ol>
    {lastPage > 0 && <div className='flex flex-wrap items-center gap-3'>
      <button type='button' disabled={currentPage === 0} onClick={() => setPage(currentPage - 1)} className='min-h-11 rounded border border-pharma-border px-3 disabled:opacity-50'>Các dòng trước</button>
      <p role='status'>Dòng {currentPage * pageSize + 1}–{Math.min((currentPage + 1) * pageSize, data.lines.length)} / {data.lines.length}</p>
      <button type='button' disabled={currentPage === lastPage} onClick={() => setPage(currentPage + 1)} className='min-h-11 rounded border border-pharma-border px-3 disabled:opacity-50'>Các dòng tiếp</button>
    </div>}
  </section>
}
