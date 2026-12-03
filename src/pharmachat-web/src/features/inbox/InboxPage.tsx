import { useEffect, useRef, useState } from 'react'
import { useSearchParams } from 'react-router-dom'
import { ArrowLeft } from 'lucide-react'
import ConversationList from './ConversationList'
import ChatArea from './ChatArea'
import CustomerMemoryPanel from './CustomerMemoryPanel'
import { useInboxRealtime } from './useInboxRealtime'
import { keepDialogFocus } from '../../components/dialogFocus'

export interface ChatDraft { text: string; pending?: { text: string; id: string } }

export default function InboxPage() {
  const [params, setParams] = useSearchParams()
  const selectedConversation = params.get('conversationId')
  const selectConversation = (id: string | null) => {
    const next = new URLSearchParams(params)
    if (id) next.set('conversationId', id)
    else next.delete('conversationId')
    setParams(next)
  }
  const [drafts, setDrafts] = useState<Record<string, ChatDraft>>({})
  const [desktopProfile, setDesktopProfile] = useState(true)
  const [profileOpen, setProfileOpen] = useState(false)
  const profileDialog = useRef<HTMLDialogElement>(null)
  useEffect(() => {
    const desktop = window.matchMedia('(min-width: 1440px)')
    const closeOnDesktop = () => { if (desktop.matches) setProfileOpen(false) }
    desktop.addEventListener('change', closeOnDesktop)
    return () => desktop.removeEventListener('change', closeOnDesktop)
  }, [])
  useEffect(() => {
    const dialog = profileDialog.current
    if (profileOpen && dialog && !dialog.open) dialog.showModal()
    if (!profileOpen && dialog?.open) dialog.close()
  }, [profileOpen])
  useInboxRealtime(selectedConversation)

  return (
    <div className='flex h-full min-h-0 min-w-0 bg-pharma-canvas'>
      <div className={`${selectedConversation ? 'hidden md:block' : 'block'} h-full w-full shrink-0 md:w-72 wide:w-80`}>
        <ConversationList onSelect={selectConversation} selectedId={selectedConversation || undefined} />
      </div>
      <div className={`${selectedConversation ? 'flex' : 'hidden md:flex'} h-full min-w-0 flex-1 flex-col`}>
        {selectedConversation && <button onClick={() => selectConversation(null)} type='button'
          className='flex min-h-11 shrink-0 items-center gap-2 border-b border-pharma-border bg-white px-3 text-sm text-pharma-primary md:hidden'>
          <ArrowLeft size={18} /> Quay lại hội thoại
        </button>}
        <ChatArea key={selectedConversation} conversationId={selectedConversation}
          draft={drafts[selectedConversation ?? ''] ?? { text: '' }}
          onDraftChange={draft => { if (selectedConversation) setDrafts(previous => ({ ...previous, [selectedConversation]: draft })) }}
          onOpenProfile={() => { if (window.matchMedia('(min-width: 1440px)').matches) setDesktopProfile(value => !value); else setProfileOpen(true) }} />
      </div>
      {desktopProfile && <div className='hidden h-full shrink-0 wide:block'><CustomerMemoryPanel conversationId={selectedConversation} onClose={() => setDesktopProfile(false)} /></div>}
      <dialog ref={profileDialog} aria-label='Hồ sơ & bộ nhớ' onKeyDown={keepDialogFocus} onCancel={() => setProfileOpen(false)} onClose={() => setProfileOpen(false)}
        className='fixed inset-y-0 right-0 left-auto m-0 h-dvh max-h-none w-[min(360px,100vw)] max-w-none border-0 p-0 backdrop:bg-slate-950/40'>
        {profileOpen && <CustomerMemoryPanel conversationId={selectedConversation} onClose={() => setProfileOpen(false)} />}
      </dialog>
    </div>
  )
}
