import { apiClient } from './apiClient'
import type { CartSource, MessageResponse } from './types'

export type OrderPaymentStatus = 'awaiting_payment' | 'customer_reported_paid'
export type PaymentStatus = OrderPaymentStatus
export interface OrdersQuery {
  q?: string; status?: OrderPaymentStatus; from: string; to: string; page: number; pageSize: 10 | 25 | 50 | 100
}
export type OrderExportFilter = Omit<OrdersQuery, 'page' | 'pageSize'>
export interface OrderListItem extends OrderReference {
  conversationId: string; createdAt: string; recipientName: string; phone: string; itemCount: number
  firstProduct: { name: string; quantity: number; unit: string } | null
}
export interface OrdersResponse {
  items: OrderListItem[]; total: number; page: number; pageSize: number; from: string; to: string
  summary: { totalOrders: number; awaitingPayment: number; customerReportedPaid: number; customerReportedPaidValueVnd: string }
}
export const getOrders = (query: OrdersQuery, signal?: AbortSignal) => {
  const params = new URLSearchParams()
  Object.entries(query).forEach(([key, value]) => { if (value !== undefined) params.set(key, String(value)) })
  return apiClient.get<OrdersResponse>(`/orders?${params}`, { signal })
}
export interface OrderReference { id: string; code: string; totalVnd: string; paymentStatus: PaymentStatus }
export interface OrderDetail extends OrderReference {
  conversationId: string; createdAt: string; subtotalVnd: string; feeVnd: string; discountVnd: string
  qrAvailability: 'not_integrated'; instruction: MessageResponse; replyMode: 'ai' | 'human'; modeRevision: number; disclaimer: string
  snapshot: { recipientName: string; phone: string; address: string; quotedAt: string; feePolicyJson: string
    payment: { bankName: string; bankBin: string; accountNumber: string; accountName: string; amountVnd: string; transferDescription: string } }
  items: { productCode: string; name: string; unit: string; quantity: number; priceVnd: string; lineTotalVnd: string; quotedStock: number; source: CartSource }[]
  reportedAt: string | null; reportActorId: string | null; reportActorName: string | null; reportSource: MessageResponse | null
}
export interface EvidencePage { items: MessageResponse[]; nextBeforeSequence: number | null }
export const money = (value: string) => new Intl.NumberFormat('vi-VN', { style: 'currency', currency: 'VND' }).format(BigInt(value))
export const paymentLabel = (status: PaymentStatus) => status === 'customer_reported_paid' ? 'Khách báo đã thanh toán' : 'Chờ khách thanh toán'
export const getOrder = (id: string, signal?: AbortSignal) => apiClient.get<OrderDetail>(`/orders/${id}`, { signal })
export const reportPayment = (id: string, sourceMessageId: string, expectedModeRevision: number) =>
  apiClient.post<OrderDetail>(`/orders/${id}/report-payment`, { sourceMessageId, expectedModeRevision })
