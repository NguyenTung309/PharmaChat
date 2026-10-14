# PharmaChat

He thong AI Agent Chat su dung RAG (Retrieval-Augmented Generation) de tu van ban hang va cham soc khach hang 24/7 cho cong ty duoc pham.

- **AI hoan toan tu dong** — 100% tu van, khong co human fallback
- **Meta Business Suite** — Facebook Messenger + Instagram DM
- **RAG Pipeline** — Knowledge Base + Qdrant vector store
- **Self-learning** — AI hoc tu chat logs, tu dong cap nhat KB
- **Platform UI** — 3-panel inbox cho sale quan ly cuoc tro chuyen

---

## Kien truc

```
PharmaChat (Clean Architecture 4 lop + gRPC)
├── src/
│   ├── api/PharmaChat.Api/              # ASP.NET Core minimal APIs
│   ├── agents/PharmaChat.Agents.Core/   # IAgent, ChatAgent, RAG, Skills
│   ├── agents/PharmaChat.AgentService/  # gRPC host
│   ├── shared/
│   │   ├── PharmaChat.Domain/           # Domain entities
│   │   ├── PharmaChat.Application/      # MediatR handlers
│   │   └── PharmaChat.Infrastructure/   # EF Core, Redis, Qdrant
│   └── pharmachat-web/                  # React 19 + Vite + Tailwind
├── tests/
│   ├── PharmaChat.Api.Tests/            # Unit tests (xUnit)
│   ├── PharmaChat.IntegrationTests/     # Integration tests (WebApplicationFactory)
│   └── PharmaChat.E2E.Tests/            # E2E tests (Playwright)
├── deploy/
│   ├── docker/                          # Dockerfiles + nginx
│   ├── migrations/                      # SQL Server DDL
│   └── seed/                            # Seed data
├── proto/                               # gRPC contracts
└── docs/                                # Documentation
```

### Docker Containers

| Container | Port | Mo ta |
|---|---|---|
| sqlserver | 1433 | SQL Server 2022 |
| qdrant | 6333 | Vector store |
| redis | 6379 | Cache + SignalR backplane |
| rabbitmq | 5672/15672 | Message queue |
| pharmachat-api | 5000 | Backend API |
| pharmachat-agent | 5001 | gRPC Agent Service |
| frontend | 3000 | React UI |

---

## Yeu cau he thong

- **Docker Desktop**: https://www.docker.com/products/docker-desktop/
- **RAM**: Toi thieu 4GB (khuyen nghi 8GB)
- **Port trong**: 5000, 5001, 3000, 1433, 6379, 6333, 5672, 15672

---

## Cai dat nhanh — Docker

### Buoc 1: Clone repo

```bash
git clone <repo-url>
cd PharmaChat
```

### Buoc 2: Cau hinh env

```bash
cp .env.example .env
# Chinh sua .env voi API keys cua ban
```

### Buoc 3: Chay

```bash
cd scripts
# Windows
start.bat

# Hoac Docker Compose
docker compose up -d --build
```

### Buoc 4: Login

- Frontend: http://localhost:3000
- **Email:** admin@huyensongkhoe.com
- **Password:** admin123

---

## Cai dat dev — Local

### Backend (.NET 8)

```bash
# Yeu cau: .NET 8 SDK
dotnet restore
dotnet run --project src/api/PharmaChat.Api
# API chay tai http://localhost:5000
```

### Frontend (React 19)

```bash
cd src/pharmachat-web
npm install
npm run dev
# Frontend chay tai http://localhost:3000
```

### Services can thiet

| Service | Port | Cach start |
|---|---|---|
| SQL Server | 1433 | Docker hoac local install |
| Redis | 6379 | Docker hoac local install |
| Qdrant | 6333 | `docker run -p 6333:6333 qdrant/qdrant` |
| RabbitMQ | 5672 | Docker |

---

## API Reference

Swagger UI: http://localhost:5000/swagger

### Auth

| Method | Endpoint | Mo ta |
|---|---|---|
| POST | `/api/auth/login` | Dang nhap |
| POST | `/api/auth/register` | Dang ky tai khoan |
| POST | `/api/auth/refresh` | Lam moi access token |
| POST | `/api/auth/logout` | Dang xuat |
| GET | `/api/auth/me` | Lay thong tin nguoi dung |

### Chat

| Method | Endpoint | Mo ta |
|---|---|---|
| GET | `/api/chat/conversations` | Danh sach cuoc tro chuyen |
| GET | `/api/chat/conversations/{id}` | Chi tiet cuoc tro chuyen |
| POST | `/api/chat/conversations/{id}/reply` | Gui tin nhan |
| POST | `/api/chat/conversations/inbound` | Nhan tin inbound (webhook) |

### Knowledge Base

| Method | Endpoint | Mo ta | Auth |
|---|---|---|---|
| GET | `/api/kb/modules` | Danh sach modules | JWT |
| GET | `/api/kb/modules/{id}` | Chi tiet module + versions | JWT |
| POST | `/api/kb/modules` | Tao module moi | Admin |
| PUT | `/api/kb/modules/{id}` | Cap nhat module | Admin |
| DELETE | `/api/kb/modules/{id}` | Xoa module | Admin |
| POST | `/api/kb/modules/{id}/versions` | Tao version moi | Admin |
| PUT | `/api/kb/versions/{id}` | Cap nhat noi dung | Admin |
| POST | `/api/kb/versions/{id}/deploy` | Deploy version | Admin |
| POST | `/api/kb/versions/{id}/rollback` | Rollback version | Admin |

### Meta Integration

| Method | Endpoint | Mo ta |
|---|---|---|
| GET | `/api/admin/meta/status` | Trang thai ket noi |
| POST | `/api/admin/meta/connect` | Ket noi Facebook |
| POST | `/api/admin/meta/config` | Luu cau hinh |
| GET/POST | `/api/webhooks/meta` | Webhook verify + handle |

### Self-learning

| Method | Endpoint | Mo ta |
|---|---|---|
| GET | `/api/admin/suggestions` | Danh sach goi y |
| POST | `/api/admin/suggestions/{id}/approve` | Duyet goi y |
| POST | `/api/admin/suggestions/{id}/reject` | Tu choi goi y |
| POST | `/api/admin/suggestions/analyze` | Chay phan tich |

### Health

| Method | Endpoint | Mo ta |
|---|---|---|
| GET | `/health` | Health check |

---

## Test

```bash
# Unit tests
dotnet test tests/PharmaChat.Api.Tests

# Integration tests
dotnet test tests/PharmaChat.IntegrationTests

# E2E tests (can Playwright + app running)
cd tests/PharmaChat.E2E.Tests
pwsh bin/Debug/net8.0/playwright.ps1 install
dotnet test
```

---

## Tech Stack

| Layer | Technology |
|---|---|
| Backend | ASP.NET Core 8, Minimal APIs |
| ORM | EF Core 8 (SQL Server) |
| Cache | Redis (StackExchange) |
| Vector Store | Qdrant |
| Message Queue | RabbitMQ (MassTransit) |
| AI/LLM | Claude Sonnet 4.6 (Anthropic) |
| Embedding | text-embedding-3-large (OpenAI) |
| Auth | JWT + ASP.NET Identity |
| Frontend | React 19, Vite, Tailwind CSS |
| State | Zustand + TanStack Query |
| Real-time | SignalR |
| gRPC | AgentService |
| Testing | xUnit, FluentAssertions, NSubstitute, Playwright |

---

## Folder structure

```
PharmaChat/
├── src/
│   ├── api/PharmaChat.Api/
│   │   ├── Auth/              # JWT, TokenService, AuthService
│   │   ├── Endpoints/         # Minimal API endpoints
│   │   ├── Hubs/              # SignalR ChatHub
│   │   ├── Middleware/        # TenantMiddleware
│   │   ├── Persistence/       # AppDbContext, Repositories
│   │   └── Services/          # Business services
│   ├── agents/
│   │   ├── PharmaChat.Agents.Core/
│   │   │   ├── Chat/          # ChatAgent, IChatAgent
│   │   │   ├── Compliance/    # ComplianceFilter
│   │   │   ├── Llm/           # ClaudeChatClient
│   │   │   ├── Rag/           # IRagRetriever
│   │   │   └── Skills/        # IntentClassifier, ToxicityFilter
│   │   └── PharmaChat.AgentService/  # gRPC host
│   ├── shared/
│   │   ├── PharmaChat.Domain/        # Entities, Value Objects
│   │   ├── PharmaChat.Application/   # DTOs
│   │   └── PharmaChat.Infrastructure/# KB, RAG, Qdrant
│   └── pharmachat-web/
│       └── src/
│           ├── features/
│           │   ├── auth/      # LoginPage
│           │   ├── inbox/     # ConversationList, ChatArea, Memory
│           │   └── admin/     # KB, Meta, Users, SelfLearning
│           ├── stores/        # Zustand authStore
│           └── lib/           # apiClient, signalRClient
├── tests/
├── deploy/
├── docs/
├── proto/
└── scripts/
```

---

## License

Proprietary — Huyen Song Khoe