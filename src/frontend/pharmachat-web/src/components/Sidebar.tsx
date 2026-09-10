import { NavLink } from 'react-router-dom';
import { useAuthStore } from '../stores/authStore';
import { MessageSquare, Users, Package, BarChart3, Settings, LogOut } from 'lucide-react';

const navItems = [
  { to: '/inbox', icon: MessageSquare, label: 'Hoi thoai' },
  { to: '/contacts', icon: Users, label: 'Khach hang' },
  { to: '/products', icon: Package, label: 'San pham' },
  { to: '/reports', icon: BarChart3, label: 'Bao cao' },
  { to: '/admin', icon: Settings, label: 'Cai dat' },
];

export default function Sidebar() {
  const { user, logout } = useAuthStore();

  return (
    <aside className="w-60 bg-white border-r border-gray-200 flex flex-col">
      {/* Logo */}
      <div className="p-4 border-b border-gray-200">
        <h1 className="text-xl font-bold text-green-600">Pharma AI</h1>
        <p className="text-xs text-gray-500">AI Sales Assistant</p>
      </div>

      {/* Navigation */}
      <nav className="flex-1 p-2 space-y-1">
        {navItems.map(({ to, icon: Icon, label }) => (
          <NavLink
            key={to}
            to={to}
            className={({ isActive }) =>
              lex items-center gap-3 px-3 py-2 rounded-lg text-sm transition-colors 
            }
          >
            <Icon size={18} />
            {label}
          </NavLink>
        ))}
      </nav>

      {/* User info */}
      <div className="p-4 border-t border-gray-200">
        <div className="flex items-center gap-3">
          <div className="w-8 h-8 bg-green-100 rounded-full flex items-center justify-center text-green-700 font-medium text-sm">
            {user?.displayName?.charAt(0) || 'U'}
          </div>
          <div className="flex-1 min-w-0">
            <p className="text-sm font-medium text-gray-900 truncate">{user?.displayName}</p>
            <p className="text-xs text-gray-500">{user?.role}</p>
          </div>
          <button onClick={logout} className="text-gray-400 hover:text-gray-600">
            <LogOut size={16} />
          </button>
        </div>
      </div>
    </aside>
  );
}
