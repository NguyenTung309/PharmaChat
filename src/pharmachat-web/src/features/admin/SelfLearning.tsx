import { useState } from 'react'
import { useQuery, useMutation, useQueryClient } from '@tanstack/react-query'
import { CheckCircle, XCircle, Play, Clock, Filter, Save } from 'lucide-react'
import { apiClient } from '../../lib/apiClient'

interface KbSuggestion {
  id: string
  moduleCode: string
  question: string
  suggestedAnswer: string
  frequency: number
  status: string
  createdAt: string
}

export default function SelfLearning() {
  const queryClient = useQueryClient()
  const [filter, setFilter] = useState<string>('pending')
  const [editingId, setEditingId] = useState<string | null>(null)
  const [draft, setDraft] = useState<{ question: string; suggestedAnswer: string; moduleCode: string }>({ question: '', suggestedAnswer: '', moduleCode: '' })

  const { data: suggestions, isLoading } = useQuery({
    queryKey: ['suggestions', filter],
    queryFn: () => apiClient.get<KbSuggestion[]>(`/admin/suggestions?status=${filter}`),
  })

  const update = useMutation({
    mutationFn: ({ id, question, suggestedAnswer, moduleCode }: { id: string; question: string; suggestedAnswer: string; moduleCode: string }) =>
      apiClient.put(`/admin/suggestions/${id}`, { question, suggestedAnswer, moduleCode }),
    onSuccess: () => queryClient.invalidateQueries({ queryKey: ['suggestions'] }),
  })

  const approve = useMutation({
    mutationFn: (id: string) => apiClient.post(`/admin/suggestions/${id}/approve`),
    onSuccess: () => queryClient.invalidateQueries({ queryKey: ['suggestions'] }),
  })

  const reject = useMutation({
    mutationFn: (id: string) => apiClient.post(`/admin/suggestions/${id}/reject`),
    onSuccess: () => queryClient.invalidateQueries({ queryKey: ['suggestions'] }),
  })

  const analyze = useMutation({
    mutationFn: () => apiClient.post<{ count: number }>('/admin/suggestions/analyze'),
    onSuccess: () => queryClient.invalidateQueries({ queryKey: ['suggestions'] }),
  })

  const startEdit = (s: KbSuggestion) => {
    setEditingId(s.id)
    setDraft({ question: s.question, suggestedAnswer: s.suggestedAnswer, moduleCode: s.moduleCode })
  }

  const saveEdit = async () => {
    if (!editingId) return
    await update.mutateAsync({ id: editingId, ...draft })
    setEditingId(null)
  }

  return (
    <div className='space-y-6'>
      <div className='flex items-center justify-between'>
        <h2 className='text-lg font-semibold text-gray-900'>Self-learning Pipeline</h2>
        <button
          onClick={() => analyze.mutate()}
          disabled={analyze.isPending}
          className='flex items-center gap-2 px-4 py-2 bg-blue-600 text-white rounded-lg text-sm font-medium hover:bg-blue-700 disabled:bg-blue-300'
        >
          <Play size={16} /> {analyze.isPending ? 'Dang phan tich...' : 'Phan tich ngay'}
        </button>
      </div>

      <div className='bg-white rounded-lg border border-gray-200 p-4'>
        <p className='text-sm text-gray-600 mb-3'>
          Self-learning tu dong phan tich chat logs va goi y them cau hoi moi vao Knowledge Base.
          Moi 12h, he thong tu dong chay. Hoac bam "Phan tich ngay" de trigger thu cong.
        </p>
        <div className='flex items-center gap-2 text-xs text-gray-500'>
          <Clock size={14} />
          <span>Lich trinh: moi 12h (00:00, 12:00)</span>
        </div>
      </div>

      <div className='flex items-center gap-2'>
        <Filter size={14} className='text-gray-400' />
        {['pending', 'approved', 'rejected'].map(s => (
          <button
            key={s}
            onClick={() => setFilter(s)}
            className={'px-3 py-1.5 text-xs font-medium rounded-lg ' +
              (filter === s ? 'bg-green-500 text-white' : 'bg-gray-100 text-gray-600 hover:bg-gray-200')
            }
          >
            {s === 'pending' ? 'Cho duyet' : s === 'approved' ? 'Da duyet' : 'Da tu choi'}
          </button>
        ))}
      </div>

      {isLoading && <div className='text-gray-400 text-sm'>Dang tai...</div>}

      {!isLoading && (!suggestions || suggestions.length === 0) && (
        <div className='text-center text-gray-400 text-sm py-8'>Khong co suggestion nao</div>
      )}

      <div className='space-y-3'>
        {suggestions?.map(s => (
          <div key={s.id} className='bg-white rounded-lg border border-gray-200 p-4'>
            <div className='flex items-start justify-between'>
              <div className='flex-1 space-y-3'>
                <div className='flex items-center gap-2'>
                  <span className='text-xs font-mono bg-gray-100 px-2 py-0.5 rounded'>{s.moduleCode}</span>
                  <span className='text-xs text-gray-500'>xuathien {s.frequency} lan</span>
                </div>

                {editingId === s.id ? (
                  <div className='space-y-3'>
                    <div>
                      <label className='block text-xs text-gray-500 mb-1'>Module</label>
                      <input
                        className='w-full border border-gray-300 rounded-lg px-3 py-2 text-sm'
                        value={draft.moduleCode}
                        onChange={e => setDraft(p => ({ ...p, moduleCode: e.target.value }))}
                      />
                    </div>
                    <div>
                      <label className='block text-xs text-gray-500 mb-1'>Cau hoi</label>
                      <input
                        className='w-full border border-gray-300 rounded-lg px-3 py-2 text-sm'
                        value={draft.question}
                        onChange={e => setDraft(p => ({ ...p, question: e.target.value }))}
                      />
                    </div>
                    <div>
                      <label className='block text-xs text-gray-500 mb-1'>Cau tra loi goi y</label>
                      <textarea
                        rows={3}
                        className='w-full border border-gray-300 rounded-lg px-3 py-2 text-sm'
                        value={draft.suggestedAnswer}
                        onChange={e => setDraft(p => ({ ...p, suggestedAnswer: e.target.value }))}
                      />
                    </div>
                  </div>
                ) : (
                  <>
                    <h4 className='font-medium text-gray-900 mb-1'>"{s.question}"</h4>
                    <p className='text-sm text-gray-600 whitespace-pre-wrap'>{s.suggestedAnswer}</p>
                  </>
                )}
              </div>

              {s.status === 'pending' && (
                <div className='flex gap-1 ml-4 shrink-0'>
                  {editingId === s.id ? (
                    <>
                      <button
                        onClick={saveEdit}
                        disabled={update.isPending}
                        className='flex items-center gap-1 px-3 py-1.5 bg-blue-500 text-white text-xs rounded-lg hover:bg-blue-600'
                      >
                        <Save size={12} /> Luu
                      </button>
                      <button
                        onClick={() => setEditingId(null)}
                        className='px-3 py-1.5 bg-gray-100 text-gray-700 text-xs rounded-lg hover:bg-gray-200'
                      >
                        Huy
                      </button>
                    </>
                  ) : (
                    <>
                      <button
                        onClick={() => startEdit(s)}
                        className='px-3 py-1.5 bg-gray-100 text-gray-700 text-xs rounded-lg hover:bg-gray-200'
                      >
                        Sua
                      </button>
                      <button
                        onClick={() => approve.mutate(s.id)}
                        disabled={approve.isPending}
                        className='flex items-center gap-1 px-3 py-1.5 bg-green-500 text-white text-xs rounded-lg hover:bg-green-600'
                      >
                        <CheckCircle size={12} /> Duyet
                      </button>
                      <button
                        onClick={() => reject.mutate(s.id)}
                        disabled={reject.isPending}
                        className='flex items-center gap-1 px-3 py-1.5 bg-red-500 text-white text-xs rounded-lg hover:bg-red-600'
                      >
                        <XCircle size={12} /> Tu choi
                      </button>
                    </>
                  )}
                </div>
              )}

              {s.status !== 'pending' && (
                <span className={'text-xs px-2 py-0.5 rounded-full font-medium shrink-0 ml-4 ' +
                  (s.status === 'approved' ? 'bg-green-100 text-green-700' : 'bg-red-100 text-red-700')
                }>
                  {s.status === 'approved' ? 'Da duyet' : 'Da tu choi'}
                </span>
              )}
            </div>
          </div>
        ))}
      </div>
    </div>
  )
}
