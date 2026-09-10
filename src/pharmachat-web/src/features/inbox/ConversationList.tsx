import { Search, AlertCircle, Clock, CheckCircle } from 'lucide-react'

const conversations = [
  { id: '1', name: 'Nguyen Khac Hieu', avatar: 'NH', lastMessage: 'Em muon thuoc bo gan Boganic Premium co ban khong a?', time: '14:08', status: 'ai_chatting' },
  { id: '2', name: 'Tran Thu Ha', avatar: 'TH', lastMessage: 'Chi hoi san pham Glucosamine...', time: '12:42', status: 'ai_chatting' },
  { id: '3', name: 'Le Minh Tu', avatar: 'LT', lastMessage: 'Em gap tu van duoc si gap...', time: '11:30', status: 'human_needed' },
  { id: '4', name: 'Vu Phuong Linh', avatar: 'PL', lastMessage: 'Thuoc day henh bao buou 4 thang u...', time: '09:15', status: 'processing' },
  { id: '5', name: 'Hoang Duc Nam', avatar: 'HN', lastMessage: 'Dan hang vien ung bao Ginkgo cu...', time: 'Hom qua', status: 'completed' },
]

export default function ConversationList({ onSelect, selectedId }: { onSelect?: (id: string) => void; selectedId?: string }) {
  return (
    <div className='w-80 bg-white border-r border-gray-200 flex flex-col h-full'>
      <div className='p-4 border-b border-gray-200'>
        <div className='flex items-center justify-between mb-3'>
          <h1 className='text-lg font-semibold text-gray-900'>Hoi thoai <span className='text-gray-400 font-normal'>(24)</span></h1>
        </div>
        <div className='relative mb-3'>
          <Search className='absolute left-3 top-1/2 -translate-y-1/2 text-gray-400' size={16} />
          <input type='text' placeholder='Tim khach hang, SDT...' className='w-full pl-9 pr-4 py-2 bg-gray-50 border border-gray-200 rounded-lg text-sm focus:outline-none focus:ring-2 focus:ring-green-500' />
        </div>
        <div className='flex gap-2 mb-2'>
          <button className='px-3 py-1.5 bg-green-500 text-white text-xs font-medium rounded-lg'>Tat ca (24)</button>
          <button className='px-3 py-1.5 bg-gray-100 text-gray-600 text-xs font-medium rounded-lg hover:bg-gray-200'>AI dang chat (16)</button>
          <button className='px-3 py-1.5 bg-gray-100 text-gray-600 text-xs font-medium rounded-lg hover:bg-gray-200'>Toi xu ly (5)</button>
        </div>
      </div>
      <div className='flex-1 overflow-y-auto'>
        {conversations.map((conv) => (
          <div key={conv.id} onClick={() => onSelect?.(conv.id)} className={'p-3 border-b border-gray-100 cursor-pointer transition-colors ' + (selectedId === conv.id ? 'bg-green-50' : 'hover:bg-gray-50')}>
            <div className='flex items-start gap-3'>
              <div className='w-10 h-10 rounded-full bg-green-100 flex items-center justify-center text-green-700 font-medium text-sm'>{conv.avatar}</div>
              <div className='flex-1 min-w-0'>
                <div className='flex items-center justify-between mb-1'>
                  <span className='font-medium text-gray-900 text-sm'>{conv.name}</span>
                  <span className='text-xs text-gray-400'>{conv.time}</span>
                </div>
                <p className='text-sm text-gray-500 truncate mb-1.5'>{conv.lastMessage}</p>
                <div className='flex items-center gap-2'>
                  {conv.status === 'ai_chatting' && <span className='inline-flex items-center gap-1 px-2 py-0.5 bg-green-100 text-green-700 text-xs rounded-full font-medium'>AI dang chat</span>}
                  {conv.status === 'human_needed' && <span className='inline-flex items-center gap-1 px-2 py-0.5 bg-red-100 text-red-700 text-xs rounded-full font-medium'><AlertCircle size={12} /> Can nhan vien</span>}
                  {conv.status === 'processing' && <span className='inline-flex items-center gap-1 px-2 py-0.5 bg-yellow-100 text-yellow-700 text-xs rounded-full font-medium'><Clock size={12} /> Dang xu ly</span>}
                  {conv.status === 'completed' && <span className='inline-flex items-center gap-1 px-2 py-0.5 bg-gray-100 text-gray-600 text-xs rounded-full font-medium'><CheckCircle size={12} /> Da hoan thanh</span>}
                </div>
              </div>
            </div>
          </div>
        ))}
      </div>
    </div>
  )
}
