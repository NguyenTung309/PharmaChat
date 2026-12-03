import { useEffect, useRef, useState, type FormEvent } from 'react'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { ApiError, apiClient } from '../../lib/apiClient'
import { useAuthStore } from '../../stores/authStore'

type BankInput = { bankBin: string; bankName: string; accountNumber: string; accountName: string }
type BankResponse = { configured: false; settings: null } | { configured: true; settings: BankInput & { updatedAt: string } }
type Field = keyof BankInput
const empty: BankInput = { bankBin: '', bankName: '', accountNumber: '', accountName: '' }
const fields: { key: Field; label: string; max: number; code: string }[] = [
  { key: 'bankBin', label: 'BIN ngân hàng', max: 6, code: 'bank_bin' },
  { key: 'bankName', label: 'Tên ngân hàng', max: 128, code: 'bank_name' },
  { key: 'accountNumber', label: 'Số tài khoản', max: 34, code: 'bank_account_number' },
  { key: 'accountName', label: 'Tên chủ tài khoản', max: 128, code: 'bank_account_name' },
]
function input(data: BankResponse): BankInput {
  const saved = data.settings
  return saved ? { bankBin: saved.bankBin, bankName: saved.bankName, accountNumber: saved.accountNumber, accountName: saved.accountName } : empty
}
function validate(value: BankInput): Partial<Record<Field, string>> {
  const errors: Partial<Record<Field, string>> = {}
  for (const field of fields) {
    const text = value[field.key].trim()
    if (!text) errors[field.key] = 'Vui lòng nhập trường này.'
    else if (field.key === 'bankBin' ? !/^[0-9]{6}$/.test(text)
      : field.key === 'accountNumber' ? !/^[0-9]{1,34}$/.test(text)
        : text.length > 128 || /[\u0000-\u001f\u007f-\u009f]/.test(text)) {
      errors[field.key] = field.key === 'bankBin' ? 'BIN phải gồm đúng 6 chữ số 0–9.'
        : field.key === 'accountNumber' ? 'Số tài khoản phải gồm 1–34 chữ số 0–9.' : 'Nhập tối đa 128 ký tự, không có ký tự điều khiển.'
    }
  }
  return errors
}

export default function BankSettings() {
  const user = useAuthStore(s => s.user)
  const token = useAuthStore(s => s.token)
  const client = useQueryClient()
  const key = ['bank-settings', user?.tenantId, user?.id] as const
  const [draft, setDraft] = useState<BankInput>(empty)
  const [errors, setErrors] = useState<Partial<Record<Field, string>>>({})
  const [message, setMessage] = useState('')
  const [failure, setFailure] = useState('')
  const [changed, setChanged] = useState(false)
  const hydrated = useRef(false)
  const observed = useRef('')
  const mounted = useRef(false)
  const pendingRequest = useRef<AbortController | null>(null)
  const controls = useRef<Partial<Record<Field, HTMLInputElement | null>>>({})
  const query = useQuery({ queryKey: key, enabled: !!user,
    queryFn: ({ signal }) => apiClient.get<BankResponse>('/settings/bank', { signal }), retry: false })
  const saved = query.data ? input(query.data) : empty
  const dirty = hydrated.current && JSON.stringify(draft) !== JSON.stringify(saved)
  useEffect(() => {
    mounted.current = true
    return () => { mounted.current = false; pendingRequest.current?.abort() }
  }, [user, token])
  useEffect(() => {
    if (!query.data) return
    const serialized = JSON.stringify(query.data)
    if (!hydrated.current) { setDraft(input(query.data)); hydrated.current = true }
    else if (observed.current !== serialized && dirty) setChanged(true)
    observed.current = serialized
  }, [query.data, dirty])
  // A logout/relogin can reuse the same tenant/user query key. Guard the session as well.
  const currentSession = () => mounted.current && useAuthStore.getState().user === user && useAuthStore.getState().token === token
  const mutation = useMutation({
    mutationFn: async (value: BankInput) => {
      await client.cancelQueries({ queryKey: key, exact: true })
      if (!currentSession()) throw new Error('Session changed')
      const controller = new AbortController(); pendingRequest.current = controller
      return apiClient.put<BankResponse>('/settings/bank', value, { signal: controller.signal })
    },
    retry: false,
    onSuccess: async data => {
      if (!currentSession()) return
      await client.cancelQueries({ queryKey: key, exact: true })
      if (!currentSession()) return
      observed.current = JSON.stringify(data)
      client.setQueryData(key, data)
      setDraft(input(data)); hydrated.current = true
      setChanged(false); setMessage('Đã lưu cấu hình ngân hàng')
    },
    onError: error => {
      if (!currentSession()) return
      const field = error instanceof ApiError ? fields.find(f => error.code === `${f.code}_required` || error.code === `${f.code}_invalid`) : undefined
      if (field) { setErrors({ [field.key]: 'Thông tin không hợp lệ. Vui lòng kiểm tra và nhập lại.' }); controls.current[field.key]?.focus() }
      else setFailure('Không thể lưu cấu hình ngân hàng. Bản đang sửa được giữ nguyên; hãy kiểm tra kết nối và thử lại.')
    },
    onSettled: () => { pendingRequest.current = null },
  })
  function submit(event: FormEvent) {
    event.preventDefault()
    if (mutation.isPending || !query.data) return
    setMessage(''); setFailure('')
    const invalid = validate(draft); setErrors(invalid)
    const first = fields.find(f => invalid[f.key])
    if (first) { controls.current[first.key]?.focus(); return }
    mutation.mutate(draft)
  }
  // Focus after pending fields have been re-enabled by the mutation observer.
  useEffect(() => {
    if (!mutation.isPending) {
      const first = fields.find(f => errors[f.key])
      if (first) controls.current[first.key]?.focus()
    }
  }, [mutation.isPending, errors])

  return <div className='space-y-5'>
    <div className='flex flex-wrap items-center justify-between gap-3'>
      <p className='max-w-2xl text-sm text-pharma-secondary'>Thông tin chuyển khoản cho các đơn hàng được tạo sau khi lưu. Nhập tên ngân hàng tương ứng BIN và kiểm tra thông tin trước khi lưu.</p>
      <button type='button' onClick={() => { void query.refetch() }} disabled={query.isFetching || mutation.isPending}
        className='min-h-11 rounded-md border border-pharma-border bg-white px-4 text-sm disabled:opacity-60'>Làm mới ngân hàng</button>
    </div>
    {query.isPending && <p role='status'>Đang tải cấu hình ngân hàng…</p>}
    {query.isError && <p role='alert' className='rounded-lg border border-red-200 bg-red-50 p-4 text-sm text-red-800'>Không thể tải cấu hình ngân hàng. {query.data ? 'Dữ liệu đang hiển thị có thể đã cũ. ' : ''}Bấm Làm mới ngân hàng để thử lại.</p>}
    {failure && <p role='alert' className='rounded-lg border border-red-200 bg-red-50 p-4 text-sm text-red-800'>{failure}</p>}
    {message && <p role='status' className='rounded-lg bg-pharma-tint p-3 text-sm text-pharma-pressed'>{message}</p>}
    {changed && <p role='status' className='text-sm text-amber-800'>Cấu hình hiện hành đã cập nhật; bản đang sửa được giữ nguyên.</p>}
    <form onSubmit={submit} noValidate className='rounded-xl border border-pharma-border bg-white p-4 md:p-6'>
      <fieldset disabled={mutation.isPending || !query.data} className='grid min-w-0 gap-4 sm:grid-cols-2'>
        <legend className='mb-4 text-base font-semibold'>Cấu hình ngân hàng</legend>
        {fields.map(field => <div key={field.key} className='min-w-0'>
          <label htmlFor={`bank-${field.key}`} className='mb-1.5 block text-sm font-medium'>{field.label}</label>
          <input id={`bank-${field.key}`} ref={node => { controls.current[field.key] = node }} type='text'
            inputMode={field.key === 'bankBin' || field.key === 'accountNumber' ? 'numeric' : 'text'}
            maxLength={field.max} value={draft[field.key]} autoComplete='off' required
            aria-invalid={!!errors[field.key]} aria-describedby={errors[field.key] ? `bank-${field.key}-error` : undefined}
            onChange={event => { setDraft({ ...draft, [field.key]: event.target.value }); setErrors({ ...errors, [field.key]: undefined }); setMessage(''); setFailure('') }}
            className='min-h-11 w-full rounded-md border border-pharma-border px-3 text-sm focus:border-pharma-primary focus:outline-none focus:ring-2 focus:ring-pharma-primary/20 disabled:bg-slate-50' />
          {errors[field.key] && <p id={`bank-${field.key}-error`} className='mt-1 text-sm text-red-700'>{errors[field.key]}</p>}
        </div>)}
      </fieldset>
      <div className='mt-5 flex flex-wrap items-center gap-3'>
        <button type='submit' aria-label='Lưu cấu hình ngân hàng' aria-busy={mutation.isPending} disabled={mutation.isPending || !query.data} className='min-h-11 rounded-md bg-pharma-primary px-5 text-sm font-medium text-white hover:bg-pharma-pressed disabled:opacity-60'>
          {mutation.isPending ? 'Đang lưu…' : 'Lưu cấu hình ngân hàng'}
        </button>
        {dirty && <p className='text-sm text-amber-800'>Có thay đổi chưa lưu · Rời tab sẽ bỏ bản đang sửa.</p>}
      </div>
    </form>
    {query.data && <section aria-label='Ngân hàng đang dùng' className='rounded-xl border border-pharma-border bg-white p-4 md:p-6'>
      <h3 className='mb-4 font-semibold'>Ngân hàng đang dùng</h3>
      {query.data.settings ? <>
        <dl className='grid gap-4 sm:grid-cols-2'>{fields.map(field => <div key={field.key} className='min-w-0'>
          <dt className='text-xs text-pharma-secondary'>{field.label}</dt><dd className='mt-1 break-words text-sm font-medium'>{query.data!.settings![field.key]}</dd>
        </div>)}</dl>
        <p className='mt-4 text-xs text-pharma-secondary'>Cập nhật lúc {new Date(query.data.settings.updatedAt).toLocaleString('vi-VN')}</p>
      </> : <p className='text-sm text-pharma-secondary'>Chưa cấu hình ngân hàng</p>}
      <p className='mt-4 text-xs text-pharma-secondary'>Thông tin do nhân viên nhập, chưa xác minh tài khoản với ngân hàng. Lần lưu sau cùng sẽ thay toàn bộ cấu hình hiện hành.</p>
    </section>}
  </div>
}
