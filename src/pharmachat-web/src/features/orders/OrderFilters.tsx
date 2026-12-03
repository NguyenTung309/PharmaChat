import { useEffect, useState } from 'react'
import { useLocation } from 'react-router-dom'
import { defaultOrderFilters, orderDateError, shiftOrderDate, type OrderFilters as Filters } from '../../lib/orderFilters'

const control = 'min-h-11 rounded-md border border-pharma-border bg-white px-3 text-sm'
export default function OrderFilters({ filters, onChange, onReset, onInvalidDate }: {
  filters: Filters; onChange: (patch: Partial<Filters>) => void; onReset: () => void; onInvalidDate: (invalid: boolean) => void
}) {
  const { key: locationKey } = useLocation()
  const [search, setSearch] = useState(filters.q)
  const [dates, setDates] = useState({ fromDate: filters.fromDate, toDate: filters.toDate })
  const [custom, setCustom] = useState(false)
  useEffect(() => { setSearch(filters.q) }, [filters.q])
  useEffect(() => { setDates({ fromDate: filters.fromDate, toDate: filters.toDate }); setCustom(false); onInvalidDate(false) }, [locationKey, filters.fromDate, filters.toDate, onInvalidDate])
  useEffect(() => {
    if (search.trim() === filters.q) return
    const timer = window.setTimeout(() => onChange({ q: search.trim() }), 300)
    // A history change cancels unsaved typing, including when the URL search itself is unchanged.
    const back = () => { window.clearTimeout(timer); setSearch(new URLSearchParams(window.location.search).get('q') ?? '') }
    window.addEventListener('popstate', back)
    return () => { window.clearTimeout(timer); window.removeEventListener('popstate', back) }
  }, [search, filters.q, onChange])
  const dateError = orderDateError({ ...filters, ...dates })
  const updateDate = (patch: Partial<typeof dates>) => {
    const next = { ...dates, ...patch }; setDates(next)
    const invalid = orderDateError({ ...filters, ...next }) === 'Ngày không hợp lệ.'
    onInvalidDate(invalid)
    if (!invalid) onChange(next)
  }
  return <section aria-label='Bộ lọc đơn hàng' className='space-y-3 rounded-xl border border-pharma-border bg-white p-4'>
    <label className='block text-sm font-medium'>Tìm kiếm
      <input type='search' maxLength={200} value={search} onChange={event => setSearch(event.target.value)}
        placeholder='Tìm mã đơn, tên khách, SĐT…' className={`${control} mt-1 w-full`} />
    </label>
    <div className='grid grid-cols-2 gap-3 md:flex md:flex-wrap md:items-end'>
      <label className='col-span-2 flex min-w-0 flex-1 flex-col gap-1 text-sm'>Khoảng ngày
        <select aria-label='Khoảng ngày' value={(() => {
          if (custom) return 'custom'
          const today = defaultOrderFilters().toDate
          if (dates.toDate === today) {
            if (dates.fromDate === today) return '1'
            if (dates.fromDate === shiftOrderDate(today, -6)) return '7'
            if (dates.fromDate === shiftOrderDate(today, -29)) return '30'
          }
          return 'custom'
        })()} className={control} onChange={event => {
          if (event.target.value === 'custom') { setCustom(true); return }
          const today = defaultOrderFilters().toDate
          const next = { fromDate: shiftOrderDate(today, 1 - Number(event.target.value)), toDate: today }
          setDates(next); setCustom(false); onInvalidDate(false); onChange(next)
        }}><option value='1'>Hôm nay</option><option value='7'>7 ngày</option><option value='30'>30 ngày</option><option value='custom'>Tùy chọn</option></select>
      </label>
      <label className='flex min-w-0 flex-1 flex-col gap-1 text-sm'>Từ ngày (VN)
        <input type='date' min='0002-01-01' max='9998-12-30' value={dates.fromDate} aria-invalid={!!dateError} aria-describedby={dateError ? 'orders-date-error' : undefined}
          onChange={event => updateDate({ fromDate: event.target.value })} className={`${control} w-full`} />
      </label>
      <label className='flex min-w-0 flex-1 flex-col gap-1 text-sm'>Đến ngày (VN)
        <input type='date' min='0002-01-01' max='9998-12-30' value={dates.toDate} aria-invalid={!!dateError} aria-describedby={dateError ? 'orders-date-error' : undefined}
          onChange={event => updateDate({ toDate: event.target.value })} className={`${control} w-full`} />
      </label>
      <button type='button' className={`${control} col-span-2 text-pharma-primary`} onClick={() => {
        const defaults = defaultOrderFilters()
        setSearch(''); setDates({ fromDate: defaults.fromDate, toDate: defaults.toDate }); setCustom(false); onInvalidDate(false); onReset()
      }}>Xóa bộ lọc</button>
    </div>
    {dateError && <p id='orders-date-error' role='alert' className='text-sm text-red-700'>{dateError}</p>}
    <p className='text-xs text-pharma-secondary'>Ngày tạo đơn theo giờ Việt Nam (UTC+7), gồm cả ngày kết thúc.</p>
  </section>
}
