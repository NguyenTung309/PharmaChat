import type { OrderPaymentStatus, OrdersQuery } from './ordersApi'

export interface OrderFilters {
  q: string; status?: OrderPaymentStatus; fromDate: string; toDate: string; page: number; pageSize: OrdersQuery['pageSize']
}
const dayMs = 86_400_000
const vnMs = 7 * 3_600_000
const validDate = (value: string) => /^\d{4}-\d{2}-\d{2}$/.test(value) && value >= '0002-01-01' && value <= '9998-12-30'
  && Number.isFinite(Date.parse(value)) && new Date(value).toISOString().slice(0, 10) === value
export const shiftOrderDate = (value: string, days: number) => new Date(Date.parse(value) + days * dayMs).toISOString().slice(0, 10)
export const defaultOrderFilters = (now = new Date()): OrderFilters => {
  const today = new Date(now.getTime() + vnMs).toISOString().slice(0, 10)
  return { q: '', fromDate: shiftOrderDate(today, -29), toDate: today, page: 1, pageSize: 25 }
}
export function orderDateError(filters: OrderFilters): string | null {
  if (!validDate(filters.fromDate) || !validDate(filters.toDate)) return 'Ngày không hợp lệ.'
  return filters.fromDate > filters.toDate ? 'Ngày kết thúc không được trước ngày bắt đầu.' : null
}
const utcStart = (value: string) => new Date(Date.parse(value) - vnMs).toISOString()
export function orderQuery(filters: OrderFilters): OrdersQuery {
  return { ...(filters.q.trim() ? { q: filters.q.trim() } : {}), ...(filters.status ? { status: filters.status } : {}),
    from: utcStart(filters.fromDate), to: utcStart(shiftOrderDate(filters.toDate, 1)), page: filters.page, pageSize: filters.pageSize }
}
export function readOrderFilters(params: URLSearchParams, now = new Date()): OrderFilters {
  const filters = defaultOrderFilters(now)
  filters.q = (params.get('q') ?? '').trim().slice(0, 200)
  const status = params.get('status')
  if (status === 'awaiting_payment' || status === 'customer_reported_paid') filters.status = status
  const page = params.get('page') ?? '1'
  if (/^[0-9]+$/.test(page) && Number(page) > 0 && Number(page) <= 2_147_483_647) filters.page = Number(page)
  const size = params.get('pageSize')
  if (size === '10' || size === '25' || size === '50' || size === '100') filters.pageSize = Number(size) as OrderFilters['pageSize']
  const from = params.get('from'), to = params.get('to')
  const parse = (raw: string | null) => {
    if (!raw || !/^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2}(?:\.\d{1,7})?(?:Z|[+-]\d{2}:\d{2})$/.test(raw) || !validDate(raw.slice(0, 10))) return null
    const instant = Date.parse(raw)
    if (!Number.isFinite(instant)) return null
    const local = new Date(instant + vnMs).toISOString().slice(0, 10)
    return validDate(local) ? local : null
  }
  const first = parse(from), end = parse(to)
  if (first && end) { filters.fromDate = first; filters.toDate = shiftOrderDate(end, -1) }
  return filters
}
export function orderSearch(filters: OrderFilters): URLSearchParams {
  const params = new URLSearchParams()
  // Invalid dates stay editable locally; only valid dates can enter a request or URL.
  const query = orderDateError(filters) === 'Ngày không hợp lệ.' ? orderQuery(defaultOrderFilters()) : orderQuery(filters)
  Object.entries(query).forEach(([key, value]) => { if (value !== undefined) params.set(key, String(value)) })
  return params
}
