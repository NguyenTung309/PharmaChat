import { useState } from 'react'
import { useQuery, useMutation, useQueryClient } from '@tanstack/react-query'
import { UserPlus, Lock, Unlock, Users } from 'lucide-react'
import { apiClient } from '../../lib/apiClient'

interface RegisterResult {
  message: string
  userId: string
}

interface UserListItem {
  id: string
  displayName: string
  email: string
  isActive: boolean
  createdAt: string
}

export default function UserManagement() {
  const [showForm, setShowForm] = useState(false)
  const [email, setEmail] = useState('')
  const [password, setPassword] = useState('')
  const [displayName, setDisplayName] = useState('')
  const [success, setSuccess] = useState('')
  const queryClient = useQueryClient()

  const usersQuery = useQuery({
    queryKey: ['admin-users'],
    queryFn: () => apiClient.get<UserListItem[]>('/auth/users'),
  })

  const register = useMutation({
    mutationFn: (data: { email: string; password: string; displayName: string; tenantSlug: string }) =>
      apiClient.post<RegisterResult>('/auth/register', data, { skipAuth: false }),
    onSuccess: (data) => {
      setSuccess(`Dang ky thanh cong: ${data.message} (ID: ${data.userId})`)
      setEmail('')
      setPassword('')
      setDisplayName('')
      setShowForm(false)
      queryClient.invalidateQueries({ queryKey: ['admin-users'] })
      setTimeout(() => setSuccess(''), 4000)
    },
  })

  const toggle = useMutation({
    mutationFn: (id: string) => apiClient.put<UserListItem>(`/auth/users/${id}/toggle`),
    onSuccess: () => queryClient.invalidateQueries({ queryKey: ['admin-users'] }),
  })

  return (
    <div className='space-y-6'>
      <div className='flex items-center justify-between'>
        <h2 className='text-lg font-semibold text-gray-900 flex items-center gap-2'>
          <Users size={20} /> Quan ly nguoi dung
        </h2>
        <button
          onClick={() => setShowForm(!showForm)}
          className='flex items-center gap-2 px-4 py-2 bg-green-500 text-white rounded-lg text-sm font-medium hover:bg-green-600 transition-colors'
        >
          <UserPlus size={16} /> Them nguoi dung
        </button>
      </div>

      {success && (
        <div className='p-3 bg-green-50 border border-green-200 rounded-lg text-sm text-green-700'>{success}</div>
      )}

      {showForm && (
        <div className='bg-white rounded-lg border border-gray-200 p-4 space-y-3'>
          <h3 className='font-medium text-gray-900'>Dang ky nguoi dung moi</h3>
          <div className='grid grid-cols-2 gap-3'>
            <input
              value={displayName}
              onChange={e => setDisplayName(e.target.value)}
              placeholder='Ten hien thi'
              className='px-3 py-2 border border-gray-300 rounded-lg text-sm focus:outline-none focus:ring-2 focus:ring-green-500'
            />
            <input
              value={email}
              onChange={e => setEmail(e.target.value)}
              type='email'
              placeholder='Email'
              className='px-3 py-2 border border-gray-300 rounded-lg text-sm focus:outline-none focus:ring-2 focus:ring-green-500'
            />
          </div>
          <input
            value={password}
            onChange={e => setPassword(e.target.value)}
            type='password'
            placeholder='Mat khau'
            className='w-full px-3 py-2 border border-gray-300 rounded-lg text-sm focus:outline-none focus:ring-2 focus:ring-green-500'
          />
          <div className='flex gap-2'>
            <button
              onClick={() => register.mutate({ email, password, displayName, tenantSlug: 'huyen-song-khoe' })}
              disabled={!email || !password || !displayName || register.isPending}
              className='px-4 py-2 bg-green-500 text-white rounded-lg text-sm font-medium hover:bg-green-600 disabled:bg-gray-300'
            >
              {register.isPending ? 'Dang xu ly...' : 'Dang ky'}
            </button>
            <button onClick={() => setShowForm(false)} className='px-4 py-2 text-gray-600 text-sm'>Huy</button>
          </div>
          {register.isError && <p className='text-sm text-red-600'>{(register.error as Error).message}</p>}
        </div>
      )}

      <div className='bg-white rounded-lg border border-gray-200 overflow-hidden'>
        <div className='px-4 py-3 border-b border-gray-100'>
          <h3 className='font-medium text-gray-900'>Danh sach nguoi dung ({usersQuery.data?.length ?? 0})</h3>
        </div>
        {usersQuery.isLoading && <p className='p-4 text-sm text-gray-400'>Dang tai...</p>}
        {usersQuery.isError && <p className='p-4 text-sm text-red-500'>Khong the tai danh sach.</p>}
        {usersQuery.data && usersQuery.data.length === 0 && (
          <p className='p-4 text-sm text-gray-500'>Chua co nguoi dung nao.</p>
        )}
        {usersQuery.data && usersQuery.data.length > 0 && (
          <table className='w-full text-sm'>
            <thead className='bg-gray-50 text-gray-500 text-xs uppercase'>
              <tr>
                <th className='px-4 py-2 text-left'>Ten</th>
                <th className='px-4 py-2 text-left'>Email</th>
                <th className='px-4 py-2 text-left'>Trang thai</th>
                <th className='px-4 py-2 text-right'>Hanh dong</th>
              </tr>
            </thead>
            <tbody>
              {usersQuery.data.map(u => (
                <tr key={u.id} className='border-t border-gray-100 hover:bg-gray-50'>
                  <td className='px-4 py-2 font-medium text-gray-900'>{u.displayName}</td>
                  <td className='px-4 py-2 text-gray-600'>{u.email}</td>
                  <td className='px-4 py-2'>
                    <span className={'inline-flex items-center gap-1 px-2 py-0.5 rounded-full text-xs font-medium ' +
                      (u.isActive ? 'bg-green-100 text-green-700' : 'bg-red-100 text-red-700')}>
                      {u.isActive ? 'Hoat dong' : 'Da khoa'}
                    </span>
                  </td>
                  <td className='px-4 py-2 text-right'>
                    <button
                      onClick={() => toggle.mutate(u.id)}
                      disabled={toggle.isPending}
                      className={'inline-flex items-center gap-1 px-3 py-1 rounded text-xs font-medium ' +
                        (u.isActive
                          ? 'bg-red-50 text-red-700 hover:bg-red-100'
                          : 'bg-green-50 text-green-700 hover:bg-green-100')}
                    >
                      {u.isActive ? <Lock size={12} /> : <Unlock size={12} />}
                      {u.isActive ? 'Khoa' : 'Mo khoa'}
                    </button>
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        )}
      </div>
    </div>
  )
}
