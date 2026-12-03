import { useEffect } from 'react'
import { createBrowserRouter, createRoutesFromElements, RouterProvider, Route, Navigate } from 'react-router-dom'
import { QueryClientProvider } from '@tanstack/react-query'
import { useAuthStore } from './stores/authStore'
import ProtectedRoute from './components/ProtectedRoute'
import LoginPage from './features/auth/LoginPage'
import ChangePasswordPage from './features/auth/ChangePasswordPage'
import InboxPage from './features/inbox/InboxPage'
import AdminLayout from './features/admin/AdminLayout'
import AppShell from './components/layout/AppShell'
import SettingsPage from './features/settings/SettingsPage'
import AiCostDashboardPage from './features/ai-costs/AiCostDashboardPage'
import KnowledgeBasePage from './features/kb/KnowledgeBasePage'
import { queryClient } from './lib/queryClient'
import { LeaveActionProvider } from './components/LeaveActionContext'
import OrderDetailPage from './features/orders/OrderDetail'
import OrdersPage from './features/orders/OrdersPage'

const router = createBrowserRouter(createRoutesFromElements(<>
  <Route path="/login" element={<LoginPage />} />
  <Route element={<ProtectedRoute />}>
    <Route path="/change-password" element={<ChangePasswordPage />} />
    <Route element={<AppShell />}>
      <Route path="/" element={<InboxPage />} />
      <Route path="/orders" element={<OrdersPage />} />
      <Route path="/orders/:id" element={<OrderDetailPage />} />
      <Route path="/settings" element={<SettingsPage />} />
      <Route path="/knowledge-base" element={<KnowledgeBasePage />} />
      <Route path="/ai-costs" element={<AiCostDashboardPage />} />
      <Route path="/admin/*" element={<AdminLayout />} />
    </Route>
  </Route>
  <Route path="*" element={<Navigate to="/" replace />} />
</>))

function App() {
  const initialize = useAuthStore((s) => s.initialize)

  useEffect(() => {
    initialize()
  }, [initialize])

  return (
    <QueryClientProvider client={queryClient}>
      <LeaveActionProvider><RouterProvider router={router} /></LeaveActionProvider>
    </QueryClientProvider>
  )
}

export default App
