export interface User {
  id: string;
  tenantId: string;
  displayName: string;
  email: string;
  role: string;
}

export interface Conversation {
  id: string;
  tenantId: string;
  contactId: string | null;
  platform: string;
  externalThreadId: string;
  status: string;
  lastMessageAt: string;
  contact?: Contact;
  lastMessage?: Message;
}

export interface Contact {
  id: string;
  tenantId: string;
  displayName: string;
  phone: string | null;
  email: string | null;
  lifetimeScore: number;
}

export interface Message {
  id: string;
  conversationId: string;
  tenantId: string;
  direction: 'in' | 'out';
  senderType: 'contact' | 'agent' | 'system';
  content: string;
  contentType: string;
  sentAt: string;
}

export interface ContactMemory {
  id: string;
  contactId: string;
  memoryType: string;
  content: string;
  confidence: number;
}

export interface KbModule {
  id: string;
  tenantId: string;
  code: string;
  name: string;
  description: string | null;
  status: string;
}

export interface LlmConfig {
  id: string;
  tenantId: string;
  provider: string;
  modelId: string;
  isActive: boolean;
}

export interface EmbeddingConfig {
  id: string;
  tenantId: string;
  provider: string;
  modelId: string;
  dimension: number;
  isActive: boolean;
}
