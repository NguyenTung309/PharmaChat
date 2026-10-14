import { useState } from 'react'
import { BookOpen, Plug, Users, Brain, DollarSign } from 'lucide-react'
import KbManagement from './KbManagement'
import MetaIntegration from './MetaIntegration'
import UserManagement from './UserManagement'
import SelfLearning from './SelfLearning'
import CostMonitor from './CostMonitor'

type AdminTab = 'kb' | 'meta' | 'users' | 'self-learning' | 'cost'

const tabs: { key: AdminTab; label: string; icon: React.ReactNode }[] = [
  { key: 'kb', label: 'Knowledge Base', icon: <BookOpen size={16} /> },
  { key: 'meta', label: 'Meta Integration', icon: <Plug size={16} /> },
  { key: 'users', label: 'Nguoi dung', icon: <Users size={16} /> },
  { key: 'self-learning', label: 'Self-learning', icon: <Brain size={16} /> },
  { key: 'cost', label: 'Chi phi', icon: <DollarSign size={16} /> },
]

export default function AdminLayout() {
  const [activeTab, setActiveTab] = useState<AdminTab>('kb')

  return (
    <div className='h-screen flex flex-col bg-gray-50'>
      <div className='bg-white border-b border-gray-200 px-6 py-4'>
        <h1 className='text-xl font-bold text-gray-900 mb-4'>Quan tri he thong</h1>
        <div className='flex gap-1'>
          {tabs.map(tab => (
            <button
              key={tab.key}
              onClick={() => setActiveTab(tab.key)}
              className={'flex items-center gap-2 px-4 py-2 text-sm font-medium rounded-lg transition-colors ' +
                (activeTab === tab.key
                  ? 'bg-green-500 text-white'
                  : 'text-gray-600 hover:bg-gray-100')
              }
            >
              {tab.icon}
              {tab.label}
            </button>
          ))}
        </div>
      </div>
      <div className='flex-1 overflow-y-auto p-6'>
        {activeTab === 'kb' && <KbManagement />}
        {activeTab === 'meta' && <MetaIntegration />}
        {activeTab === 'users' && <UserManagement />}
        {activeTab === 'self-learning' && <SelfLearning />}
        {activeTab === 'cost' && <CostMonitor />}
      </div>
    </div>
  )
}
