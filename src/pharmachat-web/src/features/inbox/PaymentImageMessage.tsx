import { useEffect, useRef, useState } from 'react'
import { apiClient } from '../../lib/apiClient'
import type { PaymentImage, PaymentReference } from '../../lib/types'
import { keepDialogFocus } from '../../components/dialogFocus'
import { useAuthStore } from '../../stores/authStore'

interface Props { conversationId: string; image?: PaymentImage | null; payment?: PaymentReference | null }

export default function PaymentImageMessage(props: Props) {
  const user = useAuthStore(s => s.user)
  const token = useAuthStore(s => s.token)
  if (!user || !token) return null
  return <ImageContent key={`${user.tenantId}:${user.id}:${token}:${props.conversationId}:${props.image?.assetId}:${props.image?.sha256}`} {...props} />
}

function ImageContent({ conversationId, image, payment }: Props) {
  const [url, setUrl] = useState('')
  const [error, setError] = useState(false)
  const [attempt, setAttempt] = useState(0)
  const [copyStatus, setCopyStatus] = useState('')
  const dialog = useRef<HTMLDialogElement>(null)
  const trigger = useRef<HTMLButtonElement>(null)
  const assetId = image?.assetId, checksum = image?.sha256
  useEffect(() => {
    const abort = new AbortController()
    let objectUrl = ''
    setUrl(''); setError(false)
    if (!assetId || !checksum) { setError(true); return () => abort.abort() }
    void apiClient.download(`/payment-images/${encodeURIComponent(assetId)}?conversationId=${encodeURIComponent(conversationId)}`, { signal: abort.signal })
      .then(async blob => {
        if (blob.type !== 'image/png' || blob.size > 1048576) throw new Error('Invalid image')
        const digest = await crypto.subtle.digest('SHA-256', await blob.arrayBuffer())
        const hex = [...new Uint8Array(digest)].map(value => value.toString(16).padStart(2, '0')).join('')
        if (hex !== checksum) throw new Error('Image checksum mismatch')
        if (abort.signal.aborted) return
        objectUrl = URL.createObjectURL(blob); setUrl(objectUrl)
      }).catch(() => { if (!abort.signal.aborted) setError(true) })
    return () => { abort.abort(); dialog.current?.close(); if (objectUrl) URL.revokeObjectURL(objectUrl) }
  }, [assetId, checksum, conversationId, attempt])

  async function copy(value: string, label: string) {
    try { await navigator.clipboard.writeText(value); setCopyStatus(`Đã sao chép ${label}.`) }
    catch { setCopyStatus('Không thể sao chép. Vui lòng chọn và sao chép nội dung bên dưới.') }
  }
  const closePreview = () => { dialog.current?.close(); trigger.current?.focus() }
  return <div className='max-w-full space-y-2 text-sm'>
    {error ? <p role='alert'>Không tải được ảnh thanh toán. {image && <button type='button' className='min-h-11 underline' onClick={() => setAttempt(value => value + 1)}>Thử tải lại ảnh</button>}</p>
      : !url ? <p role='status'>Đang tải ảnh thanh toán…</p>
      : <button ref={trigger} type='button' aria-label='Xem ảnh thanh toán' className='block max-w-full rounded-md border border-pharma-border bg-white p-2' onClick={() => dialog.current?.showModal()}>
        <img src={url} alt='Ảnh thanh toán từ hệ thống' width={image?.width} height={image?.height}
          className='h-auto max-h-48 max-w-full object-contain' onError={() => setError(true)} />
        <span className='mt-1 block text-xs text-pharma-primary'>Xem ảnh thanh toán</span>
      </button>}
    {payment && <div className='space-y-1 break-words'>
      <p>{payment.bankName} · {payment.accountName}</p>
      <p>Số tài khoản: <span className='select-all'>{payment.accountNumber}</span></p>
      <p>Mã đơn: <span className='select-all'>{payment.orderCode}</span></p>
      <p>Số tiền: {payment.amountVnd} VND</p>
      <p>Nội dung: <span className='select-all'>{payment.transferDescription}</span></p>
      <div className='flex flex-wrap gap-x-3'>
        <button type='button' className='min-h-11 text-pharma-primary underline' onClick={() => void copy(payment.accountNumber, 'số tài khoản')}>Sao chép số tài khoản</button>
        <button type='button' className='min-h-11 text-pharma-primary underline' onClick={() => void copy(payment.orderCode, 'mã đơn')}>Sao chép mã đơn</button>
        <button type='button' className='min-h-11 text-pharma-primary underline' onClick={() => void copy(payment.transferDescription, 'nội dung chuyển khoản')}>Sao chép nội dung</button>
      </div>
      <p className='text-xs text-pharma-secondary'>Chưa xác minh giao dịch ngân hàng.</p>
      {copyStatus && <p role='status' className='text-xs'>{copyStatus}</p>}
    </div>}
    <dialog ref={dialog} aria-label='Xem ảnh thanh toán' onKeyDown={keepDialogFocus} onCancel={event => { event.preventDefault(); closePreview() }}
      className='m-auto max-h-[calc(100dvh-24px)] w-[min(560px,calc(100vw-24px))] overflow-auto rounded-lg border border-pharma-border bg-white p-4 backdrop:bg-slate-950/40'>
      <h2 className='font-semibold'>Ảnh thanh toán</h2>
      {url && <img src={url} alt='Ảnh thanh toán phóng to' className='mx-auto my-4 h-auto max-h-[65dvh] max-w-full object-contain' />}
      <button type='button' onClick={closePreview} className='min-h-11 rounded-md border border-pharma-border px-4'>Đóng ảnh</button>
    </dialog>
  </div>
}
