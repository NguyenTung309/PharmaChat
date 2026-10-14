import { useQuery } from '@tanstack/react-query'
import { DollarSign, AlertTriangle, CheckCircle } from 'lucide-react'
import { apiClient } from '../../lib/apiClient'

interface CostReport {
  tenantId: string
  month: string
  costUsd: number
  capUsd: number
  remainingUsd: number
  isCapReached: boolean
}

export default function CostMonitor() {
  const user = JSON.parse(localStorage.getItem('pharmachat_user') || '{}')
  const tenantId: string | undefined = user?.tenantId

  const { data: cost, isLoading, error } = useQuery({
    queryKey: ['costs', tenantId],
    queryFn: () => apiClient.get<CostReport>(`/admin/costs/${tenantId}`),
    enabled: !!tenantId,
    refetchInterval: 30_000,
  })

  if (!tenantId) {
    return <div className='text-sm text-gray-500'>Khong tim thay tenant.</div>
  }

  if (isLoading) return <div className='text-gray-400 text-sm'>Dang tai...</div>
  if (error) return <div className='text-red-500 text-sm'>Khong the tai du lieu chi phi.</div>
  if (!cost) return null

  const pct = cost.capUsd > 0 ? Math.min(100, (cost.costUsd / cost.capUsd) * 100) : 0
  const barColor = cost.isCapReached ? 'bg-red-500' : pct >= 80 ? 'bg-yellow-500' : 'bg-green-500'

  return (
    <div className='space-y-6'>
      <div className='flex items-center justify-between'>
        <h2 className='text-lg font-semibold text-gray-900'>Chi phi LLM thang {cost.month}</h2>
        {cost.isCapReached ? (
          <span className='flex items-center gap-1 text-xs font-medium text-red-700 bg-red-100 px-2 py-1 rounded-full'>
            <AlertTriangle size={14} /> Da dat han muc
          </span>
        ) : (
          <span className='flex items-center gap-1 text-xs font-medium text-green-700 bg-green-100 px-2 py-1 rounded-full'>
            <CheckCircle size={14} /> Hoat dong binh thuong
          </span>
        )}
      </div>

      <div className='bg-white rounded-lg border border-gray-200 p-6 space-y-4'>
        <div className='flex items-baseline gap-2'>
          <DollarSign size={24} className='text-gray-400' />
          <span className='text-3xl font-bold text-gray-900'>${cost.costUsd.toFixed(4)}</span>
          <span className='text-gray-500'>/ ${cost.capUsd.toFixed(2)}</span>
        </div>

        <div className='w-full bg-gray-200 rounded-full h-3'>
          <div className={`h-3 rounded-full ${barColor}`} style={{ width: `${pct}%` }} />
        </div>

        <div className='flex justify-between text-sm text-gray-600'>
          <span>{pct.toFixed(1)}% han muc da dung</span>
          <span>Con lai: ${cost.remainingUsd.toFixed(4)}</span>
        </div>
      </div>

      <div className='bg-blue-50 border border-blue-200 rounded-lg p-4 text-sm text-blue-800'>
        Chi phi duoc luu tru Redis theo tung thang, tu dong reset khi sang thang moi.
        Han muc co the cau hinh theo tenant trong <code className='bg-blue-100 px-1 rounded'>CostTracker:TenantCaps</code>.
      </div>
    </div>
  )
}
