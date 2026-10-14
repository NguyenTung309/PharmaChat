import { useEffect } from 'react'
import { useQuery, useQueryClient } from '@tanstack/react-query'
import { Phone, Brain, AlertTriangle, ShoppingCart, MessageSquare, Info } from 'lucide-react'
import { apiClient } from '../../lib/apiClient'
import { startConnection, onEvent } from '../../lib/signalRClient'
import type { ConversationDetailResponse, MemoryItem } from '../../lib/types'

interface CustomerMemoryPanelProps {
  conversationId: string | null
}

interface MemoryGroup {
  label: string
  icon: React.ReactNode
  items: MemoryItem[]
  color: string
}

function groupMemories(memories: MemoryItem[]): MemoryGroup[] {
  const groups: Record<string, MemoryItem[]> = {
    condition: [],
    symptom: [],
    product: [],
    preference: [],
    conversation: [],
  }

  for (const mem of memories) {
    const key = mem.type in groups ? mem.type : 'conversation'
    groups[key].push(mem)
  }

  return [
    {
      label: 'Benh nen / Trieu chung',
      icon: <AlertTriangle size={14} className='text-red-500' />,
      items: [...groups.condition, ...groups.symptom],
      color: 'red',
    },
    {
      label: 'San pham quan tam',
      icon: <ShoppingCart size={14} className='text-blue-500' />,
      items: groups.product,
      color: 'blue',
    },
    {
      label: 'Yeu cau hien tai',
      icon: <Info size={14} className='text-yellow-500' />,
      items: groups.preference,
      color: 'yellow',
    },
    {
      label: 'Lich su tro chuyen',
      icon: <MessageSquare size={14} className='text-green-500' />,
      items: groups.conversation.slice(-5), // Show last 5 only
      color: 'green',
    },
  ].filter(g => g.items.length > 0)
}

const typeLabels: Record<string, string> = {
  condition: 'Benh nen',
  symptom: 'Trieu chung',
  product: 'San pham',
  preference: 'Yeu cau',
  conversation: 'Tro chuyen',
}

export default function CustomerMemoryPanel({ conversationId }: CustomerMemoryPanelProps) {
  const queryClient = useQueryClient()

  const { data: detail, isLoading } = useQuery({
    queryKey: ['conversation', conversationId],
    queryFn: () => apiClient.get<ConversationDetailResponse>(`/chat/conversations/${conversationId}`),
    enabled: !!conversationId,
  })

  // SignalR: listen for MemoryUpdated event → refetch
  useEffect(() => {
    if (!conversationId) return

    startConnection()

    const unsubMemory = onEvent<{ conversationId: string; timestamp: string }>(
      'MemoryUpdated',
      (evt) => {
        if (evt.conversationId !== conversationId) return
        queryClient.invalidateQueries({ queryKey: ['conversation', conversationId] })
      }
    )

    return () => {
      unsubMemory()
    }
  }, [conversationId, queryClient])

  if (!conversationId) {
    return (
      <aside className='w-80 bg-white border-l border-gray-200 flex flex-col h-full items-center justify-center text-gray-400 text-sm'>
        Chon cuoc tro chuyen de xem ho so
      </aside>
    )
  }

  const memories = detail?.memory?.memories || []
  const groups = groupMemories(memories)

  return (
    <aside className='w-80 bg-white border-l border-gray-200 flex flex-col h-full overflow-y-auto'>
      <div className='p-4 border-b border-gray-200'>
        <div className='flex items-center justify-between'>
          <h3 className='font-semibold text-gray-900'>Ho so & Bo nho AI</h3>
          <span className='text-xs text-gray-400'>{memories.length} memories</span>
        </div>
      </div>

      {/* Contact Profile */}
      <div className='p-4 border-b border-gray-200'>
        <div className='flex items-center gap-3 mb-3'>
          <div className='w-12 h-12 bg-green-100 rounded-full flex items-center justify-center text-green-700 font-bold text-lg shrink-0'>
            {detail?.contact.displayName?.split(' ').map(n => n[0]).join('').slice(0, 1).toUpperCase() || '?'}
          </div>
          <div className='min-w-0'>
            <h4 className='font-medium text-gray-900 truncate'>{detail?.contact.displayName || 'Dang tai...'}</h4>
            <p className='text-sm text-gray-500'>{detail?.platform || ''}</p>
          </div>
        </div>
        <div className='space-y-2 text-sm'>
          {detail?.contact.phone && (
            <div className='flex items-center gap-2'>
              <Phone size={14} className='text-gray-400 shrink-0' />
              <span className='text-gray-600'>SDT: <span className='font-medium text-gray-900'>{detail.contact.phone}</span></span>
            </div>
          )}
        </div>
      </div>

      {/* Memory Groups */}
      <div className='flex-1 p-4'>
        {isLoading && <div className='text-center text-gray-400 text-sm'>Dang tai...</div>}

        {!isLoading && groups.length === 0 && (
          <div className='text-center text-gray-400 text-sm py-4'>
            <Brain size={24} className='mx-auto mb-2 text-gray-300' />
            Chua co bo nho AI nao
          </div>
        )}

        <div className='space-y-4'>
          {groups.map((group) => (
            <div key={group.label}>
              <div className='flex items-center gap-2 mb-2'>
                {group.icon}
                <h4 className='text-xs font-semibold text-gray-700 uppercase tracking-wide'>{group.label}</h4>
                <span className='text-xs text-gray-400'>({group.items.length})</span>
              </div>
              <div className='space-y-2'>
                {group.items.map((mem, idx) => (
                  <div key={idx} className='p-2.5 bg-gray-50 rounded-lg border border-gray-100'>
                    <div className='flex items-center justify-between mb-1'>
                      <span className='text-xs font-medium text-gray-500'>{typeLabels[mem.type] || mem.type}</span>
                      {mem.confidence < 1.0 && (
                        <span className='text-xs text-gray-400'>{Math.round(mem.confidence * 100)}%</span>
                      )}
                    </div>
                    <p className='text-sm text-gray-700 leading-relaxed'>{mem.content}</p>
                  </div>
                ))}
              </div>
            </div>
          ))}
        </div>
      </div>
    </aside>
  )
}

