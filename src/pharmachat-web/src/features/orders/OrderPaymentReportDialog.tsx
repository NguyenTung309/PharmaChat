import { useEffect, useRef, useState } from 'react'
import { useInfiniteQuery, useMutation, useQueryClient } from '@tanstack/react-query'
import { apiClient, ApiError } from '../../lib/apiClient'
import { type EvidencePage, type OrderDetail, money, reportPayment } from '../../lib/ordersApi'
import { keepDialogFocus } from '../../components/dialogFocus'

export default function OrderPaymentReportDialog({ order, onClose }: { order: OrderDetail; onClose: () => void }) {
  const dialog = useRef<HTMLDialogElement>(null)
  const [selected, setSelected] = useState<string>('')
  const cache = useQueryClient()
  const evidence = useInfiniteQuery({ queryKey: ['order-evidence', order.id], initialPageParam: null as number | null,
    queryFn: ({ pageParam, signal }) => apiClient.get<EvidencePage>(`/orders/${order.id}/payment-evidence?pageSize=25${pageParam == null ? '' : `&beforeSequence=${pageParam}`}`, { signal }),
    getNextPageParam: page => page.nextBeforeSequence ?? undefined, retry: false })
  const source = evidence.data?.pages.flatMap(page => page.items).find(message => message.id === selected)
  const mutation = useMutation({ mutationFn: () => reportPayment(order.id, selected, order.modeRevision),
    onSuccess: data => { cache.setQueryData(['order', order.id], data); void cache.invalidateQueries({ queryKey: ['notifications'] }); void cache.invalidateQueries({ queryKey: ['conversation', order.conversationId] }); onClose() },
    onError: error => { if (error instanceof ApiError && error.status === 409) void cache.invalidateQueries({ queryKey: ['order', order.id] }) } })
  useEffect(() => { const previous = document.activeElement; const node = dialog.current; node?.showModal(); return () => { node?.close(); if (previous instanceof HTMLElement && previous.isConnected) previous.focus() } }, [])
  return <dialog ref={dialog} aria-labelledby='payment-report-title' onCancel={event => { event.preventDefault(); if (!mutation.isPending) onClose() }} onKeyDown={keepDialogFocus}
    className='m-auto max-h-[90dvh] w-[calc(100%-24px)] max-w-xl overflow-y-auto rounded-xl p-5 shadow-xl backdrop:bg-black/40'>
    <h2 id='payment-report-title' className='text-lg font-semibold'>Ghi nhận khách báo đã thanh toán</h2>
    <p className='mt-2 break-all text-sm'>{order.code} · {money(order.totalVnd)}</p><p className='mt-2 text-sm text-amber-800'>{order.disclaimer}. Chỉ ghi nhận lời khách.</p>
    <fieldset className='mt-4 max-h-[40dvh] space-y-2 overflow-y-auto'><legend className='mb-2 font-medium'>Chọn tin nhắn của khách</legend>
      {evidence.isPending && <p role='status'>Đang tải tin khách…</p>}
      {evidence.data?.pages.flatMap(page => page.items).map(message => <label key={message.id} className='flex cursor-pointer gap-3 rounded border border-pharma-border p-3 text-sm'>
        <input type='radio' name='payment-source' value={message.id} checked={selected === message.id} disabled={mutation.isPending} onChange={() => { setSelected(message.id); mutation.reset() }} />
        <span className='min-w-0 whitespace-pre-wrap break-words'>{message.content}<time className='mt-1 block text-xs text-pharma-secondary'>{new Date(message.sentAt).toLocaleString('vi-VN')}</time></span>
      </label>)}
      {evidence.data?.pages[0].items.length === 0 && <p>Chưa có tin khách sau khi tạo đơn.</p>}
    </fieldset>
    {evidence.isError && <p role='alert' className='mt-3 text-red-700'>Không tải được tin khách. <button onClick={() => void evidence.refetch()} className='underline'>Thử lại</button></p>}
    {evidence.hasNextPage && <button className='mt-3 min-h-11 text-pharma-primary underline' disabled={evidence.isFetchingNextPage} onClick={() => void evidence.fetchNextPage()}>Tải tin cũ hơn</button>}
    {source && <p className='mt-3 whitespace-pre-wrap break-words rounded bg-pharma-tint p-3 text-sm'>Tin đã chọn: {source.content}</p>}
    {mutation.isError && <p role='alert' className='mt-3 text-sm text-red-700'>{mutation.error.message || 'Chưa ghi nhận được. Vui lòng thử lại.'}</p>}
    <div className='mt-5 flex flex-wrap justify-end gap-3'>
      <button className='min-h-11 rounded border px-4' disabled={mutation.isPending} onClick={onClose}>Hủy</button>
      <button className='min-h-11 rounded bg-pharma-primary px-4 text-white disabled:opacity-50' disabled={!source || mutation.isPending || order.replyMode !== 'human' || order.paymentStatus !== 'awaiting_payment'} onClick={() => mutation.mutate()}>{mutation.isPending ? 'Đang ghi nhận…' : 'Xác nhận ghi nhận'}</button>
    </div>
  </dialog>
}
