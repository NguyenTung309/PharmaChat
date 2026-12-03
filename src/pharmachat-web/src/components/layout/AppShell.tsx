import { useEffect, useRef, useState } from 'react'
import { Outlet, useLocation } from 'react-router-dom'
import { X } from 'lucide-react'
import Sidebar from '../../features/inbox/Sidebar'
import AppHeader from './AppHeader'

export default function AppShell() {
  const [menuOpen, setMenuOpen] = useState(false)
  const menuTrigger = useRef<HTMLButtonElement>(null)
  const closeButton = useRef<HTMLButtonElement>(null)
  const wasOpen = useRef(false)
  const { pathname, search } = useLocation()

  const closeMenu = () => { setMenuOpen(false) }

  useEffect(() => { setMenuOpen(false) }, [pathname, search])
  useEffect(() => {
    if (menuOpen) closeButton.current?.focus()
    else if (wasOpen.current) menuTrigger.current?.focus()
    wasOpen.current = menuOpen
    const desktop = window.matchMedia('(min-width: 768px)')
    const closeOnDesktop = () => { if (desktop.matches) setMenuOpen(false) }
    desktop.addEventListener('change', closeOnDesktop)
    return () => desktop.removeEventListener('change', closeOnDesktop)
  }, [menuOpen])

  return (
    <div className='flex h-dvh overflow-hidden bg-pharma-canvas text-pharma-text'>
      <a href='#workspace' className='skip-link'>Chuyển đến nội dung chính</a>
      <div className='hidden shrink-0 md:flex' inert={menuOpen}>
        <Sidebar />
      </div>
      <div className='flex min-w-0 flex-1 flex-col' inert={menuOpen}>
        <AppHeader menuTrigger={menuTrigger} menuOpen={menuOpen} onOpenMenu={() => setMenuOpen(true)} />
        <main id='workspace' tabIndex={-1} className='min-h-0 min-w-0 flex-1 overflow-hidden'>
          <Outlet />
        </main>
      </div>
      {menuOpen && (
        <div className='fixed inset-0 z-50 bg-slate-950/40 md:hidden'>
          <div className='absolute inset-0' onClick={closeMenu} aria-hidden='true' />
          <section role='dialog' aria-modal='true' aria-label='Điều hướng'
            className='relative flex h-full w-[min(288px,calc(100vw-40px))] flex-col bg-pharma-sidebar shadow-xl'
            onKeyDown={event => {
              if (event.key === 'Escape') { event.preventDefault(); closeMenu() }
              if (event.key !== 'Tab') return
              const controls = event.currentTarget.querySelectorAll<HTMLElement>('a[href], button:not([disabled])')
              const first = controls[0], last = controls[controls.length - 1]
              if (event.shiftKey && document.activeElement === first) { event.preventDefault(); last?.focus() }
              else if (!event.shiftKey && document.activeElement === last) { event.preventDefault(); first?.focus() }
            }}>
            <button ref={closeButton} type='button' onClick={closeMenu} aria-label='Đóng menu'
              className='absolute right-3 top-4 z-10 flex size-11 items-center justify-center rounded-md text-white hover:bg-white/10'>
              <X size={20} />
            </button>
            <Sidebar mobile onNavigate={closeMenu} />
          </section>
        </div>
      )}
    </div>
  )
}
