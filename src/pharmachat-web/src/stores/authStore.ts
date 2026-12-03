import { create } from 'zustand'
import { apiClient } from '../lib/apiClient'
import { stopConnection } from '../lib/signalRClient'
import { queryClient } from '../lib/queryClient'

export interface User {
  id: string
  email: string
  displayName: string
  tenantId: string
  role: string
  mustChangePassword: boolean
}

interface AuthState {
  user: User | null
  token: string | null
  isLoading: boolean
  isAuthenticated: boolean
  login: (email: string, password: string) => Promise<void>
  changePassword: (currentPassword: string, newPassword: string) => Promise<void>
  logout: () => Promise<void>
  initialize: () => Promise<void>
}

interface LoginResponse {
  accessToken: string
  refreshToken: string
  user: User
}

interface MeResponse {
  id: string
  email: string
  tenantId: string
  role: string
  mustChangePassword: boolean
}

function persistSession(response: LoginResponse) {
  localStorage.setItem('pharmachat_token', response.accessToken)
  localStorage.setItem('pharmachat_refresh_token', response.refreshToken)
  localStorage.setItem('pharmachat_user', JSON.stringify(response.user))
}

export const useAuthStore = create<AuthState>((set) => ({
  user: null,
  token: null,
  isLoading: true,
  isAuthenticated: false,

  login: async (email: string, password: string) => {
    const response = await apiClient.post<LoginResponse>('/auth/login', { email, password }, { skipAuth: true })

    persistSession(response)

    set({
      token: response.accessToken,
      user: response.user,
      isAuthenticated: true,
    })
  },

  changePassword: async (currentPassword: string, newPassword: string) => {
    const response = await apiClient.post<LoginResponse>('/auth/change-password', { currentPassword, newPassword })
    persistSession(response)
    set({ token: response.accessToken, user: response.user, isAuthenticated: true })
  },

  logout: async () => {
    const refreshToken = localStorage.getItem('pharmachat_refresh_token')
    const accessToken = localStorage.getItem('pharmachat_token')
    localStorage.removeItem('pharmachat_token')
    localStorage.removeItem('pharmachat_refresh_token')
    localStorage.removeItem('pharmachat_user')
    set({ user: null, token: null, isAuthenticated: false })
    await queryClient.cancelQueries()
    queryClient.clear()
    await Promise.allSettled([
      stopConnection(),
      ...(refreshToken ? [apiClient.post('/auth/logout', { refreshToken }, {
        skipAuth: true,
        headers: accessToken ? { Authorization: `Bearer ${accessToken}` } : {},
        signal: AbortSignal.timeout(5000),
      })] : []),
    ])
  },

  initialize: async () => {
    const token = localStorage.getItem('pharmachat_token')
    const userJson = localStorage.getItem('pharmachat_user')
    const refreshToken = localStorage.getItem('pharmachat_refresh_token')

    if (!token || !userJson || !refreshToken) {
      set({ isLoading: false })
      return
    }

    try {
      const meResponse = await apiClient.get<MeResponse>('/auth/me')

      const storedUser: User = JSON.parse(userJson)
      const user: User = {
        ...storedUser,
        id: meResponse.id,
        email: meResponse.email,
        tenantId: meResponse.tenantId,
        role: meResponse.role,
        mustChangePassword: meResponse.mustChangePassword,
      }

      localStorage.setItem('pharmachat_user', JSON.stringify(user))

      set({
        token,
        user,
        isAuthenticated: true,
        isLoading: false,
      })
    } catch {
      localStorage.removeItem('pharmachat_token')
      localStorage.removeItem('pharmachat_refresh_token')
      localStorage.removeItem('pharmachat_user')
      set({ user: null, token: null, isAuthenticated: false, isLoading: false })
    }
  },
}))
