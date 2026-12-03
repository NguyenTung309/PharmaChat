import { useEffect, useState } from 'react'
import { aiUsageChoices, dateRangeError, shiftDate, vietnamToday, type AiUsageFilters, type AiUsageReport } from '../../lib/aiUsageApi'

const control = 'min-h-11 w-full rounded-md border border-pharma-border bg-white px-3 text-sm focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-pharma-primary'
const button = 'min-h-11 rounded-md border border-pharma-border bg-white px-3 text-sm font-medium hover:bg-pharma-tint focus-visible:outline-2 focus-visible:outline-pharma-primary'

export default function AiCostFilters({ filters, options, onChange, onReset }: {
  filters: AiUsageFilters; options?: AiUsageReport['filterOptions']; onChange: (patch: Partial<AiUsageFilters>) => void; onReset: () => void
}) {
  const [fromDate, setFromDate] = useState(filters.fromDate)
  const [toDate, setToDate] = useState(filters.toDate)
  const [submitted, setSubmitted] = useState(false)
  useEffect(() => { setFromDate(filters.fromDate); setToDate(filters.toDate); setSubmitted(false) }, [filters.fromDate, filters.toDate])
  const error = dateRangeError({ fromDate, toDate })
  const today = vietnamToday()
  const models = options?.models.filter(model => !filters.provider || model.provider === filters.provider) ?? []
  const select = (key: 'provider' | 'model' | keyof typeof aiUsageChoices, label: string, choices: { id: string; label: string }[]) =>
    <label key={key} className='min-w-0 space-y-1 text-xs text-pharma-secondary'>{label}
      <select aria-label={label} className={control + ' mt-1 text-pharma-text'} value={filters[key] ?? ''}
        onChange={event => onChange({ [key]: event.target.value || undefined, ...(key === 'provider' ? { model: undefined } : {}) })}>
        <option value=''>Tất cả</option>
        {filters[key] && !choices.some(choice => choice.id === filters[key]) && <option value={filters[key]}>{filters[key]} (không có trong kỳ)</option>}
        {choices.map(choice => <option key={choice.id} value={choice.id}>{choice.label}</option>)}
      </select>
    </label>
  return <section aria-label='Bộ lọc chi phí AI' className='space-y-4 rounded-lg border border-pharma-border bg-white p-4'>
    <div className='flex flex-wrap items-center gap-2' role='group' aria-label='Khoảng thời gian'>
      {([['Hôm nay', today], ['7 ngày', shiftDate(today, -6)], ['30 ngày', shiftDate(today, -29)], ['Tháng này', today.slice(0, 8) + '01']] as const).map(([label, from]) =>
        <button key={label} type='button' className={button + (filters.fromDate === from && filters.toDate === today ? ' ring-1 ring-pharma-primary text-pharma-primary' : '')} aria-pressed={filters.fromDate === from && filters.toDate === today}
          onClick={() => onChange({ fromDate: from, toDate: today })}>{label}</button>)}
      <button type='button' className={button + ' ml-auto text-pharma-primary'} onClick={onReset}>Xóa bộ lọc</button>
    </div>
    <form aria-label='Khoảng ngày tùy chọn' onSubmit={event => { event.preventDefault(); setSubmitted(true); if (!error) onChange({ fromDate, toDate }) }}>
      <p className='mb-2 text-xs text-pharma-secondary'>Tùy chọn · Ngày Việt Nam, bao gồm ngày bắt đầu và kết thúc · Tối đa 366 ngày</p>
      <div className='grid grid-cols-2 items-end gap-3 sm:flex sm:flex-wrap'>
        <label className='min-w-0 flex-1 text-xs text-pharma-secondary'>Từ ngày
          <input aria-label='Từ ngày' type='date' min='0001-01-02' max='9999-12-30' required className={control + ' mt-1 text-pharma-text'} value={fromDate}
            aria-describedby={submitted && error ? 'cost-date-error' : undefined} onChange={event => setFromDate(event.target.value)} />
        </label>
        <label className='min-w-0 flex-1 text-xs text-pharma-secondary'>Đến ngày
          <input aria-label='Đến ngày' type='date' min='0001-01-02' max='9999-12-30' required className={control + ' mt-1 text-pharma-text'} value={toDate}
            aria-describedby={submitted && error ? 'cost-date-error' : undefined} onChange={event => setToDate(event.target.value)} />
        </label>
        <button type='submit' className={button + ' col-span-2 justify-self-start'}>Áp dụng ngày</button>
      </div>
      {submitted && error && <p id='cost-date-error' role='alert' className='mt-2 text-sm text-red-700'>{error}</p>}
    </form>
    <div className='grid gap-3 sm:grid-cols-2 xl:grid-cols-3'>
      {select('provider', 'Provider', options?.providers ?? [])}
      {select('model', 'Model', models.map(model => ({ id: model.id, label: `${model.provider} / ${model.label}` })).filter((model, index, all) => all.findIndex(other => other.id === model.id) === index))}
      {select('purpose', 'Chức năng', options?.purposes ?? Object.entries(aiUsageChoices.purpose).map(([id, label]) => ({ id, label })))}
      {select('kind', 'Loại AI', Object.entries(aiUsageChoices.kind).map(([id, label]) => ({ id, label })))}
      {select('outcome', 'Kết quả gọi', Object.entries(aiUsageChoices.outcome).map(([id, label]) => ({ id, label })))}
      {select('costQuality', 'Chất lượng chi phí', Object.entries(aiUsageChoices.costQuality).map(([id, label]) => ({ id, label })))}
    </div>
  </section>
}
