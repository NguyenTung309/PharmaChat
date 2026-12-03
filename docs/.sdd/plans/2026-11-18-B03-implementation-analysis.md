# B03 — Phân tích triển khai T10-A → T10-B → T10-C → T10-D

> Cleanup19/11/2026: xem [trạng thái và quy tắc kiểm chứng](../CURRENT-STATE.md). PASS/count cũ là lịch sử; tests/evidence/prototype cũ đã xóa. Các ca/lệnh kiểm thử trong plan là yêu cầu cần tạo lại khi triển khai. Vị trí lưu screenshot/log/evidence theo AGENTS hiện hành, ưu tiên thư mục ngoài repo thay các đường dẫn evidence lịch sử bên dưới.

**Checkpoint18/11 sau phân tích:** T10-A đã được người dùng yêu cầu implement và đạt [local acceptance — tham chiếu sau cleanup](../CURRENT-STATE.md). Người dùng tự tích hợp VietQR sau; env chỉ reserved placeholders mặc định tắt. T10-B/C/D chưa triển khai; master19/47đạt,28mở, B03/T10/UI05 vẫn mở. Nội dung baseline18/47 và proposal bên dưới là snapshot trước execution, không phải trạng thái hiện hành.

> **For agentic workers:** tài liệu đề xuất triển khai theo yêu cầu phân tích18/11/2026, chưa phải authorization implement hoặc evidence hoàn thành B03. Khi người dùng yêu cầu implement, dùng `superpowers:subagent-driven-development`; một application/test writer trên dirty worktree, review và nghiệm thu từng child theo dependency. Không commit/push/merge/deploy.

**Goal:** từ cart và consent đã kiểm chứng của B02, tự tạo đúng một order, gửi bank text + VietQR từ cùng snapshot và ghi nhận lời khách báo trả cho đúng order một lần; hoàn tất T10/UI05 theo gate local fixture.

**Architecture:** mở rộng Agent → gRPC → fenced durable SQL commit → hai meta_send jobs → ChatChanged/NotificationsChanged → SQL projection. OrderService giữ business validation/snapshot, durable message path giữ message/job orchestration; network/provider ngoài SQL locks. LLM không quyết định bank, tiền, mã đơn hoặc trạng thái thanh toán.

**Tech Stack:** .NET8/EF Core/SQL Server, Qdrant, protobuf/gRPC, React/TypeScript/BigInt/TanStack Query, shared SignalR WebSocket, QRCoder và decoder test độc lập.

**Spec:** [completion §9–10](../specs/2026-10-28-pharmachat-completion-design.md), [UI §6.3/6.4/7.3/10](../specs/2026-10-28-pharmachat-ui-spec.md), [T10 child detail](2026-10-29-session-tasks-sales-orders.md#4-t10--ngân-hàng-order-snapshot-qr-và-lời-báo-trả), [batch/master](2026-11-17-batch-multi-agent-plan.md), [B02 handoff — tham chiếu sau cleanup](../CURRENT-STATE.md).

## 1. Baseline và ranh giới

- Checkout triển khai: `.worktrees/t01`, `feat/pharmachat-completion-t01`, HEAD42d09ba + preserved dirty baseline. Root main chưa tích hợp application. Không tạo worktree chỉ từ HEAD rồi coi là đủ source.
- B02/T09-A/B/C đã đạt18/11; master18/47 child đạt,29mở. B03 gồm đúng bốn child T10-A/B/C/D. Chưa child nào của B03 được đánh bắt đầu trong lượt phân tích này.
- Đích sau nghiệm thu cả B03: T10 và UI05 đóng; master dự kiến22/47 child đạt,25mở. T11/B04, Orders list/Dashboard đầy đủ, UI06 và N4 vẫn mở. Provider/Meta/KB thực và live acceptance thuộc T16-D/B10.
- Không manual-create/approve order, sửa amount sau tạo, bank verification/webhook, inventory reservation/deduction, shipping/refund, Excel/Sheets hoặc provider editor.
- Lượt này chỉ đọc source/spec và tra cứu tài liệu; chỉ thêm tài liệu phân tích này, không sửa application/tests/ledger, không tests/build/runtime/migration/provider calls.

## 2. Source hiện có và phần thiếu đã xác minh

| Vùng | Source hiện tại | Hệ quả B03 |
|---|---|---|
| Checkout precondition | `SalesActionProcessor.cs:13–14,87–90` trả CheckoutValidation transient, vẫn chỉ reply/receipt | Không có OrderService hoặc order được tạo; không dùng persisted checkout_checked làm quyền checkout |
| Commit | `DurableMessageService.cs:112–152` luôn tạo một generic outbound sau processor | New-order success phải thay nhánh này bằng đúng hai payment messages/jobs, tránh tin thứ ba hoặc lưu prose model |
| Fence | `DurableMessageService.cs:170–196` lock conversation → job, lease/fence/mode và transaction | Checkout/report Agent phải ở cùng transaction; không Save/commit độc lập trong OrderService |
| Facts | `CartService.cs:27–119,155–175` validate trước mutation, khóa cart/current SQL generation/source | Tái dùng current facts/fee/source/checked money, không làm resolver ngoài transaction |
| Receipt | `SalesActionProcessor.cs:38–48,115–118`, migration0019 | Preserve B payload hash và inert replay; không chuyển receipt validated cũ thành quyền tạo order |
| Sender | `MetaSendJobHandler.cs:24`, `MetaService.cs:408–446` chỉ gửi text | Cần image attachment và dùng chung sent/retry/failed/unknown classification |
| Queue | `SqlJobStore.cs:119–126` FIFO chặn earlier pending/retry_wait/running | Sequence chưa chứng minh text sent trước QR; dependency phải tính cả eligibility lẫn earlier-blocking predicate |
| Messages/UI | Message có ContentType/MetadataJson; DTO và ChatArea còn text | Thêm projection image/payment có type, không trả nguyên metadata; backend tạo QR, frontend chỉ đọc |
| Report | Enum/proto OrderCode có sẵn; processor:27 từ chối ReportPayment | Nhánh report riêng, không gắn quyền report vào revision cart đang thay đổi |
| Evidence/history | ChatService chỉ newest50; Agent history40 không giữ source IDs | Picker cần bounded pagination cho inbound cũ; source đã report phải đọc trực tiếp theo ID có authorize |
| Notifications | Tenant event-key unique/per-user reads có sẵn; chưa OrderId | Thêm typed nullable OrderId, tái dùng outbox/read model và route allowlist |
| Schema/dependencies | Migration mới nhất0020; Domain/Orders chỉ cart/receipt; chưa QR/ULID dependency | Forward migrations mới, QR renderer/decoder và PC-code generation phải được pin/verify trước dùng |

## 3. Phương án và các quyết định đề xuất

Giữ pipeline durable hiện có và chia bốn lát cắt theo child plan. Một pipeline sales mới sẽ lặp fences/outbox; chỉ bổ sung giao diện payment không đáp ứng SQL snapshot/concurrency. Hai hướng đó không phù hợp contract đã duyệt.

| Chủ đề | Đề xuất để implementer dùng |
|---|---|
| Migration | Dự kiến0021_bank_settings.sql tại A;0022_payment_delivery.sql tại B cho QR assets + nullable dependency;0023_orders_payments.sql tại C cho orders/items/events, receipt association và Notification.OrderId. Kiểm tra số thực khi bắt đầu; không dùng0011_* lịch sử hoặc sửa0018–0020 |
| Bank permission | GET/PUT policy staff: Admin và Sale cùng tenant. Admin thiết lập ban đầu là hướng dẫn vận hành, không Admin-only API. Không yêu cầu provider credentials |
| Bank validation | Bốn field bắt buộc; BIN6ASCII digits; account là string giữ0đầu, reject control/unsupported format; tên trim/bounded. Giới hạn account/amount/description phải chốt từ profile VietQR trước A/B, không dựa max của SQL/long |
| Bank persistence | Một row/tenant, PUT toàn bộ bốn field atomic; GET chưa cấu hình trả trạng thái rõ. Checkout đọc một committed row và giữ lock tới commit; thay bank không đổi order cũ |
| QR renderer | Payload TLV/CRC deterministic + PNG cross-platform. QRCoder PngByteQRCode; decoder khác QRCoder test-only, kiểm thêm parsed TLV/CRC/golden vector độc lập |
| Assets/Meta | Baseline đề xuất URL attachment theo official Meta sample: PNG bytes/checksum lưu SQL, route private có staff auth cho UI; public QR-only opaque route riêng chỉ cho ảnh đã chọn gửi. Không public KB/transcript/JSON order, không account/customer/credential trong URL. UI private fetch qua apiClient.download → blob URL → revoke |
| Vì sao chưa chọn multipart | Direct bytes tránh public route nhưng capability/request shape chưa xác minh được bằng primary docs trong lượt này; Meta doc trả429. Không tự khẳng định fixture multipart là live compatibility. Nếu chuyển hướng phải chốt trước B, không xây hai transports |
| Sender identity | Payment text và QR giữ SenderType=agent: takeover suppression và BeginDispatch hiện dựa giá trị này. Loại instruction/order là typed metadata riêng |
| Delivery dependency | QR DependsOnJobId trỏ đúng text job cùng tenant/conversation và sequence nhỏ hơn. Chỉ eligible khi text succeeded. Text failed/unknown → QR queued, reason prerequisite rõ,0attempts và không tự resend. Takeover suppress cả QR chưa dispatch |
| Tránh queue tắc | Earlier FIFO predicate phải bỏ qua dependency-blocked QR; unrelated later message vẫn chạy. Chỉ sửa logic payment dependency, không đổi thành chặn toàn bộ terminal jobs |
| Repeated QR | Sau basic tenant/inbound/mode check và legacy receipt barrier, resolve existing logical checkout trước citations/new-intent/cart refresh. Trả frozen order/instruction/delivery hiện có, không tạo order hoặc cặp jobs mới; unknown không được phát lại |
| Money/limits | Giữ integer checked và DTO strings/BigInt. Order total>0, fee có nguồn; giá trị không vừa profileQR hoặc payment text quá giới hạn Meta phải reject trước staging order, không truncate/round hoặc commit order không thể gửi |
| Report | Actual inbound canonical SQL + code thật hoặc đúng một eligible order tại thời điểm source. Không chọn newest, không lấy order đang mở trong modal làm bằng chứng. Tin trước order không được báo trả cho order đó |

### Hai prerequisite phải giải quyết trước phần QR

1. Spec yêu cầu `PC` + ULID, dài28ký tự, và transfer description đúng mã đơn. Phải đối chiếu giới hạn field của profile VietQR/NAPAS thực sự dùng, kể cả amount/account/nested TLV. Không tự cắt mã, chia mã sang field khác hoặc đổi format. Changelog Casso nói profile API hỗ trợ40ký tự, nhưng đó không chứng minh mọi encoder/profile/bank app đều nhận28. Nếu profile xác thực không chứa nguyên mã, cần đề xuất sửa contract rõ trước B; chưa kết luận mọi VietQR bị giới hạn25.
2. Chốt đúng một asset transport. URL attachment là phương án có primary sample đã thấy; public route chỉ ảnh QR được chủ động xuất và base URL server tin cậy, HTTPS cho live. Loopback base chỉ ở fixture. Live Graph fetch/attachment vẫn là gate T16-D, không gọi Meta thật để hoàn thành B03 local.

## 4. T10-A — bank settings thật

**Đầu ra:** `/settings?tab=bank`, authorized GET/PUT và persisted summary. Chưa amount/order/QR preview.

**Create:** migration0021; Domain/Orders/BankSettings.cs; Endpoints/BankSettingsEndpoints.cs; Endpoints/OrderDtos.cs; web/features/settings/BankSettings.tsx; integration Orders/CheckoutFlowTests.cs hoặc BankSettingsTests.cs.

**Modify:** AppDbContext, Program, SettingsPage, migration/auth tests. Không dùng banner “tất cả cấu hình chỉ đọc” cho tab bank; AI tabs vẫn read-only.

**Interface:** `GET/PUT /api/settings/bank`; request chỉ bankBin/bankName/accountNumber/accountName, không tenant/amount/order; response configured + authoritative fields. Tenant/actor từ claims. Domain/service validate trước ghi; không online account lookup.

- [ ] RED missing/format/Unicode digit/control, leading0, PUT invalid giữ bank valid; hai tenant/hai role; concurrent first PUT không tạo hai rows.
- [ ] Implement schema/DTO/auth/upsert atomic và form loading/save/error/summary/URL refresh; không sửa provider endpoints.
- [ ] GREEN focused bank/auth/provider-regression/migration; build phần ảnh hưởng; MCP Admin/Sale invalid→valid→reload→đổi AI tab,1440/1280/390 và screenshot `UI05-bank-settings.png`.
- [ ] Freeze child diff theo actual dirty baseline → Standards/Spec review → fix/rereview → evidence A; bàn giao bank contract/locking.

## 5. T10-B — VietQR, assets và delivery

**Đầu ra:** test-only server snapshot → bank text và PNG giải mã được; thread/copy/preview/delivery hoạt động. Chưa auto-order/public cart-write endpoint.

**Create:** migration0022; Infrastructure/Payments/VietQrBuilder.cs; API/Services/Orders/PaymentInstructionBuilder.cs; minimal tenant-owned PaymentImageAsset + authorized image endpoints; QR/PaymentDelivery tests.

**Modify:** Infrastructure.csproj; test csproj decoder; Message/BackgroundJob + DbContext nếu thêm dependency; MetaService, MetaSendJobHandler, SqlJobStore, OutboundPublisher, ChatService.ToMessageResponse, ChatDtos, web/types, ChatArea và test-only Graph bridge/runtime. Existing Graph classifier tests ở `OutboundQueueTests`, không bỏ sót vì child plan chỉ nêu MetaServiceTests.

**Interfaces:** giữ `BuildPayload(string bankBin,string account,long amountVnd,string orderCode)`; `PaymentInstructionBuilder.Build(immutable server snapshot)` trả text/payload/PNG/checksum cùng input, không reread current bank lúc retry. MessageResponse thêm typed image/payment projection optional; không expose raw MetadataJson. Một job/message, dedupe messageId.

- [ ] RED independent PNG decode+TLV/CRC,320000VND, account0đầu, nguyên code28 nếu profile hợp lệ; max/overflow/text length/invalid field reject trước mutation.
- [ ] RED text retry/failed/unknown không gửi QR sớm; queued QR không chặn unrelated later send; two workers; no extra image attempts khi chưa eligible.
- [ ] Implement bounded local renderer, SQL asset/checksum, Graph URL attachment với shared classifier và dependency riêng cho cặp payment. Không remote QR generator/frontend QR library.
- [ ] GREEN sender success/rejection/retry/timeout/malformed200→unknown; text sent+QR retry chỉ gửi lại QR cùng checksum; takeover trước dispatch, giữa text và QR, dispatch đã bắt đầu; asset cross-tenant404/public QR-only scope.
- [ ] MCP fixture API/SQL thật+Graph fake: copy/preview/Escape/focus, text sent/QR failed/unknown, reload/switch conversation/mobile; screenshot `T10-B-payment-delivery.png`. Review/evidence B trước C.

## 6. T10-C — atomic order và đúng một cặp instructions

**Create:** migration0023; Domain/Orders/{Order,OrderItem,OrderEvent}.cs; Services/Orders/OrderService.cs; totals/checkout SQL tests. Notification.OrderId nullable có thể được tạo ở migration này rồi D mới sử dụng; không thêm migration sửa script đã apply.

**Modify:** SalesActionProcessor, CartService chỉ phần validation seam cần thiết; DurableMessageService orchestration; AppDbContext, OrderDtos/ChatDtos/ChatService, web/types/CustomerMemoryPanel/ChatArea và fixtures. PC+ULID generation dùng dependency nhỏ đã verify hoặc implementation chuẩn có test vector, không thay format để né QR limit.

**Interface:** giữ `CheckoutAsync(Guid conversationId,long cartRevision,Guid sourceMessageId,CancellationToken ct)` → typed created/existing/validation/conflict result. Caller phải đang giữ fenced AI transaction; service không tự BeginTransaction/commit, không network. Receipt/order outcome gắn server IDs, không nhận model order code/amount. Không mount manual-create endpoint.

### Thứ tự và failure semantics bắt buộc

```text
LLM/RAG ngoài locks
→ existing conversation + job lease/fence/mode lock
→ validate inbound/scope + exact receipt replay barrier
→ existing logical checkout lookup/reuse (trước citations/intent/catalog refresh)
→ new checkout: current cart/source/fee + sent quote/echo/later inbound consent
→ current locked bank + checked total + code/QR/text representability
→ stage immutable order/items/event/audit
→ save text message để có sequence, rồi save QR message/asset
→ enqueue đúng text+QR jobs với explicit dependency
→ stage receipt gắn order + final effective reply, chat outbox
→ COMMIT một lần; workers mới được dispatch
```

`CheckoutValidation` chỉ được tiêu thụ trong chính transaction vừa validate; không query check_state rồi cấp quyền. OrderService phải kiểm current revision/source/sent-quote/source inbound/mode bằng dữ liệu server trong transaction đó. Tái dùng/extract phần kiểm hiện có thành internal helper khi cần; không resolver/transaction thứ hai và không validation outside lock.

Giữ conversation→job→cart/current-source lock order đã có; đọc bank bằng khóa tới commit, không tạo đường bank-update giữ bank rồi gọi ngược conversation/source. Report path khóa conversation trước order. Current source publish/restore/reindex race tests của C tiếp tục là authority cho phần dùng lại.

Order unique `(tenant,conversation,checkout_cart_revision)` và code unique tenant; source/action association FK tenant-safe. Snapshot customer/items/source module/version/generation/chunk/content+row hashes/quoted stock/time, fee policy/source/subtotal/fee/discount/total/VND, bank và transfer description bất biến. Thay KB/bank sau đó không sửa order/ảnh/text cũ. Không đổi cart check_state thành enum “ordered” ngoài CHECK constraint0020; order context là projection riêng.

Legacy receipt `validated` của B02 replay phải inert, không backfill order; khách cần một inbound mới hợp lệ. Với action mới, không stage/commit receipt validated rồi mới phát hiện bank/QR fail. Validate representability trước staging; lỗi sau order/text/asset staging phải rollback toàn ambient transaction. Không catch lỗi rồi commit câu chờ cùng graph order/messages còn tracked.

DurableMessageService hiện luôn tạo generic text: new-order outcome phải chọn branch hai messages, bỏ generic third reply. Server-rendered order acknowledgment/instructions được phép sau business success; không tắt shared no-action false-success guard F-01.

- [ ] RED same inbound/two workers/receipt conflict/legacy validated replay; repeated gửiQR sau KB/bank thay → cùng order/cặp jobs/snapshot, không bị citations stale chặn.
- [ ] RED incomplete/ambiguous/stale consent/cart/mode, unknown fee/stock, missing bank, overflow/QR/text-limit →0order.320000fixture đúng.
- [ ] RED failure sau order, sau text trước QR, sau job đầu → rollback order/items/event/receipt/messages/jobs; retry tạo đúng một bộ.
- [ ] GREEN current source activation races, snapshot bank/KB immutability, two-job sequencing/dependency; migration0020→A/B→C và rerun runner.
- [ ] MCP full Agent/gRPC/webhook/SQL/fake Meta: collect→quote sent→later consent→auto-order→text+QR→repeatQR→reload; source-price change cần reconsent. C profile có code/total/status thật; chỉ D mount route rồi mới bật Mở đơn hàng. Screenshot `UI05-payment-text-qr.png`; review/evidence C.

## 7. T10-D — lời khách báo trả và minimal detail/report route

**Create:** OrderEndpoints.cs; web/orders/{OrderDetail,OrderPaymentReportDialog}.tsx; lib/ordersApi.ts; E2E/Orders/OrderPaymentReportTests.cs.

**Modify:** OrderService/OrderDtos/entities/events từ C; SalesActionProcessor/strict parser/prompt và native gRPC mapping tests; Notification/Service/Endpoints/Panel; Program/App/AppHeader; authorized inbound evidence pagination; profile/thread references và realtime invalidation. Không mặc định thêm proto/order-context nếu existing kind/code đủ; nếu optional revision semantics đổi phải kiểm native roundtrip.

**Interfaces:** `ReportPaymentAsync(Guid orderId,Guid sourceMessageId,Guid? actorId,CancellationToken ct)` và `GET /api/orders/{id}`, `POST /api/orders/{id}/report-payment`. POST body sourceMessageId và expectedModeRevision theo mode-fence contract; tenant/actor/time/amount do server lấy. Bounded evidence endpoint theo order→conversation với cursor, ví dụ `GET /api/orders/{id}/payment-evidence?beforeSequence=...&pageSize=25`, cap100; chỉ source candidates đã authorize, không transcript vô hạn.

Agent dùng ambient transaction sau fence; staff endpoint dùng execution strategy + transaction, lock conversation rồi order, kiểm human mode/expected mode revision trong lock. Cùng report core không Save/commit/publish độc lập. ReportPayment tách khỏi cart mutation/revision authority, vẫn strict fields/source context và không nhận model payment truth.

Validation actual SQL inbound/customer, đúng tenant/conversation, source đến sau order; code trong actual text phải khớp target; không code chỉ khi đúng một eligible awaiting order tại source. Chưa/sẽ/câu hỏi/điều kiện/trích dẫn/mâu thuẫn/many orders/code khác →không chuyển. Modal chọn order không vượt các kiểm tra này. Dùng inbound sequence/association và server creation facts, không chỉ timestamp khách cung cấp.

Atomic transition `awaiting_payment→customer_reported_paid` + original source/actor/reported_at + unique event + notification key theo order + ChatEvent. Duplicate giữ source/time/actor đầu tiên, không thêm event/notification. Notification title “Có đơn hàng khách báo đã thanh toán”, typed OrderId, không arbitrary href. Có câu “Chưa xác minh giao dịch ngân hàng”; không bank_verified.

- [ ] RED source outbound/system/foreign/old, ambiguous/multiple/order mismatch, stale Agent/human-mode race; cart đã đổi vẫn không lấy cart làm payment authority.
- [ ] RED concurrent Agent+staff/two staff, replay và injected failure →một transition/event/notification hoặc rollback toàn bộ.
- [ ] Implement minimal `/orders/:id` với code/amount/status/disclaimer/source/delivery/report + conversation link; T11-B mở rộng cùng route/DTO/modal. Không Orders list/sidebar link chưa có target hoặc Dashboard.
- [ ] Evidence cũ ngoài newest50 vẫn lấy/chọn được qua cursor; reported source hiển thị bằng direct authorized ID. Dialog giữ selection khi lỗi, reset khi đổi order;409 refresh mode/order; Escape/focus restore.
- [ ] Shared ChatChanged theo conversation invalidates order detail; NotificationsChanged/reconnect/focus/manual refetch, không polling/Long Polling hoặc thêm connection.
- [ ] GREEN SQL/auth/gRPC/UI; MCP human takeover→order→source→report→duplicate/refresh→notification→đúng order/conversation, hai roles/ba viewport. Ảnh `T10-D-payment-report.png`, `T10-D-paid-notification.png`. Review/evidence D; T10/UI05 chỉ đóng sau full gate.

## 8. Điều phối và verification budget

Tối đa4slots: controller, một writer, reviewer hoặc read-only preparer, một support slot khi độc lập. A→B→C→D là execution dependency; không chia bốn writers cùng sửa Program/DbContext/processor/types/fixtures. Child sau có thể chuẩn bị read-only, chỉ được ghi sau child trước accepted và owned runtime đã nhả build locks.

Mỗi child: snapshot actual dirty baseline/hash → meaningful RED → GREEN focused tests/build → freeze → native/MCP/screenshot opened → independent Standards/Spec review → scoped fix/rereview → durable artifacts/evidence → master update. Có thể review source song song controller native khi freeze; không hai runtime owners.

Planned filters, phải xác minh tên/matched counts khi chạy:

- A: BankSettings/CheckoutFlow + AuthorizationApi/ProviderConfig + MigrationUpgrade.
- B: VietQr/OutboundQueue + PaymentDelivery/DurableMessageFlow/Takeover; independent decoder test-only.
- C: OrderTotals/VietQr + CheckoutFlow/PaymentDelivery/SalesAction/source activation/Takeover; meaningful SQL failures/rollback, không InMemory thay concurrency.
- D: payment claim/parser/native SalesGrpc + CheckoutFlow/NotificationApi/Takeover + OrderPaymentReport E2E.
- Build solution/Runtime sau shared source/proto/schema changes, frontend sau UI changes; fixture selfcheck sau fake Graph/asset changes. Không full/repeated suites mặc định nếu relevant checks đã đạt và hashes không đổi; review/risk mới quyết định mở rộng.
- Final whole-B03 review đúng batch delta, không toàn dirty HEAD; nếu có findings, một complete fix wave + scoped rereview. Final native full flow, source/manifest hashes/links/canonical-doc integrity/child counts và owned runtime cleanup.

Không hứa tổng số tests hoặc thời gian trước implementation. Test planned ≠ Passed. Artifacts giữ RED lẫn GREEN, pre/post-fix attribution, actual commands/exit/counters, source/fix diffs, screenshots và cleanup; không credentials/raw auth logs.

## 9. Tra cứu ngoài repo và giới hạn hiện tại

- [QRCoder NuGet](https://www.nuget.org/packages/QRCoder/) hiển thị1.8.1 ở lần tra cứu18/11; [renderer docs](https://github.com/Shane32/QRCoder/wiki/Advanced-usage---QR-Code-renderers) mô tả PngByteQRCode cross-platform. Đây là ứng viên, chưa restore/build/pin hoặc kiểm decoder trong project.
- [Meta-owned Messenger sample](https://github.com/fbsamples/messenger-platform-samples/blob/main/postman/messenger-platform-api.postman_collection.json) và [Meta Postman documentation](https://www.postman.com/meta/messenger-platform-api/documentation/iyp204x/messenger-platform-api) có image URL attachment. Direct attachment-upload docs trả429; chưa xác minh multipart để chọn làm baseline, chưa gọi Graph live.
- [Casso changelog](https://www.vietqr.io/changelog) nêu API hỗ trợ40ký tự từ v1.1; đây là vendor profile, không thay tài liệu NAPAS hoặc chứng minh bank-app compatibility. NAPAS technical PDF tìm thấy qua search nhưng URL hiện404/502, chưa đọc được primary field-limit table; account/amount/description bounds và code28 cần preflight resolution. Không dựa blog/encoder bên thứ ba để tự cắt mã.

Kết luận phân tích: scope/business flow đã rõ, phần source integration có thể triển khai theo bốn child; QR profile/field limits và transport phải khóa trước B. Chưa implement B03, chưa chạy test/build/MCP hoặc đổi status; không có evidence mới về bank/provider thực tế.
