import { useEffect } from 'react'
import { useQuery, useQueryClient } from '@tanstack/react-query'
import { apiClient, ApiError } from '../lib/apiClient'
import { useAuthStore } from '../stores/authStore'
import { onEvent, onReconnected, startConnection } from '../lib/signalRClient'

interface Job {
  id: string; kind: string; status: string; attempts: number; maxAttempts: number
  progressPhase: string | null; completedCount: number; totalCount: number | null
  errorCode: string | null; nextRunAt: string
}
const active = ['pending', 'running', 'retry_wait']
const statuses: Record<string, string> = {
  pending: 'Đang chờ', running: 'Đang xử lý', retry_wait: 'Chờ thử lại', succeeded: 'Hoàn tất', failed: 'Thất bại',
  delivery_unknown: 'Chưa rõ kết quả gửi', suppressed: 'Đã dừng',
}
const phases: Record<string, string> = {
  checking_providers: 'Kiểm tra khả năng phục vụ', embedding: 'Tạo vector', verifying: 'Kiểm tra dữ liệu',
  activating: 'Chuyển bộ vector', completed: 'Đã chuyển bộ vector',
  validating: 'Kiểm tra tệp', extracting: 'Đọc nội dung tệp', saving: 'Lưu bản nháp',
}
export const jobErrors: Record<string, string> = {
  generation_profile_unavailable: 'Cấu hình chưa sẵn sàng ở cả API và Agent.',
  generation_source_changed: 'Nội dung phát hành đã thay đổi trong lúc xử lý.',
  generation_verification_failed: 'Dữ liệu vector chưa vượt qua bước kiểm tra.',
  generation_activation_conflict: 'Dữ liệu hoặc quyền xử lý đã thay đổi trước khi chuyển.',
  usage_persistence_failed: 'Chưa lưu được kết quả sử dụng AI. Cần dev kiểm tra trước khi thử lại.',
  provider_unavailable: 'Dịch vụ bên ngoài tạm thời không khả dụng.',
  publish_conflict: 'Bản đang dùng hoặc nội dung đã thay đổi. Draft được giữ nguyên; hãy đóng, làm mới và xem lại trước khi tạo yêu cầu mới.',
  publish_profile_unavailable: 'Cấu hình embedding không còn tương thích. Bản đang dùng được giữ nguyên; liên hệ dev để kiểm tra.',
  publish_verification_failed: 'Vector chưa vượt qua kiểm tra. Bản đang dùng được giữ nguyên.',
  publish_invalid_request: 'Yêu cầu phát hành không hợp lệ. Hãy làm mới và xem lại phiên bản.',
  delivery_unknown: 'Cần kiểm tra kết quả gửi trước khi gửi lại.',
  attempts_exhausted: 'Đã hết số lần xử lý cho phép.',
  document_invalid_name: 'Tên tệp không hợp lệ.',
  document_unsupported_type: 'Chỉ hỗ trợ một tệp TXT, MD, DOCX, XLSX, CSV hoặc PDF.',
  document_invalid_mime: 'Loại nội dung không phù hợp với định dạng tệp.',
  document_empty: 'Tệp không có nội dung.',
  document_invalid_encoding: 'Tệp phải dùng mã hóa UTF-8 hợp lệ.',
  document_binary: 'Tệp chứa dữ liệu nhị phân, không phải văn bản TXT/MD.',
  document_too_large: 'Tệp vượt quá giới hạn 10 MiB.',
  document_invalid_storage: 'Không truy cập được bản gốc. Liên hệ dev để kiểm tra.',
  document_storage_unavailable: 'Chưa lưu được bản gốc. Hãy thử lại cùng tệp.',
  document_missing: 'Không tìm thấy bản gốc. Liên hệ dev để kiểm tra.',
  document_corrupt: 'Bản gốc không khớp checksum. Liên hệ dev để kiểm tra.',
  document_protected: 'Tệp được mã hóa bằng mật khẩu. Hãy tải bản không mã hóa.',
  document_invalid_package: 'Tệp Office bị hỏng hoặc không khớp định dạng.',
  document_resource_limit: 'Tệp vượt giới hạn xử lý hoặc dùng cấu trúc nén chưa được hỗ trợ an toàn. Hãy xuất lại tệp đơn giản hơn.',
  document_csv_invalid: 'Tệp CSV có dấu nháy hoặc số cột không nhất quán. Hãy kiểm tra và xuất lại tệp.',
  document_csv_ambiguous: 'Không xác định được dấu phân cách CSV. Hãy dùng nhất quán dấu phẩy, chấm phẩy hoặc tab và đặt nội dung chứa dấu phân cách trong dấu nháy kép.',
  document_pdf_invalid: 'Tệp PDF bị hỏng hoặc không thể đọc đầy đủ. Hãy xuất lại tệp.',
  document_pdf_no_text: 'Tệp PDF chưa có văn bản có thể trích xuất',
  document_formula_uncached: 'Tệp XLSX có công thức chưa có kết quả lưu. Hãy tính toán và lưu lại trong Excel trước khi tải lên.',
  document_conflict: 'Yêu cầu upload không khớp tệp hoặc nhóm ban đầu. Hãy chọn lại tệp.',
}

export default function JobProgress({ jobId, onSettled, onUnavailable }: { jobId: string; onSettled?: () => void; onUnavailable?: (id: string) => void }) {
  const tenant = useAuthStore(s => s.user?.tenantId)
  const queries = useQueryClient()
  const job = useQuery({
    queryKey: ['job-progress', tenant, jobId],
    queryFn: ({ signal }) => apiClient.get<Job>(`/jobs/${encodeURIComponent(jobId)}`, { signal }),
    retry: false,
  })
  useEffect(() => {
    const refresh = () => { void queries.invalidateQueries({ queryKey: ['job-progress', tenant, jobId], exact: true }) }
    const off = onEvent<{ jobId: string }>('JobChanged', event => { if (event.jobId === jobId) refresh() })
    const offReconnect = onReconnected(refresh)
    void startConnection()
    return () => { off(); offReconnect() }
  }, [queries, tenant, jobId])
  const unavailable = job.isError && job.error instanceof ApiError && [403, 404].includes(job.error.status)
  useEffect(() => {
    if (!unavailable) return
    // Discard revoked data so a later transient failure cannot reveal the old snapshot again.
    queries.removeQueries({ queryKey: ['job-progress', tenant, jobId], exact: true })
    onUnavailable?.(jobId)
  }, [unavailable, queries, tenant, jobId, onUnavailable])
  const terminal = !unavailable && !!job.data && !active.includes(job.data.status)
  useEffect(() => { if (terminal) onSettled?.() }, [terminal, onSettled])
  return <section aria-label='Tiến trình công việc' aria-live='polite' className='space-y-2 rounded-lg border border-pharma-border bg-slate-50 p-4 text-sm'>
    <div className='flex flex-wrap items-center justify-between gap-2'><h3 className='font-semibold'>Tiến trình công việc</h3>
      <button type='button' disabled={job.isFetching} onClick={() => { void job.refetch() }} className='min-h-11 rounded px-3 text-pharma-primary underline disabled:opacity-50'>Cập nhật trạng thái</button></div>
    <p className='break-all text-xs text-pharma-secondary'>Mã công việc: {jobId}</p>
    {job.isPending && <p role='status'>Đang tải trạng thái…</p>}
    {job.isError && <p role='alert' className='text-red-800'>{unavailable ? 'Công việc không còn truy cập được.' : 'Không tải được công việc. Dữ liệu đang hiển thị có thể đã cũ. Hãy cập nhật để thử lại.'}</p>}
    {!unavailable && job.data && <>
      <p className={job.data.status === 'failed' ? 'font-semibold text-red-800' : 'font-semibold'}>{statuses[job.data.status] ?? 'Đang cập nhật'}</p>
      {job.data.progressPhase && <p>Giai đoạn: {job.data.kind === 'kb_ingestion' && job.data.progressPhase === 'completed' ? 'Đã tạo bản nháp'
        : job.data.kind === 'kb_publish' && job.data.progressPhase === 'completed' ? 'Đã phát hành toàn bộ nhóm' : (phases[job.data.progressPhase] ?? 'Đang xử lý')}</p>}
      <p>Lần xử lý: {job.data.attempts}/{job.data.maxAttempts}</p>
      {job.data.totalCount !== null && <><p>Tiến độ: {job.data.completedCount}/{job.data.totalCount}</p>
        <progress aria-label='Tiến độ xử lý' className='h-2 w-full accent-emerald-700' max={Math.max(1, job.data.totalCount)} value={job.data.completedCount} /></>}
      {job.data.status === 'retry_wait' && <p>Lần thử tiếp theo: {new Date(job.data.nextRunAt).toLocaleString('vi-VN')}</p>}
      {job.data.errorCode && <p role='alert' className='text-red-800'>{jobErrors[job.data.errorCode] ?? 'Công việc chưa hoàn tất. Liên hệ dev để kiểm tra.'}</p>}
      {job.data.kind === 'embedding_reindex' && job.data.status === 'failed' && <p>Bộ vector đang phục vụ được giữ nguyên.</p>}
      {job.data.kind === 'kb_publish' && job.data.status === 'failed' && <p>Phát hành chưa thành công. Bản đang dùng được giữ nguyên.</p>}
    </>}
  </section>
}
