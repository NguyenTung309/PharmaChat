# T10-B — Image delivery và VietQR Implementation Plan

> Checkpoint19/11: phần chuẩn bị image/delivery/Inbox đã triển khai và kiểm chứng
> bằng focused checks mới; xem [handoff](2026-11-19-T10-B-preparation-handoff.md).
> VietQR/full-child acceptance còn deferred; T10-B/C/D và B03/UI05 vẫn mở.

> Cleanup19/11/2026: xem [trạng thái và quy tắc kiểm chứng](../CURRENT-STATE.md). PASS/count cũ là lịch sử; tests/evidence/prototype cũ đã xóa. Các ca/lệnh kiểm thử trong plan là yêu cầu cần tạo lại khi triển khai. Vị trí lưu screenshot/log/evidence theo AGENTS hiện hành, ưu tiên thư mục ngoài repo thay các đường dẫn evidence lịch sử bên dưới.

> **For agentic workers:** Khi được yêu cầu implement, dùng `subagent-driven-development` hoặc `executing-plans`; checklist dưới đây là kế hoạch, chưa phải acceptance. Chỉ làm phạm vi được yêu cầu; không tự tích hợp VietQR đã được người dùng hoãn.

**Goal:** Chuẩn bị ảnh thanh toán, delivery độc lập text/ảnh và Inbox preview; hoàn tất T10-B khi có VietQR thật được giải mã/kiểm chứng theo đúng snapshot.

**Architecture:** Tái dùng Message, durable meta_send jobs, mode/fence, SignalR và API client hiện có. SQL giữ immutable image bytes/checksum và quan hệ text→ảnh; backend resolve attachment, browser chỉ tải ảnh đã authorize. VietQR renderer/provider và profile được giữ ngoài phạm vi chuẩn bị khi chưa có yêu cầu tích hợp tiếp.

**Tech Stack:** .NET8/EF Core/SQL Server, Graph sender hiện có, React/TypeScript, TanStack Query, native dialog, xUnit/Testcontainers/Playwright. Không thêm QR package hoặc provider SDK ở phần chuẩn bị.

**Spec:** [T10-B child](2026-10-29-session-tasks-sales-orders.md#t10-b--vietqr-thật-ảnh-trong-thread-và-delivery-độc-lập), [completion §10](../specs/2026-10-28-pharmachat-completion-design.md#10-đơn-hàng-và-thanh-toán), [UI spec](../specs/2026-10-28-pharmachat-ui-spec.md#63-thread-và-delivery), [UI plan](2026-10-28-pharmachat-ui-plan.md#7-ui05--cart-ngân-hàng-và-thanh-toán-trong-hội-thoại), [B03 analysis](2026-11-18-B03-implementation-analysis.md), [T10-A evidence — tham chiếu sau cleanup](../CURRENT-STATE.md).

## Global Constraints

- Canonical app `.worktrees/t01`, branch `feat/pharmachat-completion-t01`, HEAD42d09ba+dirty baseline được giữ; root chỉ giữ Git/env/migrations và điều hướng tới canonical checkout.
- T10-A đã đạt. Kiểm tra hiện tại14/14source hashes A khớp; latest migration0021. Master19/47đạt,28mở; T10-B/C/D, B03/T10/UI05/live chưa đóng.
- Người dùng tự tích hợp VietQR sau. `VietQr__Enabled=false`, ApiBaseUrl/ClientId/ApiKey là reserved env placeholders chưa bind client. Không tự bật, gọi API, thêm SDK hoặc chọn vendor từ tên biến.
- Bank identity ở SQL theo tenant; account1–34 là giới hạn ứng dụng, chưa phải VietQR profile verification. QR/amount/order code không nhận từ prompt khách làm authority.
- Chỉ chuẩn bị/hoàn thiện phần B được yêu cầu; chưa tạo order tự động, order list/detail, payment report, QR composer/upload hoặc nút tạo đơn thủ công. Không bỏ dependency T10-B của T10-C.
- Một application/test writer trên dirty worktree, reviewers/preparation read-only. Snapshot delta trước task và source freeze trước native/browser acceptance.
- Không commit/push/merge/deploy, đổi stack/migrate/seed/reset DB người dùng hoặc gọi live Meta/provider. Test fixtures disposable, `PHARMACHAT_SKIP_DOTENV=1`.
- Không polling hoặc Long Polling; dùng shared ChatChanged/job updates và open/reconnect/focus/manual snapshots.

## Review Focus

1. Text chưa sent nhưng image đã dispatch; hoặc image đang đợi text failed/unknown làm tắc mọi tin sau trong FIFO.
2. Provider timeout/200thiếu message_id bị tự retry, hoặc QR retry gửi lại text đã sent.
3. URL ảnh/bearer/metadata hoặc response đến muộn làm lộ ảnh giữa tenant/conversation/session.
4. Bank thay đổi làm retry ảnh/text dùng account/amount khác snapshot ban đầu.
5. Disable VietQR nhưng production vẫn tạo payment instructions; hoặc dùng ảnh fixture để claim QR/payment hoàn tất.

## 1. Phương án phù hợp quyết định hoãn VietQR

**Đề xuất:** chuẩn bị phần image/delivery/UI trong T10-B trước, giữ phần QR generator/profile và full-child acceptance deferred. Đây là hai mốc bên trong cùng T10-B, không tạo child ID mới hoặc tăng số task hoàn thành.

| Mốc | Có thể làm khi được yêu cầu | Chưa được claim |
|---|---|---|
| Chuẩn bị image/delivery | SQL assets, typed message projection, authenticated image load, preview/copy, Graph image request/classifier với fake transport, dependency text→image, retry/takeover tests | VietQR thật, ngân hàng scan thành công, T10-B done, checkout/order ready |
| Hoàn tất QR/T10-B | Người dùng cung cấp/chọn implementation QR; bind đúng config, kiểm payload/profile/CRC và decode PNG độc lập; cùng pipeline được nghiệm thu lại | Live Meta/bank compatibility khi chỉ có fixture; order nghiệp vụ chưa có trước C |

Phương án làm trọn B ngay bằng local QRCoder có thể không cần HTTP vendor, nhưng vẫn là **tích hợp VietQR**, không được mặc định thực hiện khi người dùng đang hoãn. Phương án bỏ B rồi implement C có QR giả/nullable ảnh sẽ không đạt contract cặp instructions; không chọn.

Nếu lần yêu cầu tới chỉ nói “implement phần chuẩn bị T10-B”, dừng sau acceptance hạ tầng và giữ checkbox B mở. Chỉ câu hỏi phân tích hiện tại không cấp quyền sửa app hoặc kích hoạt integration.

## 2. Source map đã kiểm tra

| Source | Hiện tại | Điểm phải chạm |
|---|---|---|
| Domain/Conversations/Message.cs:11–12,32–63 | ContentType và MetadataJson đã có, factory nhận contentType | Reuse image message/typed metadata; không bảng message thứ hai |
| Endpoints/ChatDtos.cs MessageResponse; ChatService.cs:330–335 | DTO chỉ contentType/text; metadata chỉ project senderDisplayName | Thêm optional image/payment DTO có type; không trả raw MetadataJson |
| Jobs/MetaSendJobHandler.cs:22–27 | BeginDispatch rồi SendMessageAsync(message.Content) | Chọn text/image theo supported type, validate asset trước dispatch; giữ shared outcome semantics |
| MetaService.cs:408–440 | Graph message.text, classifier sent/retry/failed/unknown đã có | Image attachment dùng cùng classifier; text method giữ compatibility |
| OutboundPublisher.cs:10–16 | Một meta_send job/message, dedupe message.Id; method return void | Thêm optional dependency và trả job để nối text→image; hai existing callers ở DurableMessageService.cs:102,127 vẫn compile |
| SqlJobStore.cs:119–126 | FIFO earlier pending/retry_wait/running, chưa dependency | Sửa eligibility **và** earlier-blocking predicate; không chỉ thêm check ở handler |
| ChatArea.tsx:242–254 | Mọi bubble render msg.content; delivery labels có sẵn | Typed image component, ảnh tải private, preview/error/copy và trạng thái mỗi message |
| ConversationHistoryReader.cs:9–16 | Đẩy mọi Content thành assistant history | Image chỉ có mô tả text an toàn, không đưa blob URL/raw metadata/base64/token vào LLM history |
| Infrastructure.csproj | Chưa QR library | Giữ nguyên trong phần chuẩn bị; package/version/decoder chỉ chọn lúc tích hợp thực |
| Program.cs:147 + T10-A lessons | Production EnableRetryOnFailure | SQL staging transaction qua execution strategy đúng caller; network Graph không nằm trong DB retry delegate |

## 3. Image asset, contract và quyền

**Files mới dự kiến:** `Domain/Orders/PaymentImageAsset.cs`, `Api/Endpoints/PaymentImageEndpoints.cs`, `Api/Services/Orders/PaymentInstructionSnapshot.cs` nếu snapshot chưa có nơi phù hợp, `web/features/inbox/PaymentImageMessage.tsx`, integration `Orders/PaymentDeliveryTests.cs`, E2E `Chat/PaymentDeliveryTests.cs`.

**Migration dự kiến:** `deploy/migrations/0022_payment_delivery.sql`; kiểm lại số lúc bắt đầu. Additive, không sửa0021 hoặc lịch sử đã áp dụng. EF/schema phải khớp.

- `payment_image_assets`: id,tenant_id,conversation_id,immutable PNG bytes,sha256,width,height,created_at; format cố định image/png. Giới hạn đề xuất1MiB,2048×2048 cho ảnh QR; reject vượt bound trước persist, không tự resize hoặc gọi URL bên ngoài.
- Không có order table/FK trong B; C bổ sung order association bằng migration mới nếu cần. Message metadata liên kết asset ID; endpoint kiểm cả tenant và conversation/asset ownership từ SQL.
- Không cần S3/MinIO hoặc asset framework cho ảnh nhỏ. Không dùng webroot KB/document download hoặc lưu user-provided URL.
- `BackgroundJob.DependsOnJobId: Guid?` phục vụ đúng cặp meta_send. Tenant-safe FK tối thiểu `(tenant_id,depends_on_job_id)`→background_jobs(tenant_id,id) đã có unique; validation trong staging/dispatch kiểm thêm same conversation/kind và sequence text<image. Chặn self/cycle/forward dependency; không thành workflow DAG chung.
- Image bytes và metadata được validate server trước staging; saved image không bị ghi đè khi bank thay đổi. Dispatcher không reread current BankSettings để tạo lại instructions.

**Response proposal** (tên/nullable fields phải đồng bộ C#/TypeScript và tất cả projection):

```ts
type PaymentImage = { assetId: string; contentType: 'image/png'; sha256: string; width: number; height: number }
type PaymentReference = {
  orderCode: string; amountVnd: string; bankBin: string; bankName: string;
  accountNumber: string; accountName: string; transferDescription: string
}
// MessageResponse: image?: PaymentImage | null; payment?: PaymentReference | null
// dependency summary chỉ khi image còn đợi: { messageId: string; reason: 'awaiting_text' | 'text_failed' | 'text_unknown' }
```

`amountVnd` transport là decimal ASCII string, không JavaScript number để tránh mất chính xác; Domain tính checked long theo contract. OrderCode ở B là snapshot test-only do fixture server cung cấp; chưa phát link `/orders/:id` chưa có route. UI không parse text để lấy số tài khoản/amount/code.

`GET /api/payment-images/{assetId}`: policy staff, tenant từ claims, failclosed empty tenant; cross-tenant/foreign conversation/missing→404; trả PNG cố định,no-store,nosniff. Không mutation/upload hoặc create-instruction public API. Browser dùng apiClient.download rồi object URL; không gắn JWT vào img.src/query.

### Asset transport cho Meta

Private route có JWT không dùng trực tiếp làm Graph image URL. Full B phải chọn đúng một transport:

- **URL attachment đề xuất từ B03:** route QR-only riêng, opaque capability ngẫu nhiên server-generated, không có account/customer/bearer trong URL; chỉ bytes PNG đã được chủ động publish từ verified QR. Base URL tin cậy từ server config, không HTTP Host/body. Không danh sách asset/JSON/transcript/KB. Token/grant bind đúng asset; thay/revoke không được làm ảnh retry đổi nội dung.
- Multipart/attachment upload chỉ chọn thay URL nếu capability được xác minh primary docs và test request shape. Chưa triển khai hai transports.

**Khi còn deferred:** không mount public asset route trên production hoặc tạo publish grant cho ảnh fixture. Fake Graph/tests có thể dùng fixture-only image route. Đường staff-private và typed payload infrastructure có thể kiểm riêng; live Meta fetch còn gate T16. Chưa thêm PublicBaseUrl/env mới cho transport chưa được chọn.

## 4. Sender, queue và failure semantics

Giữ `MetaService.SendMessageAsync(token,recipient,text,ct)` cho text callers. Thêm `SendImageAsync(token,recipient,trustedImageUri,ct)` khi triển khai sender; cả hai dùng một phần parse/classify response chung. Không duplicate retry logic. Attachment request dự kiến `message.attachment.type=image` + `payload.url`; exact Graph shape cần pin tại lúc tích hợp, không lấy doc snapshot cũ làm live guarantee.

Handler chỉ hỗ trợ text/image đã định nghĩa; unsupported contentType không fallback gửi URL/raw metadata thành text. Resolve tenant-owned asset và Page credential ngay trước dispatch. Local validation/asset failure **trước** BeginDispatch phải là known failure không tự đổi thành delivery_unknown. Sau BeginDispatch, giữ lease/fence và unknown-on-ambiguous semantics hiện có.

| Text job | Image job | Hành vi kỳ vọng |
|---|---|---|
| pending/retry_wait/running | queued | Chưa eligible,0attempts image |
| succeeded / text sent | pending image | Image có thể claim khi fence/mode hợp lệ |
| failed | queued | Reason text_failed,0attempts; không tự gửi text hoặc image |
| delivery_unknown | queued | Reason text_unknown; không tự replay, hướng dẫn kiểm Meta |
| text sent | image retry_wait | Retry đúng image asset/checksum, không gửi lại text |
| text sent | image delivery_unknown | Không tự phát lại; giữ text sent |
| takeover trước image dispatch | image chưa dispatch | Suppressed theo fence hiện có; không chuyển SenderType để né takeover |

Không đổi job/delivery enum chỉ để hiển thị prerequisite. Giữ image queued và project reason từ SQL. Message payment text/image vẫn SenderType=agent để suppression hoạt động. Claim predicate phải kiểm prerequisite succeeded; earlier predicate phải bỏ qua image đang bị block bởi prerequisite chưa succeeded, để unrelated later message không bị đói. Eligible image vẫn FIFO bình thường; chưa thay toàn bộ conversation ordering.

Hai workers không được claim/dispatch cùng job; BeginDispatch cần recheck prerequisite cùng tenant/conversation/type/sequence trong lock/fence transaction. Nếu invariant vỡ, reject trước network. Unknown không có CTA retry thủ công nếu backend chưa có recovery contract an toàn.

Staging text+image/assets/jobs diễn ra trong transaction caller; ở B chỉ internal/test host producer, **chưa nối RequestCheckout hoặc tạo order**. Không đăng ký fake renderer/provider trong production để làm path này có vẻ hoạt động. T10-C mới thay generic Agent outbound bằng đúng hai messages trong atomic order transaction; B không làm đoạn đó trước dependency gate.

## 5. UI và lifecycle

- `ChatArea` chuyển theo contentType; extracted PaymentImageMessage giữ state ảnh/preview/copy để file chính không chứa mọi logic. Text legacy vẫn y nguyên.
- Authenticated Blob GET theo tenant/user/conversation/asset; AbortSignal và ignore stale response, revokeObjectURL khi đổi asset/conversation/logout/unmount. Không reuse blob giữa session; không log response URL/token.
- Error loading image có nhãn/retry **tải ảnh**, khác retry gửi Meta. Không suy image load200 thành delivery sent.
- Thumbnail button có aria-label; native dialog+keepDialogFocus, Escape/close trả focus về đúng trigger; đổi hội thoại đóng preview ngay, không hiện ảnh hội thoại trước.
- Copy account/code/description dùng structured payment snapshot. Clipboard failure có thông báo; không copy bank settings hiện hành vì có thể khác frozen instruction.
- Mỗi text/image bubble dùng DeliveryStatus riêng và prerequisite reason khi chờ. Không hiển thị ngân hàng đã nhận/xác minh thanh toán hoặc tạo order giả.
- Conversation row dùng text caption ngắn “Ảnh thanh toán” nếu lastMessage image; Agent history chỉ mô tả text, không bytes/URL. Không thêm image upload composer.
- Giữ ChatChanged/reconnect/focus hiện có; ảnh cache immutable theo checksum, không polling. Width1440/1280/390, keyboard/focus và loading/error không overflow.

## 6. Thứ tự implement khi được yêu cầu

### Task 1: SQL assets và private image projection

**Modify:** AppDbContext, ChatDtos/ChatService/Message, Program; **Create:**0022, PaymentImageAsset, PaymentImageEndpoints và focused tests. **Interface:** tenant-owned immutable asset và optional image/payment response §3, private GET; chưa publish.

- [ ] Snapshot dirty baseline/confirm0021latest; viết public HTTP+SQL RED private GET200PNG/sha matches, anon401/foreign404, empty tenantfailclosed, noKB/rawmetadata leak, oversize/invalid image reject.
- [ ] Viết RED fresh/0021upgrade/re-run bảo toàn bank/cart/receipt/history; FK/asset/checksum/dep invariants; chạy xác nhận failure đúng missing behavior.
- [ ] Implement additive schema/typed projection/private GET tối thiểu; malformed/unknown metadata không được phá whole thread hoặc biến URL thành arbitrary fetch.
- [ ] GREEN SQL/API+migrations+T10-A bank regression; test production EnableRetryOnFailure config nếu có transaction. Không bắt đầu runtime trỏ DB người dùng.

### Task 2: Typed image sender và dependency-aware queue

**Modify:** MetaService, MetaSendJobHandler, OutboundPublisher, SqlJobStore, BackgroundJob; DurableMessageService chỉ prerequisite validation/dispatch fence cần thiết. **Interface:** SendImageAsync và dependency relation §4; không network trong staging transaction.

- [ ] RED image request exact recipient/attachment + classifier matrix sent/rejection/retry/timeout/malformed200; giữ existing OutboundQueueTests controls cho text.
- [ ] RED realSQL two-workers/text pending/retry/failed/unknown→image0attempts; textsent→image allowed; failed image retry không resend text; blocked image không chặn unrelated later message.
- [ ] RED takeover trước text/giữa text và image/dispatch đã bắt đầu, stale lease/fence và corrupt cross-conversation dependency; known asset error trước dispatch không unknown.
- [ ] Implement typed dispatch+same classifier+eligible/earlier predicates/recheck; GREEN focused job/delivery/takeover regressions trên production-equivalent SQL host. Không generic workflow framework.

### Task 3: Inbox image UI và fixture acceptance phần chuẩn bị

**Modify:** ChatArea/types/ConversationList/ConversationHistoryReader; **Create:** PaymentImageMessage và focused browser tests; fixture bridge mở rộng có kiểm soát. **Interface:** response/blob routes đã đạt từ1–2, synthetic immutable snapshots test-only.

- [ ] RED image load/error/abort/switch/logout, structured copy/error, dialog keyboard/Escape/focus; textsent+imagefailed/unknown độc lập, no manualsend retry unknown.
- [ ] Implement UI; GREEN frontend build/affected Inbox/BankSettings/AI tabs. No QR package/provider call.
- [ ] Rebuilt native runtime with realSQL/API and fake Graph; MCP Admin/Sale desktop/mobile preview/copy/reload/takeover, screenshot `T10-B-image-delivery-preparation.png`; ảnh fixture gắn nhãn trong evidence, không gọi nó là VietQR được verify.
- [ ] Independent Spec+Quality review trên delta, fix/rereview, source freeze, cleanup/evidence. **Đạt mốc chuẩn bị không tick T10-B**; master vẫn19/47.

### Task 4: Hoàn tất QR khi người dùng tích hợp sau

**Create lúc đó:** `Infrastructure/Payments/VietQrBuilder.cs`, `Api/Services/Orders/PaymentInstructionBuilder.cs`, `Api.Tests/Orders/VietQrTests.cs`; package/config/transport thay đổi theo provider đã chọn, không scaffold mọi vendor trước.

- [ ] Freeze đúng profile/account/amount/description limits; spec yêu cầu nguyên `PC`+ULID28ký tự. Không cắt mã/round amount hoặc tự đổi format. T10-A1–34account không chứng minh mọi QR profile chấp nhận.
- [ ] Preserve contract `BuildPayload(string bankBin,string account,long amountVnd,string orderCode)` nếu dùng local EMV builder. Nếu user chọn vendor API, chốt interface async/error/timeout và kiểm response PNG/payload+snapshot, không ép remote client vào synchronous method hoặc network trong checkout transaction.
- [ ] RED golden TLV/CRC + independent decoder:320000VND,0đầu account, nguyên code28, invalid/overflow/profile bounds; QR và bank text từ cùng immutable input. Decoder khác encoder, không chỉ assert encoder output bằng chính nó.
- [ ] Bind env có validation đúng provider; Enabledfalse→stable unavailable/no outbound payment creation, không startup crash toàn app. Enabledtrue thiếu required config→failclosed, không fallback QR giả. Không provider credentials trên browser/DTO/log.
- [ ] Chốt một public-image/upload transport, verify asset publication scope; GREEN full B suite + MCP screenshot `T10-B-payment-delivery.png`, final review/evidence. Meta/live/bank app scan acceptance vẫn riêng T16.
- [ ] Chỉ sau mọi B gate mới master20/47đạt,27mở, đủ điều kiện bắt đầu C; parent T10/UI05/B03 tiếp tục mở tới D.

## 7. Test commands và điều phối

Commands dự kiến, chưa chạy trong lượt phân tích:

```powershell
$env:PHARMACHAT_SKIP_DOTENV='1'
dotnet test tests/PharmaChat.Api.Tests/PharmaChat.Api.Tests.csproj --filter 'FullyQualifiedName~OutboundQueueTests|FullyQualifiedName~MetaServiceTests'
dotnet test tests/PharmaChat.IntegrationTests/PharmaChat.IntegrationTests.csproj --filter 'FullyQualifiedName~PaymentDeliveryTests|FullyQualifiedName~DurableMessageFlowTests|FullyQualifiedName~DurableWebhookWorkerTests|FullyQualifiedName~JobRecoveryTests|FullyQualifiedName~TakeoverTests|FullyQualifiedName~MigrationUpgradeTests|FullyQualifiedName~BankSettingsTests'
dotnet build tests/PharmaChat.E2E.Runtime/PharmaChat.E2E.Runtime.csproj
npm --prefix src/pharmachat-web run build
dotnet test tests/PharmaChat.E2E.Tests/PharmaChat.E2E.Tests.csproj --filter 'FullyQualifiedName~PaymentDeliveryTests|FullyQualifiedName~InboxModeTests|FullyQualifiedName~Settings.BankSettingsTests'
```

Renderer/decoder tests `VietQrTests` chỉ thêm vào matrix khi thực sự tích hợp. Native/MCP fixtures phải giữ private credentials ngoài public artifacts; ownership một runtime/test runner, không tranh ports. Reviewer đọc độc lập queue/assets/UI; một writer thực hiện shared message/schema/job changes theo dependency.

## 8. Kết quả phân tích và giới hạn

Self-review: requirements image/type/tenant/private asset/retry/fence/UI/copy đều có test owner; năm Review Focus lần lượt ở Tasks2,2,1+3,4,3+4. Full QR requirement được ghi deferred, không bị xóa khỏi gate. Contracts C#/TS phải cùng naming/nullability; data source cho copy/QR/text là một snapshot, không current bank.

Đã xác minh live source/T10-A14hash và ledger, dùng một subagent read-only chuẩn bị phần queue/delivery. Chỉ tạo tài liệu này và mirror root; không sửa app/tests/config/ledger, chạy tests/build/runtime/MCP, gọi provider/web hoặc đọc actual.env. Các references QR/vendor ở B03 là tra cứu cũ chưa refresh; không coi đó là compatibility hiện hành.

Rủi ro chính: FIFO/dependency và takeover là shared critical path; thiếu profile có thể làm account/code28không encode được; production image transport cần được xác minh. Chuẩn bị thành công giúp giảm công việc tích hợp sau, nhưng không tự hoàn tất T10-B hay mở T10-C.
