import { useCallback, useEffect, useLayoutEffect, useState } from 'react'
import { Link, useSearchParams } from 'react-router-dom'
import { useQuery } from '@tanstack/react-query'
import { RefreshCw } from 'lucide-react'
import { ApiError } from '../../lib/apiClient'
import { getOrders, money, paymentLabel, type OrderPaymentStatus } from '../../lib/ordersApi'
import { defaultOrderFilters, orderDateError, orderQuery, orderSearch, readOrderFilters, type OrderFilters as Filters } from '../../lib/orderFilters'
import { useAuthStore } from '../../stores/authStore'
import OrderFilters from './OrderFilters'

const button = 'inline-flex min-h-11 items-center justify-center gap-2 rounded-md border border-pharma-border bg-white px-3 text-sm disabled:opacity-50'
export default function OrdersPage() {
  const tenant = useAuthStore(s => s.user?.tenantId)
  const [params, setParams] = useSearchParams()
  const [invalidDate, setInvalidDate] = useState(false)
  const [online, setOnline] = useState(navigator.onLine)
  const filters = readOrderFilters(params)
  const canonical = orderSearch(filters).toString()
  const dateError = invalidDate || !!orderDateError(filters)
  useLayoutEffect(() => { if (params.toString() !== canonical) setParams(canonical, { replace: true }) }, [params, canonical, setParams])
  const update = useCallback((patch: Partial<Filters>, resetPage = true, replace = false) => {
    setParams(() => orderSearch({ ...readOrderFilters(new URLSearchParams(window.location.search)), ...patch, ...(resetPage ? { page: 1 } : {}) }), { replace })
  }, [setParams])
  const changeFilters = useCallback((patch: Partial<Filters>) => update(patch), [update])
  useEffect(() => {
    const changed = () => setOnline(navigator.onLine)
    window.addEventListener('online', changed); window.addEventListener('offline', changed)
    return () => { window.removeEventListener('online', changed); window.removeEventListener('offline', changed) }
  }, [])
  const query = useQuery({ queryKey: ['orders', tenant, filters], queryFn: ({ signal }) => getOrders(orderQuery(filters), signal),
    enabled: !!tenant && !dateError, retry: false, refetchOnMount: 'always' })
  const data = !query.isError && online && !dateError ? query.data : undefined
  useEffect(() => { if (data && data.page !== filters.page) update({ page: data.page }, false, true) }, [data, filters.page, update])
  const summary = data?.summary
  const tabs: { label: string; value?: OrderPaymentStatus; count?: number }[] = [
    { label: 'Tất cả', count: summary?.totalOrders },
    { label: 'Chờ khách thanh toán', value: 'awaiting_payment', count: summary?.awaitingPayment },
    { label: 'Khách báo đã thanh toán', value: 'customer_reported_paid', count: summary?.customerReportedPaid },
  ]
  return <section aria-label='Quản lý đơn hàng' className='h-full min-h-0 min-w-0 overflow-y-auto bg-pharma-bg p-3 md:p-6'>
    <div className='mx-auto max-w-7xl space-y-4'>
      <header className='flex flex-wrap items-start justify-between gap-3'>
        <div><h2 className='text-xl font-semibold'>Quản lý đơn hàng</h2><p className='mt-1 text-sm text-pharma-secondary'>Theo dõi đơn do AI tạo và lời xác nhận thanh toán của khách</p></div>
        <button type='button' className={button} disabled={query.isFetching || dateError || !online} onClick={() => void query.refetch()}><RefreshCw size={16} aria-hidden='true' className={query.isFetching ? 'animate-spin' : ''} />Làm mới</button>
      </header>
      <OrderFilters filters={filters} onChange={changeFilters} onReset={() => { setInvalidDate(false); setParams(orderSearch(defaultOrderFilters())) }} onInvalidDate={setInvalidDate} />
      {!online && <p role='alert' className='rounded-lg bg-amber-50 p-4 text-sm text-amber-900'>Đang ngoại tuyến. Kết nối lại để tải dữ liệu đơn hàng.</p>}
      {query.isError && online && !dateError && <div role='alert' className='rounded-lg bg-red-50 p-4 text-sm text-red-800'>
        {query.error instanceof ApiError && query.error.status === 403 ? 'Bạn không có quyền xem đơn hàng.' : 'Không tải được danh sách đơn hàng.'}
        <button type='button' className='ml-2 min-h-11 underline' onClick={() => void query.refetch()}>Thử lại</button>
      </div>}
      {query.isPending && online && !dateError && <p role='status' className='rounded-lg border border-pharma-border bg-white p-6'>Đang tải đơn hàng…</p>}
      {summary && <section aria-label='Tổng quan đơn hàng' className='grid gap-3 sm:grid-cols-2 xl:grid-cols-4'>
        {[
          ['Tổng đơn đã tạo', summary.totalOrders.toLocaleString('vi-VN')],
          ['Chờ khách thanh toán', summary.awaitingPayment.toLocaleString('vi-VN')],
          ['Khách báo đã thanh toán', summary.customerReportedPaid.toLocaleString('vi-VN')],
          ['Giá trị đơn khách báo đã thanh toán', money(summary.customerReportedPaidValueVnd)],
        ].map(([label, value], index) => <article key={label} className='min-w-0 rounded-xl border border-pharma-border bg-white p-4'>
          <h3 className='text-sm text-pharma-secondary'>{label}</h3><p className='my-2 break-words text-2xl font-semibold tabular-nums'>{value}</p>
          {index === 3 && <p className='text-xs text-amber-800'>Chưa xác minh giao dịch ngân hàng</p>}
        </article>)}
      </section>}
      <div role='group' aria-label='Trạng thái thanh toán' className='flex flex-wrap gap-2'>
        {tabs.map(tab => <button type='button' key={tab.label} aria-pressed={filters.status === tab.value} onClick={() => changeFilters({ status: tab.value })}
          className={`${button} ${filters.status === tab.value ? 'border-pharma-primary bg-emerald-50 font-medium text-pharma-primary' : ''}`}>{tab.label}{tab.count !== undefined && ` (${tab.count.toLocaleString('vi-VN')})`}</button>)}
      </div>
      {data && <section aria-label='Kết quả đơn hàng' aria-busy={query.isFetching} className='min-w-0 overflow-hidden rounded-xl border border-pharma-border bg-white'>
        <p role='status' className='border-b border-pharma-border p-4 text-sm'>{data.total.toLocaleString('vi-VN')} đơn theo bộ lọc{query.isFetching ? ' · Đang làm mới…' : ''}</p>
        {data.items.length === 0 ? <p className='p-6 text-sm text-pharma-secondary'>Không có đơn hàng phù hợp. Hãy đổi hoặc xóa bộ lọc.</p> : <div className='overflow-x-auto' tabIndex={0} role='region' aria-label='Bảng đơn hàng, cuộn ngang để xem đủ cột'>
          <table className='w-full min-w-[880px] text-left text-sm'>
            <thead className='bg-slate-50 text-pharma-secondary'><tr>{['Mã đơn & thời gian', 'Khách hàng', 'Sản phẩm', 'Tổng thanh toán', 'Trạng thái', 'Thao tác'].map(label => <th scope='col' key={label} className='px-4 py-3 font-medium'>{label}</th>)}</tr></thead>
            <tbody className='divide-y divide-pharma-border'>{data.items.map(order => {
              const detail = `/orders/${order.id}?${canonical}`
              return <tr key={order.id} className='align-top'>
                <td className='max-w-60 px-4 py-3'><Link className='inline-flex min-h-11 items-center break-all font-medium text-pharma-primary underline' to={detail}>{order.code}</Link><p className='text-xs text-pharma-secondary'>{new Date(order.createdAt).toLocaleString('vi-VN', { timeZone: 'Asia/Ho_Chi_Minh' })}</p></td>
                <td className='max-w-52 px-4 py-3'><p className='break-words font-medium'>{order.recipientName}</p><p className='mt-1'>{order.phone}</p></td>
                <td className='max-w-52 px-4 py-3'>{order.firstProduct ? <><p className='break-words'>{order.firstProduct.name}</p><p className='mt-1 text-xs text-pharma-secondary'>{order.firstProduct.quantity} {order.firstProduct.unit}{order.itemCount > 1 && ` · +${order.itemCount - 1} sản phẩm`}</p></> : 'Không có sản phẩm'}</td>
                <td className='px-4 py-3'><p className='whitespace-nowrap font-medium tabular-nums'>{money(order.totalVnd)}</p><p className='mt-1 text-xs text-pharma-secondary'>Chuyển khoản ngân hàng</p></td>
                <td className='px-4 py-3'><span className={`inline-block rounded-full px-3 py-1 text-xs ${order.paymentStatus === 'customer_reported_paid' ? 'bg-emerald-50 text-emerald-800' : 'bg-amber-50 text-amber-900'}`}>{paymentLabel(order.paymentStatus)}</span></td>
                <td className='px-4 py-3'><Link className='inline-flex min-h-11 items-center text-pharma-primary underline' aria-label={`Chi tiết ${order.code}`} to={detail}>Chi tiết</Link><br /><Link className='inline-flex min-h-11 items-center whitespace-nowrap text-pharma-primary underline' aria-label={`Mở hội thoại ${order.code}`} to={`/?conversationId=${order.conversationId}`}>Mở hội thoại</Link></td>
              </tr>
            })}</tbody>
          </table>
        </div>}
        <footer className='flex flex-wrap items-center justify-between gap-3 border-t border-pharma-border p-4 text-sm'>
          <label className='flex items-center gap-2'>Số đơn mỗi trang <select aria-label='Số đơn mỗi trang' value={filters.pageSize} className='min-h-11 rounded border border-pharma-border px-2' onChange={event => changeFilters({ pageSize: Number(event.target.value) as Filters['pageSize'] })}>{[10, 25, 50, 100].map(size => <option key={size}>{size}</option>)}</select></label>
          <div className='flex items-center gap-3'><button type='button' className={button} disabled={data.page <= 1 || query.isFetching} onClick={() => update({ page: data.page - 1 }, false)}>Trước</button><span>Trang {data.page} / {Math.max(1, Math.ceil(data.total / data.pageSize))}</span><button type='button' className={button} disabled={data.page * data.pageSize >= data.total || query.isFetching} onClick={() => update({ page: data.page + 1 }, false)}>Sau</button></div>
        </footer>
      </section>}
    </div>
  </section>
}
