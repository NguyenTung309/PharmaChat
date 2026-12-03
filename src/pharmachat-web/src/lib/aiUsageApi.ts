import { apiClient } from './apiClient'

export interface AiUsageFilters {
  fromDate: string; toDate: string; provider?: string; model?: string; purpose?: string
  kind?: string; outcome?: string; costQuality?: string; page: number; pageSize: 25 | 50
}
export interface AiUsageAmounts { knownUsd: string; estimatedUsd: string; legacyUsd: string; unknownCostCount: number }
export interface AiUsageBreakdown extends AiUsageAmounts { key: string; label: string; externalCallCount: number }
export interface AiUsageSourceLink { kind: 'conversation' | 'job'; id: string; href: string }
export interface AiUsageItem {
  attemptId: string; startedAt: string; kind: string; purpose: string | null; origin: string
  provider: string | null; model: string | null; inputTokens: number | null; outputTokens: number | null
  calculatedUsd: string | null; outcome: string; costQuality: string; sourceStatus: string
  logicalOperationId: string | null; attemptNumber: number | null; runtimeHost: string | null
  configRevision: string | null; pricingRevision: string | null; cachedInputTokens: number | null
  inputRateUsd: string | null; outputRateUsd: string | null; cachedInputRateUsd: string | null
  dispatchStartedAt: string | null; completedAt: string | null; updatedAt: string
  errorCode: string | null; legacyIsEstimated: boolean | null
  sourceLinks: AiUsageSourceLink[]
}
export interface AiUsageReport {
  currency: 'USD'; timezone: string; asOf: string
  summary: AiUsageAmounts & {
    totalRecordedUsd: string; externalCallCount: number; pricedCallCount: number; pendingCallCount: number
    legacyRowCount: number; legacyUnknownCostCount: number; inputTokens: number; outputTokens: number
    unknownTokenCallCount: number; averagePricedCallUsd: string | null
  }
  series: (AiUsageAmounts & { date: string })[]
  byPurpose: AiUsageBreakdown[]; byModel: AiUsageBreakdown[]
  filterOptions: {
    providers: { id: string; label: string }[]; models: { id: string; label: string; provider: string }[]
    purposes: { id: string; label: string }[]
  }
  budget: { scope: string; monthUtc: string; spentUsd: string; reservedUsd: string; capUsd: string; remainingUsd: string }
  items: AiUsageItem[]; total: number; page: number; pageSize: number
}

export const vietnamToday = () => new Date(Date.now() + 7 * 60 * 60 * 1000).toISOString().slice(0, 10)
export const shiftDate = (date: string, days: number) => new Date(Date.parse(date + 'T00:00:00Z') + days * 86400000).toISOString().slice(0, 10)
export const aiUsageChoices = {
  purpose: { sales_chat: 'Tư vấn bán hàng', self_learning: 'Tự học', provider_test: 'Kiểm thử provider', rag_query: 'Tìm kiếm tri thức', kb_processing: 'Xử lý tài liệu', embedding_reindex: 'Reindex embedding', legacy: 'Lịch sử cũ' },
  kind: { llm: 'LLM', embedding: 'Embedding' },
  outcome: { started: 'Đã bắt đầu', succeeded: 'Thành công', failed: 'Thất bại', unknown: 'Chưa rõ kết quả' },
  costQuality: { pending: 'Đang xử lý', usage_priced: 'Theo usage', estimated: 'Ước tính', unknown: 'Chưa rõ chi phí', legacy: 'Lịch sử cũ' },
} as const
export function dateRangeError({ fromDate, toDate }: Pick<AiUsageFilters, 'fromDate' | 'toDate'>): string | null {
  const valid = (date: string) => /^\d{4}-\d{2}-\d{2}$/.test(date) && Number.isFinite(Date.parse(date + 'T00:00:00Z'))
    && new Date(date + 'T00:00:00Z').toISOString().slice(0, 10) === date && date >= '0001-01-02' && date <= '9999-12-30'
  if (!valid(fromDate) || !valid(toDate)) return 'Ngày báo cáo không hợp lệ.'
  const days = (Date.parse(toDate + 'T00:00:00Z') - Date.parse(fromDate + 'T00:00:00Z')) / 86400000 + 1
  return days < 1 ? 'Ngày kết thúc phải bằng hoặc sau ngày bắt đầu.' : days > 366 ? 'Khoảng báo cáo tối đa 366 ngày.' : null
}
export function readAiUsageFilters(params: URLSearchParams): AiUsageFilters {
  const defaults = defaultAiUsageFilters()
  const result: AiUsageFilters = {
    fromDate: params.get('fromDate') ?? defaults.fromDate, toDate: params.get('toDate') ?? defaults.toDate,
    page: /^\d+$/.test(params.get('page') ?? '') && Number(params.get('page')) >= 1 && Number(params.get('page')) <= 2147483647 ? Number(params.get('page')) : 1,
    pageSize: params.get('pageSize') === '50' ? 50 : 25,
  }
  for (const key of ['provider', 'model'] as const) {
    const value = params.get(key)?.trim()
    if (value && value.length <= (key === 'provider' ? 128 : 256)) result[key] = value
  }
  for (const key of ['purpose', 'kind', 'outcome', 'costQuality'] as const) {
    const value = params.get(key)
    if (value && Object.hasOwn(aiUsageChoices[key], value)) result[key] = value
  }
  return result
}
export function aiUsageSearch(filters: AiUsageFilters, current?: URLSearchParams): URLSearchParams {
  const query = new URLSearchParams({ fromDate: filters.fromDate, toDate: filters.toDate, page: String(filters.page), pageSize: String(filters.pageSize) })
  for (const key of ['provider', 'model', 'purpose', 'kind', 'outcome', 'costQuality'] as const) {
    if (filters[key]) query.set(key, filters[key])
  }
  if (current?.get('jobId')) query.set('jobId', current.get('jobId')!)
  return query
}
export function defaultAiUsageFilters(): AiUsageFilters {
  const today = vietnamToday()
  return { fromDate: shiftDate(today, -29), toDate: today, page: 1, pageSize: 25 }
}
export function toApiQuery(filters: AiUsageFilters): string {
  const error = dateRangeError(filters)
  if (error) throw new RangeError(error)
  const query = new URLSearchParams({
    from: new Date(filters.fromDate + 'T00:00:00+07:00').toISOString(),
    to: new Date(shiftDate(filters.toDate, 1) + 'T00:00:00+07:00').toISOString(),
    page: String(filters.page), pageSize: String(filters.pageSize),
  })
  for (const key of ['provider', 'model', 'purpose', 'kind', 'outcome', 'costQuality'] as const) {
    if (filters[key]) query.set(key, filters[key])
  }
  return query.toString()
}
export const getAiUsageReport = (filters: AiUsageFilters, signal: AbortSignal) =>
  apiClient.get<AiUsageReport>('/ai-usage/report?' + toApiQuery(filters), { signal })

export function formatUsd(value: string | null, precision: 6 | 8 = 6): string {
  if (value === null || !/^-?\d+(\.\d+)?$/.test(value)) return '—'
  const negative = value.startsWith('-')
  const [whole, fraction = ''] = value.replace('-', '').split('.')
  const digits = fraction.padEnd(precision + 1, '0')
  const scale = 10n ** BigInt(precision)
  const minimum = '$0.' + '0'.repeat(precision - 1) + '1'
  const nonzero = /[1-9]/.test(whole + fraction)
  if (BigInt(whole) === 0n && !/[1-9]/.test(digits.slice(0, precision)) && nonzero) return negative ? `> -${minimum}` : `< ${minimum}`
  const units = BigInt(whole) * scale + BigInt(digits.slice(0, precision)) + (digits[precision] >= '5' ? 1n : 0n)
  return `${negative && units !== 0n ? '-' : ''}$${(units / scale).toLocaleString('en-US')}.${String(units % scale).padStart(precision, '0')}`
}
