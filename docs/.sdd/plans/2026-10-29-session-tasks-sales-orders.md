# Sales và Orders — kế hoạch task theo phiên T09–T11/UI05–UI06

> Cleanup19/11/2026: xem [trạng thái và quy tắc kiểm chứng](../CURRENT-STATE.md). PASS/count cũ là lịch sử; tests/evidence/prototype cũ đã xóa. Các ca/lệnh kiểm thử trong plan là yêu cầu cần tạo lại khi triển khai. Vị trí lưu screenshot/log/evidence theo AGENTS hiện hành, ưu tiên thư mục ngoài repo thay các đường dẫn evidence lịch sử bên dưới.

**B02/T09 đã hoàn thành gate local fixture ngày18/11/2026; T09-A/B/C đã đóng.** [Evidence B02 — tham chiếu sau cleanup](../CURRENT-STATE.md); [review tích hợp — tham chiếu sau cleanup](../CURRENT-STATE.md). Cart/facts SQL, structured Agent/gRPC actions, receipt replay, current-source revalidation, server quote đã gửi và consent đến sau đã được kiểm chứng. **Master18/47child đạt,29child còn mở.** T01–T09/UI01–UI04 đã đạt; **UI05, T10/T11/N4 và live acceptance vẫn mở.** Kế tiếp B03 (T10-A → B → C → D), chỉ thực thi khi được yêu cầu. Thực thi theo batch plan17/11 với một code writer và reviewer độc lập. Application vẫn tại `.worktrees/t01` với local changes được giữ nguyên; root main chưa tích hợp app. SQL/Qdrant/API/Agent thật trong fixture disposable; LLM/embedding/Meta giả có kiểm soát. Không commit/push/merge/deploy hoặc thay stack người dùng. Mẫu KB và provider thực tế còn thuộc gate pilot/live; B03 phải revalidate trong transaction tạo order.

> **For agentic workers:** khi triển khai, dùng `superpowers:subagent-driven-development` hoặc `superpowers:executing-plans` theo cách thực thi người dùng đã chọn. Phương thức hiện hành theo [batch + multi-agent17/11](2026-11-17-batch-multi-agent-plan.md): thực hiện các child trong batch được ủy quyền, chuyển child sau khi evidence/gate hiện tại đạt.

**Goal:** Chia T09–T11 thành 11 lát cắt có thể review, từ facts/cart trong Inbox tới tự tạo một đơn, text/QR, lời khách báo thanh toán và Orders/Dashboard thật.

**Architecture:** API/SQL giữ cart, tiền, bank snapshot, order state, idempotency và jobs. Agent chỉ đề xuất action có schema dựa trên RAG đã xác thực; React hiển thị snapshot, gọi API và đọc lại SQL sau event. UI05/UI06 được làm cùng lát cắt nghiệp vụ sử dụng chúng.

**Tech Stack:** .NET 8, EF Core/SQL Server, gRPC, Qdrant, React 19/TypeScript/Vite/TanStack Query, xUnit và Playwright MCP; QRCoder/decoder độc lập theo T10 của plan cha.

**Spec:** [Completion design](../specs/2026-10-28-pharmachat-completion-design.md), mục 9–11 và 13–15; [completion plan](2026-10-28-pharmachat-completion-plan.md), T09–T11; [UI spec](../specs/2026-10-28-pharmachat-ui-spec.md), mục 6.3–8, 10, 12 và UI-AC-10–15/23/24; [UI plan](2026-10-28-pharmachat-ui-plan.md), UI05–UI06. Plan này phân rã phạm vi đã duyệt, không thay contract cha.

## 1. Mở phiên và ràng buộc chung

- Đọc `AGENTS.md` và `docs/.sdd/README.md`; chạy `git worktree list`, `git status --short`. Snapshot lập kế hoạch29/10: code mới ở `.worktrees/t01`, branch `feat/pharmachat-completion-t01`, root `main` chưa tích hợp; phải xác minh lại trước sửa. Giữ local changes.
- Các path code bên dưới tính từ checkout triển khai. File đánh dấu **mới** chưa có trong code đang đối chiếu; nếu task trước đã tạo thì sửa tiếp, giữ một contract chung. `0018_conversation_carts.sql` và `0011_orders_payments.sql` là tên theo plan cha; T10-A tách bank vào `0011_bank_settings.sql` để mỗi task có migration độc lập, T10-C tạo script order riêng. Kiểm tra ledger/thứ tự runner trước thêm, giữ lịch sử và không sửa migration đã áp dụng.
- T06.1–3/UI03-A/B đã có evidence; T06.4–5 và T07–T08 có plan con riêng. T09 dùng gate active facts/generation của T06.3 và gate workspace/retained source history của **T08**; không đóng T08 bằng việc đã có dữ liệu fixture.
- Giá/tồn/sản phẩm lấy qua RAG, rồi server nạp lại đúng source row/version/generation để kiểm chứng. Freeform không parse rõ, source mâu thuẫn hoặc unavailable → lời chờ theo persona + thông báo staff. Không dùng giá, tiền, tenant hay ngân hàng do LLM/khách đưa làm authority.
- Cart là dữ liệu tư vấn SQL có revision, chưa là order. Quantity nguyên dương, cộng dồn SKU không vượt tồn công bố; không trừ/giữ chỗ tồn KB. Checkout revalidate facts active và ý định của khách; giá/đơn vị/sản phẩm/điều kiện phí đổi cần khách đồng ý lại.
- AI/human và ModeRevision được kiểm tra trong transaction commit và dispatch theo T05. Human mode không chạy sales action/checkout từ Agent; tiếp quản giữa turn phải chặn kết quả cũ. Không thêm create/edit/approve order, shipping, stock deduction hoặc payment provider.
- Hai payment states duy nhất: `awaiting_payment` / `customer_reported_paid`. Copy dùng “Chờ khách thanh toán” / “Khách báo đã thanh toán” và “Chưa xác minh giao dịch ngân hàng”. Lời khách báo trả không chứng minh tiền đã vào ngân hàng.
- Order/bank/item/source/customer snapshot bất biến. Server sinh mã `PC` + ULID và tính tiền VND nguyên, >0, kiểm tra overflow. Một logical checkout chỉ có một order; text và QR cùng snapshot, hai delivery states/jobs riêng và có thứ tự. `delivery_unknown` không tự gửi lại.
- Tenant isolation áp dụng SQL, RAG evidence, asset, conversation, source message, order, notification và metrics. GET/detail/source links phải authorize lại; không public KB/transcript hoặc đưa PII vào URL QR.
- Tái dùng shell, dialog focus, shared SignalR WebSocket và jobs T03–T05; không polling dữ liệu trình duyệt, không connection riêng mỗi widget, không fallback Long Polling. Event chỉ invalidation; refetch SQL sau commit/open/reconnect/focus/manual refresh.
- UI08 thuộc T14–T15. T11 chuẩn hóa filter/type dùng chung nhưng chưa bật Excel/Sheets/selection như một chức năng đã hoàn thành; chỉ hiện export status có thật, hoặc trạng thái chưa có export. Không CTA giả.
- Snapshot lập kế hoạch29/10: mọi task con ở đây khi đó **chưa triển khai**. Hiện T09-A/B/C đã đạt; T10/T11 còn mở. Mỗi task tạo evidence `docs/.sdd/evidence/<ngày>-<ID>.md` ghi diff, lệnh/kết quả, ảnh, môi trường thật/fake và giới hạn. Không đánh dấu parent hoàn thành khi chỉ viết plan.
- Khi thực thi: dùng server frontend3000/API proxy5000 đang có; Playwright MCP headless phải mở trang, thao tác và chụp ít nhất một screenshot của lát cắt. Nếu MCP không có, dùng `npx playwright test` khi đã có test files; thiếu môi trường thì ghi blocked gate, không claim PASS. Không đọc/ghi `.env`, commit/push/deploy, gửi Meta thật hoặc ghi Sheets thật trong các task này.

## 2. Contract kế thừa và thứ tự

Không chốt thêm endpoint/signature khác với plan cha. Schema DTO C#/TS chưa có được định nghĩa một lần ở task tạo ra nó, sau đó các task sau mở rộng có kiểm soát; không `any`, mock shape hay cast né type check.

| Contract cha | Nơi tạo/chốt | Nơi dùng tiếp |
|---|---|---|
| `ProductFactValidator.ParseRow(string sourceRow)` → `ProductFact(ProductCode,Name,Unit,PriceVnd,StockQuantity)`; source row phải đi kèm evidence hợp lệ | T09-A | T09-B/C, T10-C |
| `SalesActionKind`: UpdateCart/RequestCheckout/ReportPayment/Escalate; product/quantity/customer/source message/evidence/order code; không price/bank/tenant authority | T09-B | T09-C, T10-C/D |
| `OrderService.CheckoutAsync(Guid conversationId, long cartRevision, Guid sourceMessageId, CancellationToken ct)` → order hoặc validation/conflict | T10-C | Agent RequestCheckout; không HTTP manual-create |
| `VietQrBuilder.BuildPayload(string bankBin, string account, long amountVnd, string orderCode)` → payload EMV/VietQR | T10-B | T10-C, immutable instruction/rendering |
| `ReportPaymentAsync(Guid orderId, Guid sourceMessageId, Guid? actorId, CancellationToken ct)` → chuyển state một lần khi evidence hợp lệ | T10-D | Agent report và `POST /api/orders/{id}/report-payment` |
| `GET/PUT /api/settings/bank`; `GET /api/orders`, `GET /api/orders/{id}`; `GET /api/dashboard/orders` | T10-A, T10-D, T11-A/C | Settings/Inbox/Orders/Dashboard |
| Orders query `q/status/from/to/page/pageSize`; `from/to` ISO UTC `[start,end)`, pageSize10/25/50/100; `OrderExportFilter = Omit<OrdersQuery,'page'|'pageSize'>` | T11-A | T11-B/C/D và UI08 sau này |

`OrderPaymentStatus`, `OrdersQuery`, `OrderExportFilter` theo đúng TypeScript contract trong UI plan UI06, export chung từ `src/pharmachat-web/src/lib/ordersApi.ts`. List trả `items/total/page/pageSize` và counts/value theo `q/from/to` **trước** status; table total sau status. Dashboard chỉ nhận from/to, không nhận ngầm search của Orders.

| Thứ tự | Task con | Dependency | Phần UI cùng task |
|---|---|---|---|
| 1 | T09-A | T05, T06.3, gate T08 | UI05 cart/facts projection trong profile |
| 2 | T09-B | T09-A | UI05 dữ liệu nhận hàng/cart sau hội thoại |
| 3 | T09-C | T09-B | UI05 thiếu facts/đổi giá/chờ xác nhận |
| 4 | T10-A | T05, UI03 settings shell | UI05 bank form + summary |
| 5 | T10-B | T10-A, T04/T05 | UI05 image/preview/copy/delivery |
| 6 | T10-C | T09-C, T10-A/B | UI05 tự checkout/order context |
| 7 | T10-D | T10-C | UI06 detail tối thiểu + report dialog |
| 8 | T11-A | T10-C/D, UI01 | UI06 query/filter/cards/list |
| 9 | T11-B | T11-A, T10-D | UI06 detail đủ8khối, sources/back/navigation |
| 10 | T11-C | T11-A/B | UI06 Dashboard/date/drill-down |
| 11 | T11-D | T11-A/B/C | UI06 cập nhật sau commit/reconnect và acceptance đa route |

T10-A/B có thể chuẩn bị trước khi T09-C đóng; luồng tự checkout chỉ bật khi toàn bộ dependencies của T10-C đạt gate.

## 3. T09 — Cart, schema actions và facts từ RAG

### T09-A — Facts có thể kiểm chứng và cart snapshot trong profile

**Dependency:** T05; T06.3 active-only/generation; gate T08 về active version/source history. **Deliverable:** server parse facts chuẩn và lưu cart có revision, conversation detail hiển thị cart read-only với nguồn và trường còn thiếu; chưa có order.

**Files:**

- **Mới:** `deploy/migrations/0018_conversation_carts.sql`; `src/shared/PharmaChat.Domain/Orders/ConversationCart.cs`; `src/api/PharmaChat.Api/Services/Sales/ProductFactValidator.cs`; `src/api/PharmaChat.Api/Services/Sales/CartService.cs`; `tests/PharmaChat.Api.Tests/Orders/ProductFactValidatorTests.cs`; `tests/PharmaChat.IntegrationTests/Orders/SalesActionTests.cs`.
- **Sửa có sẵn:** `src/api/PharmaChat.Api/Persistence/AppDbContext.cs`; `src/api/PharmaChat.Api/Services/ChatService.cs`; `src/api/PharmaChat.Api/Endpoints/ChatDtos.cs`; `src/pharmachat-web/src/lib/types.ts`; `src/pharmachat-web/src/features/inbox/CustomerMemoryPanel.tsx`.

**Consumes:** `RagChunk` metadata đã có tenant/generation/chunk index từ T06.3 và SQL active-source snapshot của T08. **Produces:** `ParseRow`/`ProductFact` của cha; cart customer fields/product refs/quantities/source versions/revision SQL và authorized projection trong conversation detail. T09-B phải dùng projection này, không thêm một cart store frontend.

- [x] Viết RED cho bảng header chuẩn `product_code | name | unit | price_vnd | stock_quantity`: SP01 giá150000/tồn10, quantity2 →300000; quantity11, stock thiếu, SKU trùng/mâu thuẫn, quantity<=0, giá không nguyên/overflow và evidence khác tenant/inactive/generation sai → từ chối facts checkout. Parse đúng row trong bảng có header, không lấy số đầu tiên của snippet.
- [x] Tạo migration/entity/cart persistence và validator; load SQL source bằng evidence thuộc kết quả RAG hiện hành, đối chiếu tenant/version/chunk/checksum/generation. Cart lưu revision và snapshot đủ để tái kiểm chứng, không mặc định stock hay tự gọi đó là đơn.
- [x] Đưa authorized cart projection vào conversation detail; profile có “Thông tin nhận hàng”, “Giỏ đang tư vấn”, `Chưa cung cấp`/trường thiếu, quantities và nguồn đã kiểm chứng. Dữ liệu thiếu hoặc lỗi tải có trạng thái rõ; không có nút tạo/duyệt/sửa amount.
- [x] GREEN bằng filters bên dưới; Playwright mở Inbox của fixture SQL cart thật, mở profile, xem SP01/quantity/source và đổi sang hội thoại không có cart; chụp `T09-A-cart-facts.png`. Fixture chỉ ở test harness, không seed/mock production.

**Tests:** `dotnet test tests/PharmaChat.Api.Tests/PharmaChat.Api.Tests.csproj --filter "FullyQualifiedName~ProductFactValidatorTests"`; integration project với `--filter "FullyQualifiedName~SalesActionTests"` cho cart persistence/tenant/source. Build frontend sau thay types/profile.

**Done gate:** fixture hợp lệ tính từ source server; mọi fixture thiếu/mâu thuẫn/khác scope không sinh checkout fact; reload profile còn cart/revision đúng, hội thoại khác không lộ dữ liệu; tests và ảnh đạt. Chưa đóng T09 hoặc UI05.

### T09-B — Structured actions thu thập cart qua Agent → API

**Dependency:** T09-A. **Deliverable:** hội thoại test thu thập đúng tên/SĐT/địa chỉ và sản phẩm/số lượng vào SQL, profile cập nhật từ snapshot thật.

**Files:**

- **Mới:** `src/agents/PharmaChat.Agents.Core/Chat/SalesAction.cs`; `src/api/PharmaChat.Api/Services/Sales/SalesActionProcessor.cs`.
- **Sửa có sẵn:** `src/agents/PharmaChat.Agents.Core/Chat/ChatAgent.cs`, `ChatAgentRequest.cs`, `ChatAgentReply.cs`; `proto/agent.proto`; `src/api/PharmaChat.Api/Services/AgentGrpcClient.cs`; `src/agents/PharmaChat.AgentService/Services/ChatAgentGrpcService.cs`; `src/api/PharmaChat.Api/Services/Jobs/AgentTurnJobHandler.cs`; `src/api/PharmaChat.Api/Services/DurableMessageService.cs`; `src/api/PharmaChat.Api/Program.cs`.
- **Sửa sau T09-A:** `CartService.cs`, `SalesActionTests.cs`, `CustomerMemoryPanel.tsx` tại các path task trước; **sửa tests có sẵn:** `tests/PharmaChat.Api.Tests/Chat/ChatAgentTests.cs`.

**Consumes:** validator/cart/projection T09-A; `ChatAgentRequest` đã có TenantId/ConversationId/MessageId/JobId/AttemptNumber; CommitAgent SQL fence T05. **Produces:** `SalesActionKind`/schema cha, gRPC mapping khứ hồi không mất evidence, action/source-message idempotency và cart revision cập nhật trong fenced commit. RequestCheckout/ReportPayment được nhận diện nhưng chưa tạo order/payment state.

- [x] RED cho JSON/schema malformed, field authority price/bank/tenant chèn từ prompt, evidence giả, action/source-message replay và transport round-trip; cùng action chỉ tăng cart revision một lần. Giữ `Escalate`/BlockReason hiện có, không tạo field escalation trùng.
- [x] Dùng structured parser/schema tại LLM boundary và map enum/customer/product/source refs qua proto/adapters hai chiều; API lấy tenant/conversation/source message từ context đã authorize. Malformed action chỉ fallback/escalation, không mutation.
- [x] Tích hợp processor vào durable Agent commit, tái dùng conversation/job fence thay vì SaveChanges rời transaction. Thu thập từng dữ kiện, giữ thông tin đã biết từ SQL/history, không hỏi lại máy móc; profile phản ánh server projection sau ChatChanged.
- [x] GREEN focused facts/action/ChatAgent và takeover regression; Playwright chạy hội thoại fake-provider qua API/SQL thật, bổ sung tên→SĐT→địa chỉ→quantity, đổi/reload hội thoại; chụp `T09-B-collected-checkout.png`.

**Tests:** API project `--filter "FullyQualifiedName~ProductFactValidatorTests|FullyQualifiedName~ChatAgentTests"`; integration `--filter "FullyQualifiedName~SalesActionTests|FullyQualifiedName~TakeoverTests"`; build solution để xác nhận proto/adapters nhất quán, build frontend nếu đổi panel.

**Done gate:** schema đi hết LLM/gRPC/worker không nhận authority ngoài server; duplicate chỉ một mutation; profile đúng dữ kiện SQL và không rò hội thoại. Không có mã đơn giả hoặc order trước T10-C.

### T09-C — RequestCheckout revalidate và chặn facts/turn cũ

**Dependency:** T09-B. **Deliverable:** yêu cầu thanh toán hoặc bị chặn có lý do nội bộ và câu chờ tự nhiên, hoặc trả kết quả validated sẵn cho CheckoutAsync T10-C; human mode chặn mọi Agent sales mutation.

**Files:**

- **Sửa sau T09-A/B:** `src/api/PharmaChat.Api/Services/Sales/{ProductFactValidator.cs,CartService.cs,SalesActionProcessor.cs}`; `src/agents/PharmaChat.Agents.Core/Chat/ChatAgent.cs`; `src/api/PharmaChat.Api/Services/{DurableMessageService.cs,NotificationService.cs}`; `src/api/PharmaChat.Api/Services/Jobs/AgentTurnJobHandler.cs`; `src/pharmachat-web/src/features/inbox/CustomerMemoryPanel.tsx`.
- **Sửa tests:** `tests/PharmaChat.IntegrationTests/Orders/SalesActionTests.cs`; `tests/PharmaChat.IntegrationTests/Chat/TakeoverTests.cs`; `tests/PharmaChat.Api.Tests/Chat/ChatAgentTests.cs`.

**Consumes:** schema/idempotency/cart revision T09-B, T06.3/T08 active snapshot và mode fence T05. **Produces:** RequestCheckout validated theo current cart/source/message và yêu cầu đồng ý lại khi facts đổi; source/action key giữ nguyên cho T10-C. Không thêm endpoint manual-checkout.

- [x] RED các race: publish/restore source sau tư vấn; giá/đơn vị/fees đổi; thiếu stock; Qdrant unavailable; cart revision cũ; khách chưa rõ ý định trả; block Agent rồi takeover trước thả kết quả. Không trường hợp nào được tạo checkout hợp lệ bằng facts/turn cũ.
- [x] Revalidate đúng active row/generation và cart trong SQL fence; giá/đơn vị/sản phẩm/điều kiện phí khác lời tư vấn → yêu cầu khách đồng ý lại với revision mới. Fee/discount chỉ dùng khi có nguồn; không đoán0 để vượt validation. Tổng quantity cùng SKU phải qua stock check.
- [x] Kết quả thiếu/mâu thuẫn/source unavailable giữ cart, đánh dấu cần staff kiểm tra và thông báo dedupe; customer text theo persona T05, không lộ reason kỹ thuật. Profile thể hiện missing/changed/pending từ server; human mode chỉ theo đường staff được đặc tả, không tự biến sửa cart thành manual-order.
- [x] GREEN tests/race; Playwright yêu cầu checkout khi đổi giá và thiếu stock, thấy câu hỏi đồng ý lại, Tiếp quản trong lúc Agent đang chạy rồi mở profile; chụp `T09-C-checkout-revalidation.png`.

**Tests:** integration `--filter "FullyQualifiedName~SalesActionTests|FullyQualifiedName~TakeoverTests"`; API `--filter "FullyQualifiedName~ProductFactValidatorTests|FullyQualifiedName~ChatAgentTests"`. Chạy với SQL thật cho transaction/race, Qdrant/provider fake ghi rõ ca unavailable; không gọi LLM fallback tìm KB.

**Done gate T09:** facts/action/cart persistence/mode/idempotency/active-change đều có evidence; profile UI05 đạt phần cart. Không phát mã order/QR hoặc cộng Dashboard trước T10-C. Parent UI05 vẫn mở.


**T09 đã đạt:** [A — tham chiếu sau cleanup](../CURRENT-STATE.md), [B — tham chiếu sau cleanup](../CURRENT-STATE.md), [C — tham chiếu sau cleanup](../CURRENT-STATE.md), [B02 — tham chiếu sau cleanup](../CURRENT-STATE.md). UI05/T10/B03 còn mở.

## 4. T10 — Ngân hàng, order snapshot, QR và lời báo trả

### T10-A — Bank settings thật và validation trước checkout

**Scope cập nhật18/11 theo người dùng:** triển khai A; VietQR sẽ được tích hợp sau. Env chỉ có placeholder `VietQr__Enabled=false`, `VietQr__ApiBaseUrl`, `VietQr__ClientId`, `VietQr__ApiKey`; không bật QR hoặc đổi bank identity từ SQL theo tenant sang cấu hình global. Giới hạn account1–34ASCII digits là validation ứng dụng, chưa chứng minh compatibility VietQR. [Phân tích và execution override — tham chiếu sau cleanup](../CURRENT-STATE.md).

**Dependency:** T05, UI03 settings shell. **Deliverable:** Admin/Sale quản lý cấu hình ngân hàng nghiệp vụ theo quyền của spec; bank invalid không đủ điều kiện checkout, không ảnh hưởng provider settings dev-only.

**Files:**

- **Mới:** `src/shared/PharmaChat.Domain/Orders/BankSettings.cs`; `src/api/PharmaChat.Api/Endpoints/BankSettingsEndpoints.cs`; `src/pharmachat-web/src/features/settings/BankSettings.tsx`; `tests/PharmaChat.IntegrationTests/Orders/BankSettingsTests.cs` (focused A; CheckoutFlowTests được bổ sung khi C có order).
- **Mới:** `deploy/migrations/0021_bank_settings.sql` chỉ tạo bank schema/indexes (thay số0011 lịch sử; recheck latest migration trước ghi); `src/api/PharmaChat.Api/Endpoints/OrderDtos.cs` giữ DTO bank/order chung của module, không đưa bank DTO vào provider configuration. T10-C dùng bank schema này, không sửa script bank đã áp dụng.
- **Sửa có sẵn:** `src/api/PharmaChat.Api/Persistence/AppDbContext.cs`; `src/api/PharmaChat.Api/Program.cs`; `src/pharmachat-web/src/features/settings/SettingsPage.tsx`; `src/pharmachat-web/src/components/dialogFocus.ts` chỉ khi form/dialog thực sự cần mở rộng.

**Consumes:** tenant/auth hiện có, `/settings` tab routing. **Produces:** `GET/PUT /api/settings/bank`, validated BIN/bank name/account number/account name theo tenant; summary hiện hành cho T10-C snapshot. Không tự chọn amount/order hoặc sinh QR preview chưa có order.

- [x] RED cho thiếu từng field, BIN/account sai format, phone-like account giữ chuỗi/số0 đầu, save/reload, 401/403 theo quyền thật và tenant B không đọc/sửa bank A. Prompt/action bank injection của T09 vẫn không gọi PUT này.
- [x] Persist/validate bank settings bằng endpoint auth và DTO không secret; field validation rõ, không log account/PII. Lưu chỉ cấu hình tương lai, không sửa snapshot order đã có.
- [x] Thêm tab `bank` theo UI spec: labels/lỗi từng field, loading/save/error/summary và URL refresh; giữ LLM/embedding chỉ đọc. Không QR giả khi chưa có amount/order.
- [x] GREEN integration, frontend build; Playwright save invalid→valid→reload bằng hai roles, xem summary và chuyển lại tab AI; chụp `UI05-bank-settings.png`.

**Tests:** integration project `--filter "FullyQualifiedName~BankSettingsTests|FullyQualifiedName~MigrationUpgradeTests|FullyQualifiedName~ProviderConfigTests|FullyQualifiedName~AuthorizationApiTests"`. Nếu T10-C chưa có order, regression snapshot sau bank change được thêm ở T10-C, không claim đã chứng minh tại đây.

**Done gate:** bank CRUD đúng quyền/tenant, invalid bị server từ chối; summary không có guessed amount/QR, provider settings giữ dev-only; tests và ảnh form thật đạt.

**Acceptance18/11:** [evidence T10-A — tham chiếu sau cleanup](../CURRENT-STATE.md), final47/47 SQL/API+10/10browser, builds/three independent reviews and controller MCP screenshots đạt. Snapshot order regression vẫn thuộc C; VietQR deferred. Parent T10/UI05/B03 còn mở.

### T10-B — VietQR thật, ảnh trong thread và delivery độc lập

**Dependency:** T10-A, T04/T05. **Deliverable:** tạo/kiểm chứng VietQR từ bank+amount+code được server cung cấp, sender hỗ trợ image, Inbox hiển thị/copy/preview và delivery của text/QR riêng. Chưa tự tạo order trước T10-C.

**Files:**

- **Mới:** `src/shared/PharmaChat.Infrastructure/Payments/VietQrBuilder.cs`; `src/api/PharmaChat.Api/Services/Orders/PaymentInstructionBuilder.cs`; `tests/PharmaChat.Api.Tests/Orders/VietQrTests.cs`; `tests/PharmaChat.IntegrationTests/Orders/PaymentDeliveryTests.cs`.
- **Sửa có sẵn:** `src/shared/PharmaChat.Infrastructure/PharmaChat.Infrastructure.csproj`; `src/api/PharmaChat.Api/Services/{MetaService.cs,OutboundPublisher.cs,DurableMessageService.cs}`; `src/api/PharmaChat.Api/Services/Jobs/MetaSendJobHandler.cs`; `src/shared/PharmaChat.Domain/Conversations/Message.cs`; `src/api/PharmaChat.Api/Endpoints/ChatDtos.cs`; `src/pharmachat-web/src/lib/types.ts`; `src/pharmachat-web/src/features/inbox/ChatArea.tsx`; `tests/PharmaChat.Api.Tests/Meta/MetaServiceTests.cs`.

**Consumes:** `BuildPayload` contract cha và bank fields T10-A; sender/status/fence T04/T05. **Produces:** server-generated text/real QR instruction từ cùng input immutable; typed image metadata/asset access và two-message rendering dùng lại ở T10-C. Không thay delivery enum hiện có để phục vụ nhãn UI.

- [ ] RED payload/CRC theo VietQR và decode ảnh bằng thư viện độc lập; amount320000/account/code phải khớp input, account có số0 đầu giữ nguyên; asset URL/ảnh không chứa địa chỉ/SĐT khách, bearer token, KB file. Kiểm tra quyền cho asset nội bộ và chỉ QR được chủ động public khi sender yêu cầu.
- [ ] Thêm QRCoder/renderer theo phiên bản stable kiểm chứng khi triển khai, build instruction deterministic từ snapshot server; sender Graph attachment và text dùng chung classification retry/failed/unknown, credential chỉ resolve lúc dispatch. Text sent + QR retry không gửi text lần nữa; unknown không tự replay.
- [ ] Thread render ảnh backend, keyboard preview/close/focus restore và copy bank/account/description; hiện hai delivery badges đúng server, không lấy guessed amount để vẽ lại ảnh. Retry thủ công chỉ xuất hiện nếu backend thật có contract an toàn; mặc định dùng trạng thái/hướng kiểm tra hiện có.
- [ ] GREEN QR/Meta/delivery tests; Playwright mở fixture test-only gồm payment text và QR server-generated, preview/close/copy, xem QR failed/unknown trong khi text sent; chụp `T10-B-payment-delivery.png`. Fixture API/SQL thật, Graph fake; ghi rõ chưa có auto-order.

**Tests:** API project `--filter "FullyQualifiedName~VietQrTests|FullyQualifiedName~MetaServiceTests"`; integration `--filter "FullyQualifiedName~PaymentDeliveryTests|FullyQualifiedName~DurableMessageFlowTests|FullyQualifiedName~TakeoverTests"`; frontend build.

**Done gate:** QR giải mã độc lập khớp text snapshot; ảnh/PII/asset scope đúng; retries không trùng text/order và unknown không resend; screenshot preview/delivery thật đạt. Meta attachment live để T16 kiểm chứng riêng.

### T10-C — Một checkout hợp lệ → một order bất biến + text/QR jobs

**Dependency:** T09-C, T10-A/B. **Deliverable:** luồng AI đủ ý định/thông tin/facts/bank tự tạo order một lần và phát hai instructions; profile có order code/total/state thật. Không chờ sale approve.

**Files:**

- **Mới:** `deploy/migrations/0011_orders_payments.sql` tạo orders/items/events và unique keys theo cha, dùng bank schema của T10-A; `src/shared/PharmaChat.Domain/Orders/{Order.cs,OrderItem.cs,OrderEvent.cs}`; `src/api/PharmaChat.Api/Services/Orders/OrderService.cs`; `tests/PharmaChat.Api.Tests/Orders/OrderTotalsTests.cs`.
- **Sửa sau task trước:** `src/api/PharmaChat.Api/Services/Sales/{CartService.cs,SalesActionProcessor.cs}`; `src/api/PharmaChat.Api/Services/Orders/PaymentInstructionBuilder.cs`; `tests/PharmaChat.IntegrationTests/Orders/{CheckoutFlowTests.cs,PaymentDeliveryTests.cs}`. Bank migration đã áp dụng giữ nguyên; order migration được kiểm chứng nâng cấp từ database đã chạy T10-A.
- **Sửa có sẵn:** `src/api/PharmaChat.Api/Persistence/AppDbContext.cs`; `src/api/PharmaChat.Api/Program.cs`; `src/api/PharmaChat.Api/Services/DurableMessageService.cs`; chat request/reply/proto/adapters nếu sales result context cần bổ sung; `src/api/PharmaChat.Api/Endpoints/ChatDtos.cs`; React `src/lib/types.ts`, `src/features/inbox/{CustomerMemoryPanel.tsx,ChatArea.tsx}` dưới `src/pharmachat-web`.

**Consumes:** current validated cart/source/mode T09-C, bank T10-A, instruction/delivery T10-B. **Produces:** đúng `CheckoutAsync` cha; unique `(tenant,conversation,cart_revision)` và source-message/action key; immutable order snapshots, awaiting event, audit, text/image jobs trong cùng transaction. Conversation detail trả code/ID/total/payment/delivery cho UI05 và T11.

- [ ] RED SQL hai workers/replay/gửi lại “gửi QR” cùng revision → một order/mã và một cặp jobs; quantity2×150000+20000 →320000; fee unknown, quantity<=0, stale facts/consent, total<=0/overflow, bank thiếu và takeover race → không order. Mã do server sinh unique trong tenant.
- [ ] Transaction revalidate mode/cart/active facts/consent → tính checked VND → snapshot customer/items/source group/version/chunk/checksum/quoted stock/time/bank/fees/discount/transfer code → order/event/audit/hai jobs có thứ tự → commit. Không trừ tồn KB hoặc sửa order cũ khi KB/bank thay.
- [ ] Nối RequestCheckout tới service, xử lý duplicate/conflict bằng order đã có; source/action retry không sinh intent mới. Muốn đổi cart sau order chờ phải xin xác nhận checkout mới và giữ lịch sử cũ; không tự chuyển payment state hoặc nhận nhầm đơn.
- [ ] UI05 profile/thread hiển thị mã/total/state/order reference thật, bank text+QR khớp snapshot và copy/preview hoạt động; `Mở đơn hàng` chỉ thành link khi T10-D có detail route thật, trước đó hiển thị code read-only. GREEN tests, Playwright thu thập→checkout tự động→lặp yêu cầu QR→reload, chụp `UI05-payment-text-qr.png`.

**Tests:** API `--filter "FullyQualifiedName~OrderTotalsTests|FullyQualifiedName~VietQrTests"`; integration `--filter "FullyQualifiedName~CheckoutFlowTests|FullyQualifiedName~PaymentDeliveryTests|FullyQualifiedName~SalesActionTests|FullyQualifiedName~TakeoverTests"`. SQL thật cho unique/transaction/two-worker; Graph/provider fake. Đổi bank/publish KB sau tạo và decode QR cũ vẫn khớp snapshot cũ.

**Done gate:** một checkout/một order bất biến, hai jobs theo thứ tự từ cùng snapshot, không sale approve/manual-create, không lẫn bank verification; SQL concurrency và Playwright flow có evidence. UI05 phần checkout đạt, parent T10 còn báo thanh toán.

### T10-D — Lời khách báo trả, source evidence và report dialog thật

**Dependency:** T10-C. **Deliverable:** Agent hoặc staff human-mode ghi nhận lời xác nhận rõ cho đúng order một lần; detail/report surface tối thiểu có route thật, notification đúng nhãn và deep-link.

**Files:**

- **Mới:** `src/api/PharmaChat.Api/Endpoints/OrderEndpoints.cs`; `src/pharmachat-web/src/features/orders/OrderDetail.tsx`; `src/pharmachat-web/src/features/orders/OrderPaymentReportDialog.tsx`; `src/pharmachat-web/src/lib/ordersApi.ts`; `tests/PharmaChat.E2E.Tests/Orders/OrderPaymentReportTests.cs`.
- **Sửa sau task trước:** `OrderService.cs`, `OrderDtos.cs`, `SalesActionProcessor.cs`, `CheckoutFlowTests.cs`; `src/pharmachat-web/src/features/inbox/{CustomerMemoryPanel.tsx,ChatArea.tsx}`.
- **Sửa có sẵn:** `src/api/PharmaChat.Api/Services/NotificationService.cs`; `src/api/PharmaChat.Api/Endpoints/NotificationEndpoints.cs`; `src/shared/PharmaChat.Domain/Notifications/Notification.cs`; `src/pharmachat-web/src/App.tsx`; `src/pharmachat-web/src/features/inbox/NotificationPanel.tsx`; tái dùng `src/pharmachat-web/src/components/dialogFocus.ts`.

**Consumes:** immutable order và conversation/source message T10-C, sales ReportPayment kind, notifications dedupe T03. **Produces:** `ReportPaymentAsync` cha, `GET /api/orders/{id}`, `POST /api/orders/{id}/report-payment`; source/actor/reported_at và unique transition/event/notification. T11-B mở rộng cùng detail/DTO, không tạo route/report modal thứ hai.

- [ ] RED: “chưa chuyển”, “sẽ chuyển”, câu hỏi tài khoản, tin outbound/khác conversation/tenant, code đơn khác và nhiều order chờ không code → không paid; đúng tin inbound xác nhận cho một order → một transition. Duplicate/race Agent+staff chỉ một event/notification; human takeover chặn report từ Agent turn cũ.
- [ ] Server resolve order/evidence theo tenant+conversation và lời khách, không chọn ngầm order gần nhất; ambiguous xin làm rõ. Commit payment state + event + notification “Có đơn hàng khách báo đã thanh toán” cùng transaction, state lặp trả hiện trạng không tạo event mới.
- [ ] Mount `/orders/:id` tối thiểu với mã/amount/payment disclaimer/source/delivery; modal chỉ order awaiting và staff đủ quyền, bắt buộc chọn tin inbound đúng conversation, preview mã/amount/source, không submit thiếu source. Không có ô bank verified; 403/404/409/error/duplicate giữ/refresh state đúng. Nối Inbox/notification→detail và detail→conversation bằng IDs thật, focus/escape đúng.
- [ ] GREEN SQL/E2E, Playwright vào human mode→mở order→chọn tin khách→ghi nhận→submit lặp/refresh→mở notification đúng order; chụp `T10-D-payment-report.png` và `T10-D-paid-notification.png`.

**Tests:** integration `--filter "FullyQualifiedName~CheckoutFlowTests|FullyQualifiedName~NotificationApiTests|FullyQualifiedName~TakeoverTests"`; E2E `--filter "FullyQualifiedName~OrderPaymentReportTests"`; frontend build. Chạy hai concurrent reports để chứng minh dedupe ở SQL, không chỉ disable nút UI.

**Done gate T10:** one transition/event/notification, đúng source/tenant/conversation, hai states và chưa xác minh ngân hàng; detail/report/notification đều thao tác được. UI05 đóng khi bank/cart/checkout/text/QR/delivery đủ evidence; UI06 mới hoàn tất phần report, còn T11.

## 5. T11 — Orders và Dashboard dùng cùng SQL authority

### T11-A — Query/filter thống nhất và Orders list + cards

**Dependency:** T10-C/D, UI01. **Deliverable:** `/orders` tìm/lọc/phân trang thật, cards và status counts theo toàn cohort thay vì rows hiện tại.

**Files:**

- **Mới:** `src/api/PharmaChat.Api/Services/Orders/OrderQueryService.cs`; `src/pharmachat-web/src/features/orders/{OrdersPage.tsx,OrderFilters.tsx}`; `src/pharmachat-web/src/lib/orderFilters.ts`; `tests/PharmaChat.IntegrationTests/Orders/OrderReportingTests.cs`; `tests/PharmaChat.E2E.Tests/Orders/OrderManagementTests.cs`.
- **Sửa sau task trước:** `src/api/PharmaChat.Api/Endpoints/{OrderEndpoints.cs,OrderDtos.cs}`; `src/pharmachat-web/src/lib/ordersApi.ts`; **sửa có sẵn:** `src/pharmachat-web/src/{App.tsx,features/inbox/Sidebar.tsx,features/admin/AdminLayout.tsx}`.

**Consumes:** order snapshot T10, auth/shell; exact query/response contract mục2. **Produces:** `GET /api/orders`, shared typed `OrderPaymentStatus/OrdersQuery/OrderExportFilter`, date helper và URL normalization dùng tiếp T11-B/C và UI08. Query aggregate orders trước join items/events, stable sort created_at desc + ID.

- [x] RED SQL: một order3items count1/sum1, counts theo q/from/to trước status, table total sau status, page2 không thay cards; tìm phone đầu0, tenant khác không thấy order. Date VN28/10 phải đổi thành `[2026-10-27T17:00:00.000Z,2026-10-28T17:00:00.000Z)`; inclusive end date dùng đầu ngày kế tiếp.
- [x] Implement list projection/aggregates/query validation và helper chung; default30ngày VN gồm hôm nay/pageSize25, choices10/25/50/100, URL q/status/from/to/page/pageSize, invalid query về giá trị an toàn. Ngày kết thúc trước bắt đầu báo field error, không query sai.
- [x] UI header/bốn cards/ba tabs/table/paging đúng spec; q debounce 300ms, đổi query reset page1, abort/ignore response cũ. Loading/empty/error/offline rõ; không giả0 khi fetch fail. Không create/approve/shipping/edit-money hoặc bật export/checkbox chọn hàng trước UI08.
- [x] GREEN SQL/E2E/build; Playwright search phone đầu0→status→date→pageSize/page→refresh/reset, mở detail/back giữ query, kiểm tra slow request cũ không ghi đè query mới ở desktop và mobile 390px; chụp `UI06-orders-list.png`, `UI06-orders-mobile.png`.

**Tests:** integration `--filter "FullyQualifiedName~OrderReportingTests"`; E2E `--filter "FullyQualifiedName~OrderManagementTests"` (list/filter/query/race cases); frontend build. Ghi fixture nhiều hơn một page để chứng minh cards không sum page.

**Done gate:** SQL cohort/table/count semantics đúng, date boundaries đúng, URL/back giữ filter, search race không stale UI; hai roles/desktop/mobile thao tác được; chưa claim UI08 export.

**Nghiệm thu26/11:** [T11-A handoff](2026-11-26-T11-A-handoff.md); focused harness mới63SQL/API,5filter, Playwright115+5 và223payment regression thay các test projects lịch sử đã xóa. Full T11/UI06 chưa đóng.

### T11-B — Detail đủ8khối, nguồn được authorize và điều hướng hai chiều

**Dependency:** T11-A, T10-D. **Deliverable:** mở đơn từ list/Inbox/notification và xem toàn bộ immutable snapshot/source/report/delivery; quay lại giữ query/context.

**Files:**

- **Sửa sau task trước:** `src/pharmachat-web/src/features/orders/{OrderDetail.tsx,OrderPaymentReportDialog.tsx,OrdersPage.tsx}`; `src/pharmachat-web/src/lib/ordersApi.ts`; `src/api/PharmaChat.Api/Endpoints/{OrderEndpoints.cs,OrderDtos.cs}`; `src/api/PharmaChat.Api/Services/Orders/OrderQueryService.cs`; `tests/PharmaChat.IntegrationTests/Orders/OrderReportingTests.cs`; `tests/PharmaChat.E2E.Tests/Orders/{OrderManagementTests.cs,OrderPaymentReportTests.cs}`.
- **Sửa có sẵn:** `src/pharmachat-web/src/features/inbox/{ChatArea.tsx,CustomerMemoryPanel.tsx,InboxPage.tsx}`; `src/pharmachat-web/src/components/layout/AppHeader.tsx` để title route đúng; `src/pharmachat-web/src/components/dialogFocus.ts` khi cần tái dùng cho preview.

**Consumes:** detail/report T10-D và normalized URL T11-A; T08 source history authorization. **Produces:** complete detail DTO/view dùng T11-C/D; link order→conversation và authorized source snapshots, không fetch profile/bank hiện tại để ghi đè order.

- [ ] RED API/UI cho source khác tenant, order404/403, bank/KB/profile đổi sau order, switch order lúc request cũ còn chạy; detail phải giữ snapshot đúng order và không lộ nguồn. Back về danh sách giữ q/status/from/to/page/pageSize.
- [ ] Hoàn thiện8khối UI spec7.3 trên cùng detail: header/customer/items+expand source/totals/bank+QR/delivery/report/export status có thật. Source giữ group/version/chunk/checksum/quoted-stock timestamp; retained historical snapshot vẫn đọc đúng quyền sau archive/publish mới.
- [ ] Copy account/code/description và keyboard QR preview; money/bank read-only, payment disclaimer gần badge, text/QR delivery riêng. Report modal T10-D dùng chung, duplicate/409 refetch. Export chưa chạy hiển thị đúng hiện trạng, không nút giả; deep links dùng IDs thật và giữ focus/context.
- [ ] GREEN query/report/E2E/build; Playwright list→detail→expand source→preview/copy→conversation→order→back list, trực tiếp deep-link và thử source unauthorized; 1440/1280/390px, chụp `UI06-order-detail.png`, `UI06-payment-report.png`.

**Tests:** integration `--filter "FullyQualifiedName~OrderReportingTests|FullyQualifiedName~CheckoutFlowTests"`; E2E `--filter "FullyQualifiedName~OrderManagementTests|FullyQualifiedName~OrderPaymentReportTests"` (detail/navigation/source/404/report cases).

**Done gate:**8khối dùng dữ liệu server đủ quyền, immutable history không đổi, navigation/back/query và keyboard/mobile đạt; không thay report engine hay tạo thêm manual-order controls.

### T11-C — Dashboard cohort và report-event tách nghĩa

**Dependency:** T11-A/B. **Deliverable:** `/dashboard` có bốn cards, created-per-day chart/bảng thay thế và report-event metric riêng; card drill-down đưa đúng date/status sang Orders.

**Files:**

- **Mới:** `src/api/PharmaChat.Api/Endpoints/DashboardEndpoints.cs`; `src/pharmachat-web/src/features/dashboard/DashboardPage.tsx`.
- **Sửa sau task trước:** `OrderQueryService.cs`, `OrderDtos.cs`, `ordersApi.ts`, `orderFilters.ts`, `OrderReportingTests.cs`, `OrderManagementTests.cs` tại path đã liệt kê; **sửa có sẵn:** `src/api/PharmaChat.Api/Program.cs`; `src/pharmachat-web/src/{App.tsx,features/inbox/Sidebar.tsx,features/admin/AdminLayout.tsx}`.

**Consumes:** SQL orders/events T10, VN date/helper/query types T11-A. **Produces:** `GET /api/dashboard/orders` theo from/to; created cohort counts/values, distinct created-per-VN-day và `customer_reported_paid_at` event count tách fields/labels; Dashboard route thật trong nav.

- [ ] RED SQL fixture: order3items count1; order00:15VN vào ngày mới; order tạo ngoài kỳ/report trong kỳ chỉ vào event metric, order tạo trong kỳ/report ngoài kỳ vẫn thuộc created cohort có current state đúng; ngày không có order là0. Không nhân total qua join items/events.
- [ ] Query aggregate orders và reports riêng, ngày UTC half-open rồi group/display VN; Dashboard chỉ date range, không nhận q/status ngầm từ list. Tính giá trị “Khách báo đã thanh toán”, không dùng doanh thu thực thu hay bank verified.
- [ ] UI bốn cards/chart một series bằng SVG/CSS nếu đủ, accessible summary/bảng text, keyboard labels/tooltips; loading/error không giả0. Card click route Orders với range/status tương ứng; heading/note phân biệt “Lượt khách báo thanh toán trong kỳ” có thể gồm đơn tạo ngoài kỳ.
- [ ] GREEN SQL/E2E/build; Playwright đổi date/custom range, đọc chart/bảng, click card chờ/báo trả→Orders và quay lại, xem empty/error ở1440/1280/390px; chụp `UI06-dashboard.png`.

**Tests:** integration `--filter "FullyQualifiedName~OrderReportingTests"` cho timezone/cohort/event/joins; E2E `--filter "FullyQualifiedName~OrderManagementTests"` cho Dashboard date/drill-down/accessibility. Xác minh chart/bảng số giống API fixture SQL, không seed số mẫu vào frontend.

**Done gate:** mọi số truy về query SQL đúng nghĩa/range, cohort khác event count, tiền không nhân qua items; chart có cách đọc thay thế và drill-down đúng filter; ảnh cả dữ liệu có thật và lỗi có evidence.

### T11-D — Realtime sau commit, reconnect và gate Orders xuyên route

**Dependency:** T11-A/B/C. **Deliverable:** Orders/Detail/Dashboard/Inbox đọc lại snapshot sau order/payment commit, event lặp không tăng số; reconnect/focus không để UI cũ, không polling.

**Files:**

- **Mới:** `src/pharmachat-web/src/features/orders/useOrdersRealtime.ts`; `tests/PharmaChat.E2E.Tests/UI/OrderScopeTests.cs`.
- **Sửa sau task trước:** `OrderService.cs`, `OrderQueryService.cs`, Order DTOs/Endpoints, OrdersPage/OrderDetail/DashboardPage, `OrderManagementTests.cs`, `OrderReportingTests.cs`.
- **Sửa có sẵn theo event contract đã chọn:** `src/api/PharmaChat.Api/{Hubs/ChatHub.cs,Services/Jobs/ChatEventWorker.cs,Services/DurableMessageService.cs}`; `src/pharmachat-web/src/{lib/signalRClient.ts,features/inbox/useInboxRealtime.ts}`; `src/api/PharmaChat.Api/Services/NotificationService.cs`. Chỉ sửa các file cần cho commit→tenant-scoped invalidation, giữ một shared connection.

**Consumes:** SQL business commit/event nền T03–T05 và query keys/IDs T11-A/B/C. **Produces:** một invalidation/refetch contract ghi vào evidence và DTO/types chung trước dùng; order/payment đã commit cập nhật list/detail/dashboard theo tenant, không phát state tính toán từ client. Không invent một tên event riêng rồi để backend/frontend khác nhau.

- [ ] RED integration: event không được phát trước commit/rollback; tenant B không nhận dữ liệu A; duplicate/reorder events không tăng count; reconnect sau mất event refetch đúng SQL. E2E chuyển filter/route/order trong lúc response/event cũ về phải giữ query/view mới.
- [ ] Chốt và wire một tenant-scoped invalidation payload từ committed order/payment (tái dùng durable chat/event pipeline khi đủ); handler register trước connect/join, unsubscribe khi unmount, reconnect/focus/manual đọc snapshot. Không interval polling hoặc tự cộng count/amount từ WebSocket.
- [ ] Kiểm tra Admin/Sale qua Inbox→Orders→detail→Dashboard, concurrent report/duplicate checkout, expired auth/403/404/409/offline/refetch; giữ draft/filter/back/focus và thông báo nguồn lỗi đúng UI. UI08 buttons/selection chỉ được bật ở T14/T15, status xuất nếu có không ảnh hưởng payment.
- [ ] GREEN targeted suites/build; Playwright hai sessions tạo checkout/report qua test harness, thấy list/cards/detail tự refetch, ngắt/reconnect rồi focus và đổi route nhanh ở1440/1280/390px; chụp `T11-D-orders-realtime.png`, `T11-D-dashboard-reconnect.png`, `T11-D-mobile-scope.png`.

**Tests:** integration `--filter "FullyQualifiedName~OrderReportingTests|FullyQualifiedName~CheckoutFlowTests|FullyQualifiedName~HubAuthorizationTests"`; E2E `--filter "FullyQualifiedName~OrderManagementTests|FullyQualifiedName~OrderPaymentReportTests|FullyQualifiedName~OrderScopeTests"`; frontend build. Mở network trong Playwright để chứng minh WebSocket-only và không periodic GET polling; SQL count/event/notification vẫn1 sau retries.

**Done gate T11/UI06:** UI-AC-11–15/23/24 đạt qua API/SQL và thao tác/screenshot; list/detail/dashboard/source/payment/delivery/navigation/filter/race/mobile đủ evidence, event không là authority và reconnect hồi đúng. T14/T15/UI08 vẫn chưa đóng.

## 6. Bảng đóng parent và handoff

| Parent | Task con phải đạt | Bằng chứng không thể thay bằng plan |
|---|---|---|
| T09 đã đạt | T09-A/B/C | RAG source parser/cart persistence/schema round-trip/mode + active-change races; profile thật |
| T10 | T10-A/B/C/D | Bank validation; independent QR decode; one-checkout SQL concurrency; immutable text/QR; payment source/dedupe/notification |
| UI05 | T09-A/B/C + T10-A/B/C/D | Cart/profile, bank form, checkout tự động, text/QR preview/copy, separate delivery; không manual-create/approve |
| T11/UI06 | T11-A/B/C/D, report UI ở T10-D | SQL aggregates/date/cohort/events; list/detail/report/dashboard và reconnect/back/race ở hai roles/ba viewport |
| UI08 | T14/T15 ở plan tương ứng | Filter types được bàn giao từ T11-A; file download/Sheets selection/upsert/job chưa được task này triển khai |

Handoff mỗi phiên ghi task vừa xong/chưa xong, các contract/DTO đã chốt, file đã sửa/mới, migration đã áp dụng ở môi trường nào, focused test results, screenshot paths, fake/live và blockers. Không tự commit/push/deploy; task kế tiếp đọc evidence gần nhất và diff trước tiếp tục.

**Handoff B03:** chọn migration forward tiếp theo sau0018/0019/0020 và lịch sử thực tế; không tái dùng các tên0010/0011 đề xuất cũ hoặc sửa script đã áp dụng.
