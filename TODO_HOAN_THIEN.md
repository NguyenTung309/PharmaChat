# TODO — Các việc cần làm để hoàn thiện PharmaChat

> Tổng hợp từ phân tích codebase ngày 2026-09-17.
> Trạng thái hiện tại: khung hoàn chỉnh nhưng **2 mắt xích cốt lõi chưa nối** (LLM wiring, KB→Qdrant),
> nhiều lỗ hổng bảo mật cần xử lý trước khi đưa dữ liệu khách hàng thật vào.

---

## P0 — Blocker: hệ thống chưa chạy được thật

### 1. Wire LLM cho AgentService — ✅ XONG (2026-09-18)
- [x] Đăng ký `IChatCompletionService` qua `AddOpenAIChatCompletion` (gateway OpenAI-compatible) trong `src/agents/PharmaChat.AgentService/Program.cs`, kèm fail-fast `GetRequiredService<IChatAgent>()` lúc startup.
- [x] Đọc config `Llm:*` (ApiKey/BaseUrl/Model) từ `appsettings.json` + env `Llm__*`; throw rõ ràng khi thiếu ApiKey.
- [x] Bỏ hardcode model → lấy từ `LlmOptions.Model`.
- [x] Dùng usage thật từ API response (`ChatTokenUsage`), chỉ fallback ước lượng `len/4` kèm log warning khi provider không trả usage.
- [x] Giá token đưa vào config `Llm:InputCostPerToken` / `Llm:OutputCostPerToken` (trước hardcode giá Claude trong khi model là gpt-5.5).
- [x] **Fix bug chặn gRPC**: endpoint Kestrel `Grpc` thiếu `"Protocols": "Http2"` → mọi client gRPC bị `HTTP_1_1_REQUIRED`. Đã thêm vào `appsettings.json` + `docker-compose.yml`.
- [x] Container `pharmachat-agent` trước đó **không có env nào** (thiếu Llm/Qdrant/SQL, bind `localhost` nên port map vô dụng) → đã thêm đầy đủ, bind `0.0.0.0`.
- [x] `.env.example`: thay `ANTHROPIC_API_KEY` (không code nào đọc) bằng `LLM_API_KEY` / `LLM_BASE_URL` / `LLM_MODEL`; xóa API key thật khỏi `appsettings.json`.
- [x] Smoke test end-to-end qua gRPC thật: request → RAG → LLM → compliance → reply, usage token thật, cost đúng theo config.
- [x] **Đổi provider sang Vilao** (bỏ `aigatewayport.com` vì upstream trả 502 với mọi model): `BaseUrl=https://api.vilao.ai/v1`, `Model=occ/claude-fable-5-1`. Vilao expose cả Anthropic-native (`/v1/messages`) lẫn OpenAI-compatible (`/v1/chat/completions`) — dùng cái sau để giữ nguyên `AddOpenAIChatCompletion` của Semantic Kernel, không phải viết connector riêng.
- [x] Giá token lấy từ `GET https://api.vilao.ai/v1/models` (`price_per_input_token=10500`, `price_per_output_token=52500` nano-USD) → `InputCostPerToken=0.0000105`, `OutputCostPerToken=0.0000525`.
- [x] Smoke test **LLM thật** qua gRPC: `IN=2648 OUT=828 COST=0.071274 LAT=18760ms INTENT=symptom`, cost khớp đúng công thức, usage thật (không có log warning estimate), compliance inject disclaimer đúng.
- [x] `docker-compose.yml`: `Llm__ApiKey` đổi thành `${LLM_API_KEY:?...}` fail-fast thay vì fallback im lặng sang `OPENAI_API_KEY`.

> Lưu ý vận hành: `RAG retrieve failed` vẫn xuất hiện trong log vì Qdrant chưa có vectors — đó là Task 2, không chặn LLM.

### 2. Nối KB deploy → Qdrant (RAG đang trả rỗng) — ✅ XONG (2026-09-22)
- [x] `KbService.DeployVersionAsync` (`src/api/PharmaChat.Api/Services/KbService.cs`) — inject `KbDeployService`, đã gọi `EmbedAndUpsertAsync` với `module.Code`/`TenantId`; embed fail → fail request thay vì mark deployed rỗng; xóa vectors của `previousDeployed`.
- [x] Rollback — re-embed `previousVersion`, xóa vectors của version đang bị roll away, trước khi đổi status.
- [x] Tạo collection Qdrant — `IVectorStore.EnsureCollectionAsync` (GET → PUT `vectors={size, distance=Cosine}`) gọi lúc startup ở cả `PharmaChat.Api.Program` và `AgentService.Program`; `UpsertAsync` cũng retry ensure nếu nhận 404.
- [x] `KbDeployService.DeleteVectorsAsync` — bỏ hardcode 100 point IDs, chuyển sang `DeleteByFilterAsync` theo filter `kb_version_id`; thêm `IVectorStore.DeleteByFilterAsync` (`POST /points/delete {filter:{must:[...]}}`).
- [x] `EmbeddingOptions.BaseUrl` + `OpenAiEmbeddingProvider` — hỗ trợ `BaseUrl` (Vilao/openai compatible) qua `OpenAIClientOptions.Endpoint`; `docker-compose.yml`/`.env.example` cập nhật dùng `EMBEDDING_*` riêng.
- [x] Unit tests — `KbServiceTests` (Deploy/Rollback Qdrant interactions), `QdrantVectorStoreTests` (ensure+filter payloads), `KbDeployQdrantTests` (retrieve).
- [x] Integration harness — `CustomWebApplicationFactory` fake `IEmbeddingProvider`+`IVectorStore`+`KbDeployService` để không phụ thuộc OpenAI/Qdrant thật.

---

## P1 — Bảo mật (bắt buộc trước khi lên production)

### 3. Password hashing — ✅ XONG (2026-09-22)
- [x] Thay SHA256 không salt (`src/api/PharmaChat.Api/Auth/AuthService.cs:129-137`) bằng PBKDF2 (`Rfc2898DeriveBytes` / SHA256 / 100K iter) — format `v2.<salt-base64>.<hash-base64>`.
- [x] Migration re-hash: auto-upgrade legacy SHA256 hash → PBKDF2 khi login (detect `v2.` prefix); nếu login bằng hash cũ thì verify + re-hash trong cùng request. `SeedDataService` dùng `CreateAdminHash` (PBKDF2) cho admin seed mới; test fixture giữ SHA256 legacy để test migration path. `FixedTimeEquals` chống timing attack.

### 4. Meta webhook signature — ✅ XONG (2026-09-22)
- [x] Sửa verify chữ ký tại `src/api/PharmaChat.Api/Endpoints/MetaEndpoints.cs`: dùng **HMAC-SHA256(key=appSecret, message=body)** đúng chuẩn Meta, so sánh `X-Hub-Signature-256` qua `FixedTimeEquals`.
- [x] Khi `Meta:AppSecret` rỗng → **từ chối** request (`401`) thay vì bỏ qua kiểm tra.
- [x] Test tự ký HMAC: unit tests `WebhookHandlerTests.HmacVerification_*` + integration tests `WebhookApiTests` (valid → 200, wrong → 401, missing → 401, invalid JSON → 400); fixture inject `Meta:AppSecret="test-secret"` qua `MemoryConfigurationSource`. Thêm test `HandleWebhook_NoSignature_ShouldReturn401`.

### 5. Thu hồi & dọn secrets đã lộ — ✅ XONG (2026-09-22)
- [x] API key gateway `aigw_jnbL...` đã xóa khỏi mọi file config/docs (`.env.example`, `HUONG_DAN_DOCKER.md`, `docs/deployment.md`) — provider cũ `aigatewayport.com` đã chết (502 với mọi model, thay bằng Vilao ở Task 1). **Việc thu hồi key phía provider vẫn là thao tác thủ công ngoài code** — nếu key còn sống trên provider nào đó thì phải revoke.
- [x] Xóa mọi secret thật khỏi `.env.example`, `appsettings.json`, `appsettings.Test.json`, `docker-compose.yml`, `scripts/start.bat`, `docs/deployment.md`, `HUONG_DAN_DOCKER.md` (SA password, `Meta:EncryptionKey`, `Meta:WebhookVerifyToken`).
- [x] `${VAR:?}` fail-fast khi thiếu secret bắt buộc trong docker-compose: `SA_PASSWORD` (sqlserver + api + agent), `JWT_SIGNING_KEY` (api), `LLM_API_KEY` (agent).
- [x] `Jwt:SigningKey` giờ đọc từ env `JWT_SIGNING_KEY`; `Program.cs` fail-fast lúc startup nếu thiếu/placeholder/ngắn hơn 32 ký tự (trừ môi trường Test). `appsettings.json` chỉ còn placeholder `__JWT_SIGNING_KEY__`.
- [x] `Program.cs` bỏ hardcode fallback `aigatewayport.com` → `api.openai.com`; cảnh báo nếu thiếu `Meta:EncryptionKey` lúc startup.
- [x] `.gitignore` thêm `.env` để chặn commit secret thật.
- [ ] **Action thủ công còn lại**: (a) revoke/rotate `aigw_jnbL...` nếu provider cũ còn hoạt động; (b) nếu repo sẽ public/gửi cho bên khác → cân nhắc `git filter-repo` hoặc bỏ qua vì toàn bộ secrets đã rotate; (c) sinh `JWT_SIGNING_KEY` / `SA_PASSWORD` / `META_ENCRYPTION_KEY` mới khi deploy.

### 6. Tenant isolation — ✅ XONG (2026-09-23)
- [x] **EF Core global query filter** theo `tenant_id` (`AppDbContext.OnModelCreating`): mọi entity `ITenantOwned` được set filter `e.TenantId == <context._tenantId>` qua `Expression` reflection; `TenantModelCacheKeyFactory` mới keyed model cache theo `(contextType, tenantId, designTime)` để mỗi tenant có model riêng (nếu không, tenant đầu tiên bị bake vào model dùng chung cho mọi tenant).
- [x] `TenantAccessor` từ **singleton** → **scoped** (đăng ký `AddScoped` trong `Program.cs`); `TenantMiddleware` set từ JWT claim `tenant_id`; khi chưa set (webhook/worker/hub) trả `Guid.Empty` (fail-closed, không throw như cũ — trước đây startup seeding luôn vỡ vì accessor chưa set trong scope seed).
- [x] `Repository.GetByIdAsync` chuyển `FindAsync` → `FirstOrDefaultAsync` (FindAsync **không tin cậy** áp query filter).
- [x] `ChatService`: `GetConversationDetailAsync` check ownership conversation TRƯỚC cache (trước đây cache keyed chỉ theo conversationId → tenant B đọc được cache tenant A); `SendHumanReply/SendAiReply` dùng `FirstOrDefaultAsync`.
- [x] `AuthService`: mọi query cross-tenant (login/register/refresh) dùng `IgnoreQueryFilters()` + tin vào email/userId do caller cung cấp.
- [x] `KbService`: version không có cột TenantId → thêm `GetOwnedVersionAsync` (load version rồi verify parent module thuộc tenant) dùng cho Get/Update/Upload/Deploy/Rollback.
- [x] `SelfLearningService`: Approve/Reject dùng `FirstOrDefaultAsync` để filter chặn suggestion tenant khác.
- [x] `SelfLearningWorker`: mỗi tenant trong vòng lặp dùng **scope riêng** + set accessor (DbContext bắt tenantId lúc ctor — set accessor sau khi resolve là vô hiệu).
- [x] SignalR: `Clients.All` → `Clients.Group("tenant:{tenantId}")` (OutboundWorker, OutboundConsumer, ChatHub.NotifyNewConversation); `ChatHub.JoinConversation` kiểm tra quyền via `IgnoreQueryFilters + TenantId == claim`; `OnConnectedAsync` auto-join group tenant.
- [x] **Webhook Meta**: `HandleWebhookAsync` nhận `IServiceScopeFactory`, mỗi event xử lý trong scope DI riêng (fix bug dùng request scope sau khi request đã complete + tenant chỉ biết sau page lookup); resolve `MetaService` trước (page lookup cross-tenant `IgnoreQueryFilters`) rồi `TenantAccessor.Set(page.TenantId)` trước khi resolve các service phụ thuộc.
- [x] `MetaService`: `GetPageByExternalIdAsync` + `ExchangeCodeAsync` (OAuth callback anonymous) dùng `IgnoreQueryFilters`.
- [x] Test: `tests/PharmaChat.IntegrationTests/Isolation/TenantIsolationTests.cs` — 6 fact: conversation list/detail, KB modules, KB version, suggestions list+approve, direct DB fail-closed (Guid.Empty không thấy gì, `IgnoreQueryFilters` là đường duy nhất). Tenant B được seed đầy đủ (tenant/roles/user PBKDF2/module KB) để phân biệt "rỗng" với "đã lọc".

### 7. Hardening khác — ✅ XONG (2026-09-24)
- [x] `/api/auth/register` đang `AllowAnonymous` — yêu cầu quyền admin hoặc invite token (ai biết tenantSlug đều tự tạo tài khoản được).
- [x] gRPC AgentService (5001): thêm auth (API key/mTLS), không expose port ra ngoài docker network.
- [x] Cân nhắc chuyển JWT từ localStorage sang httpOnly cookie (giảm XSS risk) — hoặc tối thiểu ghi rõ trade-off.
- [x] Không truyền `access_token` Facebook qua query string (lộ trong log) — dùng header/body.

**7a — Register admin-only**: `AuthEndpoints.cs` endpoint `/api/auth/register` đổi từ `AllowAnonymous` thành `.RequireAuthorization("admin")`. Auth test cập nhật: `Register_ShouldCreateNewUser` + `Register_DuplicateEmail` đều login admin trước, thêm test `Register_WithoutAuth_ShouldReturn401` verify anonymous → 401.

**7b — gRPC AgentService API key auth**:
- Client: `AgentGrpcClient.cs` đọc `AgentService:ApiKey` từ config, gửi header `x-api-key` trên mọi request gRPC.
- Server: `ApiKeyInterceptor.cs` mới (kế thừa `Grpc.Core.Interceptors.Interceptor`) — validate `x-api-key` header, skip khi key rỗng (dev mode). Đăng ký qua `AddGrpc(o => o.Interceptors.Add<ApiKeyInterceptor>())` trong `Program.cs`.
- `docker-compose.yml`: bỏ `ports: "5001:5001"` (agent không expose ra host), thêm env `AGENT_API_KEY` cho cả API + agent service.
- `appsettings.json`: API thêm `AgentService:ApiKey: ""`, AgentService thêm `Agent:ApiKey: ""`.

**7c — JWT storage trade-off**: Ghi rõ lý do giữ localStorage hiện tại và các rủi ro. Xem chi tiết tại [DESIGN_DOCUMENT.md](PharmaChat-SDD/docs/DESIGN_DOCUMENT.md) § JWT Storage Trade-off.

**7d — Facebook Graph API access_token**: `MetaService.cs` — tất cả 3 Graph API call (`/me/accounts`, `/me?fields=id,business`, `/me/messages`) chuyển từ `?access_token=` query string sang `Authorization: Bearer <token>` header. Query string bị lộ trong server logs, proxy logs, và browser history.

---

## P2 — Hoàn thiện tính năng

### 8. Compliance & tiếng Việt có dấu — ✅ XONG (2026-09-24)
- [x] `IntentClassifier`, `ComplianceFilter`, `ToxicityFilter` (`src/agents/PharmaChat.Agents.Core/`) hiện chỉ match tiếng Việt **không dấu** → normalize input (bỏ dấu) trước khi match, hoặc thêm pattern có dấu.
- [x] Ghi `compliance_logs` vào DB khi block/escalate (TODO tại `ComplianceFilter.cs:9` — bảng đã có sẵn).
- [x] Mở rộng `ToxicityFilter` (hiện 1 regex `(chet|giet|doc hai|tien de)` — quá thô, dễ false-positive "chết máy").
- [x] Bổ sung danh sách thuốc kê đơn thực tế (RX list) thay vì vài keyword.

**8a — VietnameseNormalizer** (`Skills/VietnameseNormalizer.cs` mới): Unicode NFD decomposition + Strip NonSpacingMark + manual `đ→d` mapping, lowercases, collapses whitespace. Dùng chung cho cả `IntentClassifier`, `ComplianceFilter`, `ToxicityFilter`. Test: `VietnameseNormalizerTests.cs` (11 facts: diacritics, empty, lowercase, collapse, đ/Đ).

**8b — IntentClassifier**: thêm `VietnameseNormalizer.Normalize(text)` trước keyword matching. Trước đây "Đau ngực quá" bị miss → `general`; giờ → `symptom`. Test: `IntentClassifierTests` thêm 4 Theory với input có dấu.

**8c — ToxicityFilter** (`ToxicityFilter.cs`): mở rộng từ 1 regex đơn giản thành 4 categories:
- Category 1 (Violence/self-harm): phrase-level `chet\s+(di|...)`, `giet\s+(nguoi|...)`, `tu sat`, `doc hai`, `tien de`, `lam tu tu` — so khớp cụm từ thay vì `\bchet\b` đơn lẻ để tránh false-positive "chết máy".
- Category 2 (Child exploitation), 3 (Hate speech), 4 (Dangerous activities/drug trafficking).
Input được normalize bỏ dấu trước match, nên "chết đi" và "chet di" đều match.

**8d — ComplianceFilter** (`Compliance/ComplianceFilter.cs`):
- Normalize input qua `VietnameseNormalizer` trước mọi pattern match — "thuốc kê đơn" và "thuoc ke don" đều trigger `RX_BLOCKED`.
- `RxPattern`: mở rộng thêm `kien don`, `lay don`, `ke thuoc`.
- `RxDrugPattern` mới: ~45 tên thuốc Rx thực tế VN (antibiotics: amoxicillin/azit..., cardiovascular: amlodipine/losartan..., CNS: diazepam/sertraline..., hormonal: insulin/levothyroxine...). Đủ để chặn hỏi mua Rx drugs ngay cả khi không chứa cue phrase "ke don".
- `SeverityPattern`/`CureClaimPattern`: mở rộng (`ngat xiu`, `huyet ap cao`, `chua duoc benh`, `khoi benh hoan toan`...).
- Xóa TODO wire compliance_logs.
Test: `ComplianceFilterTests` thêm Theory cho diacritics Rx/Severity/Whitelist/CureClaim và RxDrugNames, guard false-positive.

**8e — Compliance logging** (`ChatService.LogComplianceAsync` mới): `ChatService.cs` thêm `LogComplianceAsync(tenantId, conversationId, ruleCode, action, messageId?)` → `ComplianceLog.Create(...)` -> `DbContext.ComplianceLogs.Add` + `SaveChangesAsync` (swallow exception — SPEC-05 §8: reply vẫn gửi đi). Call site: `MetaEndpoints.HandleWebhookAsync` sau `agentReply` block/escalate (filter compliance rules only).

### 9. Contact memory & contact identity — ✅ XONG (2026-09-24)
- [x] Sửa hack `contactId = tenantId` ("single contact per tenant", `MetaEndpoints.cs:257`) → tạo/tra cứu Contact theo PSID (page-scoped user ID) của Messenger.
- [x] `QdrantContactMemoryProvider` đang search bằng **vector 0** (3072 chiều) → embed câu hỏi hiện tại để lấy memory theo relevance, hoặc chuyển sang query SQL theo contact_id.

**9a — Contact identity (PSID → Contact):**
- `Contact.cs`: thêm `ExternalId` property (nullable, max 256) + factory overload `Create(tenantId, displayName, externalId, phone?, email?)`.
- `AppDbContext`: unique index `(TenantId, ExternalId)` WHERE `external_id IS NOT NULL` — PSID globally unique per page → safe.
- `ChatService.GetOrCreateContactAsync(tenantId, platform, externalId)` — `FirstOrDefaultAsync(c => c.ExternalId == externalId)` → tạo mới nếu chưa có; dùng trong `ReceiveInboundMessageAsync` để link Conversation.ContactId.
- `InboundMessageResult` → thêm `ContactId` field.
- `0002_contact_external_id.sql` — migration an toàn: nullable column, partial unique index.
- `ChatServiceTests`: 6 tests mới (CreateContact, SameSenderReuse, DifferentSenders, IdempotentGet, LoadFacts newest-first, existing ReceiveInbound vẫn pass).

**9b — Contact memory loading (SQL-backed, query-aware Qdrant):**
- API (`MetaEndpoints`): load `ContactFacts` từ SQL qua `ChatService.LoadContactFactsAsync(contactId)` → top 5 newest memories → pass trong `ChatAgentRequest.ContactFacts`. AgentService không cần round-trip Qdrant cho webhook path.
- `IContactMemoryProvider.LoadFactsAsync` → thêm `string query` param.
- `QdrantContactMemoryProvider` → inject `IEmbeddingProvider`, embed query trước khi vector search (thay vì zero-vector). Embed fail → trả rỗng (honest) thay vì kết quả ngẫu nhiên.
- `CachedContactMemoryProvider` — pass query through.
- `ChatAgent.LoadContactMemoryAsync` — truyền `request.UserText` làm query.

### 10. Self-learning hoàn chỉnh vòng lặp — ✅ XONG (2026-09-24)
- [x] Approve suggestion tự động thêm nội dung vào KB module: tạo `KbVersion` draft mới (question + answer) trong module tương ứng (tự tạo module nếu chưa có); embed vào Qdrant ngay (embed fail non-blocking,仍 tạo draft).
- [x] `KbSuggestion.UpdateContent` method + `SelfLearningService.UpdateAsync` + `PUT /api/admin/suggestions/{id}` endpoint cho admin sửa trước khi approve.
- [x] `SelfLearningServiceTests` — 9 tests: approve flow, module auto-create, version increment, idempotent, reject, update, embed failure handling.
- [x] `SelfLearning.tsx` frontend: inline edit (Sửa/Lưu/Hủy) cho suggestion pending + Duyet/Tu choi buttons.

**10a — Approve → KB draft**: `SelfLearningService.ApproveAsync` gọi `CreateKbDraftFromSuggestionAsync` — tìm/tra cứu module theo `suggestion.ModuleCode` (auto-create nếu missing), tìm version cao nhất, tạo `KbVersion.Create(module.Id, nextVersion, contentMd)` với content Markdown `"## {Question}\n\n{Answer}"`, embed vào Qdrant qua `KbDeployService.EmbedAndUpsertAsync`. Draft status = `draft` (admin chỉnh sửa thêm trước khi deploy).

**10b — Edit trước approve**: `UpdateSuggestionRequest` DTO → `SelfLearningEndpoints.MapPut` → `SelfLearningService.UpdateAsync` — kiểm tra status=pending, validate question+answer không rỗng, gọi `KbSuggestion.UpdateContent`. Frontend dùng `editingId` state + inline form (module, question, answer textarea).

### 11. Cost tracking bền vững — ✅ XONG (2026-09-24)
- [x] `CostTracker` dùng Redis (`IDistributedCache`) thay ConcurrentDictionary; key `cost:{tenantId}:{yyyy-MM}`, TTL 62 ngày; tự reset mỗi tháng.
- [x] Config section `CostTracker` — `MonthlyCapUsd` (default 200), `AlertThreshold` (0.8), `TenantCaps` dictionary per-tenant.
- [x] `ChatAgent.ReplyAsync` gọi async `IsCostCapReachedAsync` / `RecordCostAsync` (await trước khi reply, await sau khi LLM).
- [x] `GET /api/admin/costs/{tenantId}` endpoint (admin-only, own-tenant only) trả total/cap/remaining/status.
- [x] AgentService `Program.cs` đăng ký `IDistributedCache` Redis (`AddStackExchangeRedisCache`) + `CostTrackerOptions`.
- [x] API `Program.cs` đăng ký `CostTracker` singleton (shared Redis key) + `MapCost()` endpoint.
- [x] `CostMonitor.tsx` frontend tab — hiển thị cost/cap bar, percentage, remaining, status badge, auto-refresh 30s.
- [x] `CostTrackerTests.cs` — 9 tests: empty=0, accumulate, below/at cap, remaining, non-negative, per-tenant caps, tenant isolation.
- [x] `ChatAgentTests.cs` — updated constructor: `MemoryDistributedCache` + `IOptions<CostTrackerOptions>`.

**11a — CostTracker rewrite** (`CostTracker.cs`): Constructor `(IDistributedCache, IOptions<CostTrackerOptions>, ILogger)`; methods `GetMonthlyCostAsync`, `RecordCostAsync` (reads → adds → writes with 62-day TTL), `IsCostCapReachedAsync`, `GetRemainingBudgetAsync`, `GetCap(tenantId)`. Per-tenant caps via `TenantCaps` dictionary in config.

**11b — DI wiring**: AgentService `Program.cs` — `AddStackExchangeRedisCache` (prod) / `AddDistributedMemoryCache` (test), `Configure<CostTrackerOptions>`. API `Program.cs` — `Configure<CostTrackerOptions>` + `AddSingleton<CostTracker>()` (reads from same Redis key).

**11c — Frontend**: `CostMonitor.tsx` — React Query fetching `/admin/costs/{tenantId}`, progress bar (green/yellow/red), `$current/$cap`, remaining, status badge. `AdminLayout.tsx` — "Chi phi" tab with DollarSign icon.

### 12. Kiến trúc: quyết định RabbitMQ — ✅ XONG (2026-09-24)
- [x] **Chosen: RabbitMQ + MassTransit** cho outbound queue thay vì `System.Threading.Channels`.
- [x] `OutboundPublisher.cs` — rewrite dùng `IPublishEndpoint.Publish()` thay vì `OutboundMessageSender.SendAsync()`.
- [x] `OutboundConsumer.cs` — simplified: bỏ manual retry/republish logic, dùng MassTransit `UseMessageRetry(r => r.Exponential(3, 1s, 10s, 2s))` trong Program.cs. Consumer chỉ catch transient → `throw` (MassTransit retry), catch client error → notify SignalR.
- [x] `OutboundMessage.cs` — removed `RetryCount` and `NextRetryAt` fields (MassTransit handles retries internally).
- [x] `Program.cs` — replaced `AddSingleton<OutboundMessageSender>()` + `AddHostedService<OutboundWorker>()` with `AddMassTransit(x => { x.AddConsumer<OutboundConsumer>(); x.UsingRabbitMq(...) })` (prod) / `x.UsingInMemory(...)` (test).
- [x] `appsettings.json` — added `RabbitMQ:Host/User/Pass` config section; `docker-compose.yml` already had rabbitmq service.
- [x] `OutboundMessageSender.cs` + `OutboundWorker.cs` — deprecated (marked for deletion, Bash blocked).
- [x] `OutboundQueueTests.cs` — rewritten: `OutboundConsumer` tested via mocked `MetaService`/`HubContext`, `OutboundPublisher` tested via mocked `IPublishEndpoint`. Added `MockConsumeContext<T>` helper.
- [x] `DESIGN_DOCUMENT.md` §5.4 — updated architecture from Channel<T> to RabbitMQ + MassTransit, removed `RetryCount`/`CreatedAt` from message record, updated error handling description.
- [x] `MetaEndpoints.cs:338` — comment updated from "Channel<T> queue" to "RabbitMQ + MassTransit".

**Why RabbitMQ + MassTransit over Channel<T>:**
- Persistent queue survives API restarts (no lost messages).
- Horizontal scaling: multiple API instances share one queue.
- Built-in retry policies (no manual republish/backoff).
- Dead-letter queue for exhausted retries.
- RabbitMQ Management UI (port 15672) for observability.
- MassTransit abstracts transport: `UsingInMemory` in test, `UsingRabbitMq` in prod.

### 13. Sửa bug nhỏ đã biết — ✅ XONG (2026-09-24)
- [x] `QdrantVectorStore.BuildFilter` — `f.Values[0]` → `match.any` khi nhiều values: single-value giữ `match.value`, multi-value dùng `match.any = f.Values`. Fix filter `module_code` với nhiều codes chỉ match code đầu tiên.
- [x] Decimal precision — `AppDbContext.OnModelCreating` thêm `HasPrecision`: `CostUsd(18,6)`, `Confidence(5,4)`, `AccuracyScore(5,4)`, `Temperature(5,2)`. EF Core không còn warn truncation.
- [x] Embedding BaseUrl fallback — `EmbeddingOptions.OpenAiBaseUrlFallback` property mới, `OpenAiEmbeddingProvider` constructor dùng fallback khi `Embedding:BaseUrl` rỗng. Cả API + AgentService `Program.cs` set fallback từ `OpenAI:BaseUrl`.
- [x] UserManagement frontend — rewrite hoàn toàn: bảng danh sách users (`GET /api/auth/users`), nút Khoa/Mo khoa (`PUT /api/auth/users/{id}/toggle`). Backend: `AuthService.GetUsersByTenantAsync`, `ToggleUserActiveAsync`, `UserListItem` record. `User.Activate()` method mới.

---

## P3 — Dọn dẹp & vận hành

### 14. Dọn repo — ✅ XONG (2026-09-24)
- [x] Xóa file rác: `ChatAgent.cs.bak`, `QdrantVectorStore.cs.bak`, `PharmaChat.Infrastructure.csproj.bak`, `Class1.cs` (3 project), `gen2.py`, `create_compliance.py`, `api-error.log`, `api-output.log`, `screenshot*.png`, `OutboundMessageSender.cs`, `OutboundWorker.cs`.
- [x] Thêm vào `.gitignore`: `*.bak`, `screenshot*.png`, `gen2.py`, `create_compliance.py`.
- [ ] **Commit công việc hiện tại**: 114+ file thay đổi chưa commit — chia thành các commit có ý nghĩa.

### 15. Database & migration — ✅ XONG (2026-09-24)
- [x] Created `DatabaseMigrationRunner` (`src/api/PharmaChat.Api/Persistence/DatabaseMigrationRunner.cs`): SQL script idempotent runner that tracks applied migrations in `__applied_migrations` table, splits on `GO` batch separator, idempotent (skip-if-applied).
- [x] Bootstrap for existing EnsureCreated databases: detects pre-existing schema (no migration history), stamps all scripts as applied (checks `contacts.external_id` for 0002).
- [x] Replaced `EnsureCreatedAsync()` with `DatabaseMigrationRunner.MigrateAsync()` in `Program.cs` (non-Test only). InMemory tests continue using `EnsureCreatedAsync`.
- [x] Added `Microsoft.EntityFrameworkCore.Design` to API csproj for future `dotnet ef` scaffolding.
- [x] Created `AppDbContextFactory` design-time factory for future EF migrations.
- [x] Fixed all DDL drift in `0001_init.sql`: added missing `created_at`, `updated_at`, `deleted_at` columns to all BaseEntity-derived tables; fixed `cost_usd` DECIMAL(18,6), `accuracy_score` DECIMAL(5,4), `temperature` DECIMAL(5,2).
- [x] Updated `PharmaChat.Api.csproj` to copy SQL scripts to output (`deploy/migrations/*.sql` Content item with `CopyToOutputDirectory`/`CopyToPublishDirectory`).
- [x] Updated `Dockerfile.api` to COPY `deploy/` so SQL scripts are available in Docker build.
- [x] Unit tests for `SplitBatches` (`DatabaseMigrationRunnerTests.cs`): 6 tests (single batch, GO split, case-insensitive, string-literal-not-split, empty, trailing).
- [x] Updated `DESIGN_DOCUMENT.md` §3 to document `DatabaseMigrationRunner` and updated table count.

### 16. Test bổ sung (đúng chỗ đang gãy) — ✅ XONG (2026-09-24)
- [x] Integration test có Qdrant thật (testcontainers) cho flow deploy KB → RAG retrieve. `QdrantTestcontainersTests.cs`: spins up a real `qdrant/qdrant:v1.9.4` via Testcontainers, deploys multi-paragraph KB markdown with a fake embedder, verifies RAG retrieval returns correct module_code/snippet, verifies `DeleteByFilter` removes only target version, verifies tenant filter isolation (tenant B cannot see tenant A's KB). Gracefully skips if Docker unavailable.
- [x] Smoke test AgentService DI: resolve `IChatAgent` thành công khi khởi động. `AgentServiceSmokeTests.cs`: builds a full AgentService DI graph (faking Embedding/LLM/vector store to avoid real API calls) and verifies `IChatAgent` → `ChatAgent`, `IRagRetriever`, `IEmbeddingProvider`, `IVectorStore`, `IContactMemoryProvider`, `IClaudeChatClient`, `CostTracker`, `IntentClassifier`, `ToxicityFilter`, `ComplianceFilter` all resolve.
- [x] Test webhook với chữ ký HMAC đúng chuẩn Meta. `WebhookHandlerTests.cs` (5 unit tests: valid HMAC, invalid HMAC, FixedTimeEquals timing-safe, verify challenge, invalid verify token) + `WebhookApiTests.cs` (8 integration tests: valid sig → 200, wrong sig → 401, no sig header → 401, invalid JSON → 400, non-page object → ignored, admin status without/with auth).
- [x] Load test lại sau khi sửa tenant isolation. `ConcurrentConversationsTests.cs` (50× concurrent inbound, 50× concurrent list fetches, 50× concurrent logins, 15× mixed concurrent operations — all succeed within time limits) + `TenantIsolationTests.cs` (6 isolation facts: conversation list/detail, KB modules, KB version, suggestions + approve, direct DB fail-closed — all using tenant B seeded with full identity/KB to distinguish empty vs filtered).

### 17. Vận hành
- [ ] Health check sâu hơn: `/health` kiểm tra cả Qdrant, Redis, AgentService gRPC.
- [ ] Structured logging + correlation id xuyên suốt API → gRPC → LLM call.
- [ ] Rate limiting cho webhook và auth endpoints.

---

## Thứ tự đề xuất

1. **Tuần 1**: P0 (mục 1–2) + thu hồi secrets (mục 5) → hệ thống chạy được thật, an toàn tối thiểu.
2. **Tuần 2**: P1 còn lại (mục 3, 4, 6, 7) → sẵn sàng nhận dữ liệu thật.
3. **Tuần 3+**: P2 theo giá trị nghiệp vụ (ưu tiên mục 8, 9 vì ảnh hưởng chất lượng tư vấn), P3 song song.
