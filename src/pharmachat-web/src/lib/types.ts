export interface ContactInfo {
  id: string
  displayName: string
  phone: string | null
}

export interface MessageResponse {
  id: string
  direction: string
  senderType: string
  content: string
  contentType: string
  sentAt: string
}

export interface ConversationResponse {
  id: string
  platform: string
  contact: ContactInfo
  lastMessage: MessageResponse | null
  status: string
  assignedTo: string | null
  lastMessageAt: string
}

export interface ConversationDetailResponse {
  id: string
  platform: string
  contact: ContactInfo
  messages: MessageResponse[]
  memory: CustomerMemoryResponse | null
}

export interface CustomerMemoryResponse {
  memories: MemoryItem[]
}

export interface MemoryItem {
  type: string
  content: string
  confidence: number
}

export type StatusFilter = 'all' | 'open' | 'closed'
export type ChannelFilter = 'all' | 'messenger' | 'instagram'

export interface NotificationEvent {
  type: string
  conversationId: string
  recipientPsid: string
  message: string
  severity: string
  timestamp: string
}

export interface TypingIndicatorEvent {
  conversationId: string
  typingUser: string
}

export interface MemoryUpdatedEvent {
  conversationId: string
  timestamp: string
}

// KB types
export interface KbModule {
  id: string
  code: string
  name: string
  description: string | null
  status: string
  versionCount: number
  createdAt: string
}

export interface KbModuleDetail extends KbModule {
  versions: KbVersion[]
}

export interface KbVersion {
  id: string
  version: number
  status: string
  accuracyScore: number | null
  createdAt: string
  deployedAt: string | null
}

export interface KbVersionDetail extends KbVersion {
  contentMd: string
}

// Meta types
export interface MetaStatusResponse {
  status: string
  connectionId: string | null
  clientBusinessId: string | null
  connectedAt: string | null
  expiresAt: string | null
  lastError: string | null
  pages: MetaPage[]
}

export interface MetaPage {
  id: string
  externalId: string
  name: string
  isDefault: boolean
}

// User types
export interface MeResponse {
  id: string
  email: string
  tenantId: string
  role: string
}
