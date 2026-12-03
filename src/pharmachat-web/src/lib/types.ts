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
  conversationId?: string
  sequence?: number
  revision?: number
  deliveryStatus?: string
  providerMessageId?: string | null
  clientRequestId?: string | null
  senderDisplayName?: string | null
  image?: PaymentImage | null
  payment?: PaymentReference | null
  orderId?: string | null
  prerequisite?: { messageId: string; reason: 'awaiting_text' | 'text_failed' | 'text_unknown' } | null
}

export interface PaymentImage { assetId: string; contentType: 'image/png'; sha256: string; width: number; height: number }
export interface PaymentReference {
  orderCode: string; amountVnd: string; bankBin: string; bankName: string
  accountNumber: string; accountName: string; transferDescription: string
}

export interface ConversationMode {
  replyMode: 'ai' | 'human'
  modeRevision: number
  modeChangedAt?: string | null
  modeChangedBy?: string | null
}
export interface ConversationListPage {
  items: ConversationResponse[]
  total: number
  page: number
  pageSize: number
  modeCounts: { all: number; ai: number; human: number }
}

export interface ConversationResponse extends ConversationMode {
  id: string
  platform: string
  contact: ContactInfo
  lastMessage: MessageResponse | null
  status: string
  assignedTo: string | null
  pageId?: string | null
  pageName?: string | null
  needsAttention?: boolean
  lastMessageAt: string
  revision?: number
}

export interface ConversationDetailResponse extends ConversationMode {
  id: string
  platform: string
  contact: ContactInfo
  messages: MessageResponse[]
  memory: CustomerMemoryResponse | null
  revision?: number
  agentProcessing?: boolean
  pageName?: string | null
  modeChangedByName?: string | null
  cart: ConversationCart | null
  orders?: import('./ordersApi').OrderReference[]
}

export interface CartSource {
  moduleId: string
  moduleCode: string
  versionId: string
  generationId: string
  chunkIndex: number
  contentHash: string
  chunkHash: string
  rowHash: string
}

export interface ConversationCart {
  revision: number
  recipient: { name: string | null; phone: string | null; address: string | null }
  items: { productCode: string; name: string; unit: string; quantity: number; priceVnd: string; quotedSubtotalVnd: string; source: CartSource }[]
  quotedSubtotalVnd: string
  missingFields: string[]
  checkState: string
  checkReason?: string | null
  feeVnd?: string | null
  discountVnd?: string | null
  quotedTotalVnd?: string | null
  feePolicy?: { policyCode: string; source: CartSource } | null
  quoteRevision?: number | null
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
  activeVersionId: string | null
  activeVersionNumber: number | null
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
  activeVersionId: string | null
}

export interface KbVersion {
  createdBy: string | null
  id: string
  version: number
  status: string
  accuracyScore: number | null
  createdAt: string
  deployedAt: string | null
  ingestionStatus?: 'pending' | 'ready' | 'failed' | null
  ingestionErrorCode?: string | null
  publishJobId?: string | null
  publishState?: string | null
  canRestore: boolean
}

export interface KbVersionDetail extends KbVersion {
  contentMd: string
  checksum: string | null
  canEdit: boolean
  updatedAt: string | null
  updatedBy: string | null
  sourceVersionId: string | null
  sourceVersionNumber: number | null
  sourceChecksum: string | null
  baseVersionId: string | null
}

export interface KbPublishRequest {
  requestId: string
  expectedActiveVersionId: string | null
  expectedChecksum: string
}

export interface KbCompareVersion {
  id: string
  version: number
  contentMd: string
  checksum: string
}

export interface KbCompare {
  moduleId: string
  from: KbCompareVersion
  to: KbCompareVersion
  hasChanges: boolean
  lines: { kind: 'unchanged' | 'removed' | 'added'; text: string; fromLine: number | null; toLine: number | null; lineCount: number }[]
}

export interface KbPublishAccepted {
  operationId: string
  jobId: string
  versionId: string
}

export interface KbDocument {
  id: string
  moduleId: string
  versionId: string
  version: number
  originalName: string
  contentType: string
  extension: string
  sizeBytes: number
  sha256: string
  createdAt: string
  createdBy: string
  jobId: string
  status: 'pending' | 'ready' | 'failed'
  errorCode: string | null
}

export interface KbDocumentAccepted {
  documentId: string
  versionId: string
  jobId: string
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
