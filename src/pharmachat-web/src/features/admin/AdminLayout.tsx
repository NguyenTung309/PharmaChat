import { useEffect } from 'react'
import { Navigate, useSearchParams } from 'react-router-dom'
import { BookOpen, Plug, Users, Brain } from 'lucide-react'
import { useAuthStore } from '../../stores/authStore'
import KbManagement from './KbManagement'
import MetaIntegration from './MetaIntegration'
import UserManagement from './UserManagement'
import SelfLearning from './SelfLearning'

const tabs = [
  { key: 'kb', label: 'Kho tri thức', icon: BookOpen, adminOnly: false },
  { key: 'self-learning', label: 'Tự học', icon: Brain, adminOnly: false },
  { key: 'meta', label: 'Meta Integration', icon: Plug, adminOnly: true },
  { key: 'users', label: 'Người dùng', icon: Users, adminOnly: true },
]

export default function AdminLayout() {
  const [params, setParams] = useSearchParams()
  const isAdmin = useAuthStore(s => s.user?.role === 'Admin')
  const visibleTabs = tabs.filter(tab => !tab.adminOnly || isAdmin)
  const activeTab = visibleTabs.find(tab => tab.key === params.get('tab'))?.key ?? 'kb'
  const requestedTab = params.get('tab')
  useEffect(() => {
    if (activeTab !== 'kb' && requestedTab !== 'cost' && requestedTab !== activeTab) setParams({ tab: activeTab }, { replace: true })
  }, [requestedTab, activeTab, setParams])

  if (activeTab === 'kb' && requestedTab !== 'cost') return <KbManagement />
  if (requestedTab === 'cost') return <Navigate to='/ai-costs' replace />

  return (
    <div className='flex h-full min-h-0 min-w-0 flex-col bg-pharma-canvas'>
      <div className='shrink-0 border-b border-pharma-border bg-white px-3 py-3 md:px-6'>
        <nav aria-label='Các mục quản lý' className='flex flex-wrap gap-1'>
          {visibleTabs.map(tab => (
            <button key={tab.key} type='button' aria-pressed={activeTab === tab.key}
              onClick={() => setParams({ tab: tab.key })}
              className={`flex min-h-10 items-center gap-2 rounded-md px-3 py-2 text-sm font-medium transition-colors ${activeTab === tab.key ? 'bg-pharma-tint text-pharma-pressed' : 'text-pharma-secondary hover:bg-slate-100'}`}>
              <tab.icon size={16} aria-hidden='true' /> {tab.label}
            </button>
          ))}
        </nav>
      </div>
      <div className='min-h-0 min-w-0 flex-1 overflow-auto p-3 md:p-6'>
        {activeTab === 'meta' && <MetaIntegration />}
        {activeTab === 'users' && <UserManagement />}
        {activeTab === 'self-learning' && <SelfLearning />}
      </div>
    </div>
  )
}
