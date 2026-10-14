import { useState } from 'react'
import { useQuery, useMutation, useQueryClient } from '@tanstack/react-query'
import { Plus, Trash2, ArrowDown, ArrowUp, FileText } from 'lucide-react'
import { apiClient } from '../../lib/apiClient'
import type { KbModule, KbModuleDetail, KbVersion } from '../../lib/types'

export default function KbManagement() {
  const queryClient = useQueryClient()
  const [selectedModule, setSelectedModule] = useState<string | null>(null)
  const [showCreate, setShowCreate] = useState(false)
  const [newCode, setNewCode] = useState('')
  const [newName, setNewName] = useState('')

  const { data: modules, isLoading } = useQuery({
    queryKey: ['kb-modules'],
    queryFn: () => apiClient.get<KbModule[]>('/kb/modules'),
  })

  const { data: moduleDetail } = useQuery({
    queryKey: ['kb-module', selectedModule],
    queryFn: () => apiClient.get<KbModuleDetail>(`/kb/modules/${selectedModule}`),
    enabled: !!selectedModule,
  })

  const createModule = useMutation({
    mutationFn: (data: { code: string; name: string }) =>
      apiClient.post<KbModule>('/kb/modules', data),
    onSuccess: () => {
      queryClient.invalidateQueries({ queryKey: ['kb-modules'] })
      setShowCreate(false)
      setNewCode('')
      setNewName('')
    },
  })

  const deleteModule = useMutation({
    mutationFn: (id: string) => apiClient.delete<void>(`/kb/modules/${id}`),
    onSuccess: () => {
      queryClient.invalidateQueries({ queryKey: ['kb-modules'] })
      setSelectedModule(null)
    },
  })

  const deployVersion = useMutation({
    mutationFn: (versionId: string) => apiClient.post<KbVersion>(`/kb/versions/${versionId}/deploy`),
    onSuccess: () => {
      queryClient.invalidateQueries({ queryKey: ['kb-module', selectedModule] })
    },
  })

  const rollbackVersion = useMutation({
    mutationFn: (versionId: string) => apiClient.post<KbVersion>(`/kb/versions/${versionId}/rollback`),
    onSuccess: () => {
      queryClient.invalidateQueries({ queryKey: ['kb-module', selectedModule] })
    },
  })

  return (
    <div className='space-y-6'>
      <div className='flex items-center justify-between'>
        <h2 className='text-lg font-semibold text-gray-900'>Knowledge Base Modules</h2>
        <button
          onClick={() => setShowCreate(true)}
          className='flex items-center gap-2 px-4 py-2 bg-green-500 text-white rounded-lg text-sm font-medium hover:bg-green-600 transition-colors'
        >
          <Plus size={16} /> Them module
        </button>
      </div>

      {showCreate && (
        <div className='bg-white rounded-lg border border-gray-200 p-4 space-y-3'>
          <h3 className='font-medium text-gray-900'>Tao module moi</h3>
          <div className='grid grid-cols-2 gap-3'>
            <input
              value={newCode}
              onChange={e => setNewCode(e.target.value)}
              placeholder='Code (VD: san-pham)'
              className='px-3 py-2 border border-gray-300 rounded-lg text-sm focus:outline-none focus:ring-2 focus:ring-green-500'
            />
            <input
              value={newName}
              onChange={e => setNewName(e.target.value)}
              placeholder='Ten module'
              className='px-3 py-2 border border-gray-300 rounded-lg text-sm focus:outline-none focus:ring-2 focus:ring-green-500'
            />
          </div>
          <div className='flex gap-2'>
            <button
              onClick={() => createModule.mutate({ code: newCode, name: newName })}
              disabled={!newCode || !newName}
              className='px-4 py-2 bg-green-500 text-white rounded-lg text-sm font-medium hover:bg-green-600 disabled:bg-gray-300'
            >
              Tao
            </button>
            <button onClick={() => setShowCreate(false)} className='px-4 py-2 text-gray-600 text-sm'>Huy</button>
          </div>
        </div>
      )}

      {isLoading && <div className='text-gray-400 text-sm'>Dang tai...</div>}

      <div className='grid grid-cols-1 md:grid-cols-2 lg:grid-cols-3 gap-4'>
        {modules?.map(mod => (
          <div
            key={mod.id}
            onClick={() => setSelectedModule(selectedModule === mod.id ? null : mod.id)}
            className={'bg-white rounded-lg border p-4 cursor-pointer transition-colors ' +
              (selectedModule === mod.id ? 'border-green-500 ring-2 ring-green-200' : 'border-gray-200 hover:border-gray-300')
            }
          >
            <div className='flex items-start justify-between mb-2'>
              <div>
                <h3 className='font-medium text-gray-900'>{mod.name}</h3>
                <p className='text-xs text-gray-500 font-mono'>{mod.code}</p>
              </div>
              <button
                onClick={(e) => { e.stopPropagation(); deleteModule.mutate(mod.id) }}
                className='text-gray-400 hover:text-red-500 transition-colors'
              >
                <Trash2 size={14} />
              </button>
            </div>
            <div className='flex items-center gap-2 text-xs text-gray-500'>
              <span className={'px-2 py-0.5 rounded-full font-medium ' +
                (mod.status === 'active' ? 'bg-green-100 text-green-700' : 'bg-gray-100 text-gray-600')
              }>{mod.status}</span>
              <span>{mod.versionCount} versions</span>
            </div>
          </div>
        ))}
      </div>

      {moduleDetail && (
        <div className='bg-white rounded-lg border border-gray-200 p-4'>
          <h3 className='font-semibold text-gray-900 mb-3'>Versions — {moduleDetail.name}</h3>
          <div className='space-y-2'>
            {moduleDetail.versions.map(v => (
              <div key={v.id} className='flex items-center justify-between p-3 bg-gray-50 rounded-lg'>
                <div className='flex items-center gap-3'>
                  <FileText size={16} className='text-gray-400' />
                  <div>
                    <span className='text-sm font-medium text-gray-900'>Version {v.version}</span>
                    <span className={'ml-2 text-xs px-2 py-0.5 rounded-full font-medium ' +
                      (v.status === 'deployed' ? 'bg-green-100 text-green-700' : 'bg-gray-100 text-gray-600')
                    }>{v.status}</span>
                  </div>
                  {v.accuracyScore !== null && (
                    <span className='text-xs text-gray-500'>Accuracy: {Math.round(v.accuracyScore * 100)}%</span>
                  )}
                </div>
                <div className='flex gap-1'>
                  {v.status !== 'deployed' && (
                    <button
                      onClick={() => deployVersion.mutate(v.id)}
                      className='flex items-center gap-1 px-3 py-1 bg-green-500 text-white text-xs rounded-lg hover:bg-green-600'
                    >
                      <ArrowUp size={12} /> Deploy
                    </button>
                  )}
                  {v.status === 'deployed' && moduleDetail.versions.some(x => x.status === 'archived') && (
                    <button
                      onClick={() => rollbackVersion.mutate(v.id)}
                      className='flex items-center gap-1 px-3 py-1 bg-yellow-500 text-white text-xs rounded-lg hover:bg-yellow-600'
                    >
                      <ArrowDown size={12} /> Rollback
                    </button>
                  )}
                </div>
              </div>
            ))}
          </div>
        </div>
      )}
    </div>
  )
}

