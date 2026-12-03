import { useQuery } from '@tanstack/react-query'
import { Link } from 'react-router-dom'
import { X, Brain } from 'lucide-react'
import { apiClient } from '../../lib/apiClient'
import type { ConversationDetailResponse } from '../../lib/types'
import { useAuthStore } from '../../stores/authStore'
import { paymentLabel } from '../../lib/ordersApi'

const money = (value: string) => new Intl.NumberFormat('vi-VN', { style: 'currency', currency: 'VND' }).format(BigInt(value))
const missingLabels: Record<string, string> = { recipient_name: 'Người nhận', phone: 'Số điện thoại', address: 'Địa chỉ' }
const checkLabels: Record<string, string> = { needs_customer_info: 'Cần bổ sung thông tin nhận hàng', needs_fee_policy: 'Cần kiểm tra phí và giảm giá', needs_confirmation: 'Chờ khách đồng ý giỏ và tổng mới', needs_staff_review: 'Cần nhân viên kiểm tra nguồn hoặc tồn', checkout_checked: 'Đã kiểm tra theo lần xác nhận hiện tại', needs_validation: 'Đang chờ kiểm tra' }
const checkReasons: Record<string, string> = { stock_unavailable: 'Nguồn hiện tại không đủ tồn cho số lượng khách chọn.', fee_policy_unavailable: 'Chưa có chính sách phí và giảm giá rõ ràng.', invalid_fee_policy: 'Chính sách phí có điều kiện hoặc chưa rõ ràng.', product_missing_or_duplicate: 'Nguồn sản phẩm thiếu hoặc trùng mã.', evidence_unavailable: 'Cần kiểm tra lại nguồn đang áp dụng.', quote_consent_required: 'Chờ khách nhận và đồng ý đúng giỏ đang tư vấn.', cart_revision_conflict: 'Giỏ đã thay đổi trong lúc tư vấn.' }

const labels: Record<string, string> = { condition: 'Bối cảnh khách cung cấp', symptom: 'Triệu chứng khách cung cấp', product: 'Sản phẩm quan tâm', preference: 'Yêu cầu hiện tại', conversation: 'Tóm tắt hội thoại' }

export default function CustomerMemoryPanel({ conversationId, onClose }: { conversationId: string | null; onClose?: () => void }) {
  const tenant = useAuthStore(s => s.user?.tenantId)
  const query = useQuery({ queryKey: ['conversation', conversationId, tenant],
    queryFn: ({ signal }) => apiClient.get<ConversationDetailResponse>(`/chat/conversations/${conversationId}`, { signal }), enabled: !!conversationId, retry: false })
  const detail = !query.isError && query.data?.id === conversationId ? query.data : undefined
  return <aside className='flex h-full min-h-0 w-80 max-w-full flex-col border-l border-pharma-border bg-white'>
    <div className='flex shrink-0 items-center justify-between gap-2 border-b border-pharma-border px-4 py-3'><h2 className='text-sm font-semibold'>Hồ sơ & bộ nhớ</h2>{onClose && <button type='button' aria-label='Đóng hồ sơ' onClick={onClose} className='flex size-11 items-center justify-center rounded-md text-pharma-secondary hover:bg-slate-100'><X size={18} /></button>}</div>
    <div className='min-h-0 flex-1 space-y-4 overflow-y-auto p-4'>
      {!conversationId && <p className='text-sm text-pharma-secondary'>Chọn hội thoại để xem hồ sơ.</p>}
      {query.isFetching && !detail && conversationId && <p role='status' className='text-sm text-pharma-secondary'>Đang tải hồ sơ…</p>}
      {query.isError && <p role='alert' className='text-sm text-red-700'>Không tải được hồ sơ. <button className='underline' onClick={() => void query.refetch()}>Thử lại</button></p>}
      {detail && <>
        <section aria-label='Đơn hàng' className='space-y-3 rounded-lg border border-pharma-border p-3'>
          <h3 className='text-sm font-semibold'>Đơn hàng</h3>
          {!detail.orders?.length && <p className='text-sm text-pharma-secondary'>Chưa có đơn hàng.</p>}
          {detail.orders?.map(order => <div key={order.id} className='space-y-1 text-sm'><p className='break-all font-medium'>{order.code}</p><p>{money(order.totalVnd)} · {paymentLabel(order.paymentStatus)}</p><p className='text-xs text-amber-800'>Chưa xác minh giao dịch ngân hàng</p><Link className='inline-flex min-h-11 items-center text-pharma-primary underline' to={`/orders/${order.id}`}>Mở đơn hàng</Link></div>)}
        </section>
        <section aria-label='Thông tin nhận hàng' className='space-y-2 rounded-lg border border-pharma-border p-3'>
          <h3 className='text-sm font-semibold'>Thông tin nhận hàng</h3>
          <dl className='space-y-2 text-sm'>
            <div><dt className='text-xs text-pharma-secondary'>Người nhận</dt><dd className='break-words'>{detail.cart?.recipient.name ?? 'Chưa cung cấp'}</dd></div>
            <div><dt className='text-xs text-pharma-secondary'>Số điện thoại nhận hàng</dt><dd>{detail.cart?.recipient.phone ?? 'Chưa cung cấp'}</dd></div>
            <div><dt className='text-xs text-pharma-secondary'>Địa chỉ nhận hàng</dt><dd className='whitespace-pre-wrap break-words'>{detail.cart?.recipient.address ?? 'Chưa cung cấp'}</dd></div>
          </dl>
          {!!detail.cart?.missingFields.length && <p className='text-xs text-amber-800'>Còn thiếu: {detail.cart.missingFields.map(field => missingLabels[field] ?? field).join(', ')}</p>}
        </section>
        <section aria-label='Giỏ đang tư vấn' className='space-y-3 rounded-lg border border-pharma-border p-3'>
          <h3 className='text-sm font-semibold'>Giỏ đang tư vấn</h3>
          {!detail.cart && <p className='text-sm text-pharma-secondary'>Chưa có giỏ tư vấn.</p>}
          {detail.cart && <>
            <p className='text-xs text-pharma-secondary'>Bản cập nhật {detail.cart.revision} · {checkLabels[detail.cart.checkState] ?? 'Cần kiểm tra điều kiện thanh toán'}</p>
            {detail.cart.checkReason && checkReasons[detail.cart.checkReason] && <p className='text-xs text-amber-800'>{checkReasons[detail.cart.checkReason]}</p>}
            <ul className='space-y-3'>
              {detail.cart.items.map(item => <li key={item.productCode} className='space-y-1 border-b border-pharma-border pb-3 text-sm'>
                <p className='break-words font-medium'>{item.name}</p><p className='break-words text-xs text-pharma-secondary'>{item.productCode}</p>
                <p>{item.quantity} {item.unit} × {money(item.priceVnd)}</p><p>Tạm tính: {money(item.quotedSubtotalVnd)}</p>
                <Link className='inline-flex min-h-11 items-center text-xs text-pharma-primary underline' to={`/knowledge-base?moduleId=${encodeURIComponent(item.source.moduleId)}&versionId=${encodeURIComponent(item.source.versionId)}`}>Nguồn: {item.source.moduleCode}</Link>
              </li>)}
            </ul>
            <p className='text-sm font-semibold'>Tạm tính sản phẩm: {money(detail.cart.quotedSubtotalVnd)}</p>
            {detail.cart.quotedTotalVnd != null && detail.cart.feeVnd != null && detail.cart.discountVnd != null ? <>
              <p className='text-sm'>Phí: {money(detail.cart.feeVnd)} · Giảm giá: {money(detail.cart.discountVnd)}</p>
              <p className='text-sm font-semibold'>Tổng đã kiểm tra: {money(detail.cart.quotedTotalVnd)}</p>
              {detail.cart.feePolicy && <Link className='inline-flex min-h-11 items-center text-xs text-pharma-primary underline' to={`/knowledge-base?moduleId=${encodeURIComponent(detail.cart.feePolicy.source.moduleId)}&versionId=${encodeURIComponent(detail.cart.feePolicy.source.versionId)}`}>Nguồn phí: {detail.cart.feePolicy.policyCode}</Link>}
            </> : <p className='text-xs text-pharma-secondary'>Phí và giảm giá chưa xác định; chưa có tổng thanh toán.</p>}
            {detail.cart.checkState === 'checkout_checked' && <p className='text-xs text-pharma-secondary'>Kết quả cho lần kiểm tra này; cần kiểm tra lại khi tạo đơn.</p>}
            <p className='text-xs text-pharma-secondary'>Giá và tồn theo lần kiểm tra nguồn. Tồn không giữ chỗ; giỏ tư vấn chưa phải đơn hàng.</p>
          </>}
        </section>
        <div><h3 className='break-words text-sm font-semibold'>{detail.contact.displayName}</h3><p className='mt-1 text-xs text-pharma-secondary'>{detail.pageName ?? 'Messenger'}</p><p className='mt-3 text-sm'>SĐT: {detail.contact.phone ?? 'Chưa cung cấp'}</p></div>
        <p className='rounded-md bg-pharma-memory p-3 text-xs text-pharma-secondary'>Thông tin ghi nhận từ hội thoại, không phải kết luận khám bệnh.</p>
        {!detail.memory?.memories.length && <p className='py-4 text-center text-sm text-pharma-secondary'><Brain size={24} className='mx-auto mb-2' />Chưa có bộ nhớ hội thoại.</p>}
        {detail.memory?.memories.map((memory, index) => <section key={index} className='rounded-lg border border-pharma-border p-3'><h3 className='text-xs font-semibold text-pharma-secondary'>{labels[memory.type] ?? 'Thông tin từ hội thoại'}</h3><p className='mt-2 whitespace-pre-wrap break-words text-sm'>{memory.content}</p></section>)}
      </>}
    </div>
  </aside>
}
