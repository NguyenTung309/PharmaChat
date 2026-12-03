const API_BASE = '/api'

export class ApiError extends Error {
  status: number
  code?: string
  constructor(message: string, status: number, code?: string) { super(message); this.status = status; this.code = code }
}

interface ApiRequestOptions extends RequestInit {
  skipAuth?: boolean
}

class ApiClient {
  private refreshPromise: { session: number; value: Promise<string> } | null = null
  private sessionRefresh: string | null = null
  private sessionRevision = 0

  private sessionVersion(): number {
    const current = this.getRefreshToken()
    if (current !== this.sessionRefresh) { this.sessionRefresh = current; this.sessionRevision++ }
    return this.sessionRevision
  }

  private getAccessToken(): string | null {
    return localStorage.getItem('pharmachat_token')
  }

  private getRefreshToken(): string | null {
    return localStorage.getItem('pharmachat_refresh_token')
  }

  private setTokens(accessToken: string, refreshToken: string) {
    localStorage.setItem('pharmachat_token', accessToken)
    localStorage.setItem('pharmachat_refresh_token', refreshToken)
    // Our own token rotation keeps the session; external login/logout advances it.
    this.sessionRefresh = refreshToken
  }

  private clearTokens() {
    localStorage.removeItem('pharmachat_token')
    localStorage.removeItem('pharmachat_refresh_token')
    localStorage.removeItem('pharmachat_user')
  }

  private async refreshAccessToken(): Promise<string> {
    const session = this.sessionVersion()
    const refreshToken = this.getRefreshToken()
    if (!refreshToken) throw new Error('No refresh token')

    const response = await fetch(`${API_BASE}/auth/refresh`, {
      method: 'POST',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify({ refreshToken }),
    })

    if (!response.ok) throw new Error('Refresh failed')
    const data = await response.json()
    if (this.sessionVersion() !== session || this.getRefreshToken() !== refreshToken) throw new Error('Session changed')
    this.setTokens(data.accessToken, data.refreshToken)
    return data.accessToken
  }

  private async response(endpoint: string, options: ApiRequestOptions = {}, json = true): Promise<Response> {
    const { skipAuth = false, ...fetchOptions } = options
    const session = this.sessionVersion()
    const requestAccess = this.getAccessToken()

    const headers: Record<string, string> = {
      ...(json ? { 'Content-Type': 'application/json' } : {}),
      ...(options.headers as Record<string, string> || {}),
    }

    if (!skipAuth) {
      const token = requestAccess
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
      if (this.sessionVersion() !== session || fetchOptions.signal?.aborted) throw new Error('Session changed or request cancelled')
      const latestToken = this.getAccessToken()
      const refresh = latestToken && latestToken !== requestAccess ? { session, value: Promise.resolve(latestToken) }
        : this.refreshPromise?.session === session ? this.refreshPromise : { session, value: this.refreshAccessToken() }
      this.refreshPromise = refresh
      try {
        const newToken = await refresh.value
        if (this.sessionVersion() !== session || this.getAccessToken() !== newToken || fetchOptions.signal?.aborted) throw new Error('Session changed or request cancelled')

        // Retry original request with new token
        headers['Authorization'] = `Bearer ${newToken}`
        response = await fetch(`${API_BASE}${endpoint}`, {
          ...fetchOptions,
          headers,
        })
      } catch {
        if (this.sessionVersion() === session && this.getAccessToken() === requestAccess && !fetchOptions.signal?.aborted) {
          this.clearTokens()
          window.location.href = '/login'
        }
        throw new Error('Unauthorized')
      } finally {
        if (this.refreshPromise === refresh) this.refreshPromise = null
      }
    }

    if (!response.ok) {
      const errorBody = await response.json().catch(() => ({ error: 'Request failed' }))
      throw new ApiError(errorBody.error || `HTTP ${response.status}`, response.status, errorBody.code ?? errorBody.error)
    }

    return response
  }

  private async request<T>(endpoint: string, options: ApiRequestOptions = {}): Promise<T> {
    const response = await this.response(endpoint, options)
    return response.status === 204 ? undefined as T : response.json()
  }

  async upload<T>(endpoint: string, body: FormData): Promise<T> {
    return (await this.response(endpoint, { method: 'POST', body }, false)).json()
  }

  async download(endpoint: string, options?: ApiRequestOptions): Promise<Blob> {
    return (await this.response(endpoint, { ...options, method: 'GET' }, false)).blob()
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
