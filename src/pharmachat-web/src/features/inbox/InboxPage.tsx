import { useState } from 'react'
import Sidebar from './Sidebar'
import ConversationList from './ConversationList'
import ChatArea from './ChatArea'
import CustomerMemoryPanel from './CustomerMemoryPanel'

export default function InboxPage() {
  const [selectedConversation, setSelectedConversation] = useState<string | null>(null)

  return (
    <div className='h-screen flex bg-gray-50'>
      <Sidebar />
      <ConversationList onSelect={setSelectedConversation} selectedId={selectedConversation || undefined} />
      <ChatArea conversationId={selectedConversation} />
      <CustomerMemoryPanel conversationId={selectedConversation} />
    </div>
  )
}
