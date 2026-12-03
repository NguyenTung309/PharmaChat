import { useEffect, useState } from 'react'
import { Link, useParams, useSearchParams } from 'react-router-dom'
import { useQuery, useQueryClient } from '@tanstack/react-query'
import { ApiError } from '../../lib/apiClient'
import { getOrder, money, paymentLabel } from '../../lib/ordersApi'
import { invoke, onEvent, onReconnected, startConnection } from '../../lib/signalRClient'
import { useAuthStore } from '../../stores/authStore'
import OrderPaymentReportDialog from './OrderPaymentReportDialog'
import { orderSearch, readOrderFilters } from '../../lib/orderFilters'

const deliveryLabels: Record<string, string> = { queued: 'Đang chờ gửi', pending: 'Đang chờ gửi', sending: 'Đang gửi', sent: 'Đã gửi tới Meta', retry_wait: 'Sẽ thử lại', failed: 'Gửi thất bại', delivery_unknown: 'Chưa xác định kết quả gửi', suppressed: 'Đã dừng do chuyển chế độ' }
const deliveryLabel = (status?: string) => status ? deliveryLabels[status] ?? status : 'Chưa có trạng thái'
export default function OrderDetailPage() {
  const { id = '' } = useParams()
  const [params] = useSearchParams()
  const tenant = useAuthStore(s => s.user?.tenantId)
  const cache = useQueryClient()
  const [reportOpen, setReportOpen] = useState(false)
  const [copyStatus, setCopyStatus] = useState('')
  const query = useQuery({ queryKey: ['order', id], queryFn: ({ signal }) => getOrder(id, signal), retry: false })
  const order = !query.isError && query.data?.id === id ? query.data : undefined
  const conversationId = order?.conversationId
  useEffect(() => { setReportOpen(false); setCopyStatus('') }, [id, tenant])
  useEffect(() => {
    let active = true
    const refresh = () => { if (active) { void cache.invalidateQueries({ queryKey: ['order', id] }); void cache.invalidateQueries({ queryKey: ['order-evidence', id] }) } }
    const catchUp = async () => { if (conversationId) await invoke('JoinConversation', conversationId).catch(() => {}); refresh() }
    const off = onEvent<{ conversationId: string }>('ChatChanged', event => { if (event.conversationId === conversationId) refresh() })
    const offReconnect = onReconnected(() => { void catchUp() })
    void startConnection().then(catchUp)
    return () => { active = false; off(); offReconnect(); if (conversationId) void invoke('LeaveConversation', conversationId).catch(() => {}) }
  }, [cache, id, conversationId, tenant])
  const copy = async (value: string) => { try { await navigator.clipboard.writeText(value); setCopyStatus('Đã sao chép') } catch { setCopyStatus('Không sao chép được; hãy chọn nội dung để sao chép.') } }
  return <section aria-label='Chi tiết đơn hàng' className='h-full min-h-0 min-w-0 overflow-y-auto bg-pharma-bg p-3 md:p-6'>
    <Link className='mb-3 inline-flex min-h-11 items-center text-pharma-primary underline' to={`/orders?${orderSearch(readOrderFilters(params))}`}>← Quay lại đơn hàng</Link>
    {query.isPending && <p role='status'>Đang tải đơn hàng…</p>}
    {query.isError && <div role='alert'>{query.error instanceof ApiError && query.error.status === 404 ? 'Không tìm thấy đơn hàng.' : query.error instanceof ApiError && query.error.status === 403 ? 'Bạn không có quyền xem đơn này.' : 'Không tải được đơn hàng.'} <button className='min-h-11 underline' onClick={() => void query.refetch()}>Thử lại</button></div>}
    {order && <div className='mx-auto max-w-6xl space-y-4'>
      <header className='flex flex-wrap items-start justify-between gap-3'><div className='min-w-0'><h2 className='break-all text-xl font-semibold'>{order.code}</h2><p className='mt-1 text-sm'>{new Date(order.createdAt).toLocaleString('vi-VN')}</p><p className='mt-2 font-medium text-pharma-primary'>{paymentLabel(order.paymentStatus)}</p><p className='text-sm text-amber-800'>{order.disclaimer}</p></div><Link className='inline-flex min-h-11 items-center text-pharma-primary underline' to={`/?conversationId=${order.conversationId}`}>Mở hội thoại</Link></header>
      <div className='grid gap-4 lg:grid-cols-2'>
        <div className='space-y-4'>
          <section className='rounded-xl border border-pharma-border bg-white p-4'><h3 className='font-semibold'>Khách hàng khi tạo đơn</h3><p className='mt-2 break-words'>{order.snapshot.recipientName}</p><p>{order.snapshot.phone}</p><p className='whitespace-pre-wrap break-words'>{order.snapshot.address}</p></section>
          <section className='rounded-xl border border-pharma-border bg-white p-4'><h3 className='font-semibold'>Sản phẩm</h3><ul className='divide-y'>{order.items.map(item => <li key={item.productCode} className='py-3'><p className='break-words font-medium'>{item.name}</p><p className='break-all text-sm'>{item.productCode}</p><p className='mt-1 text-sm'>{item.quantity} {item.unit} × {money(item.priceVnd)} = {money(item.lineTotalVnd)}</p><details className='mt-2 text-xs'><summary className='cursor-pointer py-2'>Nguồn đã chốt</summary><p className='break-all'>{item.source.moduleCode} · phiên bản {item.source.versionId} · chunk {item.source.chunkIndex}</p><p className='break-all'>Generation: {item.source.generationId}</p><p className='break-all'>Content: {item.source.contentHash}</p><p className='break-all'>Chunk: {item.source.chunkHash}</p><p className='break-all'>Row: {item.source.rowHash}</p><p>Tồn công bố: {item.quotedStock} · {new Date(order.snapshot.quotedAt).toLocaleString('vi-VN')}</p></details></li>)}</ul><p className='text-xs text-pharma-secondary'>Tồn theo nguồn lúc kiểm tra, không giữ chỗ hoặc quản lý kho realtime.</p></section>
          <section className='space-y-2 rounded-xl border border-pharma-border bg-white p-4'><h3 className='font-semibold'>Tổng kết</h3><p>Tạm tính: {money(order.subtotalVnd)}</p><p>Phí: {money(order.feeVnd)}</p><p>Giảm giá: {money(order.discountVnd)}</p><p className='font-semibold'>Tổng: {money(order.totalVnd)}</p></section>
        </div>
        <div className='space-y-4'>
          <section className='space-y-2 rounded-xl border border-pharma-border bg-white p-4'><h3 className='font-semibold'>Thông tin chuyển khoản</h3><p className='break-words'>{order.snapshot.payment.bankName}</p><p className='break-all'>Số tài khoản: {order.snapshot.payment.accountNumber}</p><p className='break-words'>Chủ tài khoản: {order.snapshot.payment.accountName}</p><p>Số tiền: {money(order.totalVnd)}</p><p className='break-all'>Nội dung: {order.snapshot.payment.transferDescription}</p><div className='flex flex-wrap gap-4 text-sm'><button className='min-h-11 text-pharma-primary underline' onClick={() => void copy(order.snapshot.payment.accountNumber)}>Sao chép tài khoản</button><button className='min-h-11 text-pharma-primary underline' onClick={() => void copy(order.code)}>Sao chép mã / nội dung</button></div><p role='status' className='text-sm'>{copyStatus}</p><p className='rounded bg-amber-50 p-3 text-sm text-amber-900'>QR chưa sẵn sàng. Dùng thông tin chuyển khoản đã chốt ở trên.</p></section>
          <section className='space-y-2 rounded-xl border border-pharma-border bg-white p-4'><h3 className='font-semibold'>Trạng thái gửi</h3><p>Thông tin ngân hàng: {deliveryLabel(order.instruction.deliveryStatus)}</p><p>QR: Chưa tích hợp</p>{order.instruction.deliveryStatus === 'delivery_unknown' && <p className='text-sm text-amber-800'>Kiểm tra hội thoại trên Meta trước khi gửi lại để tránh trùng tin.</p>}{order.instruction.deliveryStatus === 'failed' && <p className='text-sm text-red-700'>Kiểm tra Page và kết nối Meta.</p>}</section>
          <section className='space-y-2 rounded-xl border border-pharma-border bg-white p-4'><h3 className='font-semibold'>Khách báo đã trả</h3><p className='text-sm text-amber-800'>{order.disclaimer}</p>{order.reportSource ? <><p className='text-sm'>{order.reportedAt && new Date(order.reportedAt).toLocaleString('vi-VN')} · {order.reportActorId ? order.reportActorName ?? 'Nhân viên' : 'Dược sĩ Huyền · AI'}</p><blockquote className='whitespace-pre-wrap break-words border-l-2 border-pharma-primary pl-3 text-sm'>{order.reportSource.content}</blockquote></> : <p className='text-sm'>Chưa ghi nhận lời khách báo thanh toán.</p>}
            {order.paymentStatus === 'awaiting_payment' && (order.replyMode === 'human' ? <button className='min-h-11 rounded bg-pharma-primary px-4 py-2 text-white' onClick={() => setReportOpen(true)}>Ghi nhận khách báo đã thanh toán</button> : <p className='text-sm text-pharma-secondary'>Tiếp quản hội thoại trước khi ghi nhận lời khách.</p>)}</section>
        </div>
      </div>
      <button className='min-h-11 text-pharma-primary underline' onClick={() => void query.refetch()}>Tải lại đơn hàng</button>
      {reportOpen && <OrderPaymentReportDialog key={order.id} order={order} onClose={() => setReportOpen(false)} />}
    </div>}
  </section>
}
