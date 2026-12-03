# PharmaChat — thiết kế hoàn thiện pilot bán hàng AI

> Cleanup19/11/2026: xem [trạng thái và quy tắc kiểm chứng](../CURRENT-STATE.md). PASS/count cũ là lịch sử; tests/evidence/prototype cũ đã xóa. Các ca/lệnh kiểm thử trong plan là yêu cầu cần tạo lại khi triển khai. Vị trí lưu screenshot/log/evidence theo AGENTS hiện hành, ưu tiên thư mục ngoài repo thay các đường dẫn evidence lịch sử bên dưới.

**Tổ chức implementation29/10:** đã duyệt [bảng task theo phiên](../plans/2026-10-29-session-task-plan.md), mặc định một child task/phiên. T06 còn sáu child; T07–T16/UI04–UI09 có breakdown tương ứng. Spec này giữ hợp đồng nghiệp vụ/UI; trạng thái và task tiếp theo lấy từ bảng29/10, không từ lịch gộp cũ. Cập nhật tài liệu không hoàn thành thêm task implementation.

Ngày: 2026-10-28. Cập nhật29/10, phiên bản: 1.5 — toàn bộ chi phí AI, USD, cấu hình dev-only; T06.1–3/UI03-A/B đã kiểm chứng; T06.4–5/UI03-C và T06/UI03 tổng thể còn mở.

### Quyết định mới nhất — cấu hình môi trường và Dashboard chi phí AI

Người dùng đã duyệt [thiết kế AI usage/cost](2026-10-28-ai-usage-cost-design.md). Admin/Sale đều xem `/ai-costs`, lịch sử từng actual call và nguồn hội thoại/job. Không user nào sửa LLM, embedding, đơn giá hoặc ngân sách; chỉ dev quản lý bằng môi trường và chạy công cụ test/reindex. Website chỉ đọc status/progress, không Save/Test/Reindex provider. Chỉ USD. Shared key LLM/embedding có điều kiện cùng provider/endpoint và capability thực tế. Thiết kế này thay thế provider settings editable trước đây. [Plan T06.1–T06.5/UI03 — tham chiếu sau cleanup](2026-10-28-ai-usage-cost-design.md) lưu tiến độ; T06.1–3/UI03-A/B đã đạt gate: [T06.1 — tham chiếu sau cleanup](../CURRENT-STATE.md), [T06.2 — tham chiếu sau cleanup](../CURRENT-STATE.md), [T06.3 — tham chiếu sau cleanup](../CURRENT-STATE.md). Tiếp theo T06.4 report rồi T06.5/UI03-C dashboard/history.

### Baseline kế thừa sau kiểm toán SDD cũ

SDD tháng 9 có implementation tới Phase 4 (Admin + self-learning); xem [kiểm toán từng task — tham chiếu sau cleanup](../CURRENT-STATE.md). Thiết kế này nâng cấp nền đã có và bổ sung luồng đơn hàng. KB/version/deploy, Admin, suggestion API/UI và Markdown draft được kế thừa theo phần còn phù hợp. T06–T08/T12–T13 chưa hoàn thành không có nghĩa các chức năng nền đó chưa tồn tại. Giữ SPEC cũ để truy vết acceptance/engineering rules; scope xung đột theo thiết kế này. Roadmap pilot 15/10 dùng cách đánh số phase khác và báo cáo baseline ban đầu phản ánh thời điểm trước T01.

### Bổ sung UI đã được yêu cầu: thiết kế chi tiết và tiếp nối session

Người dùng xác nhận các màn Stitch là prototype và chỉ triển khai những phần thuộc phạm vi PharmaChat. [UI spec](2026-10-28-pharmachat-ui-spec.md) là hợp đồng chi tiết cho từng vùng, control, state, responsive và bảng giữ/điều chỉnh/lược bỏ; [UI plan](../plans/2026-10-28-pharmachat-ui-plan.md) chia UI01–UI09 và map dependency T05–T16. Prototype gốc đã xóa theo yêu cầu19/11/2026; UI hiện hành và UI spec là tham chiếu tiếp tục. UI01 có [evidence shell — tham chiếu sau cleanup](../CURRENT-STATE.md); UI02 có [evidence Inbox/T05 — tham chiếu sau cleanup](../CURRENT-STATE.md). UI03–UI09 còn theo kế hoạch.

### Bổ sung T04 đã duyệt: Agent + Worker và realtime

Webhook xác thực HMAC và Page/tenant, commit receipt/message/Agent job trước ACK. Channel đánh thức worker ngay sau commit; SQL polling phục hồi khi mất tín hiệu hoặc restart. Mặc định hai hội thoại gọi Agent và hai hội thoại gửi Meta song song, cấu hình được; một turn mỗi hội thoại và gửi theo thứ tự SQL. Send retries dùng câu trả lời đã lưu.

Tin và trạng thái có sequence/revision/client request ID. SQL realtime outbox commit cùng business data; dispatcher độc lập phát sự kiện invalidation theo tenant, website đọc snapshot SQL có quyền truy cập. Một SignalR connection; reconnect join lại hội thoại và tải bù danh sách/detail. UI thể hiện Agent processing và queued/sending/sent/retry/failed/delivery_unknown. `sent` nghĩa Meta trả message ID, không đồng nghĩa delivered/read. Timeout hoặc crash sau dispatch chuyển unknown, không blind retry. Rejection có kết quả rõ mới retry 5s/30s/2m/10m/30m và Retry-After, tối đa năm retries.

Đo queue, Agent (gồm RAG phía Agent), Meta, outbox và UI riêng. Mục tiêu webhook→Inbox P95 <1s, commit→UI P95 <500ms; ước tính câu trả lời thường 5–15s phụ thuộc provider. Chưa có đo live thì không xem các con số này là cam kết đã đạt. T05 đã thực thi takeover/persona/escalation theo evidence local, chưa nghiệm thu provider live.

**Trạng thái:** thiết kế đã được duyệt. T01–T05/UI01–UI02 và T06.1–3/UI03-A/B đã triển khai, kiểm chứng local. T06.3 có [evidence — tham chiếu sau cleanup](../CURRENT-STATE.md) và [hướng dẫn vận hành](../../operations/ai-provider-generations.md). Tiếp theo T06.4–5/UI03-C; parent T06/UI03, T07–T16/UI04–UI09 còn mở. Chưa commit/push/deploy hoặc nghiệm thu provider live.

**Thay thế:** các quyết định khác biệt trong pilot 2026-10-15 và `PharmaChat-SDD/docs/DESIGN_DOCUMENT.md`. Hiện trạng implementation xem [báo cáo đối chiếu — tham chiếu sau cleanup](../CURRENT-STATE.md). Kế hoạch xem [completion plan](../plans/2026-10-28-pharmachat-completion-plan.md).

## 1. Mục tiêu và ranh giới

PharmaChat tư vấn bán hàng qua Facebook Messenger, dùng giọng tư vấn Dược sĩ Huyền, thu thập thông tin khách, tự tạo đơn khi khách muốn thanh toán, gửi thông tin ngân hàng bằng text và ảnh QR. Khi khách báo đã chuyển khoản trong hội thoại, hệ thống ghi nhận, thông báo cho nhân viên và cập nhật trang quản lý/thống kê đơn.

Hoàn tất phạm vi tại thời điểm ghi nhận **khách báo đã thanh toán**. Không tích hợp ngân hàng để xác minh tiền vào, không thực hiện giao hàng, xuất kho, vận đơn, hoàn tiền hay quy trình thực hiện đơn sau đó.

Pilot một doanh nghiệp, một sale hiện tại; Admin và Sale cùng dùng các nghiệp vụ và xem chi phí AI. Giữ tenant isolation ở API, SignalR, SQL, job, file, Qdrant và xuất dữ liệu. LLM/embedding/giá/ngân sách do dev cấu hình bằng môi trường, không Admin/Sale chỉnh trên website.

### Các lựa chọn đã cân nhắc

| Nội dung | Chọn | Lý do |
|---|---|---|
| Hoàn thiện nền .NET hay chuyển backend | Giữ .NET + Agent gRPC + React | Tận dụng code/test hiện có, không thêm đợt migration backend |
| Nhân viên xác nhận trước khi tạo đơn hay AI tự làm | AI tự tạo đơn sau ý định thanh toán và validation | Đúng luồng End to End người dùng yêu cầu |
| RabbitMQ/Redis hay SQL jobs | SQL Server + hosted workers | Pilot nhỏ; dữ liệu và pending work cần bền vững |
| Sheets là nguồn hàng hay nơi xuất đơn | RAG là nguồn sản phẩm; Sheets nhận export | Theo quyết định mới nhất của người dùng |
| Nhiều tài liệu active trong một nhóm hay thay cả nhóm | Một version chứa trọn nội dung nhóm | Phù hợp file tổng, rõ publish/restore |
| Chỉ duyệt tay hay auto có điều kiện | Có cả hai; mọi nhóm đều có thể auto | Bằng chứng và mâu thuẫn quyết định việc giữ pending |

## 2. Yêu cầu đã chốt

| ID | Yêu cầu |
|---|---|
| CHAT-01 | AI tư vấn bằng giọng Dược sĩ Huyền; thông báo thiếu dữ kiện cho nhân viên ở kênh nội bộ |
| CHAT-02 | Không gửi câu “chưa đủ thông tin” hoặc lỗi kỹ thuật/cost cap cho khách; dùng lời chờ tự nhiên, không tự bịa giá/tồn/công dụng |
| CHAT-03 | Nhân viên phải bấm Tiếp quản trước khi gửi; AI dừng ở human mode; mọi nhân viên cùng tenant có thể trả lời |
| CHAT-04 | Giao lại cho AI tiếp tục với history và thông tin khách đã được cập nhật |
| MSG-01 | Webhook xác thực, lưu bền trước ACK, chống trùng; gửi AI và sale qua một luồng durable delivery |
| ORDER-01 | AI thu thập dữ liệu, tạo đơn không cần sale phê duyệt khi khách muốn thanh toán |
| ORDER-02 | Sản phẩm, đơn giá và tồn lấy từ RAG; server tính tiền và lưu snapshot nguồn |
| PAY-01 | Gửi cả text ngân hàng và ảnh QR chứa đúng số tiền, mã đơn trong nội dung chuyển khoản |
| PAY-02 | Khách báo thanh toán → ghi nhận một lần, thông báo nội bộ, cập nhật thống kê; không coi là ngân hàng đã xác nhận |
| REPORT-01 | Website có Orders, Dashboard, lọc/tìm/chi tiết và tải Excel |
| SHEET-01 | Có nút ghi trực tiếp các đơn được chọn/lọc vào Google Sheet đã kết nối |
| KB-01 | Workspace quản lý nhóm, tài liệu, nội dung, phiên bản; upload một file vào nhóm được chọn |
| KB-02 | Hỗ trợ `.docx`, `.xlsx`, `.csv`, `.pdf`, `.txt`, `.md` |
| KB-03 | Publish/restore/compare; mỗi version thay toàn bộ nội dung nhóm |
| KB-04 | Chỉ Qdrant vector search; cấu hình embedding, lọc tenant + active version; không LLM retrieval fallback |
| LEARN-01 | Đề xuất có evidence, duyệt tay hoặc tự duyệt có điều kiện trên mọi nhóm kể cả giá/tồn |
| JOB-01 | Xử lý nền, tiến trình, retry và thông báo bền vững |
| UX-01 | Dùng UI spec và UI hiện hành làm tham chiếu UI; chỉ render chức năng trong scope, với trạng thái/API/quyền thật theo UI spec |
| UX-02 | Lưu chi tiết component/state/contract/acceptance và task UI theo dependency trong repository để session mới tiếp tục được |
| AI-01–18 | Toàn bộ chi phí AI, ledger từng attempt, USD, dev-only config, quyền chỉ đọc, legacy/unknown và generation; tiêu chí đầy đủ trong AI usage/cost design |

### Không thuộc phạm vi

Bulk upload; tự phân loại tài liệu; kiểm thử Q&A, sinh câu hỏi tự động, accuracy scoreboard; SQL/full-text/LLM thay Qdrant để tìm tri thức; Instagram; nhiều tenant trên UI; phân công sale độc quyền; cổng thanh toán/webhook ngân hàng; đồng bộ danh mục từ Sheets; kho/vận chuyển sau thanh toán; nhiều API instance/backplane.

Kiểm thử phần mềm cho tenant, publish, đơn và job vẫn bắt buộc. Việc bỏ chức năng Q&A dành cho người dùng không có nghĩa bỏ regression tests của hệ thống.

## 3. Mặc định kỹ thuật được đề xuất trong bản chi tiết

Các mục dưới đây chưa được hỏi thành lựa chọn riêng trong brainstorming. Chúng là mặc định để kế hoạch có thể thực hiện; được nêu rõ để người dùng review, không ghi thành yêu cầu họ đã phát biểu.

| Mục | Mặc định |
|---|---|
| Thông tin checkout | Tên người nhận, số điện thoại, địa chỉ nhận hàng; không thu thập dữ liệu không cần cho đơn |
| Phí giao hàng/giảm giá | Chỉ tính khi có chính sách rõ trong RAG đang active; không tự giả định bằng 0 nếu còn khoản phí chưa biết |
| Learning | Giữ chu kỳ 12 giờ của pilot cũ, bật/tắt và manual/auto lưu SQL; mặc định manual khi chưa có lựa chọn lưu |
| File | Tối đa 10 MiB/file; PDF có text, chưa có OCR; file chỉ có ảnh được báo rõ cho người upload |
| Sheets auth | Service account cho bảng dùng chung của công ty; Admin kết nối credential write-only và Spreadsheet ID/tab, chia sẻ quyền Editor cho account đó |
| Sheets semantics | Xuất theo thao tác bấm nút; xuất lại cập nhật theo mã đơn, không append trùng; chưa tự đồng bộ liên tục hoặc đọc sửa đổi từ Sheets |
| Giỏ hàng | Lưu cart trong SQL, chưa tính là đơn cho tới khi tạo order thành công |
| Số tiền | VND nguyên đồng, quantity nguyên dương, tính bằng decimal/checked arithmetic; không dùng floating point |
| Tồn kho | Là snapshot được công bố trong RAG, không phải sổ kho realtime; không tự ghi giảm tồn hoặc giữ chỗ trong KB |
| Dashboard | Múi giờ Asia/Ho_Chi_Minh; lưu timestamp UTC; mặc định 30 ngày gần nhất |

Trước pilot cần cung cấp tài khoản ngân hàng, phí/chính sách bán hàng, file KB thực tế, credential/provider hợp lệ, Page test và bảng Sheets. Đây là dữ liệu cấu hình để nghiệm thu, không phải lý do dừng soạn spec/kế hoạch hoặc phát triển với fixtures.

## 4. Kiến trúc và quyền

```mermaid
flowchart TD
    M[Messenger] --> W[API xác thực webhook]
    W --> S[(SQL: inbound, messages, jobs)]
    S --> A[Worker gọi Agent gRPC]
    A --> R[Qdrant vector retrieval]
    R --> A
    A --> V[API kiểm tra mode và sales action]
    V --> S
    S --> O[Worker gửi Meta text hoặc ảnh]
    O --> M
    S --> H[SignalR và notifications]
    H --> U[React Inbox, Orders, Dashboard, KB, Settings]
    U --> E[Excel download / Sheets export job]
    E --> G[Google Sheets]
```

Giữ solution và thư mục hiện tại. SQL Server là nguồn sự thật cho business state, audit, nghiệp vụ settings, usage và pending jobs. Provider/pricing/budget lấy từ môi trường; SQL chỉ giữ metadata generation/config snapshot không secret, không là nguồn sửa provider key. Qdrant chứa vector của nội dung KB và memory đã kiểm soát. API sở hữu thay đổi order/message/mode; Agent trả nội dung và đề xuất action, không tự ghi đơn hoặc tự gửi Graph. Không thêm một lớp Application pass-through chỉ để đạt nhãn kiến trúc.

### Phân quyền

- `staff`: Admin hoặc Sale trong tenant hiện tại; inbox, tiếp quản, đơn/dashboard/export, KB, learning, đọc chi phí AI/runtime/embedding status và các nghiệp vụ hiện có.
- Không cấp quyền provider/budget write/test/reindex qua HTTP cho role nào. Công cụ dev dùng môi trường và hạ tầng nội bộ, không dùng JWT Admin làm đường sửa config. Mọi API vẫn có policy, ẩn nút UI không thay quyền server.
- Cấu hình ngân hàng và kết nối Sheets cho staff theo quyền nghiệp vụ pilot; không trả credential đã lưu về frontend. Admin thực hiện thiết lập ban đầu trong hướng dẫn vận hành.
- Đăng ký user phải thuộc tenant trong JWT, không nhận slug làm authority. Refresh từ chối user/tenant inactive; access token đã cấp có TTL và không được coi là bị thu hồi tức thì nếu chưa có kiểm tra trạng thái server.
- Webhook tenant được resolve từ Page đang active sau HMAC; job tạo scope với tenant trước khi resolve DbContext.
- Agent API key độc lập với LLM và embedding. Provider key chỉ từ môi trường; embedding có thể dùng chung LLM key theo điều kiện trong AI usage/cost design. Secret nghiệp vụ SQL khác dùng cơ chế mã hóa/key ring bền phù hợp; DTO/log không chứa token, key suffix/hash hoặc raw provider response có credential.

## 5. Inbox và tiếp quản

Conversation có `ReplyMode = ai | human`, `ModeRevision` tăng mỗi lần đổi mode. Không dùng status open/closed làm mode. Lưu actor và timestamp để audit, không dùng actor làm người sở hữu độc quyền.

**Đã triển khai T05/UI02:** migration0007, atomic mode API/SQL fence và Inbox; [evidence/tests/ảnh — tham chiếu sau cleanup](../CURRENT-STATE.md). Mode endpoints là `/api/chat/conversations/{id}/takeover` và `/return-to-ai`, body `{expectedRevision}` dùng mode revision. Staff reply mang `expectedModeRevision` và `clientRequestId`; idempotent lookup trả lại yêu cầu đã nhận trước khi kiểm tra mode mới. Actor name lấy từ detail, không từ client. Mode conflict trả409 và giữ draft.

| Hành động | Quy tắc |
|---|---|
| Khách nhắn trong AI mode | Lưu ngay, enqueue Agent turn tuần tự theo conversation |
| AI cần bổ sung dữ kiện | Tạo notification với câu hỏi/nguồn/lý do nội bộ; nhắn khách “Để Huyền kiểm tra lại thông tin này cho anh/chị nhé.” và tiếp tục phần đã biết |
| Staff gửi khi AI mode | API trả `409 takeover_required`; composer disabled kèm nút Tiếp quản |
| Bấm Tiếp quản | Atomic update mode/revision, audit, hủy job AI chưa dispatch; thông báo UI |
| Staff gửi trong human mode | Bất kỳ staff cùng tenant; lưu message + outbound job trong cùng transaction |
| Khách nhắn trong human mode | Lưu/broadcast/notify, không enqueue AI trả lời |
| Giao lại AI | Đổi mode/revision, dùng toàn bộ history phù hợp; không phát lại từng tin cũ thành nhiều reply |

Worker so sánh mode/revision lúc bắt đầu, trước commit AI action và ngay trước Meta dispatch. Kết quả Agent cũ và outbound AI chưa gửi sẽ chuyển `suppressed`. Cần chung conversation dispatch lock giữa takeover và dispatch decision. Một HTTP send đã được Meta nhận trước thời điểm takeover commit không thể thu hồi; UI không hứa chặn được tin đã rời hệ thống.

Thông báo nội bộ lưu SQL, có trạng thái đã đọc, tenant/conversation/order/job liên quan và dedupe key. SignalR chỉ đẩy ID/payload server; mất kết nối thì refresh từ SQL. Escalation không tự chuyển human mode; staff chọn Tiếp quản.

Persona áp dụng cho reply bình thường, chờ thông tin, provider lỗi và cost cap. Dùng tên/giọng Huyền do doanh nghiệp cấu hình, không bịa việc đã kiểm tra hồ sơ hoặc bằng cấp. Không hiển thị “AI lỗi”, “hết budget”, “chưa đủ thông tin” cho khách. Compliance Rx/severity vẫn chạy trước và sau LLM, không vì persona mà bỏ qua.

## 6. Message và job bền vững

### Nhận tin

1. Xác thực HMAC và payload. Resolve Page/tenant; bỏ qua echo/delivery/read không cần xử lý bán hàng.
2. SQL transaction ghi inbound event với unique `(tenant_id, page_external_id, provider_message_id)`, contact/conversation/message và job xử lý.
3. Commit thành công mới ACK 200. Duplicate mid ACK 200 và không enqueue lại. SQL không khả dụng trả lỗi để provider retry.
4. Worker xử lý mỗi conversation theo thứ tự receipt sequence SQL; truyền history cũ một lần, không lặp current message trong History và UserText.

### Gửi tin

Message, order mutation, audit/notification và outbound jobs tương ứng được commit cùng transaction khi là một hành động nghiệp vụ. Text/QR là hai job có thứ tự, payload lấy từ order snapshot, không từ chuỗi LLM. Job lưu page ID/recipient và message ID, không lưu Page access token trong payload.

`pending → running → succeeded | retry_wait | failed | delivery_unknown | suppressed` là trạng thái job. Claim bằng SQL transaction/lease, `UPDLOCK, READPAST, ROWLOCK` trên record phù hợp. Heartbeat và lease recovery cho job có thể chạy lại; fencing token chống worker cũ commit sau khi lease bị worker khác lấy. Không dùng lease recovery để tự gửi lại job Meta mà kết quả remote chưa rõ.

- Retry transient trước khi biết remote accepted: backoff 5s, 30s, 2m, 10m, 30m; tối đa 5 lần retry. Tôn trọng Retry-After.
- 4xx quyền/token/dữ liệu: failed, thông báo staff; không retry vô hạn.
- Timeout/crash sau khi request có thể đã tới Meta: `delivery_unknown`, hiển thị để kiểm tra/retry thủ công có cảnh báo nguy cơ trùng. SQL outbox không bảo đảm exactly-once ở provider không có idempotency key.
- Provider message ID hợp lệ mới đánh dấu sent. Cùng logical job không được hai worker dispatch đồng thời.

Các job KB/learning/Sheets có progress phase, completed/total, lỗi ngắn đã bỏ secrets, attempt, next run. Job row là nguồn progress, SignalR hỗ trợ UI. Danh sách có phân trang, không đưa transcript hoặc credential vào notification chung.

## 7. RAG workspace và tài liệu

### Mô hình nhóm và version

`KbModule` là “nhóm” trên UI; mỗi nhóm là một bộ nội dung hoàn chỉnh. Có một `ActiveVersionId` hoặc null. Mỗi version lưu full content, checksum, source document metadata, created actor/time, embedding generation và trạng thái publish.

- Upload **một file** vào nhóm đã chọn tạo draft mới chứa toàn bộ nội dung file; không tự ghép với file trước và không tự phân loại.
- Draft sửa được. Nội dung version đã từng publish là immutable; muốn sửa phải tạo draft khác. So sánh hai version bất kỳ cùng nhóm, hiển thị thêm/xóa/đổi.
- Publish cần preview thay toàn bộ nội dung nhóm; không gọi file mới là “bổ sung” vào version active.
- Restore chọn một version **đã từng publish**, tạo operation mới và đi qua cùng pipeline publish; không chọn draft chỉ vì số version nhỏ hơn.
- Archive group loại khỏi retrieval nhưng giữ history và nguồn đã được order tham chiếu.

### File ingestion

Lưu file gốc với storage key ngẫu nhiên trong persistent volume ngoài webroot, SQL metadata (tenant/group/version, tên gốc, MIME, extension, size, SHA256, actor). Mọi download kiểm tra tenant. Không dùng tên khách tải lên làm đường dẫn.

Extractor trả normalized Markdown và lỗi có cấu trúc. DOCX giữ paragraph/table; XLSX đọc tất cả sheet và giữ cột rỗng; CSV có quoted cells, delimiter và encoding hợp lệ; TXT/MD UTF-8; PDF trích text. Reject extension/MIME sai, file rỗng/hỏng/password-protected, quá 10 MiB; kiểm soát expanded zip size/cell count trước xử lý DOCX/XLSX. UI/backend cùng giới hạn.

PDF scan không có text báo “Tệp PDF chưa có văn bản có thể trích xuất”; không kích hoạt version rỗng. File lỗi giữ draft/error và bản active tiếp tục phục vụ.

### Publish an toàn

1. Chụp draft content checksum, expected active ID, embedding config generation; khóa chỉnh sửa draft cho operation đang chạy.
2. Tạo chunks và embed/upsert vào Qdrant với deterministic point IDs; đủ chunk count, đúng dimension và metadata mới đủ điều kiện kích hoạt.
3. SQL transaction kiểm tra content không đổi, expected active/config generation chưa đổi; atomically đổi active ID, archive bản cũ, audit và đánh dấu operation thành công.
4. Nếu conflict: không overwrite bản vừa publish của người khác; đánh dấu needs_review và cho tạo lại job từ bản mới nhất.
5. Chỉ dọn vector cũ sau SQL commit và sau các request dùng snapshot cũ kết thúc. Lỗi cleanup không làm rollback active mới. Không xóa file/version mà đơn đang tham chiếu.

Không có transaction phân tán SQL–Qdrant: vector chưa active có thể tồn tại khi crash, nhưng retrieval bắt buộc lọc active nên chưa được phục vụ. Retry publish dùng same operation/checksum để không tạo phiên bản trùng.

### Retrieval và embedding

- Embedding query → Qdrant vector search; filters gồm tenant, module nếu có, **SQL-resolved active version IDs**, embedding generation. Sau kết quả tiếp tục hậu kiểm metadata.
- Resolver bắt buộc; không có active versions trả no-hit, lỗi SQL/Qdrant/provider trả unavailable. Không bỏ filter khi resolver lỗi.
- Qdrant unavailable hoặc không có bằng chứng → thông báo nội bộ + lời chờ tự nhiên, không dùng kiến thức LLM để bịa facts bán hàng.
- Đọc SQL content theo version/chunk ID sau retrieval để xác thực nguồn hoặc hiện diff là được phép; không dùng SQL text search làm đường truy xuất KB khác.
- Cấu hình embedding do dev cấp bằng môi trường: provider OpenAI-compatible, endpoint, model, dimension, giá và key; website chỉ đọc trạng thái. Test thật qua dev command mới kiểm chứng capability/dimension, không tự gọi provider khi mở màn hình.
- Đổi model/dimension tạo generation/collection mới. Dev giữ profiles active/candidate trên API/Agent, enqueue reindex bằng công cụ nội bộ; worker reindex mọi active group, kiểm count/checksum/host capability rồi CAS active generation + manifests trong một SQL transaction. Retrieval dùng snapshot/profile cũ tới khi mới sẵn sàng; fail giữ nguyên. Không trộn dimension hoặc query vector cũ bằng model mới; đổi giá/key không tự reindex. Xem chi tiết AI usage/cost design mục9.

## 8. Đề xuất tri thức và auto-review

Nguồn: câu hỏi lặp, nội dung cần kiểm tra, trả lời của staff và tài liệu có nguồn. Lặp câu hỏi giúp ưu tiên, không phải bằng chứng cho câu trả lời. Không dùng câu AI đã sinh hoặc lời khách tự khẳng định giá/tồn làm bằng chứng duy nhất.

Suggestion lưu target group, base version/checksum, câu hỏi/nội dung đề xuất, evidence refs (document/message/staff actor/time), proposed changes, review decision/reason, reviewer/model/config revision và published version/job. PII được bỏ khỏi nội dung KB trước review/publish.

### Bổ sung đã duyệt: hội thoại → Markdown (2026-10-28)

Đánh giá từng đoạn đã giải quyết một vấn đề, gồm câu hỏi, ngữ cảnh, câu trả lời cuối và đính chính phía sau. Nguồn ứng viên: staff sửa AI, giải đáp kiến thức mới, làm rõ sản phẩm/chính sách hoặc giải thích hiểu nhầm. Một hội thoại có thể sinh nhiều đề xuất theo chủ đề. Chào hỏi, thông tin riêng của đơn và đoạn chưa có kết luận không tự trở thành kiến thức chung.

Điều kiện: có giá trị tái sử dụng; nguồn xác thực; đủ đối tượng/điều kiện/ngoại lệ; không mâu thuẫn active content; còn hiệu lực; PII đã bỏ; compliance đạt. Giá/tồn/khuyến mãi cần SKU, đơn vị, phạm vi và hiệu lực rõ; giá riêng của khách không thành giá chung, tồn lịch sử không thành tồn hiện tại. Tần suất chỉ ưu tiên, điểm tự tin AI không thay evidence. Đủ điều kiện → auto khi bật auto; thiếu/mâu thuẫn → pending kèm lý do; trùng/không phù hợp → bỏ qua có lý do.

Tri thức sau review được chuẩn hóa thành tài liệu nguồn `.md`, gồm tiêu đề, phạm vi, nội dung tư vấn, điều kiện/ngoại lệ, hiệu lực và tham chiếu bằng chứng. Actor/model/config/source message được quản lý trong metadata có tenant scope, không chép transcript/PII vào phần tri thức. Qdrant chứa chunks/vectors của Markdown; file nguồn theo version là nội dung đầy đủ của nhóm. Materializer merge thay đổi vào toàn bộ Markdown active, giữ phần không đổi, tạo bản `.md` bất biến mới và diff; chỉ active sau pipeline publish thành công. Không thay cả nhóm bằng một mẩu Q&A. Triển khai tại T12–T13, dùng nền jobs T03.

| Trạng thái | Ý nghĩa |
|---|---|
| pending | Chờ review hoặc điều kiện chưa đạt; lưu lý do |
| approved | Đã duyệt nội dung, chưa đồng nghĩa đang active |
| publishing | Đang tạo full version và embed |
| deployed | Version kết quả đã active |
| rejected | Staff từ chối và ghi lý do |

Manual mode: staff xem evidence + diff, sửa/duyệt/từ chối. Duyệt tạo full replacement draft và enqueue publish, không chỉ tạo file Q&A rời.

Auto mode: **mọi nhóm đều đủ điều kiện tham gia**, kể cả sản phẩm, giá, tồn. Reviewer phải trả kết quả có cấu trúc: đủ bằng chứng, evidence hợp lệ/còn hiệu lực, không mâu thuẫn, target đúng, không vi phạm compliance, không còn PII và không có trường còn mơ hồ. Kiểm tra deterministic xác minh refs tồn tại, tenant, schema số tiền/số lượng. Không dùng ngưỡng “AI tự chấm cao” thay bằng chứng.

Nếu reviewer/schema/source check lỗi, thiếu chứng cứ, có mâu thuẫn hoặc base version đổi: giữ pending và ghi lý do. Nếu đạt, merge thay đổi vào toàn bộ nội dung active; giữ phần cũ còn hợp lệ; publish qua cùng pipeline. Sau SQL activation mới `deployed`. Lỗi embedding không làm mất bản active và không báo đã học xong.

Không có Q&A test, accuracy score hoặc sinh câu hỏi làm gate. Giữ log quyết định/evidence để truy vết. Scheduler lưu `next_run_at` trong SQL, một tenant chỉ có một learning run đang chạy; restart không chạy trùng. Mặc định mỗi 12 giờ, có Run now và enable/manual/auto.

## 9. Từ RAG đến giỏ hàng có kiểm chứng

RAG snippets là bằng chứng văn bản, chưa phải contract cho giá/tồn. Không cho LLM tự điền một giá hợp lý hoặc tự tính total.

Agent trả đề xuất action có schema: `update_cart`, `request_checkout`, `report_payment`, `escalate`, kèm product code/quantity/customer fields, evidence IDs, order code khi có, source message ID. API kiểm tra tenant/conversation, mode/revision và nguồn trước mutation. Không nhận tenant/đơn giá/tổng tiền/ngân hàng do LLM làm authority.

Đối với checkout tự động, nội dung hàng hóa cần nhận diện duy nhất product code, tên, đơn vị bán, giá VND và tồn tại một source row/section có thể kiểm chứng. Đề xuất chuẩn hóa bảng KB với cột `product_code | name | unit | price_vnd | stock_quantity`; RAG vẫn tìm nội dung, server parse lại đúng source row thuộc active version. Các nội dung tự do khác vẫn dùng tư vấn; facts checkout không parse rõ thì thông báo staff, không tự tạo đơn.

- Quantity nguyên dương; tổng quantity cùng product không quá tồn công bố trong RAG ở thời điểm checkout.
- Nguồn mâu thuẫn, không có giá/tồn hoặc SKU trùng không xác định: không checkout, xin kiểm tra bằng lời tự nhiên.
- Cart lưu customer fields, product refs, quantities, source versions và revision trong SQL. Không cần gọi đó là Order draft trên dashboard.
- Khi khách muốn thanh toán, API refresh facts từ source active. Nếu giá/đơn vị/sản phẩm/điều kiện phí khác điều đã tư vấn: thông báo thay đổi và yêu cầu khách đồng ý trước checkout.
- Snapshot tồn không phải cơ chế ngăn hai khách mua quá tồn thực tế; hệ thống không quản lý kho realtime trong phạm vi này. UI và tài liệu vận hành cần nói rõ giới hạn cho staff.

## 10. Đơn hàng và thanh toán

### Tạo đơn

Đủ thông tin nhận hàng, có ý định thanh toán rõ, cart validated và ngân hàng đã cấu hình: API tạo order ngay, không chờ sale approve. Unique `(tenant, conversation, checkout_cart_revision)` cùng source-message/action key chống retry tạo hai đơn. Khách lặp lại “gửi QR” nhận lại đơn đang chờ của cùng checkout, không tạo đơn mới.

Order code unique trong tenant, dạng `PC` + ULID; transfer description là code ASCII để giữ nguyên khi mã hóa QR. Order item snapshot gồm product/name/unit/quantity/unit price/line total, group/version/chunk/checksum, quoted stock và timestamp. Order lưu customer snapshot, subtotal, phí/giảm giá có nguồn, total, currency, bank snapshot và transfer description.

Server tính `total = Σ(quantity × unit_price) + shipping_fee − discount`, kiểm tra VND nguyên, total > 0 và không overflow. Published KB thay đổi sau đó không sửa đơn đã tạo. Khi có đơn chờ, giữ nguyên amount/QR; muốn đổi cart phải xác nhận checkout mới, giữ lịch sử đơn cũ và không nhận định nhầm việc trả tiền cho đơn nào.

### Trạng thái

| Trạng thái | Nhãn UI | Chuyển trạng thái |
|---|---|---|
| awaiting_payment | Chờ khách thanh toán | Order transaction tạo thành công |
| customer_reported_paid | Khách báo đã thanh toán | Nhận lời xác nhận rõ gắn với đúng order, hoặc staff ghi nhận từ lời khách |

Không có trạng thái `bank_verified`, `fulfilled`, `shipped`. Delivery status của text/QR và export status tách khỏi business state. Tạo đơn xong đã có mặt trên Orders; thông báo nổi bật “Có đơn hàng khách báo đã thanh toán” được tạo khi chuyển trạng thái thứ hai.

Customer report lưu message ID, timestamp, actor/source; unique event cho lần chuyển trạng thái. “Chưa thanh toán”, “sẽ chuyển”, câu hỏi, báo thanh toán đơn khác hoặc text không rõ không được đánh dấu paid. Nhiều đơn chờ thì hỏi mã đơn; không đoán gần nhất. Report lặp lại không tăng số đơn hay gửi notification trùng.

Human mode không chạy AI tư vấn hoặc tạo checkout tự động. Staff có thao tác “Ghi nhận khách báo đã thanh toán” gắn message của khách; thao tác này không xác minh tiền. Không chạy action từ Agent turn cũ sau khi staff đã tiếp quản.

### Bank text và QR

- Bank settings: bank BIN, bank name, account number, account name; validate trước cho phép checkout. Không nhận từ prompt khách.
- Text: mã đơn, sản phẩm/số lượng, số tiền VND, ngân hàng, số tài khoản, tên người nhận và nội dung chuyển khoản chính xác.
- QR image: dùng định dạng VietQR, amount + account + order code cùng snapshot với text; adapter tạo QR xác thực payload/CRC, không dùng LLM vẽ ảnh.
- Meta sender hỗ trợ attachment image; URL nếu cần chỉ public ảnh QR đã chọn xuất, không public file KB/transcript hoặc bearer token. Không nhúng địa chỉ/số điện thoại khách vào ảnh/URL QR.
- Hai phần có delivery status riêng. Lỗi gửi ảnh retry đúng ảnh của đơn, không tạo lại đơn hoặc gửi lại text đã sent. UI cho thấy text/QR failed/unknown để staff xử lý.

## 11. Website, dashboard và export

Navigation có Inbox, Orders, Dashboard đơn hàng, Knowledge Base, Chi phí AI (`/ai-costs`) và Settings. Admin/Sale cùng xem chi phí/status; LLM/embedding/ngân sách không có form ghi. Giữ Meta/users phù hợp quyền. Áp dụng phong cách prototype theo [UI spec mục 3–5](2026-10-28-pharmachat-ui-spec.md#3-đối-chiếu-từng-cụm-prototype-với-phạm-vi): sidebar/header/logo/token dùng chung; không thêm các menu khách hàng/kho hàng/clinical tools hoặc route giả để giống ảnh.

Đặc tả từng control, loading/empty/error/offline/conflict, mode/composer/delivery, Orders/detail/report, Dashboard, RAG/learning/settings/export, responsive và accessibility nằm trong UI spec. UI01–UI09 có ledger độc lập với T01–T16; API hoặc T04 đã hoàn tất không có nghĩa UI prototype đã được áp dụng. Mọi UI task vẫn cần Playwright thao tác và screenshot ứng dụng thật, không dùng ảnh Stitch làm evidence implementation.

Orders: tìm mã/tên/số điện thoại, lọc trạng thái/khoảng ngày, phân trang, mở chi tiết + nguồn RAG snapshot + tin báo thanh toán + delivery/export status. Có đường quay lại hội thoại; staff không tự sửa amount của đơn đã gửi QR.

Dashboard:

- Tổng số đơn tạo trong khoảng lọc; số chờ và số khách báo thanh toán trong tập đơn đó.
- Giá trị đơn khách báo thanh toán, ghi nhãn đúng; không gọi là doanh thu thực thu đã xác minh.
- Biểu đồ đơn tạo theo ngày; bộ đếm sự kiện báo trả theo `customer_reported_paid_at` tách khỏi cohort created-at và có nhãn riêng.
- Dùng COUNT DISTINCT order ID và SUM order totals; không nhân tổng khi join nhiều items/events.

### Excel

Tải `.xlsx` từ bộ lọc hiện tại; worksheet Orders có một dòng/order, worksheet Items có dòng/item nối bằng order code. Cột Orders: code, created_at_vn, payment_status, reported_paid_at_vn, customer_name, phone, address, subtotal_vnd, shipping_fee_vnd, discount_vnd, total_vnd, transfer_description. Cột Items thêm product_code, product_name, unit, quantity, unit_price_vnd, line_total_vnd, source_group, source_version.

Xuất cells text cho dữ liệu khách/transfer description, không cho `=`, `+`, `-`, `@` từ input thành formula; phone giữ dạng chuỗi, timestamps rõ timezone, amount là số nguyên. Export tenant hiện tại, không công khai file chứa PII.

### Google Sheets

Staff bấm “Xuất Google Sheets”, chọn đơn hoặc dùng filter; API snapshot danh sách ID/revision rồi trả job ID. Service account có Editor trên Spreadsheet/tab chỉ định. Connection test đọc metadata và có thao tác ghi thử riêng trong vùng kiểm tra nếu người vận hành chọn; không ghi dữ liệu thật trong đợt phát triển chưa được cho phép.

Một dòng/order trong tab Orders theo schema Excel Orders. Tab do hệ thống quản lý, không hứa giữ các công thức/sắp xếp thủ công tùy ý. `order_code` là key; retry/export lại read key map và update đúng row, append chỉ key chưa tồn tại. Mỗi connection chỉ có một job ghi tại một thời điểm; timeout append phải đọc lại theo key trước retry. Không dùng riêng row index cache vì người dùng có thể di chuyển dòng.

Sheets là bản sao xuất; lỗi hoặc mất quyền không rollback order và không chặn inbox/checkout. Job hiển thị count/succeeded/failed/retry; disconnect bỏ secret, job pending báo reconnect. Không ghi khóa hoặc PII vào log. XLSX download vẫn hoạt động khi Sheets lỗi.

## 12. Dữ liệu và migration

Giữ SQL migration scripts và runner hiện có, sửa bootstrap trước khi thêm script mới. Không đánh lại số `0002_contact_external_id.sql`, không dùng EnsureCreated cho production.

| Phần | Lưu trữ cần thêm/sửa |
|---|---|
| Conversation/message | ReplyMode, ModeRevision, rowversion, inbound sequence, sender actor, provider message ID, delivery state/attachment metadata |
| Durable work | `inbound_events`, `background_jobs` (kind, dedupe key, payload, lease/fence, attempts, next run, progress), `notifications`, `audit_logs` |
| Budget | `llm_usage_records`, `llm_budget_reservations`, `llm_monthly_budgets`; tenant/month/request unique, decimal precision |
| AI cost | `ai_usage_attempts`: actual attempt, purpose, tenant/source refs, model/pricing snapshot, tokens, outcome/quality, decimal USD; ledger không chứa prompt/key/PII |
| KB | `kb_documents`, `kb_modules.active_version_id`, version immutable/checksum/published/generation metadata; publish operations dùng jobs |
| Learning | `self_learning_settings`, evidence/review/publish refs trên suggestions |
| Checkout | `conversation_carts`, `orders`, `order_items`, `order_events`; tenant ownership và unique checkout/payment-report keys |
| Settings/export | `bank_settings`, `google_sheets_connections`, job snapshot metadata; provider config tables cũ giữ lịch sử, không là runtime authority; nonsecret generation metadata trong SQL |

Thêm migration tuần tự `0003` trở đi theo task kế hoạch. Backfill conversation mode `ai`. Nhóm cũ: nếu nhiều deployed versions, chọn deployed mới nhất làm active, archive các deployed cũ và audit backfill; chưa có deployed thì active null. Không chọn draft thay thế. Reindex lại dữ liệu chưa đủ metadata trước bật retrieval mới. Nội dung order cũ không có vì hiện chưa có bảng orders.

SQL cap cần reserve trước external call bằng transaction/atomic conditional update trên monthly budget; settle đúng usage một lần bằng request ID. Timeout chưa rõ usage giữ reservation để đối soát, không tự giải phóng làm vượt cap. Giá model có version và estimated flag; chỉ read/check rồi cộng sau call không chặn được race. Không tuyên bố cap tuyệt đối với billing provider khác ước lượng đã cấu hình.

Dashboard chi phí gồm cả LLM/embedding nhưng card ngân sách giữ scope LLM/tháng UTC T02. Tổng tiền tính từ known/estimated/legacy, không gồm reserved hoặc unknown; không coi charged dự phòng là invoice. Legacy không suy đoán model/token, cache hit không thêm provider call, retry actual là attempt riêng. Quy tắc/schema/API/UI và AI-01–18 theo AI usage/cost design.

Backup DB, storage volume và key ring trước migration. Test restore trên bản sao; migration fail không đánh dấu applied. Scripts idempotent cho retry từng batch, history chỉ ghi sau hoàn tất. Không xóa bảng Q&A/accuracy cũ gây mất dữ liệu; ngừng dùng UI/API/gate liên quan.

## 13. Hợp đồng và triển khai theo cụm

Giữ các endpoint `/api/chat`, `/api/kb`, `/api/admin/meta`, `/api/auth`, `/api/admin/costs/{tenantId}` đang có; cập nhật callers/tests đồng thời khi đổi DTO. Cost endpoint legacy vẫn là ngân sách LLM, không đổi nghĩa sang tổng AI. Bổ sung route sau, định danh chỉ là tài nguyên tenant hiện tại:

| Route | Kết quả chính |
|---|---|
| `POST /api/chat/conversations/{id}/takeover` / `return-to-ai` | Mode + revision; request mang expected revision, conflict 409 |
| `GET /api/notifications`, `POST /api/notifications/{id}/read` | Notification nội bộ phân trang |
| `GET /api/jobs/{id}` | Job kind/status/progress/error đã làm sạch |
| `POST /api/kb/modules/{id}/documents` | Một file → document + draft + ingestion job, 202 |
| `POST /api/kb/versions/{id}/deploy` / `restore` | Durable publish job, 202; giữ compatibility có kiểm soát cho rollback cũ |
| `GET /api/kb/modules/{id}/compare?from=...&to=...` | Nội dung/checksum/diff cùng nhóm |
| `GET /api/settings/ai-runtime` | Staff read-only; metadata API/Agent, model/pricing/active/candidate/job; không credential hoặc paid probe |
| `GET /api/ai-usage/report` | Staff; summary/series/breakdown/history theo filters, budget LLM riêng; tiền decimal string |
| `GET/PUT /api/settings/bank` | Bank settings |
| `GET/PUT /api/settings/learning`, `POST /api/settings/learning/run` | Schedule/mode + run job |
| `GET /api/orders`, `GET /api/orders/{id}` | Danh sách/chi tiết |
| `POST /api/orders/{id}/report-payment` | Ghi nhận lời khách bởi staff, có source message |
| `GET /api/dashboard/orders` | Metrics có timezone/filter rõ |
| `GET /api/orders/export.xlsx` | Workbook theo filter |
| `GET/PUT/DELETE /api/settings/google-sheets`, `POST .../test` | Connection masked và kiểm tra |
| `POST /api/orders/export/google-sheets` | Snapshot selection/filter → job ID, 202 |

Các lời gọi tạo/sửa có request ID và optimistic concurrency ở tài nguyên có thể thay đổi. Không cho frontend hoặc Agent tự PATCH state `paid`; đi qua transition kiểm tra evidence.

## 14. Roadmap và điều kiện nghiệm thu

| Giai đoạn mới | Phạm vi | Điều kiện đóng |
|---|---|---|
| N1 — Nền tảng | T01–T03: security, migration, SQL budget, bỏ Redis/RabbitMQ, jobs/audit | Tests tenant/refresh/Rx, upgrade legacy SQL, atomic reservation, crash/lease recovery; app khởi động không cần Redis/Rabbit |
| N2 — Tin nhắn và tiếp quản | T04–T05 | Meta→SQL→Agent history→SQL→Meta; staff gửi thật qua cùng sender, takeover chặn kết quả cũ, UI screenshot |
| N3 — RAG workspace và chi phí AI | T06–T08 | T06.1–5/UI03: env/status/usage/dashboard; active-only vector/generation; T07–T08 sáu định dạng/full-group workspace; lỗi giữ bản cũ |
| N4 — Đơn hàng và thanh toán | T09–T11 | AI collect→validate→order→text+QR→report paid; không cần sale approve, chống trùng, Orders/Dashboard dùng SQL thật |
| N5 — Learning và export | T12–T15 | Auto/manual evidence review mọi nhóm, job/audit; XLSX đúng; Sheets upsert retry không trùng và UI tiến trình |
| N6 — Nghiệm thu pilot | T16 | Build/tests + Playwright flow đầy đủ, screenshots, provider/Page/Sheet test có cấu hình hợp lệ, backup/restore và giới hạn được ghi nhận |

Phân biệt kiểm thử với fake và xác minh tích hợp thật trong evidence. Không đóng N6 nếu chỉ có UI mock hoặc Docker/Qdrant chưa chạy. Mỗi phase có thể demo riêng nhưng pilot bán hàng hoàn chỉnh cần tất cả gate.

### Các ca bắt buộc ở gate cuối

1. Khách hỏi sản phẩm → RAG đúng active → hỏi số lượng/tên/điện thoại/địa chỉ → muốn trả tiền → tạo một order → nhận text và QR đúng cùng amount/code.
2. Khách báo trả → một transition/notification → dashboard và export cùng một số đơn; lặp webhook không tăng count.
3. Takeover trong khi Agent đang chạy; kết quả cũ không commit action/gửi tin mới; sale gửi được sau takeover, staff khác cùng tenant cũng gửi được.
4. Thiếu facts, Qdrant/provider lỗi hoặc hết budget → notify staff, câu khách tự nhiên; không bịa giá/tồn, không tạo order sai.
5. Upload version mới, diff/publish, restore; Qdrant lỗi không thay bản active; stale vectors/draft khác tenant không được truy xuất.
6. Auto-review giá/tồn có evidence đạt → full replacement không mất phần cũ; thiếu/mâu thuẫn/chỉ có AI answer → pending; không có Q&A/accuracy gate.
7. XLSX chống formula; Sheets retry sau timeout không duplicate, thiếu quyền hiển thị lỗi và không ảnh hưởng order.
8. API restart sau ACK, worker lease hết, duplicate report, hai publish đồng thời, hai request reserve budget đồng thời không làm mất/ghi đè sai state.
9. Admin/Sale cùng xem AI cost/history/status nhưng không ghi config; USD đúng snapshot giá, unknown/legacy/reserved tách rõ; deep links đúng tenant; reindex môi trường giữ profile/generation cũ khi lỗi. Chứng minh AI-01–18 và UI-AC-26–33.

## 15. Tự kiểm tra tài liệu

- Các lựa chọn đã chốt được tách khỏi mặc định kỹ thuật đề xuất ở mục 3.
- Prototype là tham chiếu UI; bảng scope trong UI spec có quyền ưu tiên với nội dung ảnh. UX-01/02 được truy vết qua UI plan và index/AGENTS cho session mới.
- RAG là nguồn sản phẩm, Excel/Sheets là đầu ra đơn; không có hai nguồn danh mục cạnh tranh.
- Auto-review áp dụng mọi nhóm nhưng vẫn yêu cầu evidence; không đưa Q&A/accuracy gate trở lại.
- “Khách báo đã thanh toán” không được đổi thành xác minh tiền hoặc bắt sale duyệt đơn.
- Các đường timeout/provider không hứa exactly-once hay khả năng thu hồi tin đã gửi.
- Tổng thể đã được đồng ý; implementation và các gate trong roadmap chưa được thực hiện bởi việc viết SDD này.
