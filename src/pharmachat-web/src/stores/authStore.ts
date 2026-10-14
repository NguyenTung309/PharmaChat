import { create } from 'zustand'
import { apiClient } from '../lib/apiClient'

export interface User {
  id: string
  email: string
  displayName: string
  tenantId: string
  role: string
}

interface AuthState {
  user: User | null
  token: string | null
  isLoading: boolean
  isAuthenticated: boolean
  login: (email: string, password: string) => Promise<void>
  logout: () => void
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
}

export const useAuthStore = create<AuthState>((set) => ({
  user: null,
  token: null,
  isLoading: true,
  isAuthenticated: false,

  login: async (email: string, password: string) => {
    const response = await apiClient.post<LoginResponse>('/auth/login', { email, password }, { skipAuth: true })

    localStorage.setItem('pharmachat_token', response.accessToken)
    localStorage.setItem('pharmachat_refresh_token', response.refreshToken)
    localStorage.setItem('pharmachat_user', JSON.stringify(response.user))

    set({
      token: response.accessToken,
      user: response.user,
      isAuthenticated: true,
    })
  },

  logout: async () => {
    const refreshToken = localStorage.getItem('pharmachat_refresh_token')
    if (refreshToken) {
      try {
        await apiClient.post('/auth/logout', { refreshToken })
      } catch {
        // Best-effort revoke — proceed with local cleanup regardless
      }
    }

    localStorage.removeItem('pharmachat_token')
    localStorage.removeItem('pharmachat_refresh_token')
    localStorage.removeItem('pharmachat_user')
    set({ user: null, token: null, isAuthenticated: false })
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
