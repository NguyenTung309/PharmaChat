# TASKS.md — PharmaChat Implementation Tasks

> Phien ban: 0.6 (TASK-08/09/10 refactor done, TASK-10.5 done with bug fixes)
> Tong cong: ~25 tasks, ~102h lam viec
> Moi task toi da 4h, co blocking edges ro rang

---

## Phase 0: Foundation (12h)

### TASK-01: Project scaffold (4h)
- Tao 4 .NET projects: PharmaChat.Domain, PharmaChat.Application, PharmaChat.Infrastructure, PharmaChat.Api
- Tao PharmaChat.Agents.Core + PharmaChat.AgentService (gRPC)
- Cau hinh Clean Architecture references
- Them NuGet packages: EF Core, MediatR, FluentValidation, SignalR, JWT, Semantic Kernel
- Tao appsettings.json + launchSettings.json
- **Blocked by:** khong co
- **Blocker for:** TASK-02, TASK-03, TASK-04

### TASK-02: DB schema design (4h)
- Viet DDL SQL Server: tenants, users, roles, user_roles, permissions, role_permissions
- Viet DDL: conversations, messages, contacts, contact_memories
- Viet DDL: kb_modules, kb_versions, kb_test_cases
- Viet DDL: compliance_logs, agent_sessions, agent_traces
- Viet DDL: meta_configs, meta_connections, meta_assets, meta_oauth_states
- Viet DDL: llm_configs, embedding_configs (AI config tu admin UI)
- Tao file deploy/migrations/0001_init.sql
- **Blocked by:** TASK-01
- **Blocker for:** TASK-05, TASK-06

### TASK-03: Domain entities (4h)
- Viet Tenant, User, Role, Permission entities (Domain layer)
- Viet Conversation, Message, Contact, ContactMemory entities
- Viet KbModule, KbVersion, KbTestCase entities
- Viet ComplianceLog, AgentSession, AgentTrace entities
- Them ITenantOwned interface + global query filter
- **Blocked by:** TASK-01
- **Blocker for:** TASK-05, TASK-06

### TASK-04: Frontend scaffold (4h)
- Tao React 19 + Vite + TypeScript project
- Cau hinh Tailwind, Zustand, TanStack Query
- Tao 3-panel layout co ban (Sidebar + Middle + Right)
- Tao auth pages: login
- **Blocked by:** TASK-01
- **Blocker for:** TASK-15, TASK-16

---

## Phase 1: Core Chat Pipeline (28h)

### TASK-05: Auth + Multi-tenant (4h)
- Implement JWT auth (login, refresh, logout)
- Implement EF Core global query filter for tenant_id
- Implement permission-based authorization
- Viet test: auth flow, tenant isolation
- **Blocked by:** TASK-02, TASK-03
- **Blocker for:** TASK-07, TASK-08

### TASK-06: EF Core DbContext + Repositories (4h)
- Tao AppDbContext voi all DbSets
- Cau hinh entity mapping (snake_case, soft delete)
- Implement generic repository pattern
- Viet test: CRUD operations
- **Blocked by:** TASK-02, TASK-03
- **Blocker for:** TASK-07, TASK-08

### TASK-07: Knowledge Base CRUD (4h)
- Implement KbModule CRUD endpoints
- Implement KbVersion CRUD endpoints
- Implement file upload (.txt, .md) endpoint
- Implement version deploy/rollback logic
- Viet test: KB operations, file upload
- **Blocked by:** TASK-05, TASK-06
- **Blocker for:** TASK-09

### TASK-08: Chat API + SignalR (4h)
- Implement POST /api/chat/reply endpoint
- Implement chat history endpoint
- Implement SignalR ChatHub for real-time
- Viet test: chat endpoints
- **Performance:** fix N+1 queries trong ChatService (Include + projection, 101 queries → 1 query)
- **Blocked by:** TASK-05, TASK-06
- **Blocker for:** TASK-09, TASK-10

### TASK-09: RAG Pipeline (6h)
- Implement Semantic Kernel ITextEmbeddingGeneration (text-embedding-3-large)
- Implement Qdrant IVectorStore (connect, upsert, search)
- Implement KbDeployService: chunk + embed + upsert Qdrant
- Implement RAG retriever: query embedding + cosine search + top-5
- Implement contact memory search (Qdrant)
- Viet test: RAG retrieval accuracy, chunk quality
- **Performance:** HttpClientFactory cho Qdrant (Polly retry, tranh socket exhaustion)
- **Performance:** EmbeddingCache wrapper (IMemoryCache, TTL 5min, max 2048 entries)
- **Blocked by:** TASK-07, TASK-08
- **Blocker for:** TASK-10

### TASK-10: AI Chat Agent (6h) ✅ DONE (refactored)
- Implement ChatAgent class (PII + Intent + Compliance + RAG + LLM)
- Implement Claude Sonnet 4.6 via Semantic Kernel
- Implement system prompt "Chuyen gia Duoc si, nu 30-35"
- Implement cost tracking (LLM usage)
- Implement conversation summary (tóm tat cuoc tro chuyen dai)
- Implement contact memory load (Qdrant)
- Implement chat history embed + store (Qdrant)
- Viet test: agent reply quality, compliance, memory
- **Performance:** Task.WhenAll cho RAG retrieval + contact memory load (parallel, -100ms)
- **Blocked by:** TASK-08, TASK-09
- **Blocker for:** TASK-10.5, TASK-11

---

## Phase 1.5: Performance + Compliance (6h)

### TASK-10.5: Redis Cache Layer (2h) ✅ DONE (with bug fixes)
- Setup Redis connection (AddStackExchangeRedisCache, prefix pharmachat_)
- Register IDistributedCache trong DI
- Implement CachedContactMemoryProvider: wraps IContactMemoryProvider, key cm:{tenant_id}:{contact_id}, TTL 5min
- Implement CachedConversationMeta: cache conversation detail, key conv:{id}:detail, TTL 5min
- ~~Implement CachedConfigService~~ → DELETED (dead code — config loads from appsettings.json, not DB)
- Integrate CachedConversationMeta into ChatService.GetConversationDetailAsync
- **Bugs found and fixed:**
  - Bug 1 (CRITICAL): CachedConfigService deserialize LlmConfig with private setters → silent fail → deleted
  - Bug 2: CachedConversationMeta TTL 30s too short → updated to 5 minutes
  - Bug 3: ChatService missing CachedConversationMeta injection → fixed constructor + DI
  - Bug 4: ChatServiceTests missing IDistributedCache → created InMemoryDistributedCache test helper
- **Blocked by:** TASK-10
- **Blocker for:** TASK-11

### TASK-11: Compliance Gate (4h — updated scope)
- Implement ComplianceFilter class tach rieng khoi ChatAgent
- Implement disclaimer injection (regex check, append neu chua co)
- Implement Rx advice blocker (regex keyword: "thuoc ke don", "don thuoc", "can don")
- Implement severity detection (keyword: "dau nguc", "kho tho nghiem trong", "mat tinh than")
- Implement cure claim blocker (regex: "dam bao chua benh", "chua khoi")
- Implement whitelist overrides ("khong tac dung phu" → khong block)
- Implement compliance logging → compliance_logs table
- Implement ComplianceResult (Allowed / Blocked / Escalated)
- Viet test: compliance rules, false positive cases, edge cases
- **Note:** Dung regex word boundaries + whitelist, KHONG dung Contains() substring matching
- **Blocked by:** TASK-10, TASK-10.5
- **Blocker for:** TASK-12

---

## Phase 2: Meta Business Suite Integration (12h)

### TASK-12: Meta OAuth Flow (4h)
- Implement Meta Graph client (token exchange, debug token)
- Implement OAuth callback handler
- Implement System User Token storage (encrypted)
- Viet test: OAuth flow
- **Blocked by:** TASK-11
- **Blocker for:** TASK-13

### TASK-13: Meta Webhook Handler (4h)
- Implement webhook endpoint (POST /api/webhooks/meta)
- Implement HMAC-SHA256 verification
- Implement message receive handler
- Implement comment receive handler
- Viet test: webhook processing
- **Blocked by:** TASK-12
- **Blocker for:** TASK-14

### TASK-14: Meta Message Send (4h)
- Implement message send via Graph API with retry logic
- Implement Channel<T> in-process outbound queue (System.Threading.Channels)
- Implement OutboundWorker (BackgroundService): dequeue + send via Graph API
- Implement Polly retry for 429/5xx: 3 attempts, exponential backoff (1s, 2s, 4s)
- Implement SignalR NotificationEvent broadcast khi send fail sau retries
- Implement compliance check truoc khi gui (disclaimer injection)
- Viet test: message send reliability, retry behavior, queue ordering
- **Architecture Decision:** Dung Channel<T> in-process cho MVP. RabbitMQ + MassTransit se duoc them o TASK-22 (Docker Compose) khi can multi-instance.
- **Blocked by:** TASK-13
- **Blocker for:** TASK-17

---

## Phase 3: Frontend (16h)

### TASK-15: Auth UI (6h) ✅ DONE (refresh token upgrade)
- Implement login page with API integration
- Implement refresh token endpoint (POST /api/auth/refresh)
- Implement refresh_tokens table (user_id, token_hash, expires_at, revoked_at)
- Implement TokenService: GenerateAccessToken + GenerateRefreshToken + HashToken
- Implement AuthService: CreateRefreshTokenAsync + ValidateRefreshTokenAsync + RevokeRefreshTokenAsync
- Implement POST /api/auth/logout (revoke refresh token)
- Implement frontend apiClient: Authorization header + 401 interceptor → auto refresh token
- Implement Zustand authStore: user, token, refreshToken, login, logout, initialize
- Implement ProtectedRoute component (isLoading → spinner, !isAuthenticated → redirect /login)
- Implement localStorage persistence: token + refreshToken + user
- **Blocked by:** TASK-04, TASK-05
- **Blocker for:** TASK-16, TASK-17

### TASK-16: Conversation List UI (4h) ✅ DONE
- Implement 3-panel layout (Sidebar + Middle + Right)
- Implement conversation list (sorted by last_message_at)
- Implement conversation filters (Tat ca / AI dang chat / Da hoan thanh)
- Implement channel filters (Messenger / Instagram)
- Implement "AI dang tu van" badge
- Implement SignalR integration (NewConversation, ReceiveMessage events)
- Implement search (debounce, filter by name/phone/content)
- Implement TanStack Query for data fetching
- Implement vite proxy for /hubs (WebSocket)
- **Blocked by:** TASK-08, TASK-15
- **Blocker for:** TASK-17

### TASK-17: Chat Area UI (4h) ✅ DONE
- Implement chat view (message list + composer)
- Implement "Dang suy nghi..." typing indicator (SignalR TypingIndicator event)
- Implement AI reply display (mau xanh nhat)
- Implement customer message display (mau trang)
- Implement input box + send button
- Implement send message via POST /api/chat/conversations/{id}/reply
- Implement optimistic update (add message immediately, replace on success, remove on error)
- Implement SignalR join/leave conversation group
- Implement auto-scroll (scroll to bottom on new message, "scroll to bottom" button)
- Implement deduplication (same message.id not added twice)
- Implement handle both MessageResponse and webhook anonymous object shapes
- **Blocked by:** TASK-16, TASK-08
- **Blocker for:** TASK-18

### TASK-18: Customer Memory Panel UI (4h) ✅ DONE (SignalR MemoryUpdated)
- Implement right sidebar: ho so KH (ten, SDT, platform)
- Implement bo nho AI grouped by type: Benh nen/Trieu chung, San pham, Yeu cau, Lich su tro chuyen
- Implement SignalR MemoryUpdated event (backend broadcast + frontend listener)
- Implement real-time update khi AI nho them thong tin (refetch via queryClient.invalidateQueries)
- Implement ChatService.SaveContactMemoryAsync (SQL Server persistence + dedup)
- Implement CachedConversationMeta.InvalidateAsync (cache invalidation)
- Implement confidence display (neu < 100%)
- Implement memory count badge
- **Blocked by:** TASK-17, TASK-09
- **Blocker for:** TASK-19

---

## Phase 4: Self-learning + Admin (8h)

### TASK-19: Admin Dashboard UI (4h) ✅ DONE
- Implement AdminLayout with tab navigation (KB, Meta, Users)
- Implement KB management page: module list, create module, version list, deploy/rollback
- Implement Meta integration page: connection status, connect, sync pages, disconnect
- Implement user management page: register user form
- Implement role-based UI: admin nav item only visible for Admin role
- Implement route /admin/* with ProtectedRoute
- **Note:** Self-learning toggle se duoc implement o TASK-20
- **Blocked by:** TASK-18, TASK-07
- **Blocker for:** TASK-20

### TASK-20: Self-learning Pipeline (4h) ✅ DONE (LLM-based, OpenAI GPT-5.5)
- Implement SelfLearningService: LLM-based pattern detection (Claude/GPT analyze chat logs)
- Implement SelfLearningWorker: BackgroundService timer 12h (2 lan/ngay)
- Implement kb_suggestions table (question, suggested_answer, frequency, status, moduleCode)
- Implement KbSuggestion domain entity
- Implement GET /api/admin/suggestions — list suggestions (pending/approved/rejected)
- Implement POST /api/admin/suggestions/{id}/approve — approve → add to KB
- Implement POST /api/admin/suggestions/{id}/reject — reject suggestion
- Implement POST /api/admin/suggestions/analyze — on-demand analysis trigger
- Implement admin toggle: auto_approve / admin_review (appsettings.json)
- Implement SelfLearning admin UI tab (suggestions list, approve/reject, toggle)
- LLM prompt: phan tich tin nhan, goi y FAQ voi frequency >= 3
- Viet test: suggestion flow, approve/reject, duplicate detection
- **Blocked by:** TASK-19, TASK-10
- **Blocker for:** TASK-21

---

## Phase 5: Polish & Deploy (16h)

### TASK-21: Seed Data (4h) ✅ DONE
- Implement SeedDataService: auto-seed on first startup (check if DB empty)
- Seed tenant: Huyen Song Khoe (slug: huyen-song-khoe, plan: pro)
- Seed admin user: admin@huyensongkhoe.com / admin123
- Seed roles: Admin, Sale
- Seed 5 KB modules: san-pham, faq, chinh-sach, compliance, chat-history
- Seed KB content: Boganic Premium + San pham 2 (Markdown)
- Seed FAQ: 8 cau hoi pho bien (cach dung, bao quan, gia, van chuyen...)
- Seed Chinh sach: doi tra, van chuyen, thanh toan, bao mat
- Seed Compliance: disclaimer rules, block Rx, severity detection
- **Blocked by:** TASK-20
- **Blocker for:** TASK-22

### TASK-22: Docker Compose (6h) ✅ DONE
- Tao docker-compose.yml (7 services: sqlserver, redis, qdrant, rabbitmq, api, agent, frontend)
- Tao Dockerfile.api (multi-stage dotnet build)
- Tao Dockerfile.agent (multi-stage dotnet build)
- Tao Dockerfile.frontend (node build + nginx serve)
- Tao nginx.conf (SPA fallback, API proxy, SignalR WebSocket proxy)
- Tao .env.example voi cac env vars can thiet
- Migrate Channel<T> to MassTransit + RabbitMQ: OutboundPublisher + OutboundConsumer
- Config MassTransit: RabbitMQ host, consumer endpoint
- Add MassTransit.RabbitMQ NuGet package (v9.2.2)
- **Blocked by:** TASK-21
- **Blocker for:** TASK-23

### TASK-23: E2E Testing (4h) ✅ DONE
- Viet Playwright tests: login, chat, KB management
- Viet integration tests: Meta webhook, AI reply
- Viet load test: 50 concurrent conversations
- Fix any bugs found
- **Blocked by:** TASK-22
- **Blocker for:** TASK-24

### TASK-24: Documentation + Handoff (4h) ✅ DONE
- Viet README.md (setup, run, deploy)
- Viet API documentation (Swagger)
- Viet user guide (admin, sale)
- Viet deployment guide
- **Blocked by:** TASK-23
- **Blocker for:** khong co

---

## Dependency Graph

`
TASK-01 (scaffold)
  ├── TASK-02 (DB schema)
  │     ├── TASK-05 (Auth)
  │     │     ├── TASK-07 (KB CRUD)
  │     │     │     └── TASK-09 (RAG)
  │     │     │           └── TASK-10 (AI Agent)
  │     │     │                 └── TASK-10.5 (Redis Cache)
  │     │     │                       └── TASK-11 (Compliance)
  │     │     │                             └── TASK-12 (Meta OAuth)
  │     │     │                                   └── TASK-13 (Meta Webhook)
  │     │     │                                         └── TASK-14 (Meta Send)
  │     │     └── TASK-08 (Chat API)
  │     │           ├── TASK-09 (RAG)
  │     │           └── TASK-10 (AI Agent)
  │     └── TASK-06 (EF Core)
  │           ├── TASK-07 (KB CRUD)
  │           └── TASK-08 (Chat API)
  └── TASK-03 (Domain entities)
        ├── TASK-05 (Auth)
        └── TASK-06 (EF Core)

TASK-04 (Frontend scaffold)
  └── TASK-15 (Auth UI)
        ├── TASK-16 (Conversation List)
        │     └── TASK-17 (Chat Area)
        │           └── TASK-18 (Customer Memory)
        │                 └── TASK-19 (Admin Dashboard)
        │                       └── TASK-20 (Self-learning)
        │                             └── TASK-21 (Seed Data)
        │                                   └── TASK-22 (Docker)
        │                                         └── TASK-23 (E2E)
        │                                               └── TASK-24 (Docs)
`

**Performance tasks inline (khong tach phase):**
- TASK-08: +fix N+1 queries
- TASK-09: +HttpClientFactory Qdrant, +EmbeddingCache
- TASK-10: +parallelize RAG + memory
- TASK-10.5: Redis Cache Layer (moi)
- TASK-11: updated scope (regex + whitelist, khong Contains)

---

## Timeline Estimate

| Phase | Tasks | Hours | Dependencies |
|---|---|---|---|
| Phase 0: Foundation | TASK-01..04 | 16h | None |
| Phase 1: Core Chat | TASK-05..10 | 28h | Phase 0 |
| Phase 1.5: Performance + Compliance | TASK-10.5, TASK-11 | 6h | Phase 1 |
| Phase 2: Meta Integration | TASK-12..14 | 12h | Phase 1.5 |
| Phase 3: Frontend | TASK-15..18 | 16h | Phase 0 + 2 |
| Phase 4: Self-learning | TASK-19..20 | 8h | Phase 3 |
| Phase 5: Polish & Deploy | TASK-21..24 | 16h | Phase 4 |
| **Total** | **25 tasks** | **102h** | - |

** voi 2 dev song song:** ~56-61h
** voi 3 dev song song:** ~41-46h
















