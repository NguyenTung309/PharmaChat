import { useEffect, useState } from 'react'
import { Search, RefreshCw } from 'lucide-react'
import { useInfiniteQuery, useQuery } from '@tanstack/react-query'
import { apiClient } from '../../lib/apiClient'
import type { ConversationListPage } from '../../lib/types'

export default function ConversationList({ onSelect, selectedId }: { onSelect: (id: string) => void; selectedId?: string }) {
  const [search, setSearch] = useState('')
  const [term, setTerm] = useState('')
  const [mode, setMode] = useState('')
  const [pageId, setPageId] = useState('')
  useEffect(() => { const timer = setTimeout(() => setTerm(search.trim()), 300); return () => clearTimeout(timer) }, [search])
  const pages = useQuery({ queryKey: ['chat-pages'], queryFn: ({ signal }) => apiClient.get<{id: string; name: string}[]>('/chat/pages', { signal }) })
  const query = useInfiniteQuery({
    queryKey: ['conversations', term, mode, pageId], initialPageParam: 1,
    queryFn: ({ pageParam, signal }) => {
      const params = new URLSearchParams({ page: String(pageParam), pageSize: '50' })
      if (term) params.set('search', term)
      if (mode) params.set('replyMode', mode)
      if (pageId) params.set('pageId', pageId)
      return apiClient.get<ConversationListPage>('/chat/conversations?' + params, { signal })
    },
    getNextPageParam: (last, all) => all.reduce((sum, page) => sum + page.items.length, 0) < last.total ? last.page + 1 : undefined,
  })
  const items = [...new Map(query.data?.pages.flatMap(page => page.items).map(item => [item.id, item]) ?? []).values()]
  const counts = query.data?.pages[0].modeCounts
  return (
    <section aria-label='Danh sách hội thoại' className='flex h-full min-h-0 w-full flex-col border-r border-pharma-border bg-white'>
      <div className='shrink-0 space-y-3 border-b border-pharma-border p-3'>
        <div className='flex items-center justify-between gap-2'>
          <h2 className='text-base font-semibold'>Hội thoại {query.data && <span className='font-normal text-pharma-secondary'>({query.data.pages[0].total})</span>}</h2>
          <button type='button' aria-label='Làm mới hội thoại' disabled={query.isFetching} onClick={() => void query.refetch()} className='flex size-11 items-center justify-center rounded-md text-pharma-secondary hover:bg-slate-100 disabled:opacity-40'><RefreshCw size={16} className={query.isFetching ? 'animate-spin' : ''} /></button>
        </div>
        <div className='relative'><Search size={16} className='pointer-events-none absolute left-3 top-3 text-pharma-secondary' />
          <input aria-label='Tìm tên khách hàng, SĐT' placeholder='Tìm tên khách hàng, SĐT…' maxLength={200} value={search} onChange={event => setSearch(event.target.value)} className='w-full rounded-md border border-pharma-border bg-pharma-canvas py-2 pl-9 pr-3 text-sm' />
        </div>
        <div className='grid grid-cols-3 gap-1' aria-label='Chế độ hội thoại'>
          {([['', 'Tất cả', counts?.all], ['ai', 'AI tự động', counts?.ai], ['human', 'Nhân viên tiếp quản', counts?.human]] as const).map(([key, label, count]) => (
            <button type='button' key={key} aria-pressed={mode === key} onClick={() => setMode(key)} className={`min-h-11 rounded-md px-1 py-2 text-xs font-medium ${mode === key ? 'bg-pharma-primary text-white' : 'bg-slate-100 text-pharma-secondary hover:bg-slate-200'}`}>{label}{count !== undefined && <span className='block'>({count})</span>}</button>
          ))}
        </div>
        <label className='block text-xs text-pharma-secondary'>Nguồn Messenger / Page
          <select value={pageId} onChange={event => setPageId(event.target.value)} className='mt-1 w-full rounded-md border border-pharma-border bg-white px-2 py-2 text-sm text-pharma-text'><option value=''>Tất cả Page Messenger</option>{pages.data?.map(page => <option key={page.id} value={page.id}>{page.name}</option>)}</select>
        </label>
        {pages.isError && <p className='text-xs text-red-700'>Không tải được danh sách Page. <button onClick={() => void pages.refetch()} className='underline'>Thử lại</button></p>}
      </div>
      <div className='min-h-0 flex-1 overflow-y-auto'>
        {query.isPending && <p role='status' className='p-4 text-sm text-pharma-secondary'>Đang tải hội thoại…</p>}
        {query.isError && <p role='alert' className='p-4 text-sm text-red-700'>Không tải được hội thoại. <button className='underline' onClick={() => void query.refetch()}>Thử lại</button></p>}
        {!query.isPending && !query.isError && items.length === 0 && <div className='p-4 text-center text-sm text-pharma-secondary'>{term || mode || pageId ? <>Không tìm thấy kết quả. <button className='underline' onClick={() => { setSearch(''); setTerm(''); setMode(''); setPageId('') }}>Xóa bộ lọc</button></> : 'Chưa có hội thoại nào.'}</div>}
        {items.map(item => <button type='button' key={item.id} aria-label={`Mở hội thoại ${item.contact.displayName}`} aria-current={selectedId === item.id ? 'true' : undefined} onClick={() => onSelect(item.id)} className={`block w-full border-b border-slate-100 p-3 text-left ${selectedId === item.id ? 'bg-pharma-tint' : 'hover:bg-slate-50'}`}>
          <div className='flex gap-3'><span aria-hidden='true' className='flex size-10 shrink-0 items-center justify-center rounded-full bg-pharma-tint text-sm font-semibold text-pharma-primary'>{item.contact.displayName.slice(0, 2).toUpperCase()}</span>
            <div className='min-w-0 flex-1'><div className='flex items-center justify-between gap-2'><span className='truncate text-sm font-semibold'>{item.contact.displayName}</span><time dateTime={item.lastMessageAt} className='shrink-0 text-[10px] text-pharma-secondary'>{new Date(item.lastMessageAt).toLocaleString('vi-VN', {day:'2-digit',month:'2-digit',hour:'2-digit',minute:'2-digit'})}</time></div>
              <p className='mt-1 truncate text-sm text-pharma-secondary'>{item.lastMessage?.contentType === 'image' ? 'Ảnh thanh toán' : item.lastMessage?.content ?? 'Chưa có tin nhắn'}</p><p className='mt-1 truncate text-xs text-pharma-secondary'>Messenger{item.pageName ? ` · ${item.pageName}` : ''}</p>
              <div className='mt-2 flex flex-wrap gap-1 text-[10px]'><span className={`rounded-full px-2 py-0.5 ${item.replyMode === 'ai' ? 'bg-pharma-tint text-pharma-pressed' : 'bg-amber-50 text-amber-800'}`}>{item.replyMode === 'ai' ? 'AI tự động' : 'Nhân viên tiếp quản'}</span>{item.needsAttention && <span className='rounded-full bg-red-50 px-2 py-0.5 text-red-700'>Cần nhân viên</span>}</div>
            </div>
          </div>
        </button>)}
        {query.hasNextPage && <button type='button' disabled={query.isFetchingNextPage} onClick={() => void query.fetchNextPage()} className='w-full p-3 text-sm font-medium text-pharma-primary disabled:opacity-40'>{query.isFetchingNextPage ? 'Đang tải…' : 'Tải thêm hội thoại'}</button>}
      </div>
    </section>
  )
}
