import { useState, useEffect, useRef, useCallback } from 'react'
import { useQuery, useQueryClient } from '@tanstack/react-query'
import { Send, ArrowDown, UserRound } from 'lucide-react'
import { apiClient, ApiError } from '../../lib/apiClient'
import type { ConversationDetailResponse, ConversationMode, MessageResponse } from '../../lib/types'
import type { ChatDraft } from './InboxPage'
import { useAuthStore } from '../../stores/authStore'
import { onConnectionStateChange } from '../../lib/signalRClient'
import { keepDialogFocus } from '../../components/dialogFocus'
import PaymentImageMessage from './PaymentImageMessage'
import { Link } from 'react-router-dom'

interface ChatAreaProps {
  conversationId: string | null
  draft: ChatDraft
  onDraftChange: (draft: ChatDraft) => void
  onOpenProfile: () => void
}

function mergeMessages(previous: MessageResponse[], incoming: MessageResponse[]): MessageResponse[] {
  const byId = new Map(previous.map(message => [message.id, message]))
  for (const message of incoming) {
    if (message.clientRequestId) {
      if (message.id.startsWith('temp-') && [...byId.values()].some(old =>
        !old.id.startsWith('temp-') && old.clientRequestId === message.clientRequestId)) continue
      for (const old of byId.values()) {
        if (old.id !== message.id && old.clientRequestId === message.clientRequestId) byId.delete(old.id)
      }
    }
    const old = byId.get(message.id)
    if (!old || (message.revision ?? 0) >= (old.revision ?? 0)) byId.set(message.id, message)
  }
  return [...byId.values()].sort((a, b) =>
    a.sequence && b.sequence ? a.sequence - b.sequence : new Date(a.sentAt).getTime() - new Date(b.sentAt).getTime())
}

const deliveryLabels: Record<string, string> = {
  queued: 'Đang chờ gửi', sending: 'Đang gửi', sent: 'Đã gửi tới Meta', retry: 'Sẽ thử lại',
  failed: 'Gửi thất bại', delivery_unknown: 'Chưa xác định kết quả gửi', suppressed: 'Đã dừng do chuyển chế độ',
  legacy: 'Tin lịch sử',
}

function formatMsgTime(dateStr: string): string {
  const date = new Date(dateStr)
  return date.toLocaleTimeString('vi-VN', { hour: '2-digit', minute: '2-digit' })
}

function getInitials(name: string): string {
  return name.split(' ').map(n => n[0]).join('').slice(0, 2).toUpperCase()
}

export default function ChatArea({ conversationId, draft, onDraftChange, onOpenProfile }: ChatAreaProps) {
  const [messages, setMessages] = useState<MessageResponse[]>([])
  const inputText = draft.text
  const setInputText = (text: string) => onDraftChange({ ...draft, text })
  const cache = useQueryClient()
  const user = useAuthStore(s => s.user)
  const [isSending, setIsSending] = useState(false)
  const [sendError, setSendError] = useState('')
  const pendingRequest = useRef(draft.pending ?? null)
  const [changingMode, setChangingMode] = useState(false)
  const [modeError, setModeError] = useState('')
  const [confirmReturn, setConfirmReturn] = useState(false)
  const [connected, setConnected] = useState(true)
  const returnDialog = useRef<HTMLDialogElement>(null)
  const composing = useRef(false)
  const nearBottom = useRef(true)
  useEffect(() => onConnectionStateChange(state => setConnected(state === 'Connected')), [])
  useEffect(() => { if (confirmReturn) returnDialog.current?.showModal(); else returnDialog.current?.close() }, [confirmReturn])
  const [showScrollBtn, setShowScrollBtn] = useState(false)
  const messagesEndRef = useRef<HTMLDivElement>(null)
  const messagesContainerRef = useRef<HTMLDivElement>(null)

  const { data: detail, isLoading, isError, refetch } = useQuery({
    queryKey: ['conversation', conversationId],
    queryFn: ({ signal }) => apiClient.get<ConversationDetailResponse>(`/chat/conversations/${conversationId}`, { signal }),
    enabled: !!conversationId,
    structuralSharing: (previous, next) => {
      const old = previous as ConversationDetailResponse | undefined
      const current = next as ConversationDetailResponse
      return old && (old.revision ?? 0) > (current.revision ?? 0) ? old : current
    },
  })

  useEffect(() => {
    if (!detail) return
    setMessages(previous => mergeMessages(previous, detail.messages))
    const frame = requestAnimationFrame(() => {
      const mark = performance.getEntriesByName('pharmachat.chat-event').at(-1)
      if (mark) {
        performance.measure('pharmachat.chat-event-to-render', { start: mark.startTime, end: performance.now() })
        performance.clearMarks('pharmachat.chat-event')
      }
    })
    return () => cancelAnimationFrame(frame)
  }, [detail])

  const isTyping = detail?.replyMode === 'ai' && detail.agentProcessing
  const canSend = detail?.replyMode === 'human' && !changingMode && !isSending && !isError

  const changeMode = async () => {
    if (!detail || changingMode) return
    setConfirmReturn(false); setChangingMode(true); setModeError('')
    try {
      const mode = await apiClient.post<ConversationMode>(`/chat/conversations/${conversationId}/${detail.replyMode === 'ai' ? 'takeover' : 'return-to-ai'}`, { expectedRevision: detail.modeRevision })
      cache.setQueryData<ConversationDetailResponse>(['conversation', conversationId], old => old && old.modeRevision <= mode.modeRevision ? { ...old, ...mode } : old)
    } catch (error) {
      setModeError(error instanceof ApiError && error.status === 409 ? 'Chế độ đã thay đổi ở phiên khác. Bản nháp được giữ; vui lòng kiểm tra lại.' : 'Chưa đổi được chế độ. Vui lòng thử lại.')
    } finally {
      await Promise.all([cache.invalidateQueries({ queryKey: ['conversation', conversationId] }), cache.invalidateQueries({ queryKey: ['conversations'] })])
      setChangingMode(false)
    }
  }

  // Auto-scroll when new message arrives
  useEffect(() => {
    const container = messagesContainerRef.current
    if (!container) return

    if (nearBottom.current) {
      messagesEndRef.current?.scrollIntoView({ behavior: 'smooth' })
    } else setShowScrollBtn(true)
  }, [messages, isTyping])

  const handleScroll = useCallback(() => {
    const container = messagesContainerRef.current
    if (!container) return
    const isNearBottom = container.scrollHeight - container.scrollTop - container.clientHeight < 100
    nearBottom.current = isNearBottom
    setShowScrollBtn(!isNearBottom)
  }, [])

  const scrollToBottom = () => {
    nearBottom.current = true
    messagesEndRef.current?.scrollIntoView({ behavior: 'smooth' })
    setShowScrollBtn(false)
  }

  const handleSend = async () => {
    if (!conversationId || !inputText.trim() || inputText.trim().length > 2000 || !canSend) return

    const text = inputText.trim()
    const requestId = pendingRequest.current?.text === text ? pendingRequest.current.id : crypto.randomUUID()
    pendingRequest.current = { text, id: requestId }
    setSendError('')
    onDraftChange({ text: '', pending: { text, id: requestId } })
    setIsSending(true)

    const optimisticMsg = {
      id: `temp-${requestId}`,
      clientRequestId: requestId,
      deliveryStatus: 'queued',
      conversationId,
      direction: 'out',
      senderType: 'user',
      content: text,
      contentType: 'text',
      sentAt: new Date().toISOString(), senderDisplayName: user?.displayName,
    }
    setMessages(prev => mergeMessages(prev, [optimisticMsg]))

    try {
      const result = await apiClient.post<MessageResponse>(
        `/chat/conversations/${conversationId}/reply`,
        { content: text, clientRequestId: requestId, expectedModeRevision: detail!.modeRevision }
      )
      setMessages(prev => mergeMessages(prev, [result]))
      cache.setQueryData<ConversationDetailResponse>(['conversation', conversationId], old => old ? { ...old, messages: mergeMessages(old.messages, [result]) } : old)
      pendingRequest.current = null
      onDraftChange({ text: '' })
    } catch (error) {
      const conflict = error instanceof ApiError && error.status === 409
      const knownRejected = error instanceof ApiError && error.status >= 400 && error.status < 500
      setSendError(conflict ? 'Chế độ đã thay đổi. Bản nháp được giữ; bấm Tiếp quản trước khi gửi.' : knownRejected ? 'Yêu cầu gửi không hợp lệ. Kiểm tra nội dung trước khi thử lại.' : 'Chưa xác nhận được yêu cầu gửi. Bấm gửi lại để kiểm tra cùng yêu cầu.')
      setMessages(prev => prev.filter(m => m.id !== optimisticMsg.id))
      if (knownRejected) pendingRequest.current = null
      onDraftChange({ text, pending: knownRejected ? undefined : { text, id: requestId } })
    } finally {
      void cache.invalidateQueries({ queryKey: ['conversation', conversationId] })
      void cache.invalidateQueries({ queryKey: ['conversations'] })
      setIsSending(false)
    }
  }

  const handleKeyDown = (e: React.KeyboardEvent) => {
    if (e.key === 'Enter' && !e.shiftKey && !composing.current && !e.nativeEvent.isComposing && e.keyCode !== 229) {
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
          <p className='text-sm'>Chọn hội thoại để bắt đầu</p>
        </div>
      </div>
    )
  }

  return (
    <div className='relative min-h-0 min-w-0 flex-1 flex flex-col bg-gray-50 h-full'>
      <div className='px-4 py-3 bg-white border-b border-gray-200'>
        <div className='flex flex-wrap items-center justify-between gap-3'>
          <div className='flex min-w-0 items-center gap-3'>
            <div className='w-8 h-8 bg-green-100 rounded-full flex items-center justify-center text-green-700 font-medium text-sm'>
              {detail?.contact.displayName ? getInitials(detail.contact.displayName) : '?'}
            </div>
            <div className='min-w-0'>
              <h2 className='truncate font-medium text-gray-900'>{detail?.contact.displayName || 'Đang tải…'}</h2>
              <span className='text-xs text-gray-500'>{detail?.pageName ?? 'Messenger'}</span>
            </div>
          </div>
          <div className='flex flex-wrap items-center gap-2'>
            {detail && <><span className={`rounded-full px-2 py-1 text-xs font-medium ${detail.replyMode === 'ai' ? 'bg-pharma-tint text-pharma-pressed' : 'bg-amber-50 text-amber-800'}`}>{detail.replyMode === 'ai' ? 'AI tự động' : 'Nhân viên tiếp quản'}</span>
              <button type='button' disabled={changingMode || isSending} onClick={() => { if (detail.replyMode === 'human' && draft.text.trim()) setConfirmReturn(true); else void changeMode() }} className='min-h-11 rounded-md bg-pharma-primary px-3 py-2 text-sm font-medium text-white disabled:opacity-50'>{changingMode ? 'Đang chuyển…' : detail.replyMode === 'ai' ? 'Tiếp quản' : 'Giao lại AI'}</button></>}
            <button type='button' aria-label='Mở hồ sơ & bộ nhớ' onClick={onOpenProfile} className='flex size-11 items-center justify-center rounded-md text-pharma-secondary hover:bg-slate-100'><UserRound size={18} /></button>
          </div>
        </div>
      </div>

      {!connected && <div role='status' className='bg-amber-50 px-4 py-2 text-xs text-amber-900'>Đang kết nối lại, dữ liệu có thể chưa mới. <button className='underline' onClick={() => void refetch()}>Làm mới</button></div>}
      {modeError && <p role='alert' className='px-4 py-2 text-sm text-red-700'>{modeError}</p>}

      <div
        role='log'
        aria-label='Nội dung hội thoại'
        ref={messagesContainerRef}
        onScroll={handleScroll}
        className='flex-1 overflow-y-auto p-4 space-y-4 relative'
      >
        {isLoading && <div role='status' className='text-center text-gray-400 text-sm'>Đang tải tin nhắn…</div>}
        {isError && <p role='alert' className='text-sm text-red-700'>Không tải được hội thoại hoặc bạn không có quyền truy cập. <button onClick={() => void refetch()} className='underline'>Thử lại</button></p>}
        {detail?.modeChangedAt && <p className='rounded-md bg-slate-100 p-2 text-center text-xs text-pharma-secondary'>{detail.modeChangedByName ?? 'Nhân viên'} đã chuyển sang {detail.replyMode === 'ai' ? 'AI tự động' : 'nhân viên tiếp quản'} · {new Date(detail.modeChangedAt).toLocaleString('vi-VN')}</p>}

        {!isLoading && messages.length === 0 && (
          <div className='text-center text-gray-400 text-sm py-8'>Chưa có tin nhắn nào</div>
        )}

        {messages.map((msg) => (
          <div key={msg.id} className={'flex ' + (msg.senderType === 'user' ? 'justify-end' : 'justify-start')}>
            <div className={'max-w-[88%] break-words rounded-xl px-4 py-2.5 text-pharma-text ' + (msg.senderType === 'contact' ? 'bg-white border border-pharma-border' : msg.senderType === 'agent' ? 'bg-white border-l-[3px] border-pharma-primary' : 'bg-pharma-tint')}>
              <p className='mb-1 text-[10px] font-medium text-pharma-secondary'>{msg.senderType === 'contact' ? detail?.contact.displayName : msg.senderType === 'agent' ? 'Dược sĩ Huyền · AI' : `${msg.senderDisplayName ?? 'Nhân viên'} · Nhân viên`}</p>
              {msg.contentType === 'image' ? <PaymentImageMessage conversationId={conversationId} image={msg.image} payment={msg.payment} />
                : <p className='text-sm whitespace-pre-wrap leading-relaxed'>{msg.content}</p>}
              {msg.orderId && <Link className='inline-flex min-h-11 items-center text-sm text-pharma-primary underline' to={`/orders/${msg.orderId}`}>Mở đơn hàng {msg.payment?.orderCode}</Link>}
              <p className='mt-1 text-[10px] text-pharma-secondary'>
                {formatMsgTime(msg.sentAt)}
                {msg.direction === 'out' && msg.deliveryStatus && <span className={
                  ['failed', 'delivery_unknown'].includes(msg.deliveryStatus) ? 'ml-1 rounded bg-white px-1.5 py-0.5 text-red-700 font-medium' : 'ml-1'
                }>{deliveryLabels[msg.deliveryStatus] ?? msg.deliveryStatus}</span>}
              </p>
              {msg.deliveryStatus === 'failed' && <p className='mt-1 text-xs text-red-700'>Kiểm tra Page và kết nối Meta trong Quản trị.</p>}
              {msg.prerequisite && <p className='mt-1 text-xs text-amber-800'>{msg.prerequisite.reason === 'text_failed'
                ? 'Ảnh chưa gửi vì tin thông tin thanh toán đã dừng hoặc gửi thất bại.' : msg.prerequisite.reason === 'text_unknown'
                  ? 'Ảnh chưa gửi. Kiểm tra kết quả tin thông tin thanh toán trên Meta.' : 'Ảnh đang đợi tin thông tin thanh toán gửi thành công.'}</p>}
              {msg.deliveryStatus === 'delivery_unknown' && <p className='mt-1 text-xs text-red-700'>Kiểm tra hội thoại trên Meta trước khi gửi lại để tránh trùng tin.</p>}
            </div>
          </div>
        ))}

        {isTyping && (
          <div className='flex justify-start'>
            <div className='bg-white border border-gray-200 shadow-sm rounded-2xl px-4 py-3'>
              <div className='flex items-center gap-1.5 text-xs text-pharma-secondary' role='status' aria-label='Dược sĩ Huyền đang soạn phản hồi'>
                Dược sĩ Huyền đang soạn phản hồi…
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
          aria-label='Có tin nhắn mới, xuống cuối'
          className='absolute bottom-24 right-8 w-10 h-10 bg-white border border-gray-200 shadow-lg rounded-full flex items-center justify-center text-gray-600 hover:bg-gray-50 transition-colors z-10'
        >
          <ArrowDown size={18} />
        </button>
      )}

      <div className='p-4 bg-white border-t border-gray-200'>
        {detail?.replyMode === 'ai' && <p className='mb-2 text-xs text-pharma-secondary'>Bấm Tiếp quản để gửi tin nhắn</p>}
        {sendError && <p role='alert' className='text-sm text-red-600 mb-2'>{sendError}</p>}
        <div className='flex items-center gap-2'>
          <textarea
            aria-label='Tin nhắn trả lời'
            rows={2}
            maxLength={2000}
            value={inputText}
            onChange={(e) => setInputText(e.target.value)}
            onKeyDown={handleKeyDown}
            onCompositionStart={() => { composing.current = true }}
            onCompositionEnd={() => { composing.current = false }}
            placeholder='Nhập tin nhắn tư vấn…'
            disabled={!canSend || !!draft.pending}
            className='min-w-0 flex-1 resize-none px-4 py-2.5 border border-gray-300 rounded-lg text-sm focus:ring-2 focus:ring-pharma-primary disabled:bg-gray-50'
          />
          <button
            aria-label='Gửi tin nhắn'
            onClick={handleSend}
            disabled={!inputText.trim() || !canSend}
            className='p-2.5 bg-green-500 text-white rounded-lg hover:bg-green-600 transition-colors disabled:bg-green-300 disabled:cursor-not-allowed'
          >
            <Send size={18} />
          </button>
        </div>
      </div>
      <dialog ref={returnDialog} aria-labelledby='return-ai-title' onKeyDown={keepDialogFocus} onCancel={() => setConfirmReturn(false)} onClose={() => setConfirmReturn(false)} className='m-auto w-[min(420px,calc(100vw-24px))] rounded-lg border border-pharma-border p-5 backdrop:bg-slate-950/40'>
        <h2 id='return-ai-title' className='font-semibold'>Giao lại AI?</h2><p className='my-4 text-sm'>Bản nháp sẽ được giữ, AI sẽ tiếp tục trả lời.</p>
        <div className='flex justify-end gap-3'><button type='button' onClick={() => setConfirmReturn(false)} className='min-h-11 rounded-md border border-pharma-border px-4'>Hủy</button><button type='button' onClick={() => void changeMode()} className='min-h-11 rounded-md bg-pharma-primary px-4 text-white'>Xác nhận giao lại AI</button></div>
      </dialog>
    </div>
  )
}
