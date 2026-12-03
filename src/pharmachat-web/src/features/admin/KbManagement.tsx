import { Navigate, useSearchParams } from 'react-router-dom'
import { isKbId } from '../../lib/kbApi'

// Keep supported legacy links while the workspace owns all KB rendering.
export default function KbManagement() {
  const [params] = useSearchParams()
  const supported = new URLSearchParams()
  for (const key of ['moduleId', 'jobId', 'versionId']) {
    const value = params.get(key)
    if (isKbId(value) && (key === 'moduleId' || isKbId(params.get('moduleId')))) supported.set(key, value)
  }
  return <Navigate to={`/knowledge-base${supported.size ? `?${supported}` : ''}`} replace />
}
