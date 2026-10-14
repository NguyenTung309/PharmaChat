const API_BASE = '/api'

interface ApiRequestOptions extends RequestInit {
  skipAuth?: boolean
}

class ApiClient {
  private refreshPromise: Promise<string> | null = null

  private getAccessToken(): string | null {
    return localStorage.getItem('pharmachat_token')
  }

  private getRefreshToken(): string | null {
    return localStorage.getItem('pharmachat_refresh_token')
  }

  private setTokens(accessToken: string, refreshToken: string) {
    localStorage.setItem('pharmachat_token', accessToken)
    localStorage.setItem('pharmachat_refresh_token', refreshToken)
  }

  private clearTokens() {
    localStorage.removeItem('pharmachat_token')
    localStorage.removeItem('pharmachat_refresh_token')
    localStorage.removeItem('pharmachat_user')
  }

  private async refreshAccessToken(): Promise<string> {
    const refreshToken = this.getRefreshToken()
    if (!refreshToken) throw new Error('No refresh token')

    const response = await fetch(`${API_BASE}/auth/refresh`, {
      method: 'POST',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify({ refreshToken }),
    })

    if (!response.ok) {
      this.clearTokens()
      window.location.href = '/login'
      throw new Error('Refresh failed')
    }

    const data = await response.json()
    this.setTokens(data.accessToken, data.refreshToken)
    return data.accessToken
  }

  private async request<T>(endpoint: string, options: ApiRequestOptions = {}): Promise<T> {
    const { skipAuth = false, ...fetchOptions } = options

    const headers: Record<string, string> = {
      'Content-Type': 'application/json',
      ...(options.headers as Record<string, string> || {}),
    }

    if (!skipAuth) {
      const token = this.getAccessToken()
      if (token) {
        headers['Authorization'] = `Bearer ${token}`
      }
    }

    let response = await fetch(`${API_BASE}${endpoint}`, {
      ...fetchOptions,
      headers,
    })

    // 401 interceptor — try refresh token once
    if (response.status === 401 && !skipAuth) {
      try {
        // Deduplicate concurrent refresh requests
        if (!this.refreshPromise) {
          this.refreshPromise = this.refreshAccessToken()
        }
        const newToken = await this.refreshPromise
        this.refreshPromise = null

        // Retry original request with new token
        headers['Authorization'] = `Bearer ${newToken}`
        response = await fetch(`${API_BASE}${endpoint}`, {
          ...fetchOptions,
          headers,
        })
      } catch {
        this.refreshPromise = null
        this.clearTokens()
        window.location.href = '/login'
        throw new Error('Unauthorized')
      }
    }

    if (!response.ok) {
      const errorBody = await response.json().catch(() => ({ error: 'Request failed' }))
      throw new Error(errorBody.error || `HTTP ${response.status}`)
    }

    return response.json()
  }

  get<T>(endpoint: string, options?: ApiRequestOptions): Promise<T> {
    return this.request<T>(endpoint, { ...options, method: 'GET' })
  }

  post<T>(endpoint: string, body?: unknown, options?: ApiRequestOptions): Promise<T> {
    return this.request<T>(endpoint, {
      ...options,
      method: 'POST',
      body: body ? JSON.stringify(body) : undefined,
    })
  }

  delete<T>(endpoint: string, options?: ApiRequestOptions): Promise<T> {
    return this.request<T>(endpoint, { ...options, method: 'DELETE' })
  }

  put<T>(endpoint: string, body?: unknown, options?: ApiRequestOptions): Promise<T> {
    return this.request<T>(endpoint, {
      ...options,
      method: 'PUT',
      body: body ? JSON.stringify(body) : undefined,
    })
  }
}

export const apiClient = new ApiClient()
