import { useEffect, useState, type RefObject } from 'react'
import { Menu, Radio } from 'lucide-react'
import { useLocation } from 'react-router-dom'
import NotificationPanel from '../../features/inbox/NotificationPanel'
import { onConnectionStateChange } from '../../lib/signalRClient'

const adminTitles: Record<string, string> = { kb: 'Kho tri thức', 'self-learning': 'Tự học từ hội thoại', cost: 'Chi phí AI' }

export default function AppHeader({ menuTrigger, menuOpen, onOpenMenu }: {
  menuTrigger: RefObject<HTMLButtonElement | null>
  menuOpen: boolean
  onOpenMenu: () => void
}) {
  const { pathname, search } = useLocation()
  const [connected, setConnected] = useState(false)
  const tab = new URLSearchParams(search).get('tab')
  const title = pathname.startsWith('/admin')
    ? (adminTitles[tab ?? 'kb'] ?? 'Quản trị hệ thống')
    : pathname === '/orders' ? 'Đơn hàng' : pathname.startsWith('/orders/') ? 'Chi tiết đơn hàng' : pathname === '/knowledge-base' ? 'Kho tri thức' : pathname === '/settings' ? 'Cấu hình' : pathname === '/ai-costs' ? 'Chi phí AI' : 'Hội thoại'

  useEffect(() => onConnectionStateChange(state => setConnected(state === 'Connected')), [])

  return (
    <header className='flex h-16 shrink-0 items-center justify-between gap-3 border-b border-pharma-border bg-white px-3 md:px-6'>
      <div className='flex min-w-0 items-center gap-3'>
        <button ref={menuTrigger} type='button' aria-label='Mở menu' aria-expanded={menuOpen} aria-haspopup='dialog'
          onClick={onOpenMenu} className='flex size-11 shrink-0 items-center justify-center rounded-md text-pharma-secondary hover:bg-slate-100 md:hidden'>
          <Menu size={22} />
        </button>
        <div className='min-w-0'>
          <p className='hidden text-[11px] leading-4 text-pharma-secondary md:block'>Không gian làm việc</p>
          <h1 className='truncate text-xl font-semibold leading-7 text-pharma-text md:text-2xl md:leading-8'>{title}</h1>
        </div>
      </div>
      <div className='flex shrink-0 items-center gap-2 md:gap-4'>
        <div role='status' className={`flex items-center gap-2 text-xs ${connected ? 'text-pharma-primary' : 'text-amber-700'}`}>
          <Radio size={15} aria-hidden='true' />
          <span className='sr-only sm:not-sr-only'>{connected ? 'Đã kết nối' : 'Đang kết nối lại'}</span>
        </div>
        <NotificationPanel />
      </div>
    </header>
  )
}
