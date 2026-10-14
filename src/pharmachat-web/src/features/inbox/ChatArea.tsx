import { useState, useEffect, useRef, useCallback } from 'react'
import { useQuery } from '@tanstack/react-query'
import { Send, ArrowDown } from 'lucide-react'
import { apiClient } from '../../lib/apiClient'
import { startConnection, invoke, onEvent } from '../../lib/signalRClient'
import type { ConversationDetailResponse, MessageResponse, TypingIndicatorEvent } from '../../lib/types'

interface ChatAreaProps {
  conversationId: string | null
}

// ReceiveMessage can come as MessageResponse (from ChatHub) or as anonymous object (from webhook)
interface RawReceiveMessage {
  id?: string
  conversationId?: string
  direction?: string
  senderType?: string
  content?: string
  contentType?: string
  sentAt?: string
  timestamp?: string
  messageId?: string
}

function formatMsgTime(dateStr: string): string {
  const date = new Date(dateStr)
  return date.toLocaleTimeString('vi-VN', { hour: '2-digit', minute: '2-digit' })
}

function getInitials(name: string): string {
  return name.split(' ').map(n => n[0]).join('').slice(0, 2).toUpperCase()
}

function toMessageResponse(raw: RawReceiveMessage, fallbackConversationId: string): (MessageResponse & { conversationId: string }) | null {
  // From ChatHub ReplyAsync (full MessageResponse)
  if (raw.id && raw.content && raw.sentAt) {
    return {
      id: raw.id,
      conversationId: raw.conversationId || fallbackConversationId,
      direction: raw.direction || 'out',
      senderType: raw.senderType || 'agent',
      content: raw.content,
      contentType: raw.contentType || 'text',
      sentAt: raw.sentAt,
    }
  }
  // From webhook handler (anonymous object)
  if (raw.messageId && raw.content && raw.timestamp) {
    return {
      id: raw.messageId,
      conversationId: raw.conversationId || fallbackConversationId,
      direction: 'in',
      senderType: raw.senderType || 'contact',
      content: raw.content,
      contentType: 'text',
      sentAt: raw.timestamp,
    }
  }
  return null
}

export default function ChatArea({ conversationId }: ChatAreaProps) {
  const [messages, setMessages] = useState<(MessageResponse & { conversationId: string })[]>([])
  const [inputText, setInputText] = useState('')
  const [isTyping, setIsTyping] = useState(false)
  const [isSending, setIsSending] = useState(false)
  const [showScrollBtn, setShowScrollBtn] = useState(false)
  const messagesEndRef = useRef<HTMLDivElement>(null)
  const messagesContainerRef = useRef<HTMLDivElement>(null)

  const { data: detail, isLoading } = useQuery({
    queryKey: ['conversation', conversationId],
    queryFn: () => apiClient.get<ConversationDetailResponse>(`/chat/conversations/${conversationId}`),
    enabled: !!conversationId,
  })

  // Reset messages when conversation changes
  useEffect(() => {
    if (detail) {
      setMessages(detail.messages.map(m => ({ ...m, conversationId: conversationId! })))
    } else {
      setMessages([])
    }
    setIsTyping(false)
    setInputText('')
  }, [conversationId, detail])

  // SignalR: join/leave group + listen events
  useEffect(() => {
    if (!conversationId) return

    startConnection()
    invoke('JoinConversation', conversationId)

    const unsubReceive = onEvent<RawReceiveMessage>('ReceiveMessage', (raw) => {
      const msg = toMessageResponse(raw, conversationId)
      if (!msg) return
      if (msg.conversationId !== conversationId) return
      setMessages(prev => {
        if (prev.some(m => m.id === msg.id)) return prev
        return [...prev, msg]
      })
      setIsTyping(false)
    })

    const unsubTyping = onEvent<TypingIndicatorEvent>('TypingIndicator', (evt) => {
      if (evt.conversationId !== conversationId) return
      setIsTyping(evt.typingUser === 'AI')
    })

    return () => {
      invoke('LeaveConversation', conversationId)
      unsubReceive()
      unsubTyping()
    }
  }, [conversationId])

  // Auto-scroll when new message arrives
  useEffect(() => {
    const container = messagesContainerRef.current
    if (!container) return

    const isNearBottom = container.scrollHeight - container.scrollTop - container.clientHeight < 100
    if (isNearBottom) {
      messagesEndRef.current?.scrollIntoView({ behavior: 'smooth' })
    }
  }, [messages, isTyping])

  const handleScroll = useCallback(() => {
    const container = messagesContainerRef.current
    if (!container) return
    const isNearBottom = container.scrollHeight - container.scrollTop - container.clientHeight < 100
    setShowScrollBtn(!isNearBottom)
  }, [])

  const scrollToBottom = () => {
    messagesEndRef.current?.scrollIntoView({ behavior: 'smooth' })
    setShowScrollBtn(false)
  }

  const handleSend = async () => {
    if (!conversationId || !inputText.trim() || isSending) return

    const text = inputText.trim()
    setInputText('')
    setIsSending(true)

    const optimisticMsg = {
      id: `temp-${Date.now()}`,
      conversationId,
      direction: 'out',
      senderType: 'user',
      content: text,
      contentType: 'text',
      sentAt: new Date().toISOString(),
    }
    setMessages(prev => [...prev, optimisticMsg])

    try {
      const result = await apiClient.post<MessageResponse>(
        `/chat/conversations/${conversationId}/reply`,
        { content: text }
      )
      setMessages(prev => prev.map(m => m.id === optimisticMsg.id ? { ...result, conversationId } : m))
    } catch {
      setMessages(prev => prev.filter(m => m.id !== optimisticMsg.id))
      setInputText(text)
    } finally {
      setIsSending(false)
    }
  }

  const handleKeyDown = (e: React.KeyboardEvent) => {
    if (e.key === 'Enter' && !e.shiftKey) {
      e.preventDefault()
      handleSend()
    }
  }

  if (!conversationId) {
    return (
      <div className='flex-1 flex items-center justify-center bg-gray-50 h-full'>
        <div className='text-center text-gray-400'>
          <div className='w-16 h-16 bg-gray-200 rounded-full flex items-center justify-center mx-auto mb-3'>
            <Send size={24} className='text-gray-400' />
          </div>
          <p className='text-sm'>Chon cuoc tro chuyen de bat dau</p>
        </div>
      </div>
    )
  }

  return (
    <div className='flex-1 flex flex-col bg-gray-50 h-full'>
      <div className='px-4 py-3 bg-white border-b border-gray-200'>
        <div className='flex items-center justify-between'>
          <div className='flex items-center gap-3'>
            <div className='w-8 h-8 bg-green-100 rounded-full flex items-center justify-center text-green-700 font-medium text-sm'>
              {detail?.contact.displayName ? getInitials(detail.contact.displayName) : '?'}
            </div>
            <div>
              <h2 className='font-medium text-gray-900'>{detail?.contact.displayName || 'Dang tai...'}</h2>
              <span className='text-xs text-gray-500'>{detail?.platform || ''}</span>
            </div>
          </div>
          <span className='px-3 py-1 bg-green-100 text-green-700 text-sm rounded-full font-medium'>AI dang tu van</span>
        </div>
      </div>

      <div
        ref={messagesContainerRef}
        onScroll={handleScroll}
        className='flex-1 overflow-y-auto p-4 space-y-4 relative'
      >
        {isLoading && <div className='text-center text-gray-400 text-sm'>Dang tai tin nhan...</div>}

        {!isLoading && messages.length === 0 && (
          <div className='text-center text-gray-400 text-sm py-8'>Chua co tin nhan nao</div>
        )}

        {messages.map((msg) => (
          <div key={msg.id} className={'flex ' + (msg.senderType === 'contact' ? 'justify-start' : 'justify-end')}>
            <div className={'max-w-[70%] rounded-2xl px-4 py-2.5 ' + (msg.senderType === 'contact' ? 'bg-white text-gray-900 border border-gray-200 shadow-sm' : 'bg-green-500 text-white')}>
              <p className='text-sm whitespace-pre-wrap leading-relaxed'>{msg.content}</p>
              <p className={'text-xs mt-1 ' + (msg.senderType === 'contact' ? 'text-gray-400' : 'text-green-100')}>{formatMsgTime(msg.sentAt)}</p>
            </div>
          </div>
        ))}

        {isTyping && (
          <div className='flex justify-start'>
            <div className='bg-white border border-gray-200 shadow-sm rounded-2xl px-4 py-3'>
              <div className='flex items-center gap-1.5'>
                <span className='w-2 h-2 bg-gray-400 rounded-full animate-bounce' style={{ animationDelay: '0ms' }}></span>
                <span className='w-2 h-2 bg-gray-400 rounded-full animate-bounce' style={{ animationDelay: '150ms' }}></span>
                <span className='w-2 h-2 bg-gray-400 rounded-full animate-bounce' style={{ animationDelay: '300ms' }}></span>
              </div>
            </div>
          </div>
        )}

        <div ref={messagesEndRef} />
      </div>

      {showScrollBtn && (
        <button
          onClick={scrollToBottom}
          className='absolute bottom-24 right-8 w-10 h-10 bg-white border border-gray-200 shadow-lg rounded-full flex items-center justify-center text-gray-600 hover:bg-gray-50 transition-colors z-10'
        >
          <ArrowDown size={18} />
        </button>
      )}

      <div className='p-4 bg-white border-t border-gray-200'>
        <div className='flex items-center gap-2'>
          <input
            type='text'
            value={inputText}
            onChange={(e) => setInputText(e.target.value)}
            onKeyDown={handleKeyDown}
            placeholder='Nhap tin nhan tu van duoc pham...'
            disabled={isSending}
            className='flex-1 px-4 py-2.5 border border-gray-300 rounded-lg text-sm focus:outline-none focus:ring-2 focus:ring-green-500 disabled:bg-gray-50'
          />
          <button
            onClick={handleSend}
            disabled={!inputText.trim() || isSending}
            className='p-2.5 bg-green-500 text-white rounded-lg hover:bg-green-600 transition-colors disabled:bg-green-300 disabled:cursor-not-allowed'
          >
            <Send size={18} />
          </button>
        </div>
      </div>
    </div>
  )
}
