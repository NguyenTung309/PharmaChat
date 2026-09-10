import { MessageSquare, Users, ShoppingCart, BarChart3, Settings, LogOut, Bot } from 'lucide-react'

const navItems = [
  { icon: MessageSquare, label: 'Hoi thoai da khenh', href: '/', active: true },
  { icon: Users, label: 'Khach hang', href: '/contacts' },
  { icon: ShoppingCart, label: 'San pham', href: '/products' },
  { icon: BarChart3, label: 'Don hang', href: '/orders' },
  { icon: Settings, label: 'Bao cao', href: '/reports' },
]

export default function Sidebar() {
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
      <div className='px-4 py-3 border-b border-[#2d5a42]'>
        <div className='flex items-center justify-between'>
          <span className='text-white text-sm font-medium'>Hoi thoai da khenh</span>
          <div className='w-10 h-5 bg-green-500 rounded-full relative cursor-pointer'>
            <div className='w-4 h-4 bg-white rounded-full absolute right-0.5 top-0.5 shadow'></div>
          </div>
        </div>
      </div>
      <nav className='flex-1 py-4'>
        {navItems.map((item) => (
          <a key={item.href} href={item.href} className='flex items-center gap-3 px-4 py-2.5 text-sm text-[#8fbc8f] hover:bg-[#2d5a42] hover:text-white transition-colors'>
            <item.icon size={18} />
            <span>{item.label}</span>
          </a>
        ))}
      </nav>
      <div className='p-4 border-t border-[#2d5a42]'>
        <div className='flex items-center gap-3'>
          <div className='w-9 h-9 bg-green-600 rounded-full flex items-center justify-center text-white text-sm font-medium'>A</div>
          <div className='flex-1 min-w-0'>
            <p className='text-white text-sm font-medium truncate'>Nguyen Van A</p>
            <p className='text-[#8fbc8f] text-xs'>Duoc si lam sang</p>
          </div>
          <LogOut size={16} className='text-[#8fbc8f] cursor-pointer hover:text-white' />
        </div>
      </div>
    </aside>
  )
}
