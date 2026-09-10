import { Send, Image, Paperclip, Smile } from 'lucide-react'

const messages = [
  { id: '1', sender: 'customer' as const, content: 'Em muon thuoc bo gan Boganic Premium co ban khong a?', time: '14:02' },
  { id: '2', sender: 'ai' as const, content: 'Chao ban Nguyen Khac Hieu! Nha thuoc rat hieu su lo lang cua ban ve suc khoe gan cua ban. Ban co the cho minh biet them ve trieu chung ma ban dang gap phai khong a?', time: '14:03' },
  { id: '3', sender: 'customer' as const, content: 'Em chi bi huyet ap nhe thoi, khong uong thuoc ma. Cho em hoi Boganic Premium co tot cho nguoi lon tuoi khong?', time: '14:05' },
  { id: '4', sender: 'ai' as const, content: 'Voi nguoi bi huyet ap nhe va khong dung thuoc ke don, Boganic Premium (Traphaco) la lua chon tot vi:\n\n- Ho tro men gan, giam AST/ALT\n- Tang cuong chuc nang giai doc\n- Phu hop cho nguoi lon tuoi\n\nSan pham nay gia: 210.000d/hop\n\nLuu y: Tham khao y kien bac si truoc khi dung', time: '14:06' },
]

export default function ChatArea() {
  return (
    <div className='flex-1 flex flex-col bg-gray-50 h-full'>
      <div className='px-4 py-3 bg-white border-b border-gray-200'>
        <div className='flex items-center justify-between'>
          <div className='flex items-center gap-3'>
            <div className='w-8 h-8 bg-green-100 rounded-full flex items-center justify-center text-green-700 font-medium text-sm'>NH</div>
            <div>
              <h2 className='font-medium text-gray-900'>Nguyen Khac Hieu</h2>
              <span className='text-xs text-gray-500'>Dang tu van</span>
            </div>
          </div>
          <span className='px-3 py-1 bg-green-100 text-green-700 text-sm rounded-full font-medium'>AI dang tu van</span>
        </div>
      </div>
      <div className='flex-1 overflow-y-auto p-4 space-y-4'>
        {messages.map((msg) => (
          <div key={msg.id} className={'flex ' + (msg.sender === 'customer' ? 'justify-start' : 'justify-end')}>
            <div className={'max-w-[70%] rounded-2xl px-4 py-2.5 ' + (msg.sender === 'customer' ? 'bg-white text-gray-900 border border-gray-200 shadow-sm' : 'bg-green-500 text-white')}>
              <p className='text-sm whitespace-pre-wrap leading-relaxed'>{msg.content}</p>
              <p className={'text-xs mt-1 ' + (msg.sender === 'customer' ? 'text-gray-400' : 'text-green-100')}>{msg.time}</p>
            </div>
          </div>
        ))}
      </div>
      <div className='px-4 pb-2'>
        <div className='flex items-center gap-2 text-gray-500 text-sm'>
          <span className='flex gap-1'>
            <span className='w-2 h-2 bg-gray-400 rounded-full animate-bounce'></span>
            <span className='w-2 h-2 bg-gray-400 rounded-full animate-bounce' style={{animationDelay: '150ms'}}></span>
            <span className='w-2 h-2 bg-gray-400 rounded-full animate-bounce' style={{animationDelay: '300ms'}}></span>
          </span>
          <span>AI dang suy nghi...</span>
        </div>
      </div>
      <div className='p-4 bg-white border-t border-gray-200'>
        <div className='flex items-center gap-2 mb-2'>
          <input type='text' placeholder='Nhap tin nhan tu van duoc pham...' className='flex-1 px-4 py-2.5 border border-gray-300 rounded-lg text-sm focus:outline-none focus:ring-2 focus:ring-green-500' />
          <button className='p-2.5 bg-green-500 text-white rounded-lg hover:bg-green-600 transition-colors'><Send size={18} /></button>
        </div>
        <div className='flex items-center gap-4 text-gray-400'>
          <button className='hover:text-gray-600'><Image size={18} /></button>
          <button className='hover:text-gray-600'><Paperclip size={18} /></button>
          <button className='hover:text-gray-600'><Smile size={18} /></button>
        </div>
      </div>
    </div>
  )
}
