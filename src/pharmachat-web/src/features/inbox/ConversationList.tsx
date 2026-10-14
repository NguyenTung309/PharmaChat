import { useState, useEffect, useMemo, useCallback } from 'react'
import { Search, Clock, CheckCircle } from 'lucide-react'
import { useQuery } from '@tanstack/react-query'
import { apiClient } from '../../lib/apiClient'
import { startConnection, onEvent } from '../../lib/signalRClient'
import type { ConversationResponse, StatusFilter, ChannelFilter } from '../../lib/types'

interface ConversationListProps {
  onSelect?: (id: string) => void
  selectedId?: string
}

function formatTime(dateStr: string): string {
  const date = new Date(dateStr)
  const now = new Date()
  const diffMs = now.getTime() - date.getTime()
  const diffMins = Math.floor(diffMs / 60000)
  const diffHours = Math.floor(diffMs / 3600000)

  if (diffMins < 1) return 'Vua xong'
  if (diffMins < 60) return `${diffMins}p`
  if (diffHours < 24) return `${diffHours}h`
  return `${Math.floor(diffHours / 24)}d`
}

function getInitials(name: string): string {
  return name.split(' ').map(n => n[0]).join('').slice(0, 2).toUpperCase()
}

export default function ConversationList({ onSelect, selectedId }: ConversationListProps) {
  const [searchQuery, setSearchQuery] = useState('')
  const [statusFilter, setStatusFilter] = useState<StatusFilter>('all')
  const [channelFilter, setChannelFilter] = useState<ChannelFilter>('all')
  const [conversations, setConversations] = useState<ConversationResponse[]>([])

  const { data, isLoading } = useQuery({
    queryKey: ['conversations'],
    queryFn: () => apiClient.get<ConversationResponse[]>('/chat/conversations'),
  })

  useEffect(() => {
    if (data) setConversations(data)
  }, [data])

  useEffect(() => {
    startConnection()

    const unsubNewConv = onEvent<ConversationResponse>('NewConversation', (conv) => {
      setConversations(prev => {
        if (prev.some(c => c.id === conv.id)) return prev
        return [conv, ...prev]
      })
    })

    const unsubMsg = onEvent<{ conversationId: string; lastMessage: ConversationResponse['lastMessage'] }>(
      'ReceiveMessage',
      (data) => {
        setConversations(prev =>
          prev.map(c =>
            c.id === data.conversationId
              ? { ...c, lastMessage: data.lastMessage, lastMessageAt: data.lastMessage?.sentAt || c.lastMessageAt }
              : c
          )
        )
      }
    )

    return () => {
      unsubNewConv()
      unsubMsg()
    }
  }, [])

  const filteredConversations = useMemo(() => {
    let result = conversations

    if (statusFilter !== 'all') {
      result = result.filter(c => c.status === statusFilter)
    }

    if (channelFilter !== 'all') {
      result = result.filter(c => c.platform === channelFilter)
    }

    if (searchQuery.trim()) {
      const q = searchQuery.toLowerCase()
      result = result.filter(c =>
        c.contact.displayName.toLowerCase().includes(q) ||
        c.contact.phone?.toLowerCase().includes(q) ||
        c.lastMessage?.content.toLowerCase().includes(q)
      )
    }

    return result.sort((a, b) => new Date(b.lastMessageAt).getTime() - new Date(a.lastMessageAt).getTime())
  }, [conversations, statusFilter, channelFilter, searchQuery])

  const handleSearch = useCallback((e: React.ChangeEvent<HTMLInputElement>) => {
    setSearchQuery(e.target.value)
  }, [])

  return (
    <div className='w-80 bg-white border-r border-gray-200 flex flex-col h-full'>
      <div className='p-4 border-b border-gray-200'>
        <div className='flex items-center justify-between mb-3'>
          <h1 className='text-lg font-semibold text-gray-900'>Hoi thoai <span className='text-gray-400 font-normal'>({filteredConversations.length})</span></h1>
        </div>
        <div className='relative mb-3'>
          <Search className='absolute left-3 top-1/2 -translate-y-1/2 text-gray-400' size={16} />
          <input
            type='text'
            value={searchQuery}
            onChange={handleSearch}
            placeholder='Tim khach hang, SDT...'
            className='w-full pl-9 pr-4 py-2 bg-gray-50 border border-gray-200 rounded-lg text-sm focus:outline-none focus:ring-2 focus:ring-green-500'
          />
        </div>
        <div className='flex gap-2 mb-2'>
          <button
            onClick={() => setStatusFilter('all')}
            className={'px-3 py-1.5 text-xs font-medium rounded-lg ' + (statusFilter === 'all' ? 'bg-green-500 text-white' : 'bg-gray-100 text-gray-600 hover:bg-gray-200')}
          >
            Tat ca ({conversations.length})
          </button>
          <button
            onClick={() => setStatusFilter('open')}
            className={'px-3 py-1.5 text-xs font-medium rounded-lg ' + (statusFilter === 'open' ? 'bg-green-500 text-white' : 'bg-gray-100 text-gray-600 hover:bg-gray-200')}
          >
            AI dang chat ({conversations.filter(c => c.status === 'open').length})
          </button>
          <button
            onClick={() => setStatusFilter('closed')}
            className={'px-3 py-1.5 text-xs font-medium rounded-lg ' + (statusFilter === 'closed' ? 'bg-green-500 text-white' : 'bg-gray-100 text-gray-600 hover:bg-gray-200')}
          >
            Da hoan thanh ({conversations.filter(c => c.status === 'closed').length})
          </button>
        </div>
        <div className='flex gap-1'>
          {[
            { key: 'all' as ChannelFilter, label: 'Tat ca' },
            { key: 'messenger' as ChannelFilter, label: 'Messenger' },
            { key: 'instagram' as ChannelFilter, label: 'Instagram' },
          ].map(ch => (
            <button
              key={ch.key}
              onClick={() => setChannelFilter(ch.key)}
              className={'px-2 py-1 text-xs rounded ' + (channelFilter === ch.key ? 'bg-blue-100 text-blue-700 font-medium' : 'text-gray-500 hover:bg-gray-100')}
            >
              {ch.label}
            </button>
          ))}
        </div>
      </div>
      <div className='flex-1 overflow-y-auto'>
        {isLoading && (
          <div className='p-4 text-center text-gray-400 text-sm'>Dang tai...</div>
        )}
        {!isLoading && filteredConversations.length === 0 && (
          <div className='p-4 text-center text-gray-400 text-sm'>Khong co cuoc tro chuyen nao</div>
        )}
        {filteredConversations.map((conv) => (
          <div
            key={conv.id}
            onClick={() => onSelect?.(conv.id)}
            className={'p-3 border-b border-gray-100 cursor-pointer transition-colors ' + (selectedId === conv.id ? 'bg-green-50' : 'hover:bg-gray-50')}
          >
            <div className='flex items-start gap-3'>
              <div className='w-10 h-10 rounded-full bg-green-100 flex items-center justify-center text-green-700 font-medium text-sm shrink-0'>
                {getInitials(conv.contact.displayName)}
              </div>
              <div className='flex-1 min-w-0'>
                <div className='flex items-center justify-between mb-1'>
                  <span className='font-medium text-gray-900 text-sm truncate'>{conv.contact.displayName}</span>
                  <span className='text-xs text-gray-400 shrink-0 ml-2'>
                    {conv.lastMessageAt ? formatTime(conv.lastMessageAt) : ''}
                  </span>
                </div>
                <p className='text-sm text-gray-500 truncate mb-1.5'>
                  {conv.lastMessage?.content || 'Chua co tin nhan'}
                </p>
                <div className='flex items-center gap-2'>
                  <span className='text-xs text-gray-400 uppercase'>{conv.platform}</span>
                  {conv.status === 'open' && !conv.assignedTo && (
                    <span className='inline-flex items-center gap-1 px-2 py-0.5 bg-green-100 text-green-700 text-xs rounded-full font-medium'>AI dang tu van</span>
                  )}
                  {conv.status === 'open' && conv.assignedTo && (
                    <span className='inline-flex items-center gap-1 px-2 py-0.5 bg-yellow-100 text-yellow-700 text-xs rounded-full font-medium'><Clock size={12} /> Dang xu ly</span>
                  )}
                  {conv.status === 'closed' && (
                    <span className='inline-flex items-center gap-1 px-2 py-0.5 bg-gray-100 text-gray-600 text-xs rounded-full font-medium'><CheckCircle size={12} /> Da hoan thanh</span>
                  )}
                </div>
              </div>
            </div>
          </div>
        ))}
      </div>
    </div>
  )
}
