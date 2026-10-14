import { useNavigate } from 'react-router-dom'
import { MessageSquare, Users, ShoppingCart, BarChart3, Settings, LogOut, Bot, Shield } from 'lucide-react'
import { useAuthStore } from '../../stores/authStore'

const navItems = [
  { icon: MessageSquare, label: 'Hoi thoai', href: '/' },
  { icon: Users, label: 'Khach hang', href: '/contacts' },
  { icon: ShoppingCart, label: 'San pham', href: '/products' },
  { icon: BarChart3, label: 'Don hang', href: '/orders' },
  { icon: Settings, label: 'Bao cao', href: '/reports' },
]

export default function Sidebar() {
  const user = useAuthStore((s) => s.user)
  const logout = useAuthStore((s) => s.logout)
  const navigate = useNavigate()

  const handleLogout = () => {
    logout()
    navigate('/login', { replace: true })
  }

  const initials = user?.displayName
    ? user.displayName.split(' ').map(n => n[0]).join('').slice(0, 2).toUpperCase()
    : 'U'

  const isAdmin = user?.role === 'Admin'

  return (
    <aside className='w-60 bg-[#1a3a2a] flex flex-col h-screen'>
      <div className='p-4 border-b border-[#2d5a42]'>
        <div className='flex items-center gap-2'>
          <div className='w-8 h-8 bg-green-500 rounded-lg flex items-center justify-center'>
            <Bot size={20} className='text-white' />
          </div>
          <div>
            <h1 className='text-white font-semibold text-sm'>Pharma AI</h1>
            <p className='text-[#8fbc8f] text-xs'>AI Sales Assistant</p>
          </div>
        </div>
      </div>
      <nav className='flex-1 py-4'>
        {navItems.map((item) => (
          <a
            key={item.href}
            href={item.href}
            className='flex items-center gap-3 px-4 py-2.5 text-sm text-[#8fbc8f] hover:bg-[#2d5a42] hover:text-white transition-colors'
          >
            <item.icon size={18} />
            <span>{item.label}</span>
          </a>
        ))}
        {isAdmin && (
          <a
            href='/admin'
            className='flex items-center gap-3 px-4 py-2.5 text-sm text-yellow-400 hover:bg-[#2d5a42] hover:text-white transition-colors mt-2 border-t border-[#2d5a42] pt-4'
          >
            <Shield size={18} />
            <span>Quan tri</span>
          </a>
        )}
      </nav>
      <div className='p-4 border-t border-[#2d5a42]'>
        <div className='flex items-center gap-3'>
          <div className='w-9 h-9 bg-green-600 rounded-full flex items-center justify-center text-white text-sm font-medium'>{initials}</div>
          <div className='flex-1 min-w-0'>
            <p className='text-white text-sm font-medium truncate'>{user?.displayName || 'Nguoi dung'}</p>
            <p className='text-[#8fbc8f] text-xs truncate'>{user?.role || 'Sale'}</p>
          </div>
          <button onClick={handleLogout} className='text-[#8fbc8f] hover:text-white transition-colors' title='Dang xuat'>
            <LogOut size={16} />
          </button>
        </div>
      </div>
    </aside>
  )
}
