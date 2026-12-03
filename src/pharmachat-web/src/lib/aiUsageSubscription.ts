import type { QueryClient } from '@tanstack/react-query'
import { onEvent, onReconnected } from './signalRClient'
import type { AiUsageChanged } from './signalRClient'

export function subscribeAiUsage(cache: QueryClient, tenantId: string): () => void {
  let active = true
  const invalidate = () => {
    if (active) void cache.invalidateQueries({ queryKey: ['ai-usage', tenantId] })
  }
  const offEvent = onEvent<AiUsageChanged>('AiUsageChanged', invalidate)
  const offReconnect = onReconnected(invalidate)
  return () => {
    active = false
    offEvent()
    offReconnect()
  }
}
