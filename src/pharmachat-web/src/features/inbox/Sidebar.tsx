import { useState } from 'react'
import { Link, useLocation } from 'react-router-dom'
import { BookOpen, DollarSign, LogOut, MessageSquare, Shield, Settings, ShoppingBag } from 'lucide-react'
import { useAuthStore } from '../../stores/authStore'
import { useLeaveAction } from '../../components/LeaveActionContext'

export default function Sidebar({ mobile = false, onNavigate }: { mobile?: boolean; onNavigate?: () => void }) {
  const user = useAuthStore(s => s.user)
  const logout = useAuthStore(s => s.logout)
  const leave = useLeaveAction()
  const [loggingOut, setLoggingOut] = useState(false)
  const { pathname, search } = useLocation()
  const tab = new URLSearchParams(search).get('tab') ?? 'kb'
  const knowledgeTab = ['kb', 'self-learning'].includes(tab)
  const expanded = mobile ? '' : 'md:hidden wide:block'
  const items = [
    { icon: ShoppingBag, label: 'Đơn hàng', href: '/orders', active: pathname === '/orders' || pathname.startsWith('/orders/') },
    { icon: MessageSquare, label: 'Hội thoại', href: '/', active: pathname === '/' },
    { icon: DollarSign, label: 'Chi phí AI', href: '/ai-costs', active: pathname === '/ai-costs' },
    { icon: BookOpen, label: 'Kho tri thức', href: '/knowledge-base', active: pathname === '/knowledge-base' || (pathname.startsWith('/admin') && knowledgeTab) },
    { icon: Settings, label: 'Cấu hình', href: '/settings?tab=llm', active: pathname === '/settings' },
    ...(user?.role === 'Admin' ? [{ icon: Shield, label: 'Quản trị', href: '/admin?tab=meta', active: pathname.startsWith('/admin') && !knowledgeTab }] : []),
  ]
  const initials = user?.displayName.trim().split(/\s+/).map(part => part[0]).join('').slice(0, 2).toUpperCase() || 'U'

  return (
    <aside className={`flex h-full min-h-0 flex-col bg-pharma-sidebar text-white ${mobile ? 'w-full' : 'w-18 wide:w-60'}`}>
      <Link to='/' aria-label='Pharma AI — về Hội thoại' onClick={onNavigate}
        className={`flex h-20 shrink-0 items-center gap-3 border-b border-white/10 px-4 ${mobile ? 'pr-14' : 'justify-center wide:justify-start'}`}>
        <img src='/brand/pharma-ai-logo.svg' alt='' width='36' height='36' className='size-9 shrink-0' />
        <span className={`min-w-0 ${expanded}`}>
          <span className='block text-lg font-semibold leading-6'>Pharma AI</span>
          <span className='block whitespace-nowrap text-[11px] leading-4 text-emerald-100'>AI Sales Assistant</span>
        </span>
      </Link>
      <nav aria-label='Điều hướng chính' className='min-h-0 flex-1 space-y-1 overflow-y-auto px-2 py-5'>
        {items.map(item => (
          <Link key={item.href} to={item.href} aria-label={item.label} title={item.label}
            aria-current={item.active ? 'page' : undefined} onClick={onNavigate}
            className={`flex min-h-11 items-center gap-3 rounded-md border-l-2 px-3 text-sm font-medium transition-colors ${mobile ? '' : 'justify-center wide:justify-start'} ${item.active ? 'border-emerald-200 bg-white/12 text-white' : 'border-transparent text-emerald-50 hover:bg-white/8'}`}>
            <item.icon size={20} className='shrink-0' aria-hidden='true' />
            <span className={expanded}>{item.label}</span>
          </Link>
        ))}
      </nav>
      <div className='shrink-0 border-t border-white/10 px-3 py-4'>
        <div className={`flex items-center gap-3 ${mobile ? '' : 'flex-col wide:flex-row'}`}>
          <span className='flex size-9 shrink-0 items-center justify-center rounded-full bg-white/15 text-xs font-semibold' aria-hidden='true'>{initials}</span>
          <div className={`min-w-0 flex-1 ${expanded}`}>
            <p className='truncate text-sm font-medium' title={user?.displayName}>{user?.displayName}</p>
            <p className='text-xs text-emerald-100'>{user?.role === 'Admin' ? 'Quản trị viên' : 'Nhân viên bán hàng'}</p>
          </div>
          <button type='button' aria-label='Đăng xuất' title='Đăng xuất' disabled={loggingOut}
            className='flex size-11 shrink-0 items-center justify-center rounded-md text-emerald-50 hover:bg-white/10 disabled:opacity-50'
            onClick={() => leave.confirm(() => { setLoggingOut(true); void logout() })}>
            <LogOut size={18} />
          </button>
        </div>
      </div>
    </aside>
  )
}
