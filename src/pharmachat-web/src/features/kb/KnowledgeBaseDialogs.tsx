import { useEffect, useRef, useState, type FormEvent } from 'react'
import { useMutation } from '@tanstack/react-query'
import { keepDialogFocus } from '../../components/dialogFocus'
import { ApiError } from '../../lib/apiClient'
import { kbApi, kbReadError } from '../../lib/kbApi'
import type { KbModuleDetail } from '../../lib/types'

export type GroupDialog = { key: string; kind: 'create' | 'edit' | 'archive'; module?: KbModuleDetail }

export function UnsavedChangesDialog({ saving, canSave, error, onSave, onDiscard, onStay }: {
  saving: boolean; canSave: boolean; error: string | null; onSave: () => void; onDiscard: () => void; onStay: () => void
}) {
  const element = useRef<HTMLDialogElement>(null)
  useEffect(() => { element.current?.showModal() }, [])
  return <dialog ref={element} aria-labelledby='kb-unsaved-title' onCancel={event => { event.preventDefault(); onStay() }} onKeyDown={keepDialogFocus}
    className='m-auto w-[calc(100%-2rem)] max-w-lg rounded-xl border border-pharma-border bg-white p-5 text-pharma-text shadow-xl backdrop:bg-slate-950/40'>
    <h2 id='kb-unsaved-title' className='text-lg font-semibold'>Thay đổi chưa lưu</h2>
    <p className='my-3 text-sm'>Lưu draft trước khi tiếp tục, bỏ thay đổi hoặc ở lại để chỉnh sửa.</p>
    {error && <p role='alert' className='mb-3 text-sm text-red-800'>{error}</p>}
    <div className='flex flex-wrap justify-end gap-2'>
      <button autoFocus type='button' onClick={onStay} className='min-h-11 rounded-md border border-pharma-border px-4 text-sm'>Ở lại</button>
      <button type='button' onClick={onDiscard} className='min-h-11 rounded-md border border-pharma-border px-4 text-sm'>Bỏ thay đổi</button>
      <button type='button' disabled={saving || !canSave} onClick={onSave} className='min-h-11 rounded-md bg-pharma-primary px-4 text-sm text-white disabled:opacity-50'>{saving ? 'Đang lưu…' : 'Lưu và tiếp tục'}</button>
    </div>
  </dialog>
}

export default function KnowledgeBaseDialogs({ dialog, onClose, onSaved }: {
  dialog: GroupDialog; onClose: () => void; onSaved: (id?: string) => void
}) {
  const element = useRef<HTMLDialogElement>(null)
  const [code, setCode] = useState(dialog.module?.code ?? '')
  const [name, setName] = useState(dialog.module?.name ?? '')
  const [formError, setFormError] = useState<string | null>(null)
  const [description, setDescription] = useState(dialog.module?.description ?? '')
  const archive = dialog.kind === 'archive'
  const title = archive ? 'Lưu trữ nhóm' : dialog.kind === 'create' ? 'Tạo nhóm' : 'Sửa nhóm'
  const mutation = useMutation({
    mutationFn: async () => {
      if (archive) { await kbApi.archive(dialog.module!.id); return undefined }
      const input = { name: name.trim(), description: description.trim() || null }
      return dialog.kind === 'create' ? kbApi.create({ ...input, code: code.trim() }) : kbApi.update(dialog.module!.id, input)
    },
    onSuccess: result => onSaved(result?.id),
  })
  useEffect(() => { element.current?.showModal() }, [])
  const submit = (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault()
    if (!archive && (!code.trim() || !name.trim())) {
      setFormError('Mã và tên nhóm là bắt buộc.')
      const field = event.currentTarget.elements.namedItem(!code.trim() ? 'code' : 'name') as HTMLInputElement
      field.focus()
      return
    }
    setFormError(null)
    mutation.mutate()
  }
  const error = mutation.error instanceof ApiError && mutation.error.status === 400
    ? (/exist|duplicate/i.test(mutation.error.message + ' ' + mutation.error.code) ? 'Mã nhóm đã tồn tại. Hãy dùng mã khác.' : 'Mã và tên nhóm là bắt buộc. Kiểm tra thông tin và thử lại.')
    : mutation.error ? mutation.error instanceof ApiError && [403, 404].includes(mutation.error.status) ? kbReadError(mutation.error) : 'Không lưu được nhóm. Kiểm tra kết nối và thử lại.' : null

  return <dialog ref={element} aria-labelledby='kb-dialog-title' onCancel={onClose} onClose={onClose} onKeyDown={keepDialogFocus}
    className='m-auto w-[calc(100%-2rem)] max-w-lg rounded-xl border border-pharma-border bg-white p-5 text-pharma-text shadow-xl backdrop:bg-slate-950/40'>
    <form onSubmit={submit} className='space-y-4'>
      <h2 id='kb-dialog-title' className='text-lg font-semibold'>{title}</h2>
      {archive ? <p className='text-sm'>Lưu trữ <strong>{dialog.module?.name}</strong>? Nhóm sẽ ngừng được dùng để tìm tri thức. Tài liệu và lịch sử phiên bản vẫn được giữ lại.</p> : <>
        <label className='block text-sm font-medium'>Mã nhóm
          <input autoFocus name='code' required maxLength={64} readOnly={dialog.kind === 'edit'} value={code} onChange={e => setCode(e.target.value)}
            className='mt-1 min-h-11 w-full rounded-md border border-pharma-border px-3 read-only:bg-slate-100' />
        </label>
        {dialog.kind === 'edit' && <p className='text-xs text-pharma-secondary'>Mã nhóm không thể thay đổi.</p>}
        <label className='block text-sm font-medium'>Tên nhóm
          <input name='name' required maxLength={256} value={name} onChange={e => setName(e.target.value)} className='mt-1 min-h-11 w-full rounded-md border border-pharma-border px-3' />
        </label>
        <div className='text-sm font-medium'>
          <label htmlFor='kb-group-description' className='block'>Mô tả</label>
          <textarea id='kb-group-description' name='description' rows={3} value={description} onChange={e => setDescription(e.target.value)} className='mt-1 w-full rounded-md border border-pharma-border p-3' />
        </div>
      </>}
      {(formError || error) && <p role='alert' className='text-sm text-red-800'>{formError || error}</p>}
      <div className='flex flex-wrap justify-end gap-2'>
        <button type='button' onClick={onClose} className='min-h-11 rounded-md border border-pharma-border px-4 text-sm'>Hủy</button>
        <button type='submit' disabled={mutation.isPending} className={`min-h-11 rounded-md px-4 text-sm font-medium text-white disabled:opacity-50 ${archive ? 'bg-red-700' : 'bg-pharma-primary hover:bg-pharma-pressed'}`}>
          {mutation.isPending ? 'Đang lưu…' : archive ? 'Xác nhận lưu trữ' : dialog.kind === 'create' ? 'Tạo' : 'Lưu thay đổi'}
        </button>
      </div>
    </form>
  </dialog>
}
