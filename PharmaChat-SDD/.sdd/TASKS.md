# TASKS.md — PharmaChat Implementation Tasks

> Phien ban: 0.2 (cap nhat sau brainstorming)
> Tong cong: ~28 tasks, ~100h lam viec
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
- **Blocked by:** TASK-05, TASK-06
- **Blocker for:** TASK-09, TASK-10

### TASK-09: RAG Pipeline (6h)
- Implement Semantic Kernel ITextEmbeddingGeneration (text-embedding-3-large)
- Implement Qdrant IVectorStore (connect, upsert, search)
- Implement KbDeployService: chunk + embed + upsert Qdrant
- Implement RAG retriever: query embedding + cosine search + top-5
- Implement contact memory search (Qdrant)
- Viet test: RAG retrieval accuracy, chunk quality
- **Blocked by:** TASK-07, TASK-08
- **Blocker for:** TASK-10

### TASK-10: AI Chat Agent (6h)
- Implement ChatAgent class (PII + Intent + Compliance + RAG + LLM)
- Implement Claude Sonnet 4.6 via Semantic Kernel
- Implement system prompt "Chuyen gia Duoc si, nu 30-35"
- Implement cost tracking (LLM usage)
- Implement conversation summary (tóm tat cuoc tro chuyen dai)
- Implement contact memory load (Qdrant)
- Implement chat history embed + store (Qdrant)
- Viet test: agent reply quality, compliance, memory
- **Blocked by:** TASK-08, TASK-09
- **Blocker for:** TASK-11

### TASK-11: Compliance Gate (4h)
- Implement disclaimer injection middleware
- Implement Rx advice blocker
- Implement severity detection + escalation
- Implement compliance logging
- Viet test: compliance rules
- **Blocked by:** TASK-10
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
- Implement message send via Graph API
- Implement retry + error handling (429/5xx backoff)
- Implement message queue (outbound)
- Viet test: message send reliability
- **Blocked by:** TASK-13
- **Blocker for:** TASK-17

---

## Phase 3: Frontend (16h)

### TASK-15: Auth UI (4h)
- Implement login page
- Implement JWT token management (localStorage + refresh)
- Implement protected route wrapper
- **Blocked by:** TASK-04, TASK-05
- **Blocker for:** TASK-16, TASK-17

### TASK-16: Conversation List UI (4h)
- Implement 3-panel layout (Sidebar + Middle + Right)
- Implement conversation list (sorted by last_message_at)
- Implement conversation filters (Tat ca / AI dang chat / Toi xu ly)
- Implement channel filters (FB, Messenger, Instagram)
- Implement "AI dang tu van" badge
- **Blocked by:** TASK-08, TASK-15
- **Blocker for:** TASK-17

### TASK-17: Chat Area UI (4h)
- Implement chat view (message list + composer)
- Implement "Dang suy nghi..." trang thai
- Implement AI reply display (mau xanh nhat)
- Implement customer message display (mau trang)
- Implement input box + send button
- **Blocked by:** TASK-16, TASK-08
- **Blocker for:** TASK-18

### TASK-18: Customer Memory Panel UI (4h)
- Implement right sidebar: ho so KH (ten, tuoi, SDT, tong chi tieu)
- Implement bo nho AI: benh tien su, san pham da mua, lich su chat
- Implement real-time update khi AI nho them thong tin
- **Blocked by:** TASK-17, TASK-09
- **Blocker for:** TASK-19

---

## Phase 4: Self-learning + Admin (8h)

### TASK-19: Admin Dashboard UI (4h)
- Implement KB management page (list, create, edit, deploy)
- Implement Meta integration page (connect, status, sync)
- Implement user management page
- Implement self-learning toggle (tu dong duyet / admin duyet)
- **Blocked by:** TASK-18, TASK-07
- **Blocker for:** TASK-20

### TASK-20: Self-learning Pipeline (4h)
- Implement chat log analyzer (phan tich cuoc tro chuyen cu)
- Implement pattern detection (thay cau hoi pho bien moi)
- Implement FAQ suggestion generator
- Implement admin approve/reject flow
- Implement KB auto-update (neu toggle tu dong)
- Viet test: pattern detection accuracy
- **Blocked by:** TASK-19, TASK-10
- **Blocker for:** TASK-21

---

## Phase 5: Polish & Deploy (16h)

### TASK-21: Seed Data (4h)
- Seed default tenant (Huyen Song Khoe)
- Seed default admin user
- Seed KB modules (5 modules: San pham, FAQ, Chinh sach, Compliance, Chat History)
- Seed sample KB content (2 san pham)
- Seed chat scenarios (30 scenarios duoc pham)
- Seed lead scoring rules
- **Blocked by:** TASK-20
- **Blocker for:** TASK-22

### TASK-22: Docker Compose (4h)
- Tao docker-compose.yml (SQL Server, Qdrant, Redis, API, AgentService, Frontend)
- Tao Dockerfile cho API, AgentService, Frontend
- Tao .env.example voi cac env vars can thiet
- Test: docker compose up -d
- **Blocked by:** TASK-21
- **Blocker for:** TASK-23

### TASK-23: E2E Testing (4h)
- Viet Playwright tests: login, chat, KB management
- Viet integration tests: Meta webhook, AI reply
- Viet load test: 50 concurrent conversations
- Fix any bugs found
- **Blocked by:** TASK-22
- **Blocker for:** TASK-24

### TASK-24: Documentation + Handoff (4h)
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
  │     │     │                 └── TASK-11 (Compliance)
  │     │     │                       └── TASK-12 (Meta OAuth)
  │     │     │                             └── TASK-13 (Meta Webhook)
  │     │     │                                   └── TASK-14 (Meta Send)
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

---

## Timeline Estimate

| Phase | Tasks | Hours | Dependencies |
|---|---|---|---|
| Phase 0: Foundation | TASK-01..04 | 16h | None |
| Phase 1: Core Chat | TASK-05..11 | 32h | Phase 0 |
| Phase 2: Meta Integration | TASK-12..14 | 12h | Phase 1 |
| Phase 3: Frontend | TASK-15..18 | 16h | Phase 0 + 2 |
| Phase 4: Self-learning | TASK-19..20 | 8h | Phase 3 |
| Phase 5: Polish & Deploy | TASK-21..24 | 16h | Phase 4 |
| **Total** | **24 tasks** | **100h** | - |

** voi 2 dev song song:** ~55-60h
** voi 3 dev song song:** ~40-45h


