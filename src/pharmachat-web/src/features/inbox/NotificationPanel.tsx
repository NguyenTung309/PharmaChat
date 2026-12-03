import JobProgress from '../../components/JobProgress'
import { useEffect, useRef, useState } from 'react'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { Bell, X } from 'lucide-react'
import { apiClient } from '../../lib/apiClient'
import { onEvent, onReconnected, startConnection } from '../../lib/signalRClient'
import { useAuthStore } from '../../stores/authStore'
import { useNavigate } from 'react-router-dom'

interface NotificationItem {
  id: string
  title: string
  body: string
  jobId: string | null
  conversationId?: string | null
  orderId?: string | null
  createdAt: string
  isRead: boolean
}

interface NotificationPage {
  items: NotificationItem[]
  total: number
  unreadCount: number
  page: number
  pageSize: number
}

export default function NotificationPanel() {
  const navigate = useNavigate()
  const user = useAuthStore(s => s.user)
  const [open, setOpen] = useState(false)
  const [page, setPage] = useState(1)
  const [jobId, setJobId] = useState<string | null>(null)
  const trigger = useRef<HTMLButtonElement>(null)
  const queries = useQueryClient()
  const notifications = useQuery({
    queryKey: ['notifications', user?.id, page],
    queryFn: () => apiClient.get<NotificationPage>(`/notifications?page=${page}&pageSize=10`),
    enabled: !!user,
  })
  const markRead = useMutation({
    mutationFn: (id: string) => apiClient.post(`/notifications/${id}/read`, {}),
    onSuccess: () => { void queries.invalidateQueries({ queryKey: ['notifications', user?.id] }); void queries.invalidateQueries({ queryKey: ['conversations'] }) },
  })

  useEffect(() => {
    const refresh = () => {
      void queries.invalidateQueries({ queryKey: ['notifications', user?.id] })
    }
    const off = onEvent('NotificationsChanged', refresh)
    const offReconnect = onReconnected(refresh)
    void startConnection()
    return () => { off(); offReconnect() }
  }, [queries, user?.id, user?.tenantId])

  const close = () => { setOpen(false); setJobId(null); trigger.current?.focus() }

  return (
    <div className='relative'>
      <button ref={trigger} onClick={() => setOpen(!open)} aria-label='Thông báo' aria-expanded={open} aria-controls='notifications-panel'
        className='relative flex size-11 items-center justify-center rounded-md text-pharma-secondary hover:bg-slate-100'>
        <Bell size={18} />
        {!!notifications.data?.unreadCount && <span className='absolute right-0 top-0 min-w-4 rounded-full bg-red-600 px-1 text-[10px] leading-4 text-white'>{notifications.data.unreadCount}<span className='sr-only'> chưa đọc</span></span>}
      </button>
      {open && (
        <section id='notifications-panel' role='dialog' aria-label='Thông báo' onKeyDown={event => { if (event.key === 'Escape') close() }}
          className='absolute right-0 top-full z-40 mt-2 flex max-h-[calc(100dvh-88px)] w-96 max-w-[calc(100vw-24px)] flex-col overflow-hidden rounded-xl border border-gray-200 bg-white text-gray-900 shadow-xl'>
          <div className='flex shrink-0 items-center justify-between border-b border-gray-200 p-4'>
            <h2 className='font-semibold'>Thông báo {notifications.data ? `(${notifications.data.unreadCount} chưa đọc)` : ''}</h2>
            <button aria-label='Đóng thông báo' onClick={close} className='rounded p-1 hover:bg-gray-100'><X size={18} /></button>
          </div>
          <div className='min-h-0 flex-1 overflow-y-auto'>
            {notifications.isPending && <p role='status' className='p-4 text-sm'>Đang tải thông báo…</p>}
            {notifications.isError && <div role='alert' className='p-4 text-sm text-red-700'>Không tải được thông báo. <button className='underline' onClick={() => void notifications.refetch()}>Thử lại</button></div>}
            {notifications.data?.items.length === 0 && <p className='p-6 text-center text-sm text-gray-500'>Chưa có thông báo.</p>}
            {notifications.data?.items.map(item => (
              <article key={item.id} className={`border-b border-gray-100 p-4 ${item.isRead ? '' : 'bg-green-50'}`}>
                <h3 className='text-sm font-semibold'>{item.title}</h3>
                <p className='mt-1 whitespace-pre-wrap break-words text-sm text-gray-600'>{item.body}</p>
                <time className='mt-2 block text-xs text-gray-500' dateTime={item.createdAt}>{new Date(item.createdAt).toLocaleString('vi-VN')}</time>
                <div className='mt-2 flex gap-4 text-xs'>
                  {!item.isRead ? <button disabled={markRead.isPending} onClick={() => markRead.mutate(item.id)} className='font-medium text-green-800 hover:underline disabled:opacity-50'>Đánh dấu đã đọc</button> : <span className='text-gray-500'>Đã đọc</span>}
                  {item.jobId && <button onClick={() => setJobId(item.jobId)} className='font-medium text-blue-700 hover:underline'>Xem trạng thái</button>}
                  {item.orderId && <button onClick={() => { if (!item.isRead) markRead.mutate(item.id); close(); navigate('/orders/' + encodeURIComponent(item.orderId!)) }} className='font-medium text-pharma-primary hover:underline'>Mở đơn hàng</button>}
                  {item.conversationId && <button onClick={() => { if (!item.isRead) markRead.mutate(item.id); close(); navigate('/?conversationId=' + encodeURIComponent(item.conversationId!)) }} className='font-medium text-pharma-primary hover:underline'>Mở hội thoại</button>}
                </div>
              </article>
            ))}
          </div>
          {markRead.isError && <p role='alert' className='p-3 text-sm text-red-700'>Chưa đánh dấu được. Vui lòng thử lại.</p>}
          {jobId && <div className='max-h-80 shrink-0 overflow-y-auto'><JobProgress jobId={jobId} /></div>}
          {notifications.data && notifications.data.total > 10 && <div className='flex shrink-0 items-center justify-between border-t border-gray-200 p-3 text-sm'>
            <button disabled={page === 1} onClick={() => { setPage(p => p - 1); setJobId(null) }} className='disabled:opacity-40'>Trang trước</button>
            <span>Trang {page}</span>
            <button disabled={page * 10 >= notifications.data.total} onClick={() => { setPage(p => p + 1); setJobId(null) }} className='disabled:opacity-40'>Trang sau</button>
          </div>}
        </section>
      )}
    </div>
  )
}
