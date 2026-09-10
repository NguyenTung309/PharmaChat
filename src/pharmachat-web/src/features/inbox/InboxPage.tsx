import { useState } from 'react'
import Sidebar from './Sidebar'
import ConversationList from './ConversationList'
import ChatArea from './ChatArea'
import CustomerMemoryPanel from './CustomerMemoryPanel'

export default function InboxPage() {
  const [selectedConversation, setSelectedConversation] = useState('1')

  return (
    <div className='h-screen flex bg-gray-50'>
      <Sidebar />
      <ConversationList onSelect={setSelectedConversation} selectedId={selectedConversation} />
      <ChatArea />
      <CustomerMemoryPanel />
    </div>
  )
}
