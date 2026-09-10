import { Phone, ShoppingCart, Heart, Brain, AlertTriangle, TrendingUp } from 'lucide-react'

export default function CustomerMemoryPanel() {
  return (
    <aside className='w-80 bg-white border-l border-gray-200 flex flex-col h-full overflow-y-auto'>
      <div className='p-4 border-b border-gray-200'>
        <div className='flex items-center justify-between'>
          <h3 className='font-semibold text-gray-900'>Ho so & Bo nho AI</h3>
          <button className='text-sm text-green-600 hover:text-green-700 font-medium'>Bo nho CRM</button>
        </div>
      </div>
      <div className='p-4 border-b border-gray-200'>
        <div className='flex items-center gap-3 mb-4'>
          <div className='w-12 h-12 bg-green-100 rounded-full flex items-center justify-center text-green-700 font-bold text-lg'>N</div>
          <div>
            <h4 className='font-medium text-gray-900'>Nguyen Khac Hieu</h4>
            <p className='text-sm text-gray-500'>Nam 32 tuoi (Nguoi than lien he)</p>
          </div>
        </div>
        <div className='space-y-2.5 text-sm'>
          <div className='flex items-center gap-2.5'>
            <Phone size={14} className='text-gray-400' />
            <span className='text-gray-600'>So dien thoai: <span className='font-medium text-gray-900'>8988...412</span></span>
          </div>
          <div className='flex items-center gap-2.5'>
            <ShoppingCart size={14} className='text-gray-400' />
            <span className='text-gray-600'>Tong chi tieu: <span className='font-medium text-gray-900'>1.859.880d (3 don)</span></span>
          </div>
          <div className='flex items-center gap-2.5'>
            <Heart size={14} className='text-gray-400' />
            <span className='text-gray-600'>Don gan nhat: <span className='font-medium text-gray-900'>15 ngay truoc</span></span>
          </div>
        </div>
      </div>
      <div className='p-4 border-b border-gray-200'>
        <div className='flex items-center justify-between mb-3'>
          <h3 className='font-medium text-gray-900 text-sm'>BO CANH AI DANG LOC</h3>
          <span className='px-2 py-0.5 bg-green-100 text-green-700 text-xs rounded-full font-medium'>Active</span>
        </div>
        <div className='space-y-2.5 text-sm'>
          <div className='flex items-center gap-2.5'>
            <Brain size={14} className='text-gray-400' />
            <span className='text-gray-600'>Y dinh: <span className='font-medium text-gray-900'>Tu van Boganic Premium</span></span>
          </div>
          <div className='flex items-center gap-2.5'>
            <AlertTriangle size={14} className='text-gray-400' />
            <span className='text-gray-600'>Muc do rui ro: <span className='font-medium text-gray-900'>Thap (OTC/TPCN)</span></span>
          </div>
          <div className='flex items-center gap-2.5'>
            <TrendingUp size={14} className='text-gray-400' />
            <span className='text-gray-600'>Diem tu van: <span className='font-medium text-gray-900'>94%</span></span>
          </div>
        </div>
      </div>
      <div className='p-4'>
        <h3 className='font-medium text-gray-900 text-sm mb-3'>BO NHO HOI THOAI (MEMORY)</h3>
        <div className='space-y-3'>
          <div className='p-3 bg-gray-50 rounded-lg border border-gray-100'>
            <div className='flex items-center gap-2 mb-1'>
              <span className='text-xs font-medium text-gray-500 uppercase tracking-wide'>Nguoi dung thuoc</span>
            </div>
            <p className='text-sm text-gray-700'>B6 (khong 60 tuoi), met moi, men gan cao (AST/ALT 65).</p>
          </div>
          <div className='p-3 bg-gray-50 rounded-lg border border-gray-100'>
            <div className='flex items-center gap-2 mb-1'>
              <span className='text-xs font-medium text-gray-500 uppercase tracking-wide'>Benh nen lien quan</span>
            </div>
            <p className='text-sm text-gray-700'>Tang huyet ap nhe, dang uong Amlodipin 5mg buoi sang.</p>
          </div>
          <div className='p-3 bg-gray-50 rounded-lg border border-gray-100'>
            <div className='flex items-center gap-2 mb-1'>
              <span className='text-xs font-medium text-gray-500 uppercase tracking-wide'>San pham dinh huong</span>
            </div>
            <p className='text-sm text-gray-700'>Boganic Premium (Traphaco).</p>
          </div>
          <div className='p-3 bg-gray-50 rounded-lg border border-gray-100'>
            <div className='flex items-center gap-2 mb-1'>
              <span className='text-xs font-medium text-gray-500 uppercase tracking-wide'>Yeu cau hien tai</span>
            </div>
            <p className='text-sm text-gray-700'>Can biet bao gia va huong dan lieu dung chuan.</p>
          </div>
        </div>
      </div>
    </aside>
  )
}
