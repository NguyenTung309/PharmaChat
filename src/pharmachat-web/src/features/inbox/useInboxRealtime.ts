import { useEffect } from 'react'
import { useQueryClient } from '@tanstack/react-query'
import { invoke, onEvent, onReconnected, startConnection } from '../../lib/signalRClient'

export function useInboxRealtime(conversationId: string | null) {
  const cache = useQueryClient()
  useEffect(() => {
    let active = true
    const revisions = new Map<string, number>()
    const catchUp = async () => {
      if (!active) return
      if (conversationId) await invoke('JoinConversation', conversationId).catch(() => {})
      if (!active) return
      await cache.invalidateQueries({ queryKey: ['conversations'] })
      if (conversationId) await cache.invalidateQueries({ queryKey: ['conversation', conversationId] })
    }
    const off = onEvent<{ eventId: string; conversationId: string; revision: number }>('ChatChanged', event => {
      if (event.revision <= (revisions.get(event.conversationId) ?? -1)) return
      revisions.set(event.conversationId, event.revision)
      void cache.invalidateQueries({ queryKey: ['conversations'] })
      if (event.conversationId === conversationId) {
        performance.mark('pharmachat.chat-event')
        void cache.invalidateQueries({ queryKey: ['conversation', conversationId] })
      }
    })
    const offReconnect = onReconnected(() => { void catchUp() })
    void startConnection().then(catchUp)
    return () => {
      active = false
      off(); offReconnect()
      if (conversationId) void invoke('LeaveConversation', conversationId).catch(() => {})
    }
  }, [cache, conversationId])
}
