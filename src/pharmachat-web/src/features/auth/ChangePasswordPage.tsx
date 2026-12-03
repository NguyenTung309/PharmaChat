import { useState } from 'react'
import { useNavigate } from 'react-router-dom'
import { useAuthStore } from '../../stores/authStore'

export default function ChangePasswordPage() {
  const [currentPassword, setCurrentPassword] = useState('')
  const [newPassword, setNewPassword] = useState('')
  const [confirmation, setConfirmation] = useState('')
  const [error, setError] = useState('')
  const [isSubmitting, setIsSubmitting] = useState(false)
  const { changePassword, logout, user } = useAuthStore()
  const navigate = useNavigate()

  const submit = async (event: React.FormEvent) => {
    event.preventDefault()
    setError('')
    if (newPassword !== confirmation) {
      setError('Mật khẩu xác nhận chưa khớp.')
      return
    }
    setIsSubmitting(true)
    try {
      await changePassword(currentPassword, newPassword)
      navigate('/', { replace: true })
    } catch (failure) {
      setError(failure instanceof Error ? failure.message : 'Không thể đổi mật khẩu. Vui lòng thử lại.')
    } finally {
      setIsSubmitting(false)
    }
  }

  return (
    <main className="min-h-dvh bg-pharma-canvas flex items-center justify-center p-4">
      <section className="w-full max-w-md rounded-xl border border-pharma-border bg-white p-6 shadow-sm sm:p-8">
        <img src='/brand/pharma-ai-logo.svg' alt='Pharma AI' width='40' height='40' className='mb-5 size-10' />
        <h1 className="text-2xl font-semibold text-gray-900">Đổi mật khẩu</h1>
        <p className="mt-2 mb-6 text-sm text-gray-600">
          {user?.mustChangePassword
            ? 'Vui lòng thay mật khẩu khởi tạo để tiếp tục sử dụng PharmaChat.'
            : 'Chọn mật khẩu mới để bảo vệ tài khoản PharmaChat.'}
        </p>
        {error && <p role="alert" className="mb-4 rounded border border-red-200 bg-red-50 p-3 text-sm text-red-700">{error}</p>}
        <form onSubmit={submit} className="space-y-4">
          <div>
            <label htmlFor="current-password" className="mb-1 block text-sm font-medium">Mật khẩu hiện tại</label>
            <input id="current-password" type="password" autoComplete="current-password" required disabled={isSubmitting}
              value={currentPassword} onChange={e => setCurrentPassword(e.target.value)}
              className="w-full rounded border border-gray-300 px-3 py-2 focus:outline-none focus:ring-2 focus:ring-green-500" />
          </div>
          <div>
            <label htmlFor="new-password" className="mb-1 block text-sm font-medium">Mật khẩu mới</label>
            <input id="new-password" type="password" autoComplete="new-password" required minLength={12} maxLength={128}
              disabled={isSubmitting} value={newPassword} onChange={e => setNewPassword(e.target.value)}
              aria-describedby="password-help"
              className="w-full rounded border border-gray-300 px-3 py-2 focus:outline-none focus:ring-2 focus:ring-green-500" />
            <p id="password-help" className="mt-1 text-xs text-gray-500">Từ 12 đến 128 ký tự, khác mật khẩu hiện tại.</p>
          </div>
          <div>
            <label htmlFor="confirm-password" className="mb-1 block text-sm font-medium">Xác nhận mật khẩu mới</label>
            <input id="confirm-password" type="password" autoComplete="new-password" required minLength={12} maxLength={128}
              disabled={isSubmitting} value={confirmation} onChange={e => setConfirmation(e.target.value)}
              className="w-full rounded border border-gray-300 px-3 py-2 focus:outline-none focus:ring-2 focus:ring-green-500" />
          </div>
          <button type="submit" disabled={isSubmitting}
            className="w-full rounded bg-green-500 py-2 font-medium text-white hover:bg-green-600 disabled:opacity-50">
            {isSubmitting ? 'Đang lưu...' : 'Lưu mật khẩu mới'}
          </button>
          <button type="button" disabled={isSubmitting} onClick={() => { void logout() }}
            className="w-full py-2 text-sm text-gray-600 hover:text-gray-900">Đăng xuất</button>
        </form>
      </section>
    </main>
  )
}
