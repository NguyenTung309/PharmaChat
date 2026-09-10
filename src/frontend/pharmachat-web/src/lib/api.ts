const API_BASE = '/api';

async function request<T>(path: string, options?: RequestInit): Promise<T> {
  const token = localStorage.getItem('token');
  const headers: Record<string, string> = {
    'Content-Type': 'application/json',
    ...(token ? { Authorization: Bearer  } : {}),
    ...((options?.headers as Record<string, string>) || {}),
  };

  const response = await fetch(${API_BASE}, {
    ...options,
    headers,
  });

  if (!response.ok) {
    throw new Error(API error: );
  }

  return response.json();
}

export const api = {
  // Auth
  login: (email: string, password: string) =>
    request<{ token: string; user: User }>('/auth/login', {
      method: 'POST',
      body: JSON.stringify({ email, password }),
    }),

  // Conversations
  getConversations: () => request<Conversation[]>('/inbox/conversations'),
  getConversation: (id: string) => request<Conversation>(/inbox/conversations/),
  getMessages: (conversationId: string) =>
    request<Message[]>(/inbox/conversations//messages),

  // Contact Memory
  getContactMemory: (contactId: string) =>
    request<ContactMemory[]>(/inbox/contacts//memory),

  // KB
  getKbModules: () => request<KbModule[]>('/kb/modules'),

  // AI Config
  getLlmConfig: () => request<LlmConfig>('/admin/ai-config/llm'),
  getEmbeddingConfig: () => request<EmbeddingConfig>('/admin/ai-config/embedding'),
};
