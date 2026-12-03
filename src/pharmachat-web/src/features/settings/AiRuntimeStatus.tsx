import type { ReactNode } from 'react'

interface ProviderStatus {
  provider: string; model: string; keyConfigured: boolean
  credentialSource: 'dedicated' | 'llm_shared' | 'missing'
  dimension: number | null; inputCostPerToken: number | null; outputCostPerToken: number | null
  maxInputTokens: number | null; maxOutputTokens: number | null; status: string; errors: string[]
  cachedInputCostPerToken?: number | null
}
interface HostStatus {
  status: string; configRevision: string; pricingRevision: string; llm: ProviderStatus
  embeddingProfiles: Record<string, ProviderStatus>; candidateProfileId: string | null; errors: string[]
}
export interface RuntimeResponse {
  status: string; api: HostStatus; agent: HostStatus | null; synchronized: boolean
  budget: { monthlyCapUsd: number; alertThreshold: number; monthUtc: string }
  activeGeneration: string | null; activeProfileId: string | null; jobId: string | null
  lastProviderTestStatus: string
  lastProviderTestAt?: string | null; lastProviderTestHost?: string | null; lastProviderTestTarget?: string | null
  activeDimension?: number | null; activeVectorRevision?: string | null; retrievalStatus?: string
}
const errors: Record<string, string> = {
  provider_missing: 'Chưa cấu hình provider', model_missing: 'Chưa cấu hình model', key_missing: 'Chưa cấu hình khóa',
  endpoint_invalid: 'Endpoint không hợp lệ', shared_key_target_mismatch: 'Không thể dùng chung khóa với endpoint hoặc provider khác',
  input_price_missing_or_invalid: 'Thiếu hoặc sai giá input', output_price_missing_or_invalid: 'Thiếu hoặc sai giá output',
  dimension_invalid: 'Số chiều không hợp lệ', input_limit_invalid: 'Giới hạn input không hợp lệ',
  output_limit_invalid: 'Giới hạn output không hợp lệ', llm_budget_bound_invalid: 'Chưa tính được mức dự phòng LLM hợp lệ',
  cached_input_price_invalid: 'Giá input cache không hợp lệ',
  candidate_profile_missing: 'Thiếu profile dự kiến', invalid_budget_cap: 'Hạn mức không hợp lệ',
  invalid_alert_threshold: 'Ngưỡng cảnh báo không hợp lệ', invalid_tenant_cap: 'Hạn mức tenant không hợp lệ',
}
function Fields({ rows }: { rows: [string, ReactNode][] }) {
  return <dl className='grid gap-4 sm:grid-cols-2'>{rows.map(([label, value]) => (
    <div key={label} className='min-w-0'><dt className='text-xs text-pharma-secondary'>{label}</dt>
      <dd className='mt-1 break-all text-sm font-medium'>{value}</dd></div>
  ))}</dl>
}
const price = (value: number | null) => value === null ? 'Chưa cấu hình' : `${value.toLocaleString('en-US', { maximumFractionDigits: 16 })} USD/token`
function Provider({ value, embedding }: { value: ProviderStatus; embedding: boolean }) {
  return <div className='space-y-4'>
    <Fields rows={[
      ['Provider', value.provider || 'Chưa cấu hình'], ['Model', value.model || 'Chưa cấu hình'],
      ['Khóa API', value.keyConfigured ? 'Đã cấu hình' : 'Chưa cấu hình'],
      ['Nguồn khóa', value.credentialSource === 'llm_shared' ? 'Dùng chung khóa LLM' : value.credentialSource === 'dedicated' ? 'Khóa riêng' : 'Chưa cấu hình'],
      ['Giá input', price(value.inputCostPerToken)],
      ...(embedding ? [['Số chiều', value.dimension || 'Chưa cấu hình']] as [string, ReactNode][] : [
        ['Giá output', price(value.outputCostPerToken)], ['Giới hạn input', value.maxInputTokens], ['Giới hạn output', value.maxOutputTokens],
        ['Giá input cache', price(value.cachedInputCostPerToken ?? null)],
      ] as [string, ReactNode][]),
    ]} />
    {value.errors.length > 0 && <ul className='list-inside list-disc text-sm text-amber-800'>
      {value.errors.map(error => <li key={error}>{errors[error] ?? 'Cấu hình chưa hợp lệ; liên hệ dev.'}</li>)}
    </ul>}
  </div>
}
function Host({ name, value, tab }: { name: string; value: HostStatus | null; tab: 'llm' | 'embedding' }) {
  return <article className='min-w-0 space-y-5 rounded-lg border border-pharma-border bg-white p-5'>
    <div className='flex flex-wrap items-center justify-between gap-2'>
      <h3 className='font-semibold'>{name}</h3>
      <span className={`rounded-full px-2.5 py-1 text-xs font-medium ${value?.status === 'ready' ? 'bg-pharma-tint text-pharma-pressed' : 'bg-amber-50 text-amber-800'}`}>
        {!value ? 'Không kết nối' : value.status === 'ready' ? 'Đủ cấu hình' : 'Chưa đủ cấu hình'}
      </span>
    </div>
    {!value ? <p className='text-sm text-pharma-secondary'>Chưa nhận được trạng thái Agent. Liên hệ dev kiểm tra dịch vụ và kết nối nội bộ.</p> : <>
      {tab === 'llm' ? <Provider value={value.llm} embedding={false} /> : Object.entries(value.embeddingProfiles).map(([id, profile]) => (
        <section key={id} className='space-y-3'><h4 className='break-all text-sm font-semibold'>Profile: {id}</h4><Provider value={profile} embedding /></section>
      ))}
      {value.errors.length > 0 && <ul className='list-inside list-disc text-sm text-amber-800'>{value.errors.map(error => <li key={error}>{errors[error] ?? 'Cấu hình chưa hợp lệ; liên hệ dev.'}</li>)}</ul>}
      <div className='border-t border-pharma-divider pt-4'><Fields rows={[
        ['Phiên bản cấu hình', <code className='text-xs'>{value.configRevision}</code>],
        ['Phiên bản đơn giá', <code className='text-xs'>{value.pricingRevision}</code>],
      ]} /></div>
    </>}
  </article>
}
export default function AiRuntimeStatus({ data, tab, job }: { data: RuntimeResponse; tab: 'llm' | 'embedding'; job?: ReactNode }) {
  return <>
    <div className={`rounded-lg border p-4 text-sm ${data.synchronized ? 'border-emerald-100 bg-white' : 'border-amber-200 bg-amber-50 text-amber-900'}`}>
      <p className='font-medium'>{!data.agent ? 'Agent chưa sẵn sàng' : data.synchronized ? 'API và Agent cùng phiên bản cấu hình, đơn giá' : 'API và Agent khác phiên bản cấu hình hoặc đơn giá'}</p>
      <p className='mt-1 text-xs'>{data.lastProviderTestStatus === 'succeeded' && data.lastProviderTestAt
        ? `Kiểm tra thành công gần nhất: ${data.lastProviderTestHost?.toUpperCase()} · ${data.lastProviderTestTarget} · ${new Date(data.lastProviderTestAt).toLocaleString('vi-VN')}. Kết quả phản ánh thời điểm kiểm tra.`
        : 'Đủ cấu hình chưa xác nhận khóa hợp lệ hoặc provider hoạt động. Chưa có kết quả kiểm tra provider được ghi nhận.'}</p>
    </div>
    {tab === 'llm' && <div className='grid gap-5 xl:grid-cols-2'><Host name='API' value={data.api} tab={tab} /><Host name='Agent' value={data.agent} tab={tab} /></div>}
    <article className='space-y-4 rounded-lg border border-pharma-border bg-white p-5'>
      <h3 className='font-semibold'>{tab === 'llm' ? 'Hạn mức LLM theo tháng UTC' : 'Trạng thái bộ vector'}</h3>
      {tab === 'llm' ? <>
        <Fields rows={[
          ['Tháng UTC', data.budget.monthUtc], ['Hạn mức LLM', `${data.budget.monthlyCapUsd.toLocaleString('en-US')} USD`],
          ['Ngưỡng cảnh báo', `${data.budget.alertThreshold * 100}%`],
        ]} />
        <p className='text-xs text-pharma-secondary'>Áp dụng cho LLM của công ty hiện tại; tổng chi phí AI có embedding là chỉ số riêng. Hạn mức do dev quản lý.</p>
      </> : <>
        <Fields rows={[
          ['Profile đang dùng', data.activeProfileId ?? 'Chưa có metadata generation'],
          ['Generation đang dùng', data.activeGeneration ?? 'Chưa có metadata generation'],
          ['Số chiều đang phục vụ', data.activeDimension ?? 'Chưa xác minh'],
          ['Trạng thái truy xuất', data.retrievalStatus === 'verified' ? 'Đã xác minh bộ vector' : data.retrievalStatus === 'no_hits' ? 'Chưa có nội dung đang phát hành' : 'Chưa sẵn sàng'],
          ['Profile dự kiến (API)', data.api.candidateProfileId ?? 'Chưa cấu hình'],
          ['Job chuyển generation', data.jobId ?? 'Chưa có thông tin'],
        ]} />
        <p className='text-xs text-pharma-secondary'>{data.activeGeneration
          ? 'Truy xuất sử dụng bộ vector đang phục vụ. Trong lúc cập nhật, bộ hiện tại tiếp tục được sử dụng cho đến khi bộ mới đã kiểm tra xong.'
          : 'Chưa có bộ vector đã xác minh. Dev cần khởi tạo dữ liệu trước khi truy xuất.'}</p>
      </>}
    </article>
    {tab === 'embedding' && <>{job}<div className='grid gap-5 xl:grid-cols-2'><Host name='API' value={data.api} tab={tab} /><Host name='Agent' value={data.agent} tab={tab} /></div></>}
  </>
}
