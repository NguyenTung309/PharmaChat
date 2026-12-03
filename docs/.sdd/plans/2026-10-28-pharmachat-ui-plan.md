# PharmaChat UI Implementation Plan — Stitch trong phạm vi pilot

> Cleanup19/11/2026: xem [trạng thái và quy tắc kiểm chứng](../CURRENT-STATE.md). PASS/count cũ là lịch sử; tests/evidence/prototype cũ đã xóa. Các ca/lệnh kiểm thử trong plan là yêu cầu cần tạo lại khi triển khai. Vị trí lưu screenshot/log/evidence theo AGENTS hiện hành, ưu tiên thư mục ngoài repo thay các đường dẫn evidence lịch sử bên dưới.

> **Hiện hành18/11:** thực thi theo [batch + multi-agent17/11](2026-11-17-batch-multi-agent-plan.md); mặc định một child/phiên bên dưới là lịch sử.

> **For agentic workers:** thực thi một child task theo [bảng task29/10](2026-10-29-session-task-plan.md), dùng Superpowers workflow theo routing phiên. UI01–UI09 là gate theo màn/chức năng, không phải task làm trọn trong một phiên.

**Goal:** Triển khai UI tham chiếu Stitch cho Inbox/Orders và phong cách chung cho KB/Settings/Dashboard; bổ sung Chi phí AI USD/history và provider status read-only, giữ đúng luồng bán hàng đã duyệt.

**Architecture:** Giữ React/Tailwind/TanStack Query/SignalR hiện có. Shell dùng chung, component theo feature, API/SQL là authority cho mode/order/job/metrics. Chia UI theo dependency T05–T16; không thay backend bằng script hoặc số liệu mẫu của prototype.

**Tech Stack:** React 19, TypeScript, Tailwind 4, Vite, lucide-react, TanStack Query, Zustand, SignalR; Playwright MCP; bộ kiểm chứng phù hợp cần tạo lại khi triển khai sau cleanup.

**Spec:** [UI spec hiện hành](../specs/2026-10-28-pharmachat-ui-spec.md), [business completion design](../specs/2026-10-28-pharmachat-completion-design.md), [AI usage/cost design](../specs/2026-10-28-ai-usage-cost-design.md).

**Parent plan:** [T01–T16](2026-10-28-pharmachat-completion-plan.md). **Entry point:** [SDD index](../README.md).

**T06/UI03 chi tiết:** [T06.1–T06.5 — env, usage, RAG và Dashboard chi phí — tham chiếu sau cleanup](../specs/2026-10-28-ai-usage-cost-design.md). Quyết định mới: Admin/Sale cùng đọc cost/status; dev cấu hình LLM/embedding/giá/ngân sách bằng môi trường, không provider forms/Save/Test/Reindex trên website. Dashboard USD có history/source links. UI03-C đã được nghiệm thu trong T06.5-D; UI04–UI09 vẫn mở.

**Status30/10:** UI01–UI02, UI03-A/B/C đã kiểm chứng. T06.5-D đạt theo [evidence D — tham chiếu sau cleanup](../CURRENT-STATE.md): API56/56, full E2E61/61, integration75/76 + affected rerun1/1, build/MCP/review. UI04–UI09 còn mở; task tiếp theo T07-A. Code tại worktree, chưa commit/push/deploy.

**Kế thừa UI cũ:** login/Inbox và Admin KB/Meta/users/self-learning/cost đã có component và API wiring; UI01–UI09 đo phần nâng cấp theo spec mới. Trước khi thay Admin/KB/learning, đọc [kiểm toán SDD tháng 9 — tham chiếu sau cleanup](../CURRENT-STATE.md) và giữ các tương tác còn phù hợp. Phase 4 cũ đã được implement một phần; việc UI plan còn unchecked không phủ nhận phần nền này.

**Chia nhỏ29/10 đã duyệt:** [Bảng task theo phiên](2026-10-29-session-task-plan.md) là nguồn trạng thái child/dependency/evidence. UI03-C thuộc T06.5-B/C/D (events ở A); UI04 thuộc T07/T08, UI05–06 thuộc T09–T11, UI07 thuộc T12/T13, UI08 thuộc T14/T15, UI09 thuộc T16. Đọc detail child tương ứng; chưa đạt child không tự đóng UI parent.

> **Trạng thái hiện hành18/11, thay các handoff lịch sử ở trên:** UI01–UI04 đã đạt; UI05–UI09 còn mở. [evidence B01/T08-D — tham chiếu sau cleanup](../CURRENT-STATE.md); T10-A đã đóng; tiếp theo T10-B khi được yêu cầu, VietQR vẫn hoãn.

## Global Constraints

- Người dùng xác nhận Stitch là prototype. Dùng bố cục, phong cách, màu sắc và logo làm tham chiếu; chức năng và dữ liệu tuân theo completion design.
- Chỉ triển khai thành phần thuộc phạm vi PharmaChat. Những hành động có trong ảnh nhưng chưa được duyệt không tự trở thành yêu cầu sản phẩm.
- Mọi nhãn tiền phải phân biệt lời khách báo với xác minh ngân hàng. Không thêm bước sale duyệt đơn vào luồng AI.
- Staff phải bấm Tiếp quản và server xác nhận human trước khi nhập/gửi; mọi staff cùng tenant đều trả lời được.
- Hai payment states: `awaiting_payment`, `customer_reported_paid`; dừng phạm vi sau khách báo thanh toán.
- Sáu định dạng `.docx,.xlsx,.csv,.pdf,.txt,.md`, một file/nhóm/lần, tối đa 10 MiB; mỗi version thay toàn bộ nội dung nhóm.
- Prototype gốc đã xóa theo yêu cầu19/11/2026; dùng UI spec, tokens/layout và UI sản phẩm hiện hành làm tham chiếu.
- API/SQL quyết định state; một SignalR connection dùng chung, snapshot refetch sau invalidation/reconnect.
- Các kích thước, cách chia component, debounce và breakpoint dưới đây là mặc định triển khai UI, không phải mở rộng nghiệp vụ. Điều chỉnh để tránh tràn, giữ khả năng đọc và thao tác; ghi lý do nếu thay bố cục chính.
- Giữ thay đổi chưa commit của root/worktree. Chỉ commit/push/deploy hoặc ghi Meta/Sheets thật khi đã được cho phép tương ứng.
- Mỗi task tác động app cần Playwright MCP: mở màn, thao tác thực, screenshot. Kiểm thử software rủi ro phải có; đổi CSS đơn thuần không cần thêm unit test chỉ chép lại class.
- Không chứa secret/PII thật trong fixture, ảnh, README hoặc output. Giữ seed/login/đổi mật khẩu của T01.
- LLM/embedding/đơn giá/cap là dev env-only; cả hai roles chỉ đọc metadata/status. UI03 gồm `/ai-costs`, USD/history và read-only `/settings`; không khôi phục quyền Admin sửa LLM từ plan cũ.

## 1. Mở phiên và xác định checkout

1. Đọc SDD index → completion design → UI spec → parent plan và task UI sắp làm.
2. Chạy hai lệnh read-only tại checkout nhận được:

```powershell
git status --short
git worktree list
```

3. Code T01–T04 hiện ở `C:\Users\Admin\Documents\hoc\Duoc pham\PharmaChat\.worktrees\t01`, branch `feat/pharmachat-completion-t01`; root `main` không chứa toàn bộ implementation. Nếu worktree này còn tồn tại và chưa được tích hợp, thực hiện implementation trong đó, không sửa backend root rồi giả định đã có T04.
4. Nếu workspace/branch đã được người dùng chuyển/merge sau ngày tài liệu, xác minh bằng code/evidence và cập nhật index; không tự tạo lại branch cùng tên hoặc bỏ qua diff local.
5. Mở local assets trong mục 2 UI spec. Các HTML gốc chỉ là reference; không chạy các handler demo để kiểm thử production behavior.
6. Chỉ bắt đầu task khi dependency nghiệp vụ đã có hoặc đang làm trong cùng phiên theo parent plan. Thiếu backend thì ghi chờ dependency, không triển khai button giả.

### Dependency UI — lịch child task29/10 có ưu tiên

| UI task | Business dependency | Deliverable | Child mapping/lịch hiện hành |
|---|---|---|---|
| UI01 | T04 đã đạt | Token/logo/shell/navigation/auth/notification dùng chung | Đầu phiên T05, có thể tách một phiên UI |
| UI02 | UI01 + T05 | Inbox có mode thật, draft, delivery và responsive | Cùng T05 sau API/SQL gate |
| UI03 | UI01 + T06.1–5 | Read-only runtime status, shared job view, Dashboard chi phí AI/history USD | Đã đạt T06.5-D; evidence liên kết ở UI03-C |
| UI04 | UI01/UI03 + T07–T08 | Workspace documents/content/version/diff | T07-A..E → T08-A..D |
| UI05 | UI02 + T09–T10 | Cart/order context, bank settings, text/QR | T09-A..C → T10-A..D |
| UI06 | UI01/UI05 + T11 | Orders list/detail/report, Dashboard | T11-A..D |
| UI07 | UI03/UI04 + T12–T13 | Learning settings + evidence/full .md suggestions | T12-A..E → T13-A..E |
| UI08 | UI03/UI06 + T14–T15 | XLSX, Sheets selection/job/result | T14-A/B → T15-A..E |
| UI09 | UI01–UI08 + T16 | Visual/behavior/accessibility nghiệm thu tổng | T16-A..D; local/visual và live ghi riêng |

T06 + UI03 đã đạt gate business/UI. Child kế tiếp T07-A; xem bảng29/10 để chọn đúng phạm vi một phiên. Các task sau chỉ đóng khi đạt cả backend và UI gate tương ứng; không đổi số T01–T16 hoặc suy completion từ prototype.

## 2. File map và contract dùng chung

| File tạo/sửa khi task đến | Trách nhiệm |
|---|---|
| `src/pharmachat-web/src/index.css` | Token/theme, typography và focus; không copy Tailwind CDN config |
| `src/pharmachat-web/public/brand/pharma-ai-logo.svg`, `public/fonts/*` | Logo gốc và font self-host có license; không dùng portrait giả |
| `src/pharmachat-web/src/components/layout/{AppShell.tsx,AppHeader.tsx}` | Một shell/toolbar/notification placement và Outlet |
| `src/pharmachat-web/src/features/inbox/Sidebar.tsx` | Tái dùng menu hiện tại trong shell; route active/quyền/mobile/rail, không làm menu thứ hai |
| `src/pharmachat-web/src/features/inbox/{InboxPage.tsx,ConversationList.tsx,ChatArea.tsx,CustomerMemoryPanel.tsx,NotificationPanel.tsx,useInboxRealtime.ts}` | Giữ seam realtime/dedup hiện có, bổ sung mode/query/responsive theo nhiệm vụ |
| `src/pharmachat-web/src/lib/{types.ts,signalRClient.ts,apiClient.ts}` | Nâng DTO/callers đồng thời; auth/mode/revision/request ID và connection dùng chung |
| `src/pharmachat-web/src/lib/orderFilters.ts` | Chuẩn hóa query, VN dates, page reset, dùng chung list/export/dashboard date helper |
| `src/pharmachat-web/src/lib/ordersApi.ts` | Typed Orders query/list/detail/report/export; không tính tiền authoritative ở browser |
| `src/pharmachat-web/src/features/orders/{OrdersPage.tsx,OrderDetail.tsx,OrderFilters.tsx,OrderPaymentReportDialog.tsx,OrderExportDialog.tsx}` | List/detail/filter/report/export dialogs, chỉ tách component khi chứa state/action riêng |
| `src/pharmachat-web/src/features/dashboard/DashboardPage.tsx` | Metrics/biểu đồ và date controls từ API; không tự tổng từ trang Orders |
| `src/pharmachat-web/src/features/settings/{SettingsPage.tsx,AiRuntimeStatus.tsx,BankSettings.tsx,LearningSettings.tsx,GoogleSheetsSettings.tsx}` | Provider read-only status T06; forms nghiệp vụ khác theo dependency/quyền, secret write-only khi cần |
| `src/pharmachat-web/src/features/ai-costs/{AiCostDashboardPage.tsx,AiCostFilters.tsx,AiUsageTable.tsx}`, `src/pharmachat-web/src/lib/aiUsageApi.ts` | Report filters/decimal USD/cards/chart/breakdown/history/source links; không client-authoritative sums hoặc sửa ngân sách |
| `src/pharmachat-web/src/features/kb/{KnowledgeBasePage.tsx,KnowledgeBaseWorkspace.tsx,KnowledgeBaseDialogs.tsx,VersionDiff.tsx,SuggestionsPanel.tsx}` | Nhóm/draft/active/documents/version/diff/learning; không tái tạo Q&A feature |
| `src/pharmachat-web/src/components/JobProgress.tsx` | Shared job view nhận jobId, fields T03; WebSocket JobChanged + initial/reconnect/focus/manual GET, không polling |
| `src/pharmachat-web/src/features/admin/{AdminLayout.tsx,KbManagement.tsx,SelfLearning.tsx,MetaIntegration.tsx,UserManagement.tsx,CostMonitor.tsx}` | Chuyển/giữ route cũ, bỏ control trái scope, style các màn hiện hữu; giữ API authorization |
| `src/pharmachat-web/src/App.tsx` | Protected shell routes, giữ login/change-password outside business shell và legacy links |

Không cần tạo tất cả file trước. UI task tạo file khi sử dụng; nếu component vẫn gọn thì giữ cùng page, ghi deviation đường dẫn trong evidence để task sau tìm đúng. Không tạo framework form/table/query wrapper mới.

### Contract mode và job

T05 bổ sung vào DTO conversation hiện có, không thay thế sequence/revision/delivery T04:

```ts
type ReplyMode = 'ai' | 'human'
type ConversationMode = {
  replyMode: ReplyMode
  modeRevision: number
  modeChangedAt: string | null
  modeChangedBy: string | null
}
type ChangeModeRequest = { expectedRevision: number }
interface ConversationListPage {
  items: ConversationResponse[] // Existing type in lib/types.ts, extended by T05
  total: number
  page: number
  pageSize: number
  modeCounts: { all: number; ai: number; human: number }
}
```

`expectedRevision` của change-mode là **modeRevision**, khác message/conversation realtime revision. Staff send có `clientRequestId` và mode fence do T05 kiểm tra; không bỏ request ID đang có. Hành vi 409: refetch mode/detail, giữ draft, chưa tạo send intent mới.

Shared `JobProgress` đọc đúng T03 response: `id,kind,status,attempts,maxAttempts,nextRunAt,progressPhase,completedCount,totalCount,errorCode,createdAt,updatedAt`. `errorCode` dùng mapping đã làm sạch; không đòi raw exception từ API.

## 3. UI01 — Token, logo và shell có thể dùng thật

**Files:** index.css, public/brand/fonts, components/layout, Sidebar, App, admin layout, LoginPage/ChangePasswordPage style; tạo `tests/PharmaChat.E2E.Tests/UI/AppShellTests.cs`.

**Consumes:** AuthStore/ProtectedRoute T01, NotificationPanel T03 và route Inbox/admin hiện có. **Produces:** `AppShell` với Outlet; shared nav/header dùng cho những route đã mount; token/brand phục vụ mọi UI task.

- [x] Đọc UI spec mục 3–5 và ảnh Inbox/Orders. Liệt kê menu thật đang mount; bỏ route giả contacts/products/reports, không dựng trang trống thay thế.
- [x] Thêm E2E kiểm tra navigation hoạt động, Sale không thấy admin-only controls và logout không để lại dữ liệu. LLM settings chưa mount, gate riêng thuộc UI03. Những route Orders/KB/Settings chưa có chỉ được thêm ở task sở hữu.
- [x] Chuyển token CSS và copy SVG gốc sang public brand. Font Be Vietnam Pro có fallback, kèm license; kiểm tra tiếng Việt 400/500/600/700. Dùng lucide hiện có.
- [x] Cho AppShell sở hữu sidebar/header; Inbox chỉ sở hữu list/thread/profile. Di chuyển một NotificationPanel vào header; giữ connection dùng chung và cleanup subscriptions sau route changes; E2E xác minh một lần negotiate khi đổi trang.
- [x] Responsive theo UI spec: sidebar/rail/mobile drawer, không whole-page horizontal overflow. Login/change-password giữ route/auth behavior T01 và thêm label liên kết input khi cần.
- [x] Chạy frontend build; Playwright đi Inbox → route hiện hữu → back → logout, keyboard mở/đóng nav drawer, chụp desktop và 390px.
- [x] Evidence `UI01-shell-desktop.png`, `UI01-shell-mobile.png`; route tiếp theo ghi trong [evidence UI01 — tham chiếu sau cleanup](../CURRENT-STATE.md). UI-AC-01/02/03/22 đạt phần shell; không đóng các phần nghiệp vụ/LLM/deep link/export còn phụ thuộc UI02/UI03/UI08.

**Kết quả UI01:** `npm run build` exit0; E2E 20 passed, 0 failed/skipped (4 ca AppShell); MCP desktop/tablet/mobile và font tiếng Việt đạt, console0 errors/warnings. API test dùng EF InMemory; không thay gate SQL/provider live T05–T16. Dùng breakpoint `wide: 90rem` cho mốc1440px, tránh trộn đơn vị px/rem trong thứ tự responsive Tailwind4. Nav hiện có: `/`, `/admin?tab=kb`, Admin-only `/admin?tab=meta`; `/knowledge-base`, `/settings`, `/orders`, `/dashboard` được mount ở task sở hữu.

CSS nền cần giữ format này trong Tailwind 4 thay cho script CDN; thêm đủ token theo spec khi thực hiện:

```css
@import "tailwindcss";
@theme {
  --color-pharma: #16805b;
  --color-pharma-dark: #126b4d;
  --color-pharma-tint: #e8f5ef;
  --font-sans: "Be Vietnam Pro", sans-serif;
}
```

## 4. UI02 — Inbox, takeover và realtime

**Đã hoàn thành:** [evidence T05/UI02 — tham chiếu sau cleanup](../CURRENT-STATE.md), 25 E2E toàn bộ + 221 API/122 integration; screenshot ở ba viewport, restart/reconnect, processing/retry và escalation. `components/dialogFocus.ts` dùng cho profile/return-confirmation; profile đóng khi chuyển desktop1440px. Nội dung payment/cart/order trong spec chờ UI05, không thuộc nghiệm thu UI02.

**Files:** InboxPage/ConversationList/ChatArea/CustomerMemoryPanel/NotificationPanel/useInboxRealtime, App query selection, types/signalRClient; backend T05 files trong parent plan. Test `tests/PharmaChat.E2E.Tests/Chat/InboxModeTests.cs` và `Chat/TakeoverTests.cs` integration của T05.

**Consumes:** ConversationMode và mode APIs T05, T04 message merging/request IDs, UI01 shell. **Produces:** Inbox đủ hợp đồng mục 6 UI spec; UI05 gắn cart/order context mà không đổi cơ chế send.

- [x] Viết regression đầu tiên: AI mode không thể nhập/gửi, click takeover có request expectedRevision, server thành công mới enable. Hai browser contexts kiểm tra bất kỳ staff gửi trong human.
- [x] Chạy focused TakeoverTests/InboxModeTests trước sửa, giữ failure thật tại mode/composer; RED/GREEN trong evidence.
- [x] SQL/API fencing trước UI; cập nhật list/detail, GET search/replyMode/pageId/page/pageSize, paginated response và toàn bộ callers/tests. Không dùng open/closed đoán mode.
- [x] Mode state machine/pending buttons/draft từng hội thoại/Enter/Shift+Enter/IME/409 giữ draft. Không tự takeover khi gõ.
- [x] Giữ mergeMessages/request ID/sequence/revision và SQL snapshot invalidation. Human inbound không chạy AI, context khác đổi mode khóa composer.
- [x] List/thread/profile và mobile back theo URL; request cũ có AbortSignal. Memory read-only thật, bỏ score/clinical/loyalty giả. Dialog focus/resize có regression.
- [x] Sent/failed/unknown/retry/processing đúng với fake Graph/Agent; takeover stale side effects được chặn trên SQL. Không thêm API retry thủ công.
- [x] Playwright hai staff, ai→human→send→ai, A/B đang gửi, reconnect/restart, scroll; đủ bốn ảnh yêu cầu cùng ảnh bổ sung trong evidence.
- [x] API/integration/E2E và frontend build đạt. E2E cũ được cập nhật chọn hội thoại trước composer; KB harness500 đã xử lý. UI-AC-04–09/24 đạt phạm vi Inbox, UI09 còn mở.

E2E assertion cốt lõi dùng một conversation test đang AI mode; login và fixture seeding giữ pattern suite hiện có, không hardcode token/password:

```csharp
var composer = page.GetByRole(AriaRole.Textbox,
    new() { Name = "Tin nhắn trả lời" });
await Assertions.Expect(composer).ToBeDisabledAsync();
await page.GetByRole(AriaRole.Button,
    new() { Name = "Tiếp quản", Exact = true }).ClickAsync();
await Assertions.Expect(composer).ToBeEnabledAsync();
await composer.FillAsync("Tin kiểm thử từ nhân viên");
await page.GetByRole(AriaRole.Button,
    new() { Name = "Gửi tin nhắn", Exact = true }).ClickAsync();
await Assertions.Expect(page.GetByText("Tin kiểm thử từ nhân viên", new() { Exact = true }))
    .ToHaveCountAsync(1);
```

## 5. UI03 — Provider status chỉ đọc, job dùng chung và Dashboard chi phí AI

**Nguồn chi tiết:** [AI usage/cost design mục7–8](../specs/2026-10-28-ai-usage-cost-design.md#7-hợp-đồng-đọc-dữ-liệu), [plan T06.1–5 — tham chiếu sau cleanup](../specs/2026-10-28-ai-usage-cost-design.md). Quyết định read-only thay thế toàn bộ editor provider cũ, kể cả Admin.

**Files:** settings SettingsPage/AiRuntimeStatus, features/ai-costs AiCostDashboardPage/AiCostFilters/AiUsageTable, lib/aiUsageApi, components/JobProgress; App/Sidebar/AppHeader/AdminLayout/CostMonitor; E2E Settings/AiRuntimeStatusTests và Usage/AiCostDashboardTests. File map đầy đủ ở detailed plan.

**Consumes:** GET /api/settings/ai-runtime (T06.1/3), GET /api/ai-usage/report (T06.4), GET /api/jobs/{id} (T03). **Produces:** `/settings?tab=llm|embedding` read-only cho staff; `/ai-costs` và legacy redirect; JobProgress dùng lại UI04/UI07/UI08.

### UI03-A — Runtime status cùng T06.1

- [x] Kiểm chứng: cả Admin/Sale GET được, không form key/model/giá/cap hoặc Save/Test/Reindex; HTTP write không side effect; GET không tăng provider call counter.
- [x] Render metadata provider/model/pricing/revision/keyConfigured, không key/suffix/hash; hiển thị API/Agent status khác nhau nếu Agent chưa sẵn sàng. Tab invalid normalize, unknown status không giả configured.
- [x] Giữ routes/quyền KB/Meta/users và tabs bank/learning/Sheets khi task sở hữu đến; chỉ provider là read-only.
- [x] MCP Admin/Sale mở/refresh status, screenshot `UI03-runtime-status.png`; chưa đóng toàn UI03.

### UI03-B — Embedding generation/job cùng T06.3

- [x] Phân biệt configured/candidate và SQL-active profile/generation/dimension; lỗi reindex giữ active cũ. Không nút enqueue; dev commands tạo SQL jobs trên fixture riêng.
- [x] JobProgress dùng lại Settings/NotificationPanel, phase/count/attempt/error T03; JobChanged theo jobId, URL refresh/reconnect/focus/manual update; không polling. NotificationsChanged không làm mới job không liên quan. SignalR WebSocket-only; kiểm thử idle hơn31s không request định kỳ.
- [x] MCP running/completed/failed/mobile390px, refresh/manual update và NotificationPanel đạt; ảnh `UI03-reindex-job.png`, `UI03-reindex-completed.png`, `UI03-reindex-failure.png`, `UI03-reindex-mobile.png` trong [evidence T06.3 — tham chiếu sau cleanup](../CURRENT-STATE.md).

### UI03-C — Dashboard/history cùng T06.4–5

**Ảnh nghiệm thu hiện hành:** [desktop — tham chiếu sau cleanup](../CURRENT-STATE.md), [mobile — tham chiếu sau cleanup](../CURRENT-STATE.md), [history — tham chiếu sau cleanup](../CURRENT-STATE.md), [error — tham chiếu sau cleanup](../CURRENT-STATE.md), [runtime — tham chiếu sau cleanup](../CURRENT-STATE.md), [worker/reindex — tham chiếu sau cleanup](../CURRENT-STATE.md), [candidate failure — tham chiếu sau cleanup](../CURRENT-STATE.md). Ảnh runtime/reindex T06.3 cũ được giữ nguyên.

**Tiến độ30/10:** T06.4-A/B và T06.5-A/B/C/D đã đạt; [B overview/filters — tham chiếu sau cleanup](../CURRENT-STATE.md), [C history/detail/source — tham chiếu sau cleanup](../CURRENT-STATE.md), [D nghiệm thu — tham chiếu sau cleanup](../CURRENT-STATE.md). UI03-C đã đủ gate: API56/56, full E2E61/61, integration75/76 + affected rerun1/1, build và MCP hai roles/ba viewport.

- [x] RED/GREEN filters/URL/Back/reload/page/race;25/50 rows không giới hạn tổng report; tiền USD giữ snapshot giá; unknown/estimated/legacy/reserved có nhãn khác nhau.
- [x] Header/cards/monthly LLM UTC budget/daily VN chart text alternative/purpose+model breakdown/history; source links kiểm quyền, Back giữ query, job dùng shared progress.
- [x] Route `/ai-costs` và nav cho cả roles; redirect legacy đúng, TanStack Query tenant+filters; không polling; event/focus/reconnect/manual refresh chỉ GET, không provider call.
- [x] Loading/empty/error/stale/mobile/keyboard, tiền nhỏ không render0 giả; không export cost/provider editor ngoài scope.
- [x] MCP hai roles tại1440/1280/390; bộ ảnh UI03 và state screenshots được liên kết trong evidence D.
- [x] Chạy report/config/usage integration, UI E2E/frontend build; A/B/C và UI-AC-26–33 đủ evidence D.

## 6. UI04 — RAG workspace: nhóm/tài liệu/nội dung/version

**Files:** KnowledgeBasePage/Workspace/Dialogs/VersionDiff, `lib/kbApi.ts`, shared JobProgress, App/admin KB routing; `tests/PharmaChat.E2E.Tests/KnowledgeBase/KbWorkspaceTests.cs`.

**Consumes:** T07 extraction/storage/publish/restore jobs, T08 compare/docs contracts, UI03 JobProgress. **Produces:** route `/knowledge-base`, group/version query selection, draft/active/diff UI; suggestion slot dành cho T13 chứ chưa tính là chức năng đã có.

- [x] RED: tạo nhóm → upload một file → draft → publish → compare → restore; active không editable, input không multiple, sai nhóm/base conflict không ghi đè.
- [x] Implement hai vùng group/workspace và tabs Content/Documents/Versions theo UI spec mục 9; search nhóm, group empty/active null, form errors thật.
- [x] Uploader accept đúng sáu types, max10MiB ở cả client/server; cảnh báo full-group replacement trước publish/restore. Scan-only PDF báo chưa hỗ trợ text extraction, không âm thầm dùng OCR/LLM.
- [x] Draft/editor có unsaved-change guard; Markdown escaped text hoặc renderer an toàn nếu đã dùng; compare từ/to cùng nhóm, nhãn added/removed và nội dung đầy đủ.
- [x] Shared progress cho ingest/publish/restore; lỗi giữ active cũ, CAS conflict giữ draft và yêu cầu compare lại. Không lấy việc nhận 202 làm phát hành thành công.
- [x] Playwright Sale đủ create/upload/edit/diff/publish/restore, đổi nhóm khi request đang chạy, restart/refetch job. Chụp `UI04-workspace.png`, `UI04-version-diff.png`, `UI04-publish-failure.png`.
- [x] Chạy T07/T08 tests và frontend build; đóng UI04 với UI-AC-16/17/22/23. Không có accuracy/Q&A/bulk/classify controls.

Uploader tối thiểu sau khi gắn label/event thật:

```tsx
<input aria-label="Tải tài liệu vào nhóm đã chọn"
  type="file" accept=".docx,.xlsx,.csv,.pdf,.txt,.md" />
```

**Gate UI04 đạt17/11:** [evidence B01/T08-D — tham chiếu sau cleanup](../CURRENT-STATE.md); [Standards/Spec review — tham chiếu sau cleanup](../CURRENT-STATE.md). UI-AC-16/17/22/23/24 đạt cho KB; Suggestions/learning ở T13, live acceptance ở T16-D vẫn mở.

## 7. UI05 — Cart, ngân hàng và thanh toán trong hội thoại

**Slice cart/quote/revalidation T09 đã đạt:** [B02 — tham chiếu sau cleanup](../CURRENT-STATE.md). UI05 vẫn mở tới T10-D; bank/order/text/QR/payment không thuộc B02.

**Files:** BankSettings, SettingsPage, ChatArea/CustomerMemoryPanel, types/ordersApi theo T10, media rendering giữ payload server; `tests/PharmaChat.E2E.Tests/Orders/CheckoutUiTests.cs`; OrderTotals/VietQr/CheckoutFlow tests ở parent plan.

**Consumes:** T09 cart/facts và T10 order/bank/QR/delivery endpoints; UI02 mode/send. **Produces:** checkout visual context, immutable bank text + QR hiển thị trong thread, deep link order ID cho UI06.

- [ ] RED: cart chưa là order; field checkout thiếu có nhãn thật; AI yêu cầu checkout validated tạo một order không sale approve; hai message text/QR có cùng snapshot/code/amount.
- [x] BankSettings validate BIN/name/account/accountName, Save và persisted summary; [T10-A evidence18/11 — tham chiếu sau cleanup](../CURRENT-STATE.md), controller MCP Admin/Sale/mobile đạt. Không tự đặt phí/giảm giá/amount. UI05 parent và QR/payment vẫn mở; VietQR deferred.
- [ ] Panel hiển thị tên/SĐT/địa chỉ, quantities và nguồn facts đã kiểm chứng; không thêm nút tạo/sửa đơn thủ công. Thiếu facts vẫn là dữ liệu nội bộ, customer fallback theo persona T05.
- [ ] Render QR image URL được backend authorize/public hóa có kiểm soát; preview keyboard, copy bank/account/description; không vẽ lại QR bằng LLM hoặc frontend guessed amount.
- [ ] Payment state và delivery state riêng. Retry QR lỗi không tạo lại đơn/gửi text đã sent; không có bank verified/received label.
- [ ] Playwright checkout một lần và webhook/action duplicate → cùng mã; ảnh decode test độc lập thuộc T10, không chỉ nhìn screenshot. Chụp `UI05-bank-settings.png`, `UI05-payment-text-qr.png`.
- [ ] Chạy T09/T10 gates và frontend build; UI-AC-10 cùng PAY-01/02 phải đạt trước UI06.

## 8. UI06 — Orders list/detail và Dashboard

**Files:** OrdersPage/OrderDetail/OrderFilters/OrderPaymentReportDialog, DashboardPage, `lib/{ordersApi.ts,orderFilters.ts}`, App/sidebar/ChatArea links; API OrderQueryService/DashboardEndpoints/T11 DTOs; `tests/PharmaChat.E2E.Tests/Orders/OrderManagementTests.cs` và `UI/OrderScopeTests.cs`.

**Consumes:** T10 snapshots/report-payment, T11 query/metrics, UI01 shell, UI05 order context. **Produces:** `/orders`, `/orders/:id`, `/dashboard`; normalized filter contract cho UI08.

- [ ] RED SQL: một order ba items → count1/sum một lần; 00:15 VN thuộc ngày mới; order tạo ngoài kỳ nhưng report trong kỳ chỉ vào event metric; tenant khác không thấy order.
- [ ] RED UI: search SĐT đầu0, status/date/page URL và back detail giữ filter; chỉ hai trạng thái và không có approve/create-manual/shipping/COD/VNPay.
- [ ] Tạo orderFilters helper dùng UTC `[start,end)` từ date VN; response summary counts trước status và table count sau status. Không tính summary từ items trang hiện tại.
- [ ] Xây header/cards/filter/table/paging theo UI spec mục 7. Default pageSize25, date30ngày; q debounce300ms; abort/ignore request cũ. Mount Orders/Dashboard nav khi route thật có.
- [ ] Detail có 8 khối trong spec: customer/items/totals/source/bank+QR/delivery/report/export. Amount và bank read-only từ snapshot, copy/preview hoạt động, back giữ query.
- [ ] Report modal chỉ awaiting, chọn tin inbound đúng conversation, kiểm tra server evidence/transition; duplicate/conflict refresh state, không tự cộng card. Hiện `Chưa xác minh giao dịch ngân hàng` gần payment summary.
- [ ] Dashboard bốn cards, created-per-day chart + bảng text thay thế; report event count tách biệt. Dùng SVG/CSS đơn giản nếu đủ, không thêm chart dependency chỉ cho một series; tooltip/labels đọc được bằng bàn phím.
- [ ] Realtime invalidation cho order/payment sau commit; nếu T11 chưa có event chuyên biệt thì dùng shared invalidation/refetch contract được cập nhật trong task, không tăng count từ event lặp.
- [ ] Playwright populated/empty/error/detail/report/dashboard, refresh/back, 1440/1280/390; chụp `UI06-orders-list.png`, `UI06-order-detail.png`, `UI06-payment-report.png`, `UI06-dashboard.png`, `UI06-orders-mobile.png`.
- [ ] Chạy OrderReportingTests/OrderManagementTests và frontend build; đóng UI06 với UI-AC-11–15/23/24. Excel/Sheets buttons chưa được đóng ở đây.

Contract TypeScript được export từ `lib/ordersApi.ts`, dùng chung UI08:

```ts
export type OrderPaymentStatus = 'awaiting_payment' | 'customer_reported_paid'
export interface OrdersQuery {
  q?: string
  status?: OrderPaymentStatus
  from: string // ISO UTC inclusive
  to: string   // ISO UTC exclusive
  page: number
  pageSize: 10 | 25 | 50 | 100
}
export type OrderExportFilter = Omit<OrdersQuery, 'page' | 'pageSize'>
```

Ca boundary bắt buộc cho helper `orderFilters`: ngày VN 2026-10-28 có start `2026-10-27T17:00:00.000Z`, end `2026-10-28T17:00:00.000Z`. Ngày inclusive cuối khoảng dùng start ngày kế tiếp làm end; không dùng 23:59:59 rồi mất fractional seconds.

## 9. UI07 — Learning controls, evidence và full-group Markdown

**Files:** SuggestionsPanel, LearningSettings, SettingsPage/KB tab, shared JobProgress; E2E `tests/PharmaChat.E2E.Tests/KnowledgeBase/LearningUiTests.cs`; integration LearningSchedule/SuggestionReview/LearningPublish của T12/T13.

**Consumes:** T12 evidence/reviewer/full-group `.md`, T13 persisted schedule/settings/run. **Produces:** suggestions UI đúng state và settings bền, một đường Run now.

- [ ] RED: chỉ AI answer/khách tự nêu giá giữ pending; auto giá/tồn chỉ khi evidence đủ; private quote/stock lịch sử không thành dữ liệu chung hiện tại.
- [ ] Settings enable/manual/auto/next-last run/Run now; đang chạy thì trả job hiện tại, không enqueue thêm. Chuyển mode theo revision và audit, giữ mặc định12giờ/manual khi chưa lưu lựa chọn.
- [ ] Danh sách/detail theo UI spec mục 9.2; full `.md` preview + diff trước/sau của cả nhóm, refs/hiệu lực/conflict/pending reason. Nguồn hội thoại có quyền, KB preview không chứa PII/transcript.
- [ ] Approve/reject/edit đi qua API; reject reason required, approved không đồng nghĩa deployed. Base changed giữ pending, publish lỗi giữ active cũ và thể hiện job thất bại.
- [ ] Playwright Sale đổi setting, Run now, manual approve/reject, auto đủ/thiếu evidence và refresh/restart; chụp `UI07-learning-settings.png`, `UI07-suggestion-evidence.png`, `UI07-full-markdown-diff.png`.
- [ ] Chạy T12/T13 gates + frontend build; đóng UI07 theo UI-AC-18/19/22/23, không thêm QA benchmark hoặc accuracy scoreboard.

## 10. UI08 — Excel và Google Sheets, chọn đơn và job

**Files:** OrderExportDialog, OrdersPage, ordersApi/orderFilters, GoogleSheetsSettings/SettingsPage, shared JobProgress/NotificationPanel; E2E `tests/PharmaChat.E2E.Tests/Orders/OrderExportUiTests.cs`; T14 workbook và T15 export integration tests.

**Consumes:** UI06 OrderExportFilter, T14 download và T15 encrypted connection/snapshot/upsert jobs. **Produces:** export thật theo phạm vi rõ, job có thể mở lại từ thông báo/reload.

- [ ] T14 trước: Excel từ toàn bộ filter, không page-only; file có Orders/Items, phone text đầu0, dangerous formula strings vẫn là text. Kết nối binary download có auth và lỗi giữ filter.
- [ ] Playwright download và đọc workbook theo ca T14; chụp `UI08-excel-export.png`. Chỉ đánh dấu phần XLSX đạt, không coi Sheets hoàn thành.
- [ ] T15: Sheets settings credential write-only, Save/Test/Disconnect và header/schema errors; test ghi thử là thao tác riêng có phạm vi rõ, không tự ghi bảng thật khi mở form.
- [ ] Checkbox chọn trang hiện tại bằng IDs; đổi query/page/pageSize clear selection. Dialog phân biệt selected IDs với toàn bộ filtered result, ghi tên bảng/tab và count đúng.
- [ ] Một submit/request key → snapshot job; đóng dialog không hủy, refresh vẫn theo dõi job. Shared progress/result, link bảng, reconnect permission guidance; không browser append trực tiếp.
- [ ] Test timeout append/remote already wrote, repeat export/update theo mã, moved rows, 403/429 và hai jobs cùng connection; SQL order không bị rollback/đổi state khi Sheets lỗi.
- [ ] Playwright mock/test connection → selected/filtered exports → progress/success/failure → notification/job reopen; chụp `UI08-sheets-dialog.png`, `UI08-export-job.png`, `UI08-sheets-failure.png`.
- [ ] Chạy T14/T15 tests + build; đóng UI08 khi UI-AC-20–22/23 đạt. Ghi live-write chưa kiểm chứng nếu mới dùng HTTP fake, không gộp thành nghiệm thu Google thật.

## 11. UI09 — Nghiệm thu thiết kế và hành vi đã tích hợp

**Files:** cập nhật E2E selectors/flows và `docs/.sdd/evidence/YYYY-MM-DD-UI09.md`, parent T16 evidence/runbook. Không sửa prototype gốc để che việc UI không giống.

**Consumes:** UI01–UI08 và T16 environment. **Produces:** ma trận UI-AC-01–33 và AI-01–18 có evidence/path, trạng thái app thật và giới hạn live rõ ràng.

- [ ] Đối chiếu từng row bảng scope mục 3 UI spec với màn thật: giữ/adapt/remove đã đúng; không còn nút giả hoặc feature vận chuyển/toa thuốc ngoài phạm vi.
- [ ] Chạy focused regression còn rủi ro và gate T16 theo parent plan; không lặp full suite sau mọi chỉnh spacing nếu không có regression cụ thể.
- [ ] Playwright ở 1440×900/1280×800/390×844, Admin/Sale, loading/empty/error/offline/conflict; keyboard/focus/IME, scroll, copy/QR, download và realtime catch-up.
- [ ] So sánh visual với ảnh local: brand, palette, mật độ, panel hierarchy, table/cards/composer. Những khác biệt scope có trong bảng là chủ ý, không thêm UI để đạt pixel giống ảnh gốc.
- [ ] Screenshot app thật cho từng màn/state; không dùng screenshot Stitch làm bằng chứng đã implement. Giữ ảnh không secret/PII thật trong evidence, raw tool snapshots ở chỗ tạm.
- [ ] Cập nhật ledger từng UI task, map UI-AC với ảnh/test/lệnh/exit code, ghi phần chưa kiểm chứng live. Không auto-commit/push/deploy.
- [ ] Chỉ đóng UI09 khi toàn bộ tiêu chí trong phạm vi đạt; nếu thiếu provider/live acceptance thì tách local UI verified với N6 còn mở theo T16.

## 12. Lệnh kiểm chứng và evidence

Chạy từ worktree đang triển khai. Lệnh tham khảo dưới đây không tự là bằng chứng đã chạy; xem evidence theo task. UI01 có lệnh/kết quả riêng trong evidence UI01.

```powershell
# Working directory: src/pharmachat-web
npm run build
```

```powershell
# Working directory: repository/worktree root; dev API/Vite và tài khoản test tách biệt đã sẵn sàng
dotnet test tests/PharmaChat.E2E.Tests/PharmaChat.E2E.Tests.csproj --filter "FullyQualifiedName~InboxModeTests"
dotnet test tests/PharmaChat.E2E.Tests/PharmaChat.E2E.Tests.csproj --filter "FullyQualifiedName~OrderManagementTests"
dotnet test tests/PharmaChat.IntegrationTests/PharmaChat.IntegrationTests.csproj --filter "FullyQualifiedName~OrderReportingTests"
```

Chọn filter theo task; Docker phải chạy cho SQL/Qdrant gates. `PHARMACHAT_E2E_PASSWORD` là credential test từ môi trường, không paste vào tài liệu. Nếu chưa có suite/file mới thì tạo ở task nêu trên; không báo PASS vì filter match0 tests. Playwright MCP vẫn bắt buộc theo AGENTS ngay cả khi automated E2E đã pass.

Mỗi evidence ghi: checkout/branch, file thay đổi, requirement IDs, API/fixture thật hay fake, thao tác UI, lệnh + exit code + số tests, screenshot links, phần chưa làm và task kế tiếp. Sau khi sửa tài liệu, xác minh relative links/assets và hai bộ SDD root/worktree đồng bộ; không rerun tests app chỉ để nghiệm thu prose.

## 13. Ledger tiếp tục phiên sau

- [x] UI01 — shell/token/logo/navigation; [evidence 2026-10-28 — tham chiếu sau cleanup](../CURRENT-STATE.md)
- [x] UI02 — Inbox/mode/realtime; [evidence T05/UI02 — tham chiếu sau cleanup](../CURRENT-STATE.md)
- [x] UI03-A — env runtime status read-only cùng T06.1
- [x] UI03-B — embedding generation/shared job cùng T06.3; [evidence — tham chiếu sau cleanup](../CURRENT-STATE.md)
- [x] UI03-C — Dashboard chi phí AI/history USD cùng T06.4–5
- [x] UI04 — KB workspace/version/diff; [evidence B01/T08-D — tham chiếu sau cleanup](../CURRENT-STATE.md)
- [ ] UI05 — cart/bank/payment messages
- [ ] UI06 — Orders/detail/report/Dashboard
- [ ] UI07 — learning/settings/full Markdown
- [ ] UI08 — XLSX/Sheets/export progress
- [ ] UI09 — integrated visual/behavior acceptance

**B02/T09 đã hoàn thành gate local fixture ngày18/11/2026; T09-A/B/C đã đóng.** [Evidence B02 — tham chiếu sau cleanup](../CURRENT-STATE.md); [review tích hợp — tham chiếu sau cleanup](../CURRENT-STATE.md). Cart/facts SQL, structured Agent/gRPC actions, receipt replay, current-source revalidation, server quote đã gửi và consent đến sau đã được kiểm chứng. **Master18/47child đạt,29child còn mở.** T01–T09/UI01–UI04 đã đạt; **UI05, T10/T11/N4 và live acceptance vẫn mở.** Kế tiếp B03 (T10-A → B → C → D), chỉ thực thi khi được yêu cầu. Thực thi theo batch plan17/11 với một code writer và reviewer độc lập. Application vẫn tại `.worktrees/t01` với local changes được giữ nguyên; root main chưa tích hợp app. SQL/Qdrant/API/Agent thật trong fixture disposable; LLM/embedding/Meta giả có kiểm soát. Không commit/push/merge/deploy hoặc thay stack người dùng. Mẫu KB và provider thực tế còn thuộc gate pilot/live; B03 phải revalidate trong transaction tạo order.
