import { apiClient, ApiError } from './apiClient'
import type { KbCompare, KbDocument, KbDocumentAccepted, KbModule, KbModuleDetail, KbPublishAccepted, KbPublishRequest, KbVersion, KbVersionDetail } from './types'

export const isKbId = (value: string | null): value is string => !!value && /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i.test(value)
export const kbApi = {
  modules: (signal?: AbortSignal) => apiClient.get<KbModule[]>('/kb/modules', { signal }),
  module: (id: string, signal?: AbortSignal) => apiClient.get<KbModuleDetail>(`/kb/modules/${id}`, { signal }),
  create: (input: { code: string; name: string; description: string | null }) => apiClient.post<KbModule>('/kb/modules', input),
  update: (id: string, input: { name: string; description: string | null }) => apiClient.put<KbModule>(`/kb/modules/${id}`, input),
  archive: (id: string) => apiClient.delete<void>(`/kb/modules/${id}`),
  documents: (id: string, signal?: AbortSignal) => apiClient.get<KbDocument[]>(`/kb/modules/${id}/documents`, { signal }),
  version: (id: string, signal?: AbortSignal) => apiClient.get<KbVersionDetail>(`/kb/versions/${id}`, { signal }),
  compare: (id: string, from: string, to: string, signal?: AbortSignal) => apiClient.get<KbCompare>(`/kb/modules/${id}/compare?from=${from}&to=${to}`, { signal }),
  createDraft: (id: string, source?: { sourceVersionId: string; expectedChecksum: string }) => apiClient.post<KbVersion>(`/kb/modules/${id}/versions`, source ?? {}),
  saveDraft: (id: string, input: { contentMd: string; expectedChecksum: string }) => apiClient.put<KbVersionDetail>(`/kb/versions/${id}`, input),
  upload: (input: { moduleId: string; file: File; requestId: string }) => {
    const data = new FormData()
    data.append('file', input.file)
    data.append('requestId', input.requestId)
    return apiClient.upload<KbDocumentAccepted>(`/kb/modules/${input.moduleId}/documents`, data)
  },
  download: (document: KbDocument) => apiClient.download(`/kb/modules/${document.moduleId}/documents/${document.id}/download`),
  publish: (id: string, action: 'deploy' | 'restore', request: KbPublishRequest) => apiClient.post<KbPublishAccepted>(`/kb/versions/${id}/${action}`, request),
}

export function kbReadError(error: unknown, subject = 'nhóm') {
  if (error instanceof ApiError && error.status === 403) return 'Bạn không có quyền truy cập dữ liệu này.'
  if (error instanceof ApiError && error.status === 404) return 'Không tìm thấy nhóm hoặc phiên bản. Hãy chọn lại nhóm.'
  return `Không tải được ${subject}. Kiểm tra kết nối và thử lại.`
}
