import { useQuery, useMutation, useQueryClient } from '@tanstack/react-query'
import { Plug, Unplug, RefreshCw, CheckCircle, AlertCircle, ExternalLink } from 'lucide-react'
import { apiClient } from '../../lib/apiClient'
import type { MetaStatusResponse } from '../../lib/types'

export default function MetaIntegration() {
  const queryClient = useQueryClient()

  const { data: status, isLoading } = useQuery({
    queryKey: ['meta-status'],
    queryFn: () => apiClient.get<MetaStatusResponse>('/admin/meta/status'),
  })

  const connect = useMutation({
    mutationFn: () => apiClient.post<{ url: string; state: string }>('/admin/meta/connect'),
    onSuccess: (data) => {
      window.open(data.url, '_blank')
    },
  })

  const sync = useMutation({
    mutationFn: () => apiClient.post<{ pageCount: number; pages: unknown[] }>('/admin/meta/sync'),
    onSuccess: () => {
      queryClient.invalidateQueries({ queryKey: ['meta-status'] })
    },
  })

  const subscribe = useMutation({
    mutationFn: () => apiClient.post<{ status: string }>('/admin/meta/subscribe'),
    onSuccess: () => {
      queryClient.invalidateQueries({ queryKey: ['meta-status'] })
    },
  })

  const disconnect = useMutation({
    mutationFn: () => apiClient.delete<void>('/admin/meta'),
    onSuccess: () => {
      queryClient.invalidateQueries({ queryKey: ['meta-status'] })
    },
  })

  if (isLoading) return <div className='text-gray-400 text-sm'>Dang tai...</div>

  const isConnected = status?.status === 'active'
  const needsReconnect = status?.status === 'reconnect_required'

  return (
    <div className='space-y-6'>
      <h2 className='text-lg font-semibold text-gray-900'>Meta Business Suite</h2>

      {/* Connection Status */}
      <div className='bg-white rounded-lg border border-gray-200 p-6'>
        <div className='flex items-center justify-between mb-4'>
          <div className='flex items-center gap-3'>
            {isConnected ? (
              <CheckCircle size={24} className='text-green-500' />
            ) : needsReconnect ? (
              <AlertCircle size={24} className='text-yellow-500' />
            ) : (
              <Plug size={24} className='text-gray-400' />
            )}
            <div>
              <h3 className='font-medium text-gray-900'>
                {isConnected ? 'Da ket noi' : needsReconnect ? 'Can ket noi lai' : 'Chua ket noi'}
              </h3>
              <p className='text-sm text-gray-500'>
                {isConnected
                  ? `Business ID: ${status?.clientBusinessId || 'N/A'}`
                  : 'Ket noi Meta de bat dau tu van Messenger/Instagram'}
              </p>
            </div>
          </div>
          <div className='flex gap-2'>
            {!isConnected && (
              <button
                onClick={() => connect.mutate()}
                disabled={connect.isPending}
                className='flex items-center gap-2 px-4 py-2 bg-blue-600 text-white rounded-lg text-sm font-medium hover:bg-blue-700 disabled:bg-blue-300'
              >
                <Plug size={16} /> {connect.isPending ? 'Dang ket noi...' : 'Connect Meta'}
              </button>
            )}
            {isConnected && (
              <>
                <button
                  onClick={() => sync.mutate()}
                  disabled={sync.isPending}
                  className='flex items-center gap-2 px-4 py-2 bg-green-500 text-white rounded-lg text-sm font-medium hover:bg-green-600 disabled:bg-green-300'
                >
                  <RefreshCw size={16} /> {sync.isPending ? 'Dang dong bo...' : 'Dong bo pages'}
                </button>
                <button
                  onClick={() => subscribe.mutate()}
                  disabled={subscribe.isPending}
                  className='flex items-center gap-2 px-4 py-2 bg-violet-600 text-white rounded-lg text-sm font-medium hover:bg-violet-700 disabled:bg-violet-300'
                >
                  <RefreshCw size={16} /> {subscribe.isPending ? 'Dang subscribe...' : 'Subscribe webhooks'}
                </button>
                <button
                  onClick={() => disconnect.mutate()}
                  disabled={disconnect.isPending}
                  className='flex items-center gap-2 px-4 py-2 border border-red-300 text-red-600 rounded-lg text-sm font-medium hover:bg-red-50'
                >
                  <Unplug size={16} /> Ngat ket noi
                </button>
              </>
            )}
          </div>
        </div>

        {status?.lastError && (
          <div className='p-3 bg-red-50 border border-red-200 rounded-lg text-sm text-red-700'>
            {status.lastError}
          </div>
        )}
      </div>

      {/* Pages */}
      {isConnected && status?.pages && status.pages.length > 0 && (
        <div className='bg-white rounded-lg border border-gray-200 p-6'>
          <h3 className='font-medium text-gray-900 mb-3'>Pages da dong bo</h3>
          <div className='space-y-2'>
            {status.pages.map(page => (
              <div key={page.id} className='flex items-center justify-between p-3 bg-gray-50 rounded-lg'>
                <div className='flex items-center gap-3'>
                  <div className='w-8 h-8 bg-blue-100 rounded-lg flex items-center justify-center'>
                    <ExternalLink size={14} className='text-blue-600' />
                  </div>
                  <div>
                    <p className='text-sm font-medium text-gray-900'>{page.name}</p>
                    <p className='text-xs text-gray-500'>ID: {page.externalId}</p>
                  </div>
                </div>
                {page.isDefault && (
                  <span className='text-xs bg-green-100 text-green-700 px-2 py-0.5 rounded-full font-medium'>Mac dinh</span>
                )}
              </div>
            ))}
          </div>
        </div>
      )}
    </div>
  )
}
