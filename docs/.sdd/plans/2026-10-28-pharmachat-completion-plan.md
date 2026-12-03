# PharmaChat Completion Implementation Plan

> Cleanup19/11/2026: xem [trạng thái và quy tắc kiểm chứng](../CURRENT-STATE.md). PASS/count cũ là lịch sử; tests/evidence/prototype cũ đã xóa. Các ca/lệnh kiểm thử trong plan là yêu cầu cần tạo lại khi triển khai. Vị trí lưu screenshot/log/evidence theo AGENTS hiện hành, ưu tiên thư mục ngoài repo thay các đường dẫn evidence lịch sử bên dưới.

> **Hiện hành18/11:** thực thi theo [batch + multi-agent17/11](2026-11-17-batch-multi-agent-plan.md); mặc định một child/phiên bên dưới là lịch sử.

> **For agentic workers:** dùng Superpowers workflow theo routing của phiên. Chọn một child task từ [bảng task29/10](2026-10-29-session-task-plan.md); không dùng task cha như phạm vi một phiên. Không tự commit/push/deploy.

**Goal:** Hoàn thiện pilot AI tư vấn → thu thập thông tin → tự tạo đơn → text ngân hàng + QR → khách báo thanh toán → thông báo, quản lý, thống kê/xuất đơn; bổ sung thống kê toàn bộ chi phí AI USD với cấu hình dev-only qua môi trường.

**Architecture:** Giữ API .NET và Agent gRPC, React, SQL Server và Qdrant. API sở hữu business mutations và durable jobs; Agent đề xuất action có schema. SQL workers xử lý tin nhắn, publish KB, learning và Sheets; SignalR cập nhật UI từ dữ liệu đã commit.

**Tech Stack:** .NET 8, ASP.NET Core minimal API, EF Core/SQL Server, gRPC, React 19/TypeScript/Vite, Qdrant, xUnit/FluentAssertions/NSubstitute, Playwright MCP.

**Spec:** [Completion design](../specs/2026-10-28-pharmachat-completion-design.md).

**UI contract:** [UI spec chi tiết](../specs/2026-10-28-pharmachat-ui-spec.md) và [UI01–UI09 implementation plan](2026-10-28-pharmachat-ui-plan.md). Các màn Stitch là prototype; đọc bảng giữ/điều chỉnh/lược bỏ trước khi sửa giao diện.

**Scope T06/UI03:** [AI usage/cost design](../specs/2026-10-28-ai-usage-cost-design.md), [detailed plan — tham chiếu sau cleanup](../specs/2026-10-28-ai-usage-cost-design.md). Dev quản lý cấu hình/key/giá/cap qua môi trường; staff chỉ đọc USD/status/history. T06.1–5/UI03-A/B/C đã đạt gate: [evidence T06.5-D — tham chiếu sau cleanup](../CURRENT-STATE.md). Task kế tiếp T07-D; live provider/billing vẫn thuộc T16-D. **Không polling dữ liệu trình duyệt**; shared SignalR WebSocket nhận ChatChanged/JobChanged/NotificationsChanged, không fallback Long Polling.

**Baseline:** [Hiện trạng và khoảng trống trước T01 — tham chiếu sau cleanup](../CURRENT-STATE.md); [kiểm toán SDD tháng 9 và implementation Phase 4 — tham chiếu sau cleanup](../CURRENT-STATE.md).

**Status:** T01–T05/UI01–UI02, T06.1–5/UI03-A/B/C đã kiểm chứng. [Evidence T06.5-D — tham chiếu sau cleanup](../CURRENT-STATE.md) ghi API56/56, full E2E61/61, integration75/76 + affected rerun1/1, build/MCP. Code ở `.worktrees/t01`, branch `feat/pharmachat-completion-t01`; root main chưa tích hợp. Task kế tiếp T07-D; T07–T16/UI04–UI09 còn mở. Không commit/push/deploy.

**Cập nhật31/10:** T07-A/B/C đã hoàn thành; [evidence T07-C — tham chiếu sau cleanup](../CURRENT-STATE.md): unit194/194, SQL40/40, E2E31/31, CLI1/1,5ảnh đã xem, Windows/Linux packaging và review đạt. T07/T08/UI04 vẫn mở; dùng child ledger để chọn T07-D.

**Execution breakdown đã duyệt29/10:** [Bảng task theo phiên](2026-10-29-session-task-plan.md) quản lý trạng thái/evidence; sáu task T06 còn lại và toàn bộ T07–T16 có child plans. Các mục Txx bên dưới giữ business contracts và gate cha. UI làm cùng child nghiệp vụ. Mặc định một child task/phiên.

> **Cập nhật01/11, thay các handoff lịch sử ở trên:** T07-A/B/C/D/E và pipeline T07 đã đạt; [evidence T07-E — tham chiếu sau cleanup](../CURRENT-STATE.md). Task kế tiếp T08-A; T08/UI04 còn mở. Không commit/push/deploy.

**B02/T09 đã hoàn thành gate local fixture ngày18/11/2026; T09-A/B/C đã đóng.** [Evidence B02 — tham chiếu sau cleanup](../CURRENT-STATE.md); [review tích hợp — tham chiếu sau cleanup](../CURRENT-STATE.md). Cart/facts SQL, structured Agent/gRPC actions, receipt replay, current-source revalidation, server quote đã gửi và consent đến sau đã được kiểm chứng. **Master18/47child đạt,29child còn mở.** T01–T09/UI01–UI04 đã đạt; **UI05, T10/T11/N4 và live acceptance vẫn mở.** Kế tiếp B03 (T10-A → B → C → D), chỉ thực thi khi được yêu cầu. Thực thi theo batch plan17/11 với một code writer và reviewer độc lập. Application vẫn tại `.worktrees/t01` với local changes được giữ nguyên; root main chưa tích hợp app. SQL/Qdrant/API/Agent thật trong fixture disposable; LLM/embedding/Meta giả có kiểm soát. Không commit/push/merge/deploy hoặc thay stack người dùng. Mẫu KB và provider thực tế còn thuộc gate pilot/live; B03 phải revalidate trong transaction tạo order.

## Kế thừa implementation cũ

SDD tháng 9 đã có code tới Phase 4: Inbox, Admin/KB/Meta/users và self-learning cơ bản. Các checkbox mới đo **phần nâng cấp theo scope 28/10**, không đặt lại tiến độ cũ về 0. Khi bắt đầu task, đọc code/tests đang có và chỉ thay phần thiếu hoặc xung đột. Chi tiết từng TASK-xx và tiêu chí chưa đạt nằm trong báo cáo kiểm toán được liên kết ở trên.

| Task mới | Kế thừa | Phần cần hoàn thiện |
|---|---|---|
| T05 / UI01–UI02 | Inbox, history/realtime T04, compliance | Mode AI/human, server gate, takeover race, persona và giao diện trong scope |
| T06 / UI03 | Client LLM/embedding, Qdrant, SQL budget/cost T02 và entity config cũ | Dev env resolver, usage ledger toàn AI, dashboard USD/status read-only, generation/active-only; entity cũ không là nguồn provider config |
| T07–T08 / UI04 | Module/version, Markdown, extractor, deploy/rollback API và KB list UI | Sáu định dạng, file gốc, editor/upload workspace, full-group publish/restore jobs, diff và recovery |
| T12–T13 / UI07 | `SelfLearningService`, suggestion model/API, edit/approve/reject UI và tests | Evidence/reviewer, Markdown toàn nhóm, trạng thái publish, settings manual/auto, đăng ký scheduler dùng SQL jobs và thông báo |
| T09–T11, T14–T15 / UI05–UI06, UI08 | Auth, jobs, notification và audit T01–T04 | Nghiệp vụ sales actions, đơn/QR/báo thanh toán, dashboard và export mới |
| T16 / UI09 | Tests/evidence hiện có, Compose và tài liệu vận hành | Kiểm chứng luồng mới, provider thật trong phạm vi cho phép và recovery; checkbox DONE cũ không thay gate này |

Phase 4 tháng 9 khác Phase 4 pilot 15/10. Giữ SDD tháng 9 để truy vết; quyết định xung đột theo completion design. Không triển khai lại Q&A/accuracy gate, Instagram hoặc Redis/RabbitMQ vì chúng xuất hiện trong tài liệu cũ.

## Global Constraints

- Pilot một doanh nghiệp, một sale hiện tại; một API instance; tenant isolation luôn bắt buộc.
- Facebook Messenger trong phạm vi; Instagram ngoài phạm vi.
- SQL Server là nguồn sự thật cho business state và pending work; Qdrant là đường duy nhất để truy xuất KB.
- Bỏ Redis, RabbitMQ và MassTransit khỏi MVP sau khi thay toàn bộ callers; không thay bằng broker/framework mới.
- Admin/Sale cùng dùng nghiệp vụ và đọc AI cost/status; không user nào thay LLM/embedding/đơn giá/ngân sách hoặc gọi HTTP Test/Reindex. Chỉ dev cấu hình môi trường/công cụ nội bộ; backend kiểm tra quyền.
- Staff phải Tiếp quản trước khi gửi; human mode dừng AI; không khóa hội thoại vào một nhân viên.
- AI tự tạo đơn khi checkout hợp lệ, không cần sale approve. “Khách báo đã thanh toán” không phải bank verification.
- Giá/tồn/sản phẩm từ RAG; amount, bank data và trạng thái đơn do server xác thực.
- Sáu định dạng, upload từng file vào nhóm chọn trước, full-group versions, compare/publish/restore.
- Không bulk upload, tự phân loại, Q&A test, sinh câu hỏi, accuracy gate/scoreboard hoặc LLM retrieval fallback.
- Conditional auto-review được dùng cho mọi nhóm, kể cả giá/tồn; thiếu/mâu thuẫn evidence phải pending.
- Preserve thay đổi local đã có. Không commit, push, deploy, gửi Meta thật hoặc ghi Sheets thật nếu chưa có yêu cầu/cho phép tương ứng.
- Không đọc/ghi `.env` hoặc đưa secrets vào code, logs, screenshots, output hay tài liệu.
- Mỗi implementation task tác động ứng dụng phải dùng Playwright MCP: mở trang, thao tác liên quan, chụp screenshot; không có screenshot thì chưa đóng task theo AGENTS.
- Dùng frontend port 3000, API proxy 5000; tái sử dụng dev server đang chạy. Browser headless.
- Không bỏ qua lỗi môi trường rồi gọi gate là PASS. Unit/fake checks và tích hợp thật được ghi riêng.
- UI theo spec đã lưu: component/state/route/API/quyền phải đúng phạm vi; trạng thái UI task độc lập với business task, chưa làm UI thì giữ unchecked dù backend đã có.

### Tích hợp UI vào từng task nghiệp vụ

| Task nghiệp vụ | UI task / phần spec | Gate bổ sung |
|---|---|---|
| T05 | UI01 shell + UI02 Inbox | Token/logo/nav đúng scope, mode/composer/race/draft/realtime, desktop/mobile |
| T06.1–5 | UI03 read-only provider/status + Dashboard chi phí AI | Admin/Sale đều xem USD, không ghi config; ledger/source links/accounting đúng; reindex generation/job thật |
| T07–T08 | UI04 RAG workspace | Một file/sáu types, draft/active/full replacement/diff/restore/job |
| T09–T10 | UI05 checkout/bank/text/QR | Không sale approve/manual order, ảnh và text cùng snapshot, delivery riêng |
| T11 | UI06 Orders/detail/Dashboard | Chỉ hai states, filter/query/snapshot/evidence, cohort và report-event metrics |
| T12–T13 | UI07 learning | Evidence/pending reason, full-group .md/diff, schedule bền |
| T14–T15 | UI08 export | Excel toàn filter, Sheets selection/upsert/job, lỗi tách khỏi đơn |
| T16 | UI09 acceptance | UI-AC-01–33, AI-01–18, ba viewport, hai roles, keyboard và ảnh app thật |

Khi user yêu cầu tiếp, đọc [evidence T06.5-D — tham chiếu sau cleanup](../CURRENT-STATE.md) và [evidence T07-B — tham chiếu sau cleanup](../CURRENT-STATE.md), sau đó bắt đầu **T07-C** theo ledger. Tái dùng JobProgress/storage/Kb code hiện có, không form provider editable hoặc polling.

## 1. Cách thực thi và chia giai đoạn

Đây là kế hoạch tích hợp của một pilot, chia theo deliverable có thể nghiệm thu. Không rewrite nền tảng. Mỗi task có giao diện dùng lại cho task sau; mỗi giai đoạn kết thúc ở trạng thái chạy được, dù chức năng bán hàng hoàn chỉnh cần đủ N1–N6.

| Giai đoạn | Tasks | Đầu ra và gate |
|---|---|---|
| N1 Nền tảng | T01–T03 | Tenant/security + migration an toàn + SQL budget/jobs; không Redis/Rabbit |
| N2 Tin nhắn/tiếp quản | T04–T05 | Durable Messenger và inbox với takeover thực sự |
| N3 RAG/chi phí AI | T06–T08 | T06.1–5 env/status/usage/dashboard USD + active-only/generation; T07–T08 sáu formats/workspace |
| N4 Đơn hàng | T09–T11 | Validated sales actions, order/QR/payment-report, Orders/Dashboard |
| N5 Learning/export | T12–T15 | Evidence-based learning, XLSX và Sheets jobs |
| N6 Pilot | T16 | Full-stack, provider thật được phép, backup/recovery, screenshots và evidence |

Chuỗi phụ thuộc chính: `T01 → T02 → T03 → T04 → T05 → T06 → T07 → T08 → T09 → T10 → T11 → T12 → T13 → T14 → T15 → T16`. Thứ tự tuyến tính là mặc định để giảm xung đột code và migrations; không cần nhiều agent.

### Đánh giá sẵn sàng và các điều kiện cần đúng lúc

Rà lại sau khi người dùng hỏi còn vướng gì trước implementation, ngày 2026-10-28:

- Không còn quyết định kiến trúc/nghiệp vụ bắt buộc phải brainstorm thêm trước T01. Tiếp tục dùng scope đã chốt; các mặc định ở spec mục 3 vẫn được ghi là đề xuất, không chuyển thành lựa chọn người dùng đã xác nhận.
- Docker hiện trả server version `29.5.3`. Chạy lại riêng ba `QdrantTestcontainersTests` trước đây bị chặn: **3 PASS, 0 FAIL, 0 SKIP**. Không gộp với 55 ca của lần chạy trước thành một kết quả full-suite mới.
- Stack Docker hiện có SQL Server/Qdrant/API/Agent và cả Redis/RabbitMQ cũ. Đây là trạng thái quan sát, không phải bằng chứng image đang chạy chứa toàn bộ local diff hoặc luồng nghiệp vụ đã đạt. API chiếm 5000, frontend container ở 3001; implementation dùng Vite 3000 theo AGENTS và xác minh backend đang test là bản build phù hợp.
- Checkout có code và tài liệu local chưa commit. Trước sửa phải lưu baseline diff và hash, dùng feature branch/worktree có đầy đủ thay đổi nền đang cần; không bỏ local fixes, không chuyển branch ghi đè hoặc reset working tree.
- Lần yêu cầu này là lập lịch implementation theo phiên. Việc bổ sung lịch không tự thực thi T01 hoặc ghi dữ liệu ra Meta/Sheets.

| Cần chuẩn bị | Cần trước | Cách xử lý khi chưa có |
|---|---|---|
| Mẫu tài liệu sản phẩm/giá/tồn thực tế, cách ghi đơn vị và mã sản phẩm | Chốt parser/checkout T09 | T07 dùng fixtures sáu định dạng; T09 chỉ tự checkout dữ liệu kiểm chứng được, không đoán schema/giá |
| Chính sách phí giao hàng/giảm giá và trường checkout khác mặc định | Bật checkout thực tế T10 | Hiện cấu hình còn thiếu cho staff; không giả định phí bằng 0 hoặc tự chốt khoản chưa biết |
| Thông tin ngân hàng nhận tiền | T10 cấu hình/live QR | Dùng dữ liệu test rõ ràng trong fixtures; nhập thông tin thật qua Settings trước pilot |
| LLM/embedding provider hợp lệ và Page test được phép gửi/nhận | Kiểm tra kết nối T06, Meta thật T16 | Phát triển bằng fake xác định; chưa có thì phần live mang trạng thái chưa kiểm chứng |
| Google service account, Spreadsheet ID/tab đã chia sẻ Editor | T15 live export, T16 | Xây/test client bằng HTTP fake; setup qua Settings, không yêu cầu gửi private key vào chat |

Các mục cấu hình trên không chặn T01–T05. Không yêu cầu người dùng cung cấp toàn bộ trước khi bắt đầu phát triển. Trước task phụ thuộc dữ liệu chưa có, hỏi đúng một vấn đề cần quyết định hoặc cho người dùng cấu hình trên giao diện đã làm.

### Lịch implementation theo phiên — nguồn hiện hành29/10

Lịch gộp T06.4→T06.5, T12→T13 hoặc T14→T15 vào một phiên được thay bằng [bảng task theo phiên](2026-10-29-session-task-plan.md). Mỗi dòng child là một đầu ra có gate và một phiên mặc định; số task không phải cam kết thời gian hoặc số phiên thực tế.

| Phần | Child kế hoạch hiện hành | Cách đóng gate |
|---|---|---|
| Đã đạt | T01–T05/UI01–UI02, T06.1–3/UI03-A/B | Giữ evidence28–29/10; không tạo task để làm lại |
| T06 còn lại | T06.4-A/B → T06.5-A/B/C/D | SQL → history/authorize → events → overview → history UI → nghiệm thu |
| T07/T08/T12/T13 | [RAG/learning child plan](2026-10-29-session-tasks-rag-learning.md) | Pipeline/workspace và evidence/Markdown/scheduler/UI có task riêng |
| T09/T10/T11 | [Sales/orders child plan](2026-10-29-session-tasks-sales-orders.md) | Facts/action → bank/order/QR/report → list/detail/dashboard |
| T14/T15/T16 | [Export/acceptance child plan](2026-10-29-session-tasks-export-acceptance.md) | XLSX → connection/job/upsert/UI → local/recovery/visual/live gates |

Thứ tự mặc định tuyến tính theo bảng task để giảm xung đột. Chỉ gộp khi người dùng yêu cầu; từng child vẫn cần evidence riêng. Chưa đạt gate thì giữ đang làm và tiếp tục cùng child ở phiên sau.

### Phiên 01 — checklist mở phiên và kết thúc

- [x] Đọc spec hiện hành, báo cáo baseline và toàn bộ T01; kiểm tra diff mới phát sinh so với lần lập kế hoạch.
- [x] Chuẩn bị feature branch/workspace không làm mất local changes; lưu baseline patch/hash ở local, không commit hoặc push tự động.
- [x] Xác minh Docker, SQL/Qdrant, backend build và ports; dùng DB test riêng. Không migrate database người dùng đang vận hành để chạy regression test.
- [x] Viết/chạy các regression bảo mật và migration T01 để thấy lỗi đúng nguyên nhân.
- [x] Thực hiện T01 cùng callers/DTO/fixtures; chỉ chuyển bước khi test liên quan đạt.
- [x] Build API/Agent/frontend liên quan; chạy SQL migration tests, security tests và Playwright flow T01; chụp screenshot không chứa secrets.
- [x] Cập nhật evidence và checkbox của T01; báo đã thay gì, kiểm tra nào đạt/chưa đạt và task mở đầu phiên tiếp theo. T02 chưa tự được coi là hoàn thành.

### Mẫu chu kỳ task

1. Đọc spec và các file task; kiểm tra git diff để không ghi đè thay đổi user.
2. Viết regression test rủi ro chính, chạy để thấy FAIL đúng nguyên nhân.
3. Thực hiện thay đổi nhỏ nhất, cập nhật callers/DTO/config/fixtures cùng lúc.
4. Chạy test của task và build phần ảnh hưởng; fix lỗi thực tế.
5. Kiểm tra UI bằng Playwright + screenshot; ghi evidence.
6. Cập nhật checkbox sau gate. Giữ thay đổi local, không auto-commit.

Các code block bên dưới là contract và ca kiểm tra cốt lõi, không phải implementation đã có. Test case còn lại được chỉ định bằng input/expected rõ ràng. Không tạo đủ mọi production type chỉ để scaffolding; tạo cùng task sử dụng nó.

### Quy ước file và evidence

- Domain business entities ở `src/shared/PharmaChat.Domain/<area>/`.
- Endpoint/DTO và orchestration ở `src/api/PharmaChat.Api/Endpoints/`, `Services/`; persistence mapping tại `Persistence/AppDbContext.cs`.
- Tái dùng Infrastructure cho SQL budget, extractor, embedding, Qdrant, QR/XLSX adapters; không đưa `AppDbContext` của API vào project shared.
- Agent sales proposal và retrieval contracts ở `src/agents/PharmaChat.Agents.Core/`; gRPC dùng `proto/agent.proto` và hai caller/server adapters.
- React giữ pattern `features/`, `lib/apiClient.ts`, `lib/types.ts`, TanStack Query. Tách DTO theo feature nếu file types hiện tại trở nên khó đọc.
- Evidence từng task lưu tại `docs/.sdd/evidence/YYYY-MM-DD-Txx.md`, kèm lệnh, exit code, test summary, screenshot path và phần chưa kiểm chứng; không chép secrets hoặc transcript khách thật.
- Migration numbers bên dưới dành cho baseline chỉ có 0001/0002. Nếu người khác thêm script trước lúc chạy, dùng số tiếp theo và cập nhật bảng này; không sửa nội dung migration đã được apply.

## N1 — Nền tảng

### T01 — Tenant, auth, hub, compliance và migration bootstrap

**Files sửa:** `src/api/PharmaChat.Api/{Program.cs,Hubs/ChatHub.cs,Auth/AuthService.cs,Auth/AuthEndpoints.cs,Auth/TokenService.cs,Endpoints/ChatEndpoints.cs,Endpoints/ChatDtos.cs,Services/SeedDataService.cs,Persistence/DatabaseMigrationRunner.cs,Persistence/AppDbContext.cs}`; `src/shared/PharmaChat.Domain/Tenants/User.cs`; `src/agents/PharmaChat.Agents.Core/Compliance/ComplianceFilter.cs`; React `stores/authStore.ts`, `components/ProtectedRoute.tsx`, `App.tsx`; test fixtures/login tests.

**Files tạo:** `deploy/migrations/0003_auth_hardening.sql`; `src/pharmachat-web/src/features/auth/ChangePasswordPage.tsx`; `tests/PharmaChat.IntegrationTests/Security/HubAuthorizationTests.cs`; `tests/PharmaChat.IntegrationTests/Security/AuthorizationApiTests.cs`; `tests/PharmaChat.IntegrationTests/Persistence/MigrationUpgradeTests.cs`; `tests/PharmaChat.IntegrationTests/Fixtures/SqlServerFixture.cs`.

**Contract:** `staff` = Admin/Sale, `provider-admin` = Admin. Inbound DTO bỏ tenant/conversation authority; registration lấy authenticated tenant. Hub chỉ có authorized Join/Leave cho client. `/api/auth/change-password` yêu cầu password hiện tại, password mới; seed user có `MustChangePassword`, chỉ cấp quyền đổi password trước khi vào nghiệp vụ. Mọi token mới kiểm tra user/tenant active.

- [x] **RED:** thêm kiểm thử tenant A gọi inbound với tenant B; admin A register vào B; client gọi hub NotifyNewMessage của B; refresh inactive user. Mong đợi 400/403/404 theo contract và không ghi dữ liệu B. Viết regression Rx trong `ComplianceFilterTests.cs`:

```csharp
[Fact]
public void Whitelist_must_not_bypass_prescription_drug_check()
{
    var filter = new ComplianceFilter(
        NSubstitute.Substitute.For<Microsoft.Extensions.Logging.ILogger<ComplianceFilter>>());
    filter.CheckUserInput("Amoxicillin không tác dụng phụ phải không?")
        .Status.Should().Be(ComplianceStatus.Blocked);
}
```

- [x] Chạy API filter `FullyQualifiedName~ComplianceFilterTests`; integration filters `FullyQualifiedName~HubAuthorizationTests` và `FullyQualifiedName~AuthorizationApiTests`. Ghi lỗi trước sửa; không chấp nhận test pass chỉ vì route không tồn tại. Hub được kiểm tra qua SignalR client thật thay cho unit test ở vị trí dự kiến ban đầu.
- [x] Sửa quyền/DTO/callers, loại public broadcast hub; reject refresh inactive trước khi phát token, cập nhật token rotation trong cùng transaction. Rx/severity chạy trước whitelist. Seed từ `Seed:AdminPassword`, không reset password user đã có khi restart; user bootstrap buộc đổi password trước business routes, revoke refresh sau đổi.
- [x] Sửa bootstrap migration: chỉ stamp `0001_init.sql` khi kiểm chứng baseline schema đã đủ và `0002_contact_external_id.sql` nếu cột/index tương ứng tồn tại; migration `0003+` phải chạy. Quote database identifier bằng cơ chế SQL identifier escaping, không nối trực tiếp tên DB vào DDL. Script lỗi không stamp applied; retry idempotent.
- [x] Tạo SQL fixture dùng Testcontainers SQL Server, expose `ConnectionString` và `CreateDatabaseAsync(string name, CancellationToken ct)` để test fresh DB, legacy tenants/no history, tracked DB và partial-migration retry. Assert `users.must_change_password` tồn tại sau upgrade, không chỉ có history row.
- [x] GREEN: chạy các filter trên + MigrationUpgradeTests với Docker khả dụng. Playwright login bootstrap → đổi password → inbox; kiểm tra chặn truy cập tenant khác qua API, chụp screenshot màn hình đã vào sau đổi password. Không hiển thị password trên ảnh.

**Gate:** không tenant spoofing qua các đường đã nêu; user inactive không refresh; hub không cho client broadcast; legacy DB thật sự chạy migration mới; seed không có default credential production.

### T02 — SQL usage/budget và loại Redis/RabbitMQ

**Files sửa:** `src/agents/PharmaChat.Agents.Core/{Skills/CostTracker.cs,Chat/ChatAgent.cs}`; `src/api/PharmaChat.Api/{Program.cs,Endpoints/CostEndpoints.cs,Services/ChatService.cs,Services/OutboundPublisher.cs}`; AgentService `Program.cs`; API/Agent/Infrastructure csproj; `docker-compose.yml`; cấu hình appsettings không chứa secret; React `features/admin/CostMonitor.tsx`; cost/agent/outbound tests.

**Files tạo:** `deploy/migrations/0004_llm_budget.sql`; Domain `Agents/{LlmUsageRecord.cs,LlmBudgetReservation.cs}`; Infrastructure `Usage/{IUsageBudget.cs,SqlUsageBudget.cs}`; `tests/PharmaChat.IntegrationTests/Usage/SqlUsageBudgetTests.cs`.

**Files bỏ sau khi thay callers:** API `Services/{CachedContactMemoryProvider.cs,CachedConversationMeta.cs,OutboundConsumer.cs}`; Redis-only cache wrappers/packages không còn references. Giữ `CachedEmbeddingProvider` nếu chỉ dùng `IMemoryCache` và key đã gồm model/generation, không xóa theo tên file.

**Interface:** `IUsageBudget.TryReserveAsync(Guid tenantId, string requestId, DateOnly monthUtc, decimal maximumUsd, CancellationToken ct)` → `Task<bool>`; `SettleAsync(Guid tenantId, string requestId, decimal actualUsd, bool estimated, CancellationToken ct)` → `Task`; `GetMonthAsync(...)` trả spent/reserved/cap. `SqlUsageBudget(string connectionString)` dùng parameterized SQL và cùng schema cho cả API/Agent; endpoint chỉ hiển thị masked business usage.

- [x] RED: hai reservation 0.75 USD cùng lúc, cap 1 USD, chỉ một được nhận; settle cùng request ID hai lần không cộng đôi; failed/unknown usage không giải phóng bừa reservation. Test phải dùng SQL Server fixture T01, không EF InMemory.
- [x] Chạy `dotnet test tests/PharmaChat.IntegrationTests/PharmaChat.IntegrationTests.csproj --filter FullyQualifiedName~SqlUsageBudgetTests`. Kiểm tra test fail vì tracker cũ không có atomic reservation.
- [x] Implement transaction theo mẫu, khởi tạo row monthly budget qua unique key + retry insert conflict trước bước UPDATE:

```sql
UPDATE llm_monthly_budgets WITH (UPDLOCK, ROWLOCK)
SET reserved_usd = reserved_usd + @maximum
WHERE tenant_id = @tenant AND month_utc = @month
  AND spent_usd + reserved_usd + @maximum <= cap_usd;
-- Chỉ insert reservation trong cùng transaction khi @@ROWCOUNT = 1.
-- UNIQUE (tenant_id, request_id); duplicate trả lại kết quả đã ghi.
```

- [x] Sửa ChatAgent/LLM caller reserve trước call, settle usage đầy đủ đúng request ID; failure chưa rõ usage giữ reserve. Tách mapping `LLM_*`, `EMBEDDING_*`, `AGENT_API_KEY`, không map chat model sang embedding. Thay callers cache bằng SQL/direct memory interfaces hiện có; không thêm cache thay thế không cần thiết.
- [x] Bỏ packages/DI/config/Compose Redis/RabbitMQ/MassTransit và consumer không dùng. OutboundPublisher còn direct tạm thời cho tới T04; không gọi nó là durable ở giai đoạn này. Cập nhật tests, frontend cost copy và nâng đúng dependencies bị audit high, không force update cả tree.
- [x] GREEN: build solution + frontend, CostTracker/ChatAgent tests, SQL budget tests. Search active paths bằng `rg -n 'MassTransit|StackExchange.Redis|AddStackExchangeRedis|RabbitMQ|ConnectionStrings__Redis' src docker-compose.yml`; còn comment lịch sử phải ghi rõ, không còn runtime/package references. Playwright xem cost page và inbox; chụp ảnh.

**Gate:** chạy stack không yêu cầu Redis/Rabbit; cap race test đạt; usage bền qua restart; không dùng entity config DB như bằng chứng runtime config đã xong trước T06.

### T03 — Durable jobs, notification và audit dùng chung

**Files tạo:** `deploy/migrations/0005_durable_jobs.sql`; Domain `Jobs/BackgroundJob.cs`, `Notifications/Notification.cs`, `Audit/AuditLog.cs`; API `Services/Jobs/{SqlJobStore.cs,JobWorker.cs,JobHandler.cs}`, `Services/NotificationService.cs`, `Endpoints/{JobEndpoints.cs,NotificationEndpoints.cs}`; tests `IntegrationTests/Jobs/JobRecoveryTests.cs`, `IntegrationTests/Jobs/NotificationApiTests.cs`; React `features/inbox/NotificationPanel.tsx`.

**Files sửa:** API `Persistence/AppDbContext.cs`, `Program.cs`; React `lib/signalRClient.ts`, inbox navigation; DTO types tại NotificationPanel.

**Contract:** `SqlJobStore.Enqueue(Guid tenantId, string kind, string dedupeKey, string payloadJson)` thêm entity vào current DbContext, không tự commit; caller transaction commit cùng business change. `ClaimAsync(string workerId, CancellationToken ct)` trả job + fencing token; `CompleteAsync(Guid jobId, long fence, CancellationToken ct)` chỉ update nếu fence/lease đúng. `IJobHandler.HandleAsync(BackgroundJob job, JobExecutionContext context, CancellationToken ct)` được dispatch theo kind đã đăng ký, kind lạ fail rõ. Chưa tạo các handler nghiệp vụ chưa dùng.

- [x] RED: enqueue cùng key hai lần chỉ một logical job; crash running worker rồi lease hết được claim lại; worker cũ không Complete được với fence cũ; tenant B không GET job/notification của A. Define dedupe unique `(tenant_id, kind, dedupe_key)`.
- [x] Chạy filter `FullyQualifiedName~JobRecoveryTests|FullyQualifiedName~NotificationApiTests`; ghi lỗi.
- [x] Migration gồm state/attempts/next_run/lease_until/fence/progress/correlation, indexes pending và tenant, audit/notifications/read state. Implement atomic claim bằng transaction; SQL selection cơ bản:

```sql
;WITH candidate AS (
 SELECT TOP (1) * FROM background_jobs WITH (UPDLOCK, READPAST, ROWLOCK)
 WHERE status IN ('pending','retry_wait') AND next_run_at <= @now
 ORDER BY next_run_at, created_at, id
)
UPDATE candidate SET status = 'running', lease_until = @leaseUntil,
 lease_owner = @worker, fence = fence + 1
OUTPUT inserted.*;
```

- [x] Implement heartbeat, bounded retry/error sanitization, recovery policy theo kind. Meta-send job có `dispatch_started` mà chưa outcome phải `delivery_unknown`, không tự retry như ingestion job. Enqueue notification/audit trong transaction; broadcast sau commit, UI refetch khi reconnect.
- [x] GREEN: SQL concurrency/restart tests và role tests. Playwright notification list, mark read, reconnect/refetch, chụp screenshot. Không tạo notification demo trong production data để chụp ảnh.

**Gate:** pending work bền, fencing có tác dụng trên SQL thật; progress/error endpoint đúng tenant; nền này được dùng lại bởi mọi task sau.

## N2 — Tin nhắn và tiếp quản

### T04 — Inbound dedup, Agent history và Meta delivery

**Đã triển khai và kiểm chứng — phạm vi bổ sung đã duyệt:** SQL là nguồn công việc bền; Channel đánh thức sau commit và polling dự phòng. Mặc định hai Agent turns và hai Meta sends song song giữa các hội thoại, cấu hình được; tuần tự trong một hội thoại. Realtime có SQL outbox riêng, không đợi Agent. Một SignalR connection, reconnect join lại và đọc bù SQL; message sequence/revision và client request ID chống lặp/stale. UI hiển thị Agent processing và queued/sending/sent/retry/failed/delivery_unknown. Đo riêng queue/Agent/Meta/outbox/UI; các mục tiêu P95 <1s webhook→Inbox và <500ms commit→UI chỉ là mục tiêu, 5–15s trả lời AI là ước tính, chưa phải kết quả đo live. Meta retry 5s/30s/2m/10m/30m (tối đa năm retries), tôn trọng Retry-After; timeout/dispatch crash không tự gửi lại. T05 giữ phạm vi takeover/persona.

**Files tạo:** `deploy/migrations/0006_message_delivery.sql`; Domain `Integrations/InboundEvent.cs`; API `Services/Jobs/{AgentTurnJobHandler.cs,MetaSendJobHandler.cs,ChatEventWorker.cs,JobWakeSignal.cs}`; `Services/{DurableMessageService.cs,MessageMetrics.cs}`; Domain `Conversations/ChatEvent.cs`; React `useInboxRealtime.ts`; `Services/ConversationHistoryReader.cs`; `tests/PharmaChat.IntegrationTests/Meta/{DurableMessageFlowTests.cs,DurableWebhookWorkerTests.cs}`.

**Files sửa:** API `Endpoints/{MetaEndpoints.cs,MetaDtos.cs,ChatEndpoints.cs,ChatDtos.cs}`, `Services/{ChatService.cs,MetaService.cs,OutboundPublisher.cs,OutboundMessage.cs,AgentGrpcClient.cs}`, `Persistence/AppDbContext.cs`; Domain `Conversations/{Conversation.cs,Message.cs}`; AgentService gRPC adapter đã có mapping history được tái dùng; webhook/outbound/chat tests; React message types và ChatArea delivery badges.

**Contract:** inbound key `(tenant, page_id, mid)`, conversation identity `(tenant, page_id, sender_psid)` tránh ghép khách cùng PSID giữa Page. `ConversationHistoryReader.ReadAsync(Guid conversationId, Guid currentMessageId, CancellationToken ct)` trả turns theo receipt sequence trước current, gồm reply của turn trước được lưu sau current; current không lặp trong history. `OutboundPublisher.Enqueue(...)` thêm message/job cùng transaction, không gọi Graph. `MetaService` trả kết quả có provider ID hoặc structured failure/unknown.

- [x] Regression SQL/API: webhook POST cùng signed payload/mid hai lần → một inbound/message/job; restart sau ACK vẫn xử lý; current text không xuất hiện hai lần trong Agent history. Thêm cases hai Page cùng sender, echo/read/delivery events, signature sai và SQL unavailable không ACK thành công.
- [x] RED trước implementation tại seam durable receipt và structured Meta outcome; GREEN các nhóm DurableMessageFlowTests/DurableWebhookWorkerTests/WebhookApiTests/OutboundQueueTests, rồi full suite 347 tests.
- [x] Thay fire-and-forget bằng durable receive. Sau xác thực, persist inbound/message/job trước ACK. Receipt sequence do SQL cấp; xử lý tuần tự một conversation; load history và facts tenant đúng, không `History: []` mặc định. Kết quả Agent, message và send job commit cùng transaction.
- [x] Implement Meta send transition:

```text
pending -> running -> dispatch_started
provider_message_id received -> succeeded / message sent
definitive rejected 4xx -> failed / staff notification
known retryable rejection -> retry_wait (bounded)
timeout or crash after possible acceptance -> delivery_unknown
```

- [x] Shared sender dùng cho AI và human reply; null result không thành sent. Không đưa Page token vào job JSON. Retry không enqueue lại logical message. Chuẩn hóa thành ChatChanged invalidation trong SQL outbox; list/detail lấy snapshot đã commit, gồm conversation mới.
- [x] GREEN: replay/restart/delivery tests, SQL và Meta fake HTTP handler phân biệt remote reject với timeout. Playwright inbox nhận tin test → AI queued/sent, human path sẽ gated ở T05; xem failed/unknown badge và chụp ảnh. Chỉ chạy Page test thật khi có cấu hình/ủy quyền phù hợp, ghi riêng evidence.

**Bằng chứng:** [T04 và ảnh Playwright — tham chiếu sau cleanup](../CURRENT-STATE.md). Receipt chạy trong webhook transaction trước ACK, không thêm inbound job trung gian.

**Gate:** không ACK mất việc; duplicate inbound không tạo reply trùng; không hứa exactly-once với Meta; human send tới chung sender đã nối.

### T05 — AI/human mode, takeover và persona/escalation

**Đã triển khai và kiểm chứng:** [evidence T05/UI02 — tham chiếu sau cleanup](../CURRENT-STATE.md), gồm SQL races, persona/compliance, hai staff, draft/409 và MCP. Không gọi Meta/LLM live. Reuse BlockReason/Escalate trong proto/gRPC đã có, không thêm trường trùng; dispatch fence thực hiện trong DurableMessageService, giữ MetaSendJobHandler dùng chung. UI helper `components/dialogFocus.ts` dùng cho hai dialog Inbox.

**UI:** tái dùng UI01 prerequisite đã hoàn thành và thực hiện [UI02](2026-10-28-pharmachat-ui-plan.md#4-ui02--inbox-takeover-và-realtime); UI spec mục 6. State mode khác open/closed; ba tabs Tất cả/AI tự động/Nhân viên tiếp quản; không auto-takeover khi gõ hoặc pause mode thứ ba.

**Files tạo:** `deploy/migrations/0007_conversation_modes.sql`; API `Services/ConversationModeService.cs`; `tests/PharmaChat.IntegrationTests/Chat/TakeoverTests.cs`.

**Files sửa:** Domain Conversation; API ChatEndpoints/ChatDtos/ChatService/AgentTurnJobHandler/MetaSendJobHandler; Core `Chat/{ChatAgent.cs,ChatAgentRequest.cs,ChatAgentReply.cs}`; `proto/agent.proto` và gRPC adapters; React `features/inbox/{ChatArea.tsx,InboxPage.tsx,ConversationList.tsx}`, `lib/{signalRClient.ts,types.ts}`.

**Contract:** `ChangeModeAsync(Guid conversationId, string targetMode, long expectedRevision, Guid actorId, CancellationToken ct)` trả mode/revision hoặc 409. Outbound AI payload lưu expected ModeRevision; cả action commit và dispatch phải match. Shared conversation dispatch lock serialize takeover commit và quyết định dispatch.

- [x] RED: staff POST reply khi mode ai → 409 và không có send job; takeover rồi staff khác cùng tenant gửi → accepted; block Agent fake giữa chừng, takeover, thả fake → không AI message/action được commit. Return-to-AI lấy history gồm staff messages, không replay tất cả inbound cũ.
- [x] Chạy filter `FullyQualifiedName~TakeoverTests|FullyQualifiedName~ChatAgentTests`; các lớp này còn nằm trong toàn bộ API/integration suite cuối.
- [x] Migration backfill mode ai/revision 0; dùng ModeRevision concurrency token + expected revision + SQL lock. Suppress queued AI job và stale result; inbound human chỉ lưu và notify. Tái dùng shared SignalR start promise/handler-before-join/reconnect đã có, kiểm chứng lại sau restart API.
- [x] Persona fallback dùng cùng mapping server cho no-evidence/provider/cap, ví dụ:

```csharp
const string customerWaitText =
    "Để Huyền kiểm tra lại thông tin này cho anh/chị nhé.";
// Nội bộ giữ reason/evidence; text gửi khách không chứa lỗi kỹ thuật.
```

- [x] UI composer disabled khi ai, nút Tiếp quản/Giao lại AI và badge trạng thái; notification deep-link hội thoại, không hiển thị internal reason trong customer thread. Kiểm tra Rx/severity vẫn có hiệu lực, kể cả hết budget.
- [x] GREEN: takeover race test + Playwright hai staff sessions, ai→human→send→ai và screenshot. Ghi giới hạn request Meta đã rời server trước takeover không thu hồi được.

**Gate:** mode được server enforce, mọi staff gửi được trong human; AI cũ không tạo side effects; customer fallback tự nhiên.

## N3 — RAG workspace

### T06 — Dev environment, usage toàn AI, active-only retrieval và Dashboard chi phí

**UI:** UI03; spec mục10–12/UI-AC-26–33. [AI usage/cost design](../specs/2026-10-28-ai-usage-cost-design.md), [detailed plan — tham chiếu sau cleanup](../specs/2026-10-28-ai-usage-cost-design.md). T06.1–5/UI03-A/B/C đã đạt; [evidence D — tham chiếu sau cleanup](../CURRENT-STATE.md) đối chiếu AI-01–18/UI-AC-26–33. T07-A/B/C đã đạt; T07-D tiếp theo.

| Task | Deliverable | Files/chủ sở hữu và gate |
|---|---|---|
| T06.1 | Resolver môi trường, status API/Agent, không user ghi cấu hình | Infrastructure Configuration, Program hai host, proto, AiRuntimeEndpoints, settings read-only; AI-02/03/04/15 |
| T06.2 | Ledger attempts/pricing/legacy và LLM/self-learning usage | 0008_ai_usage.sql, SqlAiUsageRecorder, SqlUsageBudget, ChatAgent/ClaudeChatClient/SelfLearningService; AI-05/06/07/13/18 |
| T06.3 — đạt | Embedding usage/cache, active-only và generation/dev jobs | 0008_provider_generations.sql, EmbeddingContracts/SqlEmbeddingGenerationStore, ConfiguredEmbeddingProvider, Qdrant/KbDeploy, AiDeveloperCommands/ReindexJobHandler/JobChanged; AI-08/09/10/17 |
| T06.4 | Report API tổng hợp toàn filters/source links | AiUsageEndpoints/Dtos/QueryService; AI-11/12/14 |
| T06.5/UI03 | Dashboard USD/history, provider status và shared JobProgress | features/ai-costs, settings, aiUsageApi, App/Sidebar/Admin legacy redirect; UI-AC-26–33 |

**Interface:** `IActiveKbVersionResolver.ResolveActiveSnapshotAsync(Guid tenantId, IReadOnlyCollection<string>? moduleCodes, CancellationToken ct)` trả active version IDs và generation trong cùng SQL snapshot. `IRagRetriever` phân biệt ok/no_hits/unavailable, giữ citations/snippets và metadata hậu kiểm. Resolver config/usage/active SQL ở Infrastructure, không tham chiếu API DbContext hoặc thêm vòng project reference. Provider key không lưu SQL runtime settings.

- [x] T06.1: Admin/Sale đều GET status, không role ghi config/budget/Test/Reindex qua HTTP. Key dùng chung chỉ cùng provider/endpoint; dev thay env cần restart/recreate, không giữ yêu cầu hot reload cũ.
- [x] T06.2: Begin/completion idempotent, dispatch single-use; settlement cùng transaction; snapshots token/model/rate và unknown/legacy đúng; không cộng charged dự phòng như invoice. Giữ cap LLM UTC riêng khỏi tổng AI.
- [x] T06.3: tenant/module/SQL-active IDs/generation và hậu kiểm; lỗi không search thiếu filter; actual embedding usage dưới cache, context bắt buộc và không raw text/key logs.
- [x] T06.3 generation: profiles hai host -> dev enqueue -> build/verify -> SQL CAS/manifests; failure giữ cũ, không trộn dimension. Replay activation không gọi lại provider, giữ old collections; JobChanged sau commit và WebSocket progress không polling.
- [x] T06.4/5: report/filter/dayVN/history/source đúng tenant, USD only, không tự sum page; tái dùng read-only settings/JobProgress. Dashboard dùng event/reconnect/focus/manual GET, không polling.
- [x] GREEN: suite API/E2E/integration/build, SQL/Qdrant thật và provider fixture; Playwright Admin/Sale/ba viewport, screenshot runtime/cost/history/reindex failure. T06/UI03 đủ gate tại D.

**Gate:** AI-01–18 và UI-AC-26–33, không draft leak/LLM KB fallback; cấu hình do dev, query/write cùng snapshot generation, total AI không lẫn reservation/cap. Không tự triển khai provider editor hoặc billing integration ngoài thiết kế.

### T07 — Sáu formats, tài liệu gốc và publish/restore jobs

**Files tạo:** `deploy/migrations/0009_kb_workspace.sql`; Domain `KnowledgeBase/KbDocument.cs`; Infrastructure `Documents/{DocumentTextExtractor.cs,DocumentStorage.cs}`; API `Services/Jobs/{KbIngestionJobHandler.cs,KbPublishJobHandler.cs}`; tests `Api.Tests/KnowledgeBase/DocumentTextExtractorTests.cs`, `IntegrationTests/KnowledgeBase/KbPublishRecoveryTests.cs`; sáu fixture files dưới `tests/fixtures/kb/`.

**Files sửa:** KbService/KbEndpoints/KbDtos, KbVersion/KbModule, DbContext, Infrastructure csproj, KbDeployService/QdrantVectorStore; KB deploy/rollback tests.

**Contract:** `DocumentTextExtractor.Extract(Stream source, string fileName)` trả normalized markdown hoặc typed lỗi; `DocumentStorage` nhận tenant + generated storage key, không dùng tên upload làm path. Publish operation lưu expected active, content checksum, generation. `KbPublishJobHandler` dùng chung deploy/restore, chỉ kích hoạt SQL sau embedding đủ; restore version đã từng publish.

- [x] RED: mỗi sáu fixtures trích đủ text; XLSX nhiều sheet/cột rỗng; CSV quoted comma; PDF scan/hỏng/oversize/path traversal reject. Publish embed fail giữ active cũ; crash sau upsert retry không trùng; hai publish cùng base chỉ một CAS thành công. Restore không được chọn draft.
- [x] Chạy extractor unit filter và `FullyQualifiedName~KbPublishRecoveryTests` trên SQL+Qdrant thật cho các ca vector/transaction.
- [x] Port phần extractor cần từ Clawbot sau đọc license/callers; dùng `DocumentFormat.OpenXml` và `PdfPig` đã được reference repo dùng, pin phiên bản stable được kiểm chứng khi thêm. CSV dùng parser có quoted-field support (standard library `TextFieldParser`), reject delimiter mơ hồ thay vì Split(','). Không port batch/classify/Q&A packages.
- [x] Lưu file trên persistent volume ngoài webroot, metadata checksum/tenant/version; limit 10 MiB giống UI, kiểm soát expanded zip/cell count, reject empty/locked/unsupported. File nội bộ download qua authorized endpoint.
- [x] Implement pipeline và transition bằng chung handler:

```text
capture immutable publish input + expected active/config
extract/chunk/embed/upsert deterministic points
verify all points -> SQL transaction CAS active/version/audit/job
after commit -> keep published artifacts for old readers/history; cleanup retired staging with SQL retry/tombstones
on failure -> draft/error + notification, old active untouched
```

- [x] Giữ content từng publish immutable; version số unique `(module_id, version)` trong SQL, không dựa `Max+1` không khóa. Chuyển endpoint deploy sang 202 job; cập nhật rollback compatibility và mọi callers. Không xóa history đang được orders dùng sau này.
- [x] Mọi external embedding của ingestion/publish/restore dùng recorder T06, purpose kb_processing, context tenant/job/version/generation. Không cộng lại vector cache hit hoặc bỏ sót attempts do job retry.
- [x] GREEN: extractor/publish/recovery tests. Playwright dùng KB UI hiện có để upload sáu types lần lượt vào một nhóm, publish, xem progress/failure rồi restore; chụp screenshot. T08 mới làm workspace/diff hoàn chỉnh, không đóng yêu cầu UI đó tại đây.

**Gate đạt01/11:** T07-A/B/C/D/E và pipeline sáu formats/publish/restore/recovery đã hoàn thành; [evidence T07-E — tham chiếu sau cleanup](../CURRENT-STATE.md), final Playwright16/16 gồm sáu uploads → TXT/PDF publish → restore TXT trên desktop/mobile. Published artifacts được giữ lâu dài theo thiết kế T07-E; chỉ cleanup retired staging. T08/UI04 còn mở.

### T08 — Workspace nhóm/nội dung/phiên bản và compare

**UI:** UI04; UI spec mục 9.1. Dùng phong cách chung đã ghi, không thêm clinical tools từ prototype Inbox/Orders.

**Files tạo:** React `features/kb/{KnowledgeBasePage.tsx,KnowledgeBaseWorkspace.tsx,KnowledgeBaseDialogs.tsx,VersionDiff.tsx}`; `lib/kbApi.ts`; `tests/PharmaChat.E2E.Tests/KnowledgeBase/KbWorkspaceTests.cs`. Tái dùng `components/JobProgress.tsx` từ UI03.

**Files sửa:** React App/AdminLayout/KbManagement và types; API KbEndpoints/KbService/KbDtos thêm compare, document metadata/download; KB E2E cũ.

**Contract:** route `/knowledge-base`; nhóm trái → nội dung draft/active + version history; compare chỉ hai versions cùng module tenant hiện tại, trả from/to content/checksums. Diff text deterministic, không cần LLM.

- [x] RED: E2E tạo nhóm → upload một file → sửa draft → publish → compare hai versions → restore bản đã publish. Version active không chỉnh trực tiếp; đổi nhóm không để mutation vào nhóm cũ; nút upload không có multiple/classify/Q&A.
- [x] Chạy focused KB E2E với API/Vite đang chạy, ghi missing route/control trước thay.
- [x] UI dùng TanStack Query keys gồm module/version/job; upload flow chọn nhóm rõ, text xác nhận “Phiên bản mới thay toàn bộ nội dung nhóm”. Diff có added/removed và title chỉ nguồn đang xem. Subscribe JobChanged rồi refetch SQL status, không suy state chỉ từ websocket.

```tsx
<input type="file" accept=".docx,.xlsx,.csv,.pdf,.txt,.md" />
// Không thuộc tính multiple; cả client và server kiểm tra 10 MiB.
```

- [x] Đổi điều hướng admin KB cũ sang route workspace, giữ deep links có kiểm soát. Không hiển thị AccuracyScore; không drop dữ liệu lịch sử hoặc giả score. Native React escaped text cho nội dung chưa sanitize.
- [x] GREEN: Playwright đầy đủ flow, screenshot workspace, diff và publish/restore status; test Sale dùng cùng quyền KB. Giữ source semantics Clawbot; áp dụng token/layout/control theo UI04 và UI spec đã lưu, không chép chức năng ngoài scope của prototype.

**Gate đạt17/11:** [evidence B01/T08-D — tham chiếu sau cleanup](../CURRENT-STATE.md); [Standards/Spec review — tham chiếu sau cleanup](../CURRENT-STATE.md).  nhóm là bộ nội dung hoàn chỉnh; người dùng thấy rõ draft/active/history và thao tác phục hồi có thể theo dõi.

## N4 — Đơn hàng và thanh toán

### T09 — Sales action schema, cart và facts từ RAG

**Files tạo:** `deploy/migrations/0018_conversation_carts.sql`; Domain `Orders/ConversationCart.cs`; Core `Chat/SalesAction.cs`; API `Services/Sales/{ProductFactValidator.cs,CartService.cs,SalesActionProcessor.cs}`; tests `Api.Tests/Orders/ProductFactValidatorTests.cs`, `IntegrationTests/Orders/SalesActionTests.cs`.

**Files sửa:** ChatAgent request/reply/prompts, `proto/agent.proto`, AgentGrpcClient/gRPC host adapter, AgentTurnJobHandler, DbContext; React CustomerMemoryPanel/ChatArea để xem dữ liệu checkout đã thu thập.

**Contract:** `SalesActionKind` gồm UpdateCart/RequestCheckout/ReportPayment/Escalate; action chứa product code/quantity/customer fields/source message/evidence IDs/order code; không chứa authority tenant/price/bank. API xác minh mode/revision. `ProductFactValidator.ParseRow(string sourceRow)` trả `ProductFact(ProductCode,Name,Unit,PriceVnd,StockQuantity)` từ header bảng chuẩn spec. Evidence ID phải thuộc kết quả RAG active cùng tenant; source SQL load theo ID để kiểm chứng.

- [x] RED: candidate AI giá sai dù citation đúng → không dùng giá AI; thiếu stock/ambiguous SKU/negative quantity/overflow/non-active evidence → pending/escalation, không checkout. Customer prompt chèn bank/account/action JSON không được đổi cấu hình hoặc gọi mutation tùy ý.
- [x] Chạy filters `FullyQualifiedName~ProductFactValidatorTests|FullyQualifiedName~SalesActionTests|FullyQualifiedName~ChatAgentTests`.
- [x] Tạo cart SQL revision và validated evidence snapshot; normalize bảng đúng tên cột; chỉ parse dòng thuộc header nguồn, không regex lấy số đầu tiên trong snippet. Test fixture tối thiểu:

```text
product_code | name | unit | price_vnd | stock_quantity
SP01 | Sản phẩm A | hộp | 150000 | 10

Cart quantity=2 -> unit price=150000, subtotal=300000.
Cart quantity=11 -> reject checkout, notify staff.
Missing stock_quantity -> reject checkout, no default stock.
```

- [x] Agent gọi LLM với JSON schema/structured parser; malformed action không được mutation. Collect name/phone/address từng dữ kiện, không nhắc dữ liệu đã biết trong SQL/history. Gắn source message/action idempotency key. Trong human mode chỉ staff cập nhật dữ liệu, không chạy sales action từ Agent.
- [x] RequestCheckout revalidate active facts và cart revision; giá/chính sách đổi phải xin khách đồng ý lại. No-evidence/unavailable gửi lời chờ + notification. Chưa tạo order cho tới T10, response action không giả mã đơn.
- [x] GREEN: test facts/action/tenant/mode; Playwright inbox thấy dữ liệu/cart sau hội thoại test và không có giá bịa, screenshot. Coverage với KB thực tế giữ ở gate pilot, chưa được fixture thay thế.

**Gate:** LLM không điều khiển tiền/state; RAG vẫn là authority, freeform không parse được phải đi qua staff clarification.


**Nghiệm thu T09:** [B02 — tham chiếu sau cleanup](../CURRENT-STATE.md); A/B/C đã đạt local gates. T10 và N4 còn mở.

### T10 — Order transaction, bank text, VietQR và báo thanh toán

**UI:** UI05; UI spec mục 6.3–6.4, 7.3 và 10. Bank form và text/QR cần dữ liệu snapshot thật; không tạo CTA duyệt/tạo đơn thủ công.

**Files tạo theo child:** `deploy/migrations/0011_bank_settings.sql` tại T10-A và `0011_orders_payments.sql` tại T10-C (script mới, không sửa script đã apply); Domain `Orders/{Order.cs,OrderItem.cs,OrderEvent.cs,BankSettings.cs}`; API `Services/Orders/{OrderService.cs,PaymentInstructionBuilder.cs}`, `Endpoints/{OrderEndpoints.cs,OrderDtos.cs,BankSettingsEndpoints.cs}`; Infrastructure `Payments/VietQrBuilder.cs`; React `features/settings/BankSettings.tsx`; tests `Api.Tests/Orders/{OrderTotalsTests.cs,VietQrTests.cs}`, `IntegrationTests/Orders/CheckoutFlowTests.cs`.

**Files sửa:** DbContext, Program, SalesActionProcessor, MetaService/MetaSendJobHandler attachment support, message content types, React ChatArea image rendering/settings, order-related gRPC sales result context.

**Contract:** `OrderService.CheckoutAsync(Guid conversationId, long cartRevision, Guid sourceMessageId, CancellationToken ct)` trả order hoặc validation/conflict. Unique `(tenant,conversation,cart_revision)`; processor gọi sau RequestCheckout đã xác nhận. `ReportPaymentAsync(Guid orderId, Guid sourceMessageId, Guid? actorId, CancellationToken ct)` chuyển state một lần khi evidence hợp lệ. `VietQrBuilder.BuildPayload(string bankBin, string account, long amountVnd, string orderCode)` trả payload EMV/VietQR; renderer dùng QRCoder, không dùng AI vẽ mã.

- [ ] RED: same checkout action hai lần/hai workers → một order; quantity=2, price=150000, shipping=20000 →320000; quantity<=0/fee unknown/account thiếu → không order. Text/QR phải chứa cùng amount/code/account đã snapshot.
- [ ] Test payment language: “chưa chuyển”, “sẽ chuyển”, hỏi tài khoản, code không thuộc conversation → không paid; xác nhận rõ cho đúng một order → một transition; report lặp → không duplicate notification. Hai order chờ, không code → yêu cầu làm rõ. Human mode dùng staff report endpoint gắn source message.
- [ ] Chạy `FullyQualifiedName~OrderTotalsTests|FullyQualifiedName~VietQrTests|FullyQualifiedName~CheckoutFlowTests` trước sửa.
- [ ] Implement transaction: revalidate mode/cart/facts → compute decimal total checked → snapshot customer/items/bank/source → insert order + event + text/image outbound jobs + audit → commit. Không sửa KB stock, không giả giữ chỗ. Dùng mã `PC` + ULID với unique index, không biến prompt thành order code.

```csharp
// Kiểm tra tiền trong transaction; values đã được validate không âm/nguyên VND.
decimal total = checked(subtotalVnd + shippingFeeVnd - discountVnd);
if (total <= 0 || decimal.Truncate(total) != total)
    throw new InvalidOperationException("invalid_order_amount");
```

- [ ] Build VietQR theo định dạng/CRC đúng, bank BIN/account/amount/description đúng; decode ảnh generated bằng decoder độc lập trong test và so với bank snapshot, không chỉ so chuỗi encoder tự sinh. Validate external QR/renderer library phiên bản stable khi thêm; public QR asset không chứa PII và không mở webroot KB files.
- [ ] Text và image là jobs tuần tự; ảnh lỗi retry không gửi lại text sent. Payment report transition có unique event, notification nội bộ “Có đơn hàng khách báo đã thanh toán”; không claim “đã nhận tiền” trong reply/UI.
- [ ] GREEN: SQL checkout/payment/retry tests và decoder QR test. Playwright từ inbox thu thập dữ liệu → checkout tự động không sale approve → xem text/QR → khách báo trả, screenshot. Provider fake đủ gate task; Meta attachment thật cần evidence riêng tại T16.

**Gate:** một logical checkout → một đơn; ngân hàng text/QR đồng nhất; khách báo trả đúng state và không lẫn bank verification.

### T11 — Orders, Dashboard và điều hướng nghiệp vụ

**UI:** UI06; UI spec mục 7–8 là hợp đồng chi tiết cho header/KPI/filter/columns/selection/detail/report/modal/date/metrics. Asset `orders.html/png` chỉ là tham chiếu, không lấy shipping/approval/COD/VNPay hoặc số liệu mẫu vào nghiệp vụ.

**Files tạo:** React `features/orders/{OrdersPage.tsx,OrderDetail.tsx}`, `features/dashboard/DashboardPage.tsx`, `lib/ordersApi.ts`; API `Endpoints/DashboardEndpoints.cs`, `Services/Orders/OrderQueryService.cs`; tests `IntegrationTests/Orders/OrderReportingTests.cs`, `E2E.Tests/Orders/OrderManagementTests.cs`.

**Files sửa:** App/Sidebar/AdminLayout, OrderEndpoints/DTOs, ChatArea order links.

**Contract:** `/orders`, `/orders/:id`, `/dashboard`; Orders query `q/status/from/to/page/pageSize` trên tenant theo UI spec mục 12. Dashboard dùng khoảng date VN đổi sang UTC `[start,end)`; created-order cohort và payment-report event count trả fields riêng, total không nhân khi join items. Detail gồm snapshots/evidence, payment report source và delivery status.

- [ ] RED: một order ba items chỉ count 1 và total đúng một lần; order 00:15 VN thuộc ngày VN mới; report thanh toán ngày khác phân biệt cohort/event metrics; tìm phone không mất số 0 đầu; tenant B không nhìn order A.
- [ ] Chạy `FullyQualifiedName~OrderReportingTests` và E2E OrderManagementTests trước sửa UI.
- [ ] Implement query projection phân trang và aggregate trên orders riêng trước join items; wire UI states loading/empty/error. Tạo navigation Inbox/Orders/Dashboard/KB/Settings giữ cùng auth. Nội dung status/copy cố định:

```ts
export const paymentStatusLabels = {
  awaiting_payment: 'Chờ khách thanh toán',
  customer_reported_paid: 'Khách báo đã thanh toán',
} as const
```

- [ ] Staff report từ detail yêu cầu chọn tin khách làm nguồn, không có nút “xác minh ngân hàng”. Snapshot amount không editable sau gửi QR. Deep-link order→conversation và notification→order; refresh từ SQL sau reconnect.
- [ ] GREEN: Playwright tìm/lọc/mở chi tiết/quay lại inbox, tạo/report order test rồi xem dashboard cập nhật; screenshot list/detail/dashboard. Không seed dashboard số liệu giả để che API chưa nối.

**Gate:** website quản lý đơn thật, mọi con số truy về SQL state rõ nghĩa.

## N5 — Learning và xuất dữ liệu

### T12 — Evidence, reviewer và full-group suggestion materialization

**Nâng cấp pipeline đã có:** giữ ý nghĩa quản lý suggestion và tests phù hợp; thay đầu vào chỉ gồm tin khách/tần suất bằng đoạn hội thoại có evidence. Code approve hiện tạo Markdown một Q&A, embed draft ngay và có thể trả thành công khi tạo draft lỗi; T12 thay các hành vi này bằng full-group draft và publish operation có trạng thái rõ.

**Files tạo:** `deploy/migrations/0012_learning_evidence.sql`; Domain `KnowledgeBase/SuggestionEvidence.cs`; API `Services/Learning/{SuggestionReviewer.cs,SuggestionMaterializer.cs}`, `Services/Jobs/LearningJobHandler.cs`; tests `Api.Tests/KnowledgeBase/SuggestionReviewTests.cs`, `IntegrationTests/KnowledgeBase/LearningPublishTests.cs`.

**Files sửa:** SelfLearningService/SelfLearningEndpoints, KbSuggestion/AppDbContext, dùng LLM config runtime/usage budget T02/T06; KbPublishJobHandler.

**Contract:** reviewer result `{sufficientEvidence, noConflict, compliant, piiRemoved, evidenceIds, reason}`; server xác minh refs/tenant/schema. `SuggestionMaterializer.BuildFullContent(string activeContent, IReadOnlyList<ReviewedChange> changes)` giữ toàn bộ phần không đổi và tạo draft với base active/checksum. Approved → publishing → deployed chỉ theo publish operation T07.

**Bổ sung được duyệt 2026-10-28:** đánh giá đoạn hội thoại có kết luận và đủ ngữ cảnh; điều kiện tái sử dụng/nguồn/hiệu lực/compliance/PII theo spec mục 8. Tri thức sau review chuẩn hóa thành `.md` theo version đầy đủ của nhóm, có phạm vi/ngoại lệ/hiệu lực/tham chiếu nguồn. Thêm regression: private quote không thành giá chung, tồn lịch sử không thành tồn hiện tại; Markdown mới giữ phần không đổi và không chứa transcript/PII; bản active chỉ đổi sau publish thành công. Không dùng confidence score hoặc tần suất làm bằng chứng.

- [ ] RED: chỉ có AI answer hoặc khách tự khẳng định giá → pending; staff correction + evidence hợp lệ không mâu thuẫn → auto được kể cả nhóm giá/tồn; conflicting values → pending; unknown/ref khác tenant/schema reviewer hỏng → pending; PII không đi vào KB.
- [ ] Chạy `FullyQualifiedName~SuggestionReviewTests|FullyQualifiedName~LearningPublishTests`.
- [ ] Thay việc auto-generate answer theo frequency bằng evidence-backed proposal; frequency chỉ xếp ưu tiên. Reviewer dùng runtime LLM config/budget, không thêm key/model hardcode. Store base version, source refs, reviewer/config revision/reason, redact phone/address trước gửi reviewer khi không cần.
- [ ] Reviewer/đề xuất mới dùng env resolver và recorder T06 với purpose self_learning, job/source context; không mở nhánh OpenAI config/provider key riêng hoặc bỏ thống kê khi retry.
- [ ] Materialize full content từ active base; evidence diff phải thể hiện chính xác các mục thay đổi. Stale base buộc review lại, không overwrite publish mới. Mẫu invariant test:

```text
Active: sản phẩm A=150000, sản phẩm B=200000.
Reviewed change: A=160000 kèm staff evidence hợp lệ.
Full draft: A=160000 VÀ B=200000; không chỉ có đoạn A.
Embed fail -> active vẫn A=150000/B=200000, suggestion chưa deployed.
```

- [ ] Không embed draft khi mới approve. Publish bằng chung handler; log audit manual/auto, reviewer, evidence, output version và error. Không gọi Q&A test/accuracy field để quyết định auto.
- [ ] GREEN: manual/auto/evidence/publish conflict tests; Playwright duyệt đề xuất có evidence và xem full diff/job/failure, screenshot. Không auto-enable learning trên data thật chỉ để kiểm tra.

**Gate:** mọi nhóm có thể auto khi đạt điều kiện, không tự học từ lời AI, không làm mất nội dung nhóm, không draft leak.

### T13 — Learning settings/schedule, suggestion UI và thông báo tiến trình

**Hiện trạng được xác minh:** `SelfLearningWorker.cs` đã tồn tại nhưng chưa được đăng ký trong host; UI hiện có thao tác phân tích/sửa/duyệt/từ chối, chưa có toggle manual/auto hoặc settings bền. T13 hoàn thiện wiring/scheduler và UI hiện có, không xây self-learning lại từ đầu. Dòng mô tả lịch 00:00/12:00 trên UI cũ không phải bằng chứng worker đang chạy.

**UI:** UI07; UI spec mục 9.2 và 10. Preview full-group Markdown/diff/evidence cùng shared JobProgress, không dùng confidence scoreboard.

**Files tạo:** React `features/kb/SuggestionsPanel.tsx`, `features/settings/LearningSettings.tsx`; API `Endpoints/LearningSettingsEndpoints.cs`; tests `IntegrationTests/KnowledgeBase/LearningScheduleTests.cs`.

**Files sửa:** SelfLearningWorker/SelfLearningService, Program, SelfLearning UI cũ, Settings/KB workspace, AppDbContext dùng settings table trong migration T12.

**Contract:** settings persisted `{enabled, mode: manual|auto, intervalHours:12, nextRunAt,lastRunAt}`; `POST /api/settings/learning/run` trả job ID. Scheduler chỉ enqueue due run có unique `(tenant,scheduled_slot)`; SQL lease chống trùng, restart đọc nextRunAt. Mặc định manual; quyền staff.

- [ ] RED: restart scheduler cùng slot không enqueue 2 runs; disabled không chạy; Run now trong lúc đang run trả job hiện tại; đổi manual→auto được audit và chỉ áp dụng theo revision đã chụp cho run mới.
- [ ] Chạy filter `FullyQualifiedName~LearningScheduleTests|FullyQualifiedName~SelfLearningServiceTests`.
- [ ] Đăng ký worker thật, bỏ lịch in-memory-only; worker scheduler enqueue job thay vì phân tích trực tiếp. Công thức lịch:

```text
successful enqueue scheduled slot -> persist next_run_at = slot + 12h
duplicate slot -> return existing job
worker crash -> job recovery, not a second learning run
manual Run now -> separate request key; do not shift scheduled slot silently
```

- [ ] UI mode/enable/Run now, next/last run, pending reason, evidence source, approve/reject/full diff và progress. Bỏ mọi accuracy/test controls; thông báo khi run/publish failed hoặc đề xuất cần người duyệt, dedupe bằng job/suggestion ID.
- [ ] GREEN: fake clock + SQL uniqueness tests, Playwright Sale bật/tắt/manual/auto/Run now và xem suggestion/result; screenshot. 12 giờ là mặc định cần người dùng review, không thêm cron/compression scheduler không được yêu cầu.

**Gate:** lịch bền và observable; auto/manual đúng setting/audit, không chỉ toggle React.

### T14 — Tải Excel theo bộ lọc

**UI:** phần Excel của UI08; UI spec mục 11.1. Toàn bộ kết quả q/status/from/to, không page-only và không lấy checked rows thay semantics Excel đã chốt.

**Files tạo:** Infrastructure `Exports/OrderWorkbookWriter.cs`; API `Endpoints/OrderExportEndpoints.cs`; tests `Api.Tests/Orders/OrderWorkbookTests.cs`.

**Files sửa:** OrderQueryService/OrdersPage/ordersApi; Infrastructure csproj chỉ thêm OpenXml đã dùng ở T07, không thêm ClosedXML chỉ để có exporter thứ hai.

**Contract:** `OrderWorkbookWriter.Write(IReadOnlyList<OrderExportRow> orders, IReadOnlyList<OrderItemExportRow> items)` → workbook bytes; DTO rows và tên cột theo spec mục 11. `GET /api/orders/export.xlsx` dùng đúng filter Orders; server giới hạn kích thước/query tài nguyên, trả lỗi rõ nếu vượt mức được cấu hình thay vì truncate im lặng.

- [ ] RED: XLSX có Orders một dòng/order và Items theo line; phone đầu 0 giữ nguyên; `=HYPERLINK(...)`, `+1`, `-1`, `@SUM(...)` trong customer text không trở thành formula; amount numeric nguyên, ngày VN rõ; tenant B không xuất A.
- [ ] Chạy filter `FullyQualifiedName~OrderWorkbookTests|FullyQualifiedName~OrderReportingTests`.
- [ ] Tạo OpenXml workbook với string cells cho dữ liệu người dùng, number cells cho amount/quantity; không set CellFormula từ input. Kiểm tra bằng đọc lại workbook:

```csharp
// Đặt trong OrderWorkbookTests sau khi writer tạo bytes từ fixture text nguy hiểm.
using var document = DocumentFormat.OpenXml.Packaging.SpreadsheetDocument
    .Open(new MemoryStream(bytes), false);
document.WorkbookPart!.WorksheetParts
    .SelectMany(p => p.Worksheet.Descendants<DocumentFormat.OpenXml.Spreadsheet.CellFormula>())
    .Should().BeEmpty();
```

- [ ] UI tải file từ authenticated request, giữ filename/date/filter rõ; không chuyển URL có bearer token sang public. Export failure không sửa order.
- [ ] GREEN: workbook readback + auth tests. Playwright lọc trạng thái/ngày, bấm tải, đối chiếu số dòng với API và chụp screenshot download interaction. Đây là software export implementation, không sửa một workbook người dùng gửi nên không cần thêm spreadsheet artifact workflow.

**Gate:** file `.xlsx` thực mở/đọc được, đúng dữ liệu/filter và không formula injection.

### T15 — Kết nối Google Sheets và export job upsert

**UI:** phần Sheets của UI08; UI spec mục 11.2–11.3. Chọn đơn trang hiện tại hoặc toàn bộ filter phải rõ trước submit, có count/bảng/tab/job và xử lý reconnect/failure.

**Files tạo:** `deploy/migrations/0013_google_sheets.sql`; Domain `Integrations/GoogleSheetsConnection.cs`; Infrastructure `Exports/GoogleSheetsClient.cs`; API `Endpoints/GoogleSheetsEndpoints.cs`, `Services/Jobs/GoogleSheetsExportJobHandler.cs`; React `features/settings/GoogleSheetsSettings.tsx`; tests `IntegrationTests/Exports/GoogleSheetsExportTests.cs`.

**Files sửa:** DbContext/Program/OrderExportEndpoints/OrdersPage/ordersApi, job handler registrations và notifications.

**Contract:** connection giữ Spreadsheet ID/tab/service-account encrypted credential, `hasCredential` read DTO. Export endpoint snapshot order IDs + revisions từ selection/filter và enqueue request key; job một writer/connection. Client dùng Google Sheets REST với service-account OAuth qua thư viện Google Auth stable, không tự viết JWT signing. Không đưa OAuth interactive flow vào pilot nếu service account đủ nhu cầu.

- [ ] RED: export 2 lần cùng code không thêm dòng; timeout append rồi retry phải read keys và không append trùng; hai jobs cùng connection serialize; row bị di chuyển vẫn update theo key; credentials không xuất hiện trong DTO/log; Sheets 403/429 không sửa SQL order.
- [ ] Chạy filter `FullyQualifiedName~GoogleSheetsExportTests`; HTTP fake phải giả cả trường hợp remote đã append nhưng client timeout, không chỉ lỗi trước gửi.
- [ ] Implement auth/connection test; T15-A tạo credential protector bằng ASP.NET Core Data Protection với key ring bền, không dùng provider config store T06. Validate tab/header managed schema, detect duplicate order_code hiện có và báo lỗi xử lý thay vì cập nhật tùy ý một dòng. Không ghi dữ liệu thật trong tests.
- [ ] Upsert algorithm cố định:

```text
acquire connection write lease + fence
read order_code column -> map key to current row
for each snapshot order:
  existing code -> update that row with RAW values
  missing code -> append with RAW values
after ambiguous append -> read keys again before retry
persist progress + result; release lease; notify completion/failure
```

- [ ] Gửi dữ liệu Sheets bằng `valueInputOption=RAW` để text không thành formula; giữ phone chuỗi, amount số. Job dữ liệu riêng tenant; snapshot revision ngăn một lần export nửa cũ nửa mới. Credential disconnect xóa secret, pending job yêu cầu reconnect; không chặn Excel/checkout.
- [ ] UI setup/test/masked connection, nút export trong Orders, xem progress/retry/error và link bảng. Run thật với bảng test chỉ sau khi người dùng cung cấp kết nối và cho phép ghi; fake-backed UI có nhãn test rõ.
- [ ] GREEN: SQL lease + HTTP fake timeout/dedup/auth tests; Playwright kết nối test → chọn/lọc đơn → export → progress/result, screenshot. Ghi riêng phần service-account/permission và live-write chưa được xác minh nếu chưa thực hiện.

**Gate:** nút ghi trực tiếp vào bảng đã kết nối hoạt động, retry không tạo duplicate theo order code, failure tách khỏi nghiệp vụ đơn.

## N6 — Nghiệm thu pilot

### T16 — Full-stack, recovery, tài liệu vận hành và evidence

**UI:** UI09; truy từng UI-AC-01–33 và AI-01–18 về screenshot/test trong UI spec và AI usage/cost design. Không dùng ảnh Stitch hoặc T04 test summary làm bằng chứng redesign đã nghiệm thu.

**Files sửa:** `README.md`, `docs/{deployment.md,user-guide.md}`, `HUONG_DAN_DOCKER.md`, root historical plan/TODO nếu còn hướng dẫn chạy mâu thuẫn, `.gitignore`, Compose health/storage config; `tests/PharmaChat.E2E.Tests/{PlaywrightFixture.cs,Auth/LoginTests.cs,Chat/ChatTests.cs,KnowledgeBase/KbManagementTests.cs}`.

**Files tạo:** `tests/PharmaChat.E2E.Tests/Orders/EndToEndSalesTests.cs`; `docs/.sdd/evidence/YYYY-MM-DD-pilot-verification.md`; runbook `docs/pilot-operations.md`. Không tạo CI/deploy pipeline mới ngoài scope chỉ để đóng task.

- [ ] Chuẩn bị Docker daemon, SQL Server, Qdrant, API5000, Agent gRPC nội bộ và web3000. Kiểm tra ports/health thật, không chỉ container Running. Không khởi động service visible window không cần thiết. Backup DB, file volume và Data Protection key ring trước upgrade.
- [ ] Restore bản sao DB + storage/key ring và chạy migration fresh/legacy/tracked; kiểm tra orders/KB/jobs/usage không mất, secret nghiệp vụ SQL còn giải mã được, provider credentials vẫn chỉ từ môi trường do dev cấp. Không restore phá dữ liệu đang dùng. Sửa startup warning/error và dependency audit high trước gate, không xóa test để pass.
- [ ] Chạy serial từ root:

```powershell
dotnet build PharmaChat.sln --no-restore
dotnet test tests/PharmaChat.Api.Tests/PharmaChat.Api.Tests.csproj --no-build --no-restore
dotnet test tests/PharmaChat.IntegrationTests/PharmaChat.IntegrationTests.csproj --no-build --no-restore
dotnet test tests/PharmaChat.E2E.Tests/PharmaChat.E2E.Tests.csproj --no-build --no-restore
git diff --check
```

- [ ] Chạy từ `src/pharmachat-web`:

```powershell
npm ci
npm run build
npm audit
```

- [ ] Chạy Playwright MCP headless: login → KB upload/publish → Inbox tư vấn và collect → checkout tự động → text+QR → report paid → Orders/Dashboard → Excel → Sheets test. Thao tác takeover giữa Agent turn và resume; chụp screenshot KB, inbox/QR/takeover, order detail, dashboard, export progress. Không mock các API nghiệp vụ trong bài nghiệm thu cuối.
- [ ] Kiểm tra failure/recovery: replay webhook; restart worker sau ACK; timeout Meta→unknown; crash sau vector upsert trước SQL; publish cùng base; stale lease; thiếu facts; budget race; report trùng/negative/multiple orders; learning giá/tồn đủ/thiếu evidence; Sheets append timeout. Mỗi ca có assertion state/count/active source, không chỉ screenshot.
- [ ] Với provider/Page/Sheet test do người dùng cấu hình và cho phép: xác minh một completion, embedding, inbound/outbound text+image và write/re-export cùng order code. HTTP 200 chưa đủ: kiểm tra body/provider message ID, ảnh khách nhận được và dòng Sheet thực. Nếu không có credential/permission thì ghi NOT VERIFIED, chưa đóng N6.
- [ ] Cập nhật runbook: cấu hình tách LLM/embedding/internal auth/bank/Sheets; tenant scope; manual/auto evidence; active version và nguồn tồn; paid self-report; retry failed/unknown; key-ring persistence; backup/restore; giới hạn một instance. Không lưu secret ví dụ có vẻ thật.
- [ ] Ghi test counts/exit codes, version/commit và local-diff hash, screenshots và live/fake boundaries. Chưa có screenshot implementation thì không dùng “done”; không commit/push/deploy trong task nếu chưa được yêu cầu.

**Gate cuối:** đủ toàn bộ case spec mục 14; không P0 bảo mật/nghiệp vụ; có evidence thật cho luồng pilot và ghi đúng giới hạn self-report/tồn snapshot/Meta unknown. Nếu một gate bị môi trường chặn, báo đúng task chưa hoàn thành thay vì đánh dấu roadmap xong.

## 2. Ma trận truy vết yêu cầu

| Yêu cầu spec | Tasks |
|---|---|
| CHAT-01/02 persona, notify, no fabricated facts | T05, T09, T12 |
| CHAT-03/04 takeover/human/resume | T04, T05, T10 |
| MSG-01 durable receive/send | T01, T03, T04 |
| ORDER-01 automatic checkout | T09, T10 |
| ORDER-02 RAG facts/snapshot | T06, T07, T09, T10 |
| PAY-01 text + QR | T10, T16 |
| PAY-02 report-paid, notification/statistics | T03, T10, T11 |
| REPORT-01 Orders/Dashboard/XLSX | T11, T14 |
| SHEET-01 direct Sheets export | T15, T16 |
| KB-01/02 documents/six formats | T07, T08 |
| KB-03 versions/compare/publish/restore | T06, T07, T08 |
| KB-04 Qdrant-only, embedding config | T06, T07 |
| LEARN-01 manual/auto/evidence/all groups | T12, T13 |
| JOB-01 background/progress/notification | T03, T04, T07, T13, T15 |
| Auth/tenant/secrets/migrations/cost/runtime | T01, T02, T03, T06, T16 |
| AI-01–18 toàn AI/USD/env-only/attempts/source/accounting | T06.1–5/UI03; T07/T12 dùng lại recorder; T16 nghiệm thu |
| UX-01 prototype trong scope, component/state/responsive | UI01–UI09 gắn T05–T16; UI-AC-01–24 |
| UX-02 session continuity và nguồn tham chiếu local | SDD index/AGENTS/UI plan ledger; UI-AC-25 |

## 3. Tự review kế hoạch

- Các task có file, interface, regression input/expected, bước chạy trước/sau và gate có thể kiểm chứng.
- Không dùng số phase cũ để đánh dấu task mới đã xong; local build fixes được tái dùng thay vì làm lại.
- Định nghĩa schema/action và nguồn facts trước order; dùng chung publish handler và job store thay vì tạo ba đường deploy/queue riêng.
- Không thêm approval sale vào checkout; không gọi report-paid là bank verified; không thêm inventory/fulfillment engine.
- Không đưa Q&A/accuracy gate trở lại dưới tên kiểm tra reviewer. Software regression tests không phải feature Q&A.
- Mặc định đề xuất ở spec mục 3 cần được đọc khi review; có thể đổi tại task liên quan trước implementation, không âm thầm coi là quyết định đã xác nhận.
- Mỗi task dùng Playwright/screenshot; SQL transaction/concurrency có test SQL thật, không coi EF InMemory là bằng chứng atomicity.
- Không auto-commit hoặc gửi dữ liệu ra Meta/Sheets thật chỉ từ việc thực thi unit/integration tests.

## 4. Điểm bắt đầu khi triển khai

**B02/T09 đã hoàn thành gate local fixture ngày18/11/2026; T09-A/B/C đã đóng.** [Evidence B02 — tham chiếu sau cleanup](../CURRENT-STATE.md); [review tích hợp — tham chiếu sau cleanup](../CURRENT-STATE.md). Cart/facts SQL, structured Agent/gRPC actions, receipt replay, current-source revalidation, server quote đã gửi và consent đến sau đã được kiểm chứng. **Master18/47child đạt,29child còn mở.** T01–T09/UI01–UI04 đã đạt; **UI05, T10/T11/N4 và live acceptance vẫn mở.** Kế tiếp B03 (T10-A → B → C → D), chỉ thực thi khi được yêu cầu. Thực thi theo batch plan17/11 với một code writer và reviewer độc lập. Application vẫn tại `.worktrees/t01` với local changes được giữ nguyên; root main chưa tích hợp app. SQL/Qdrant/API/Agent thật trong fixture disposable; LLM/embedding/Meta giả có kiểm soát. Không commit/push/merge/deploy hoặc thay stack người dùng. Mẫu KB và provider thực tế còn thuộc gate pilot/live; B03 phải revalidate trong transaction tạo order.
