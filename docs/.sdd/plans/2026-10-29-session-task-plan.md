# PharmaChat — bảng kiểm soát implementation theo phiên

**Cập nhật26/11:** T11-A đạt local acceptance ([handoff](2026-11-26-T11-A-handoff.md)); **22/47 child đóng,25 mở**. B04 mới hoàn tất A; T11-B/C/D/UI06 và T10-B/VietQR/live vẫn mở.

**Cập nhật23/11 — thay thứ tự cũ:** theo yêu cầu người dùng, T10-C/D đã triển khai trước B; [handoff](2026-11-23-T10-CD-handoff.md). **21/47 child đóng,26 mở**. C đóng phạm vi bank-text/order; QR chuyển về gate B đang hoãn. T10/B03/UI05 và T11/UI06/live vẫn mở. Các snapshot19/47 dưới đây là lịch sử.

> Cleanup19/11/2026: xem [trạng thái và quy tắc kiểm chứng](../CURRENT-STATE.md). PASS/count cũ là lịch sử; tests/evidence/prototype cũ đã xóa. Các ca/lệnh kiểm thử trong plan là yêu cầu cần tạo lại khi triển khai. Vị trí lưu screenshot/log/evidence theo AGENTS hiện hành, ưu tiên thư mục ngoài repo thay các đường dẫn evidence lịch sử bên dưới.

> **For agentic workers:** đọc file này và [kế hoạch batch + multi-agent17/11](2026-11-17-batch-multi-agent-plan.md) trước implementation, rồi child plan/spec liên quan. Người dùng đã thay mặc định một child mỗi phiên bằng batch được chọn. Dùng `superpowers:subagent-driven-development` cho agent tasks; giữ dependency/review/verification/evidence từng child và dừng ở ranh giới batch được yêu cầu. Bảng này tiếp tục sở hữu child status; lập batch không đóng task.

**Goal:** người dùng chọn và nghiệm thu từng đầu ra nhỏ, có thể chuyển phiên mà không phải mang theo toàn bộ lịch sử chat.

**Architecture:** giữ roadmap T01–T16/UI01–UI09 và toàn bộ business contracts28/10. Bảng này sở hữu thứ tự, trạng thái child và evidence; bốn child plans sở hữu files, steps, dependency và gate chi tiết. UI được triển khai cùng child nghiệp vụ, không tách thành một đợt làm lại sau backend.

**Tech Stack:** .NET 8/SQL Server/Qdrant, Agent gRPC, React/TypeScript, shared SignalR WebSocket, xUnit và Playwright MCP.

**Specs:** [Completion](../specs/2026-10-28-pharmachat-completion-design.md), [UI](../specs/2026-10-28-pharmachat-ui-spec.md), [AI usage/cost](../specs/2026-10-28-ai-usage-cost-design.md).

**Parent plans:** [Business](2026-10-28-pharmachat-completion-plan.md), [UI](2026-10-28-pharmachat-ui-plan.md), [T06 — tham chiếu sau cleanup](../specs/2026-10-28-ai-usage-cost-design.md).

## 1. Quyết định và baseline29/10

**Cập nhật17/11:** người dùng chọn gộp batch và multi-agent. Dùng [10 batch bao phủ33 child ở snapshot lập kế hoạch, hiện còn28 child mở](2026-11-17-batch-multi-agent-plan.md); các đoạn mô tả một child/phiên bên dưới là lịch sử29/10, đã được thay về cách thực thi. Không thay dependency hoặc trạng thái bảng. Trong batch được yêu cầu, chuyển child sau khi child trước đạt, không hỏi lại giữa chừng. Mọi gate business/UI/live giữ nguyên.

- Người dùng duyệt sáu child của T06 và chia nhỏ tất cả phần còn lại, thông thường một task con/phiên. Số task không phải cam kết số giờ hoặc số phiên; một task chưa đạt gate được tiếp tục ở phiên sau.
- **Đã đạt, không mở lại:** T01–T05/UI01–UI02, T06.1–T06.3/UI03-A/B; xem [T06.3 evidence — tham chiếu sau cleanup](../CURRENT-STATE.md) và links evidence trong [index](../README.md).
**T10-A bank settings đạt local fixture acceptance18/11/2026; B02/T09 vẫn giữ gate đã đạt.** [Evidence T10-A — tham chiếu sau cleanup](../CURRENT-STATE.md); [final review PASS — tham chiếu sau cleanup](../CURRENT-STATE.md). SQL/API47/47, affected browser10/10, builds và controller MCP Admin/Sale/mobile/SQL đối chiếu đạt; source14hash khớp, runtime disposable đã dọn. **Master19/47child đạt,28child còn mở.** T10-A closed; **T10-B/C/D, B03/T10/UI05, T11/N4 và live acceptance vẫn mở.** Người dùng hoãn VietQR integration, chỉ thêm env placeholders mặc định tắt; account1–34 là bound ứng dụng, không claim QR/bank compatibility. Kế tiếp T10-B chỉ khi được yêu cầu; không tự thực thi B03 phần còn lại. Application vẫn tại `.worktrees/t01`, branch feat/pharmachat-completion-t01 với dirty baseline được giữ; root chỉ giữ Git/env/migrations và điều hướng tới canonical checkout. Không commit/push/merge/deploy hoặc thay stack người dùng. T10-C sẽ revalidate trong transaction và chứng minh frozen bank/order snapshots.
- **Handoff lịch sử01/11, đã được B01 thay thế:** T07-D đã đạt01/11: [evidence — tham chiếu sau cleanup](../CURRENT-STATE.md), unit33/33, final SQL publish25/25 +jobs14/14 +callers12/12, E2E38/39 +transport rerun1/1, CLI1/1,4ảnh đã xem, builds và review đạt. T07-A/B/C giữ evidence tương ứng. Tại mốc này T06/UI03 và pipeline T07 đã đóng; T08–T16/UI04–UI09 còn mở.
- Baseline Git42d09ba + local changes; implementation tại `.worktrees/t01`, branch `feat/pharmachat-completion-t01`; root `main` chưa tích hợp đầy đủ. Kiểm `git worktree list`, `git status --short` và code trước khi dùng thông tin này. Không reset/clean/ghi đè local work.
- Lịch gộp task trước29/10 bị thay bởi bảng này. Task cha trong các plan28/10 giữ contract/gate; child mới chia cách thực thi, không thêm nghiệp vụ.

## 2. Global Constraints và điều kiện đóng một task

1. Tenant scope backend bắt buộc; Admin/Sale cùng quyền nghiệp vụ đã duyệt. AI/human mode, explicit takeover và existing delivery/idempotency phải giữ nguyên.
2. SQL là authority nghiệp vụ/jobs; Qdrant là đường truy xuất tri thức duy nhất. Sáu định dạng upload một file/nhóm, full-group version; active chỉ đổi sau verify/CAS, lỗi giữ bản cũ.
3. LLM/embedding/key/đơn giá/budget do dev cấu hình môi trường; website chỉ đọc AI status/cost. USD only, không sửa cap/giá hoặc gọi paid probe qua GET.
4. Không polling dữ liệu trình duyệt: một SignalR WebSocket connection; invalidation sau commit, GET khi open/filter/event/focus/reconnect/manual. SQL worker recovery/scheduler nội bộ vẫn có, không thay bằng report GET định kỳ.
5. AI tạo đơn hợp lệ không sale approve; server tính tiền/bank/state. `customer_reported_paid` là lời khách báo, không xác minh ngân hàng; không fulfillment/inventory engine/clinical features ngoài scope.
6. Self-learning giữ evidence và loại PII; tài liệu nhập RAG là full-group `.md`, manual hoặc conditional auto cho mọi nhóm, không tự coi câu AI là nguồn sự thật.
7. Mỗi child có đầu ra kiểm chứng riêng, cùng callers/DTO/fixtures tối thiểu. Tests SQL cho atomicity/concurrency; test filters match0 không phải PASS. Tests rủi ro chính và build phần ảnh hưởng là gate, không lặp full suite nếu không có rủi ro/gate tương ứng.
8. Playwright MCP: mở trang, thao tác và screenshot theo AGENTS. Với internal-only child chưa có UI, ghi smoke màn liên quan là regression và dùng assertion SQL/workbook/API làm bằng chứng đầu ra; không giả đã có UI. Parent UI chỉ đóng ở child tích hợp đúng scope.
9. Dùng test database/volume/account tách biệt; evidence ghi SQL/Qdrant/API thật, provider/Meta/Google fake hay live, command/exit/count và screenshot không secret/PII. Chưa có live credentials không chặn các child dùng fixture, nhưng N6/live gate còn mở.
10. Không tự commit/push/deploy hoặc gửi tin/ghi Sheets thật từ regression tests. Thao tác ngoài hệ thống theo ủy quyền hiện có và đúng tài nguyên test.

### Trạng thái

`[ ]` chưa làm; `[-]` đang làm/chưa đạt gate; `[x]` đã đạt và có evidence. Đặt ghi chú dependency/môi trường ở cột evidence nếu cần, không biến việc viết plan thành completion. Trạng thái child chỉ tổng hợp tại đây; checklist trong child plan là bước thực hiện và checklist trong parent là acceptance tổng thể.

Khi child đổi: cập nhật đúng dòng, đường dẫn evidence thực, task kế tiếp và handoff ở mục7; cập nhật parent/UI chỉ nếu đã đủ tất cả child/gate tương ứng. Không cần người dùng duyệt lại scope đã được duyệt ở mỗi phiên. Nếu phát hiện task quá lớn trước khi code, tách suffix chi tiết, giữ nguyên trace về parent và cập nhật bảng trước khi thực hiện.

## 3. T06 còn lại — đúng sáu task đã duyệt

**Detail:** [Sáu task AI cost — tham chiếu sau cleanup](../specs/2026-10-28-ai-usage-cost-design.md). Gate UI: UI03-C; T06.1–3/UI03-A/B giữ evidence đã đạt.

| Tiến độ | Task | Đầu ra review được | Dependency | Evidence |
|---|---|---|---|---|
| [x] | T06.4-A | SQL aggregate/filters, ngày VN và cap LLM UTC; read service nội bộ | T06.3 đạt | [24/24 SQL regression, API build, MCP/ảnh — tham chiếu sau cleanup](../CURRENT-STATE.md); chưa mount report endpoint |
| [x] | T06.4-B | History/page/source ownership và report endpoint đủ contract | T06.4-A đạt | [31/31 SQL/HTTP regression, API build, MCP/ảnh — tham chiếu sau cleanup](../CURRENT-STATE.md); T06.4 backend đạt, UI03-C còn mở |
| [x] | T06.5-A | Usage invalidation bền API+Agent → shared WebSocket | T06.4-B | [46/46 integration +1/1 E2E; builds, MCP tenant/reconnect/idle, ảnh — tham chiếu sau cleanup](../CURRENT-STATE.md); Dashboard thuộc B |
| [x] | T06.5-B | Dashboard tổng quan/filters/route/read-only budget card | T06.5-A | [30/10:21 E2E +12 SQL/MCP/build — tham chiếu sau cleanup](../CURRENT-STATE.md) |
| [x] | T06.5-C | History/detail/source navigation/Back/job progress | T06.5-B | [30/10:58 E2E +12 SQL/build/MCP/review — tham chiếu sau cleanup](../CURRENT-STATE.md) |
| [x] | T06.5-D | Nghiệm thu T06/UI03, AC/test/screenshot và handoff | T06.5-C | [Evidence D: 61/61 E2E, API56/56, integration 75/76 + affected rerun1/1, build/MCP — tham chiếu sau cleanup](../CURRENT-STATE.md) |

## 4. T07–T13 — RAG, sales/orders và learning

**Detail RAG/learning:** [T07/T08/T12/T13](2026-10-29-session-tasks-rag-learning.md). **Detail commerce:** [T09/T10/T11](2026-10-29-session-tasks-sales-orders.md). Mỗi nhóm đi từ A đến suffix cuối; các dependency bổ sung nằm trong child detail.

| Tiến độ | Task | Đầu ra review được | Dependency mặc định | Evidence |
|---|---|---|---|---|
| [x] | T07-A | Lưu tài liệu gốc + ingestion TXT/MD + upload tối thiểu | T06.5-D | [Evidence: unit72/72,42 SQL cases,15 E2E,5 MCP screenshots — tham chiếu sau cleanup](../CURRENT-STATE.md) |
| [x] | T07-B | Extraction DOCX/XLSX có giới hạn tài nguyên | T07-A | [Evidence: unit142/142, SQL29/29, E2E22/22, CLI1/1 và5ảnh; review sạch — tham chiếu sau cleanup](../CURRENT-STATE.md) |
| [x] | T07-C | Extraction CSV/PDF text; hoàn tất sáu định dạng | T07-B | [Evidence: unit194/194, SQL40/40, E2E31/31, CLI1/1,5ảnh; Windows/Linux packaging và review đạt — tham chiếu sau cleanup](../CURRENT-STATE.md) |
| [x] | T07-D | Publish full-group bằng job/verify/CAS | T07-C | [Evidence: unit33/33; final SQL25/25 +14/14 +12/12; E2E38/39 +rerun1/1; CLI1/1,4ảnh; builds/review đạt — tham chiếu sau cleanup](../CURRENT-STATE.md) |
| [x] | T07-E | Restore, replay/recovery và gate pipeline T07 | T07-D | [Evidence: SQL/Qdrant39/39 +crash2/2 +fairness1/1; unit37/37 +extractors152/152; Playwright16/16,4ảnh; builds/review đạt — tham chiếu sau cleanup](../CURRENT-STATE.md) |
| [x] | T08-A | Route workspace và quản lý nhóm | T07-E | [Evidence: unit16/16; SQL32/32 +10/10 +13/13; Qdrant28/29 +retry1/1; Playwright71/72 +retry1/1,9ảnh; builds/review đạt — tham chiếu sau cleanup](../CURRENT-STATE.md) |
| [x] | T08-B | Editor/draft/document download và unsaved guard | T08-A | [Evidence: unit16/16, SQL89/89, Qdrant32/32; E2E95/96 +transport fix1/1, stability2lần1/1;12ảnh, builds/review đạt — tham chiếu sau cleanup](../CURRENT-STATE.md) |
| [x] | T08-C | Compare/version history đúng nhóm/tenant | T08-B | [Evidence: unit48/48, HTTP30/30 (17SQL), browser54/54, realSQL/Qdrant2/2;9ảnh, builds/rereview đạt — tham chiếu sau cleanup](../CURRENT-STATE.md) |
| [x] | T08-D | Publish/restore progress/conflict và gate UI04 | T08-C | [evidence B01/T08-D — tham chiếu sau cleanup](../CURRENT-STATE.md);57/57 post-fix UI/runtime,32/32 backend, builds/MCP/review đạt; T08/UI04 đóng |
| [x] | T09-A | Facts RAG hợp lệ + cart SQL/projection | T08-D | [Evidence17/11 — tham chiếu sau cleanup](../CURRENT-STATE.md); SQL56 + cart30 sau fix, API477, UI9, review PASS; T09 đã đạt; UI05/T10 còn mở |
| [x] | T09-B | Sales actions/collect và Agent↔API transport | T09-A | [Evidence17/11 — tham chiếu sau cleanup](../CURRENT-STATE.md); API509,SQL/gRPC49,UI9,review PASS; native full collection/replay/takeover/realtime đạt |
| [x] | T09-C | Checkout revalidation/evidence/mode fences | T09-B | [Nghiệm thu18/11 — tham chiếu sau cleanup](../CURRENT-STATE.md); current facts/fees/quote-sent/consent, reviews và MCP đạt |
| [x] | T10-A | Bank settings có validation và UI thật | T09-C | [Evidence18/11 — tham chiếu sau cleanup](../CURRENT-STATE.md); SQL47/47, browser10/10, MCP/Admin/Sale, builds/reviews PASS; VietQR deferred |
| [ ] | T10-B | VietQR thật + text/image delivery và thread preview | T10-A | [Preparation19/11](2026-11-19-T10-B-preparation-handoff.md):133 backend +64 browser assertions; QR integration deferred, child vẫn mở |
| [x] | T10-C | Atomic checkout/order snapshots + bank text; QR hoãn sang B | T09-C + T10-A; user override23/11 | [Local acceptance23/11](2026-11-23-T10-CD-handoff.md); C bank-text scope đạt, full QR gate vẫn ở B |
| [x] | T10-D | Khách báo thanh toán, evidence/notification/report surface | T10-C | [Local acceptance23/11](2026-11-23-T10-CD-handoff.md); backend223 + browser65, 2 review regressions fixed |
| [x] | T11-A | Orders query/filters/list/paging đúng toàn tập | T10-D | [Local26/11](2026-11-26-T11-A-handoff.md):63SQL/API+5filter+223regression, Playwright115+5; B/C/D mở |
| [ ] | T11-B | Detail đầy đủ/source/navigation và report UI | T11-A | — |
| [ ] | T11-C | Dashboard metrics ngày VN và UI từ SQL | T11-B | — |
| [ ] | T11-D | Realtime/race/mobile/cross-route và gate UI06 | T11-C | — |
| [ ] | T12-A | Chọn đoạn hội thoại/evidence và loại PII | T11-D | — |
| [ ] | T12-B | Reviewer manual/conditional auto cho mọi nhóm | T12-A | — |
| [ ] | T12-C | Materialize full-group Markdown có provenance | T12-B | — |
| [ ] | T12-D | Approve/reject/edit và publish state/base conflict | T12-C | — |
| [ ] | T12-E | Durable analysis runner và gate T12 | T12-D | — |
| [ ] | T13-A | Settings learning bền/revision/defaults | T12-E | — |
| [ ] | T13-B | Một đường Run now, dedupe/run job | T13-A | — |
| [ ] | T13-C | Scheduler SQL/restart/manual-auto | T13-B | — |
| [ ] | T13-D | Suggestions/evidence/full .md diff UI | T13-C | — |
| [ ] | T13-E | Settings/progress/notification/restart và gate UI07 | T13-D | — |

## 5. T14–T16 — Export và nghiệm thu

**Detail:** [Excel/Sheets/acceptance](2026-10-29-session-tasks-export-acceptance.md). UI08 chỉ đóng sau cả Excel và Sheets; UI09/N6 cần ma trận local/live đầy đủ.

| Tiến độ | Task | Đầu ra review được | Dependency mặc định | Evidence |
|---|---|---|---|---|
| [ ] | T14-A | Workbook Orders/Items đúng dữ liệu, phone/formula safety | T13-E | — |
| [ ] | T14-B | Download toàn filter có auth và UI Excel | T14-A | — |
| [ ] | T15-A | Encrypted connection, metadata, Test/Disconnect và UI | T14-B | — |
| [ ] | T15-B | Internal snapshot/request dedupe, SQL/test-host; chưa mount export | T15-A | — |
| [ ] | T15-C | Mount export endpoint cùng worker upsert/reconcile/recovery hoàn chỉnh | T15-B | — |
| [ ] | T15-D | Selection/dialog/export progress và reconnect UI | T15-C | — |
| [ ] | T15-E | Tích hợp export/permission/ambiguous response, gate UI08 | T15-D | — |
| [ ] | T16-A | Local full-stack business E2E không mock API nghiệp vụ | T15-E | — |
| [ ] | T16-B | Failure/recovery/security/regression và backup restore | T16-A | — |
| [ ] | T16-C | Visual/responsive/keyboard và ma trận UI09 | T16-B | — |
| [ ] | T16-D | Live GPT/embedding/Meta/Sheets, runbook và gate N6 | T16-C + cấu hình/ủy quyền live đúng tài nguyên | — |

### Khi nào đóng task cha/UI?

| Parent | Children/gate cần đủ |
|---|---|
| T06 / UI03 | T06.1–3 và sáu child đã đạt; UI03-C và AI/UI AC đủ ở T06.5-D; T07-A..E/T08-A/B/C đã đạt; B01/T08-D đạt17/11; T10-A đã đạt; kế tiếp T10-B deferred |
| T07 / T08 / UI04 | T07-A..E cho pipeline; T08-A..D cho workspace; T08-D đã đạt17/11; T08/UI04 đã đóng, xem evidence B01 |
| T09 / T10 / UI05 | T09-A/B/C và parent T09 đã đạt; T10-A đã đạt; T10-B/C/D/B03 và UI05 còn mở, UI05 chỉ đóng sau T10-D |
| T11 / UI06 | T11-A..D; export chưa coi hoàn thành trước T14/T15 |
| T12 / T13 / UI07 | T12-A..E learning pipeline; T13-A..E settings/scheduler/UI; UI07 đóng tại T13-E |
| T14 / T15 / UI08 | T14-A/B đạt XLSX; T15-A..E đạt Sheets; UI08 đóng tại T15-E |
| T16 / UI09 / N6 | T16-A..D và tất cả upstream gates; UI local/visual có thể verified trước, N6 vẫn mở nếu live chưa verified |

## 6. GPT/Cockpit — context mới phải mang sang phiên sau

**Mong muốn đã nêu:** dùng GPT qua Cockpit đang chạy trên máy người dùng, BaseURL `http://localhost:54460/v1`. Đây là lựa chọn endpoint cho phát triển đang cần hoàn thiện cấu hình, không phải bằng chứng đã kết nối.

- Official OpenAI .NET SDK đã có trong Agents.Core và Infrastructure, version2.1.0-beta.2, Agent có custom endpoint; không cần cài trùng hay tự nâng package/đổi Semantic Kernel chỉ để dùng GPT.
- Kiểm tra29/10 thấy listener127.0.0.1:54460; unauthenticated models trả401 chỉ chứng minh có HTTP endpoint được bảo vệ. Chưa có authenticated completion hoặc embedding thành công; chưa lưu/cấu hình API key được gửi trong chat. Tài liệu này không chứa key.
- `AiRuntimeOptionsResolver` hiện cho HTTP loopback chỉ khi environment chính xác `Test`; Development/Production từ chối. `host.docker.internal` không được coi là loopback. Không đổi toàn app sang Test để lách validation.
- Cần chốt đúng model ID Cockpit, đơn giá USD/token phục vụ budget/report và nơi chạy Agent: native Windows, Docker hay VPS. Không đoán giá proxy hoặc suy key Cockpit dùng được trực tiếp với `api.openai.com`.
- Native cùng host có thể dùng localhost. Trong Docker localhost là container; đường tới host/binding phải kiểm chứng. VPS localhost là VPS. Nếu phụ thuộc Cockpit trên máy cá nhân thì máy/Cockpit/network phải hoạt động lúc AI cần trả lời; muốn bỏ phụ thuộc này cần endpoint/server hoạt động liên tục phù hợp.
- GPT chat và embedding là capability riêng. Không tự thay embedding model/dimension hoặc SQL-active generation theo thay đổi chat; dùng lại quy trình T06.3 nếu phải reindex.

Các lựa chọn này **không chặn T06.4-A hay các child có provider fixture**. Khi người dùng ưu tiên cấu hình Cockpit trước roadmap, lập một task cấu hình riêng có phạm vi native/Docker rõ, test endpoint policy và completion tracked; giữ nguyên sáu child T06 đã duyệt. Live integration thuộc T16-D cho tới khi có evidence thực.

## 7. Mở và kết thúc mỗi phiên

### Mở phiên

1. Đọc AGENTS → SDD index → bảng này; nhận task ID người dùng chỉ định hoặc chọn task chưa xong sớm nhất có dependency đủ. Hiện tại là **B03/T10-B (VietQR deferred theo người dùng)**; task đang dở có ưu tiên tiếp tục.
2. Đọc đúng child detail + parent contract/spec/AC + evidence dependency; kiểm code thực và git để biết những gì đã có. Không nạp toàn bộ bốn child plans nếu chỉ làm một task.
3. Xác minh môi trường cần đúng lúc: DB/ports/provider fake/test accounts; không cần live keys để implement query/UI bằng fixture. Không migrate/seed/reset stack người dùng để chạy tests.
4. Báo ngắn task/phạm vi/gate; implement trong scope đã duyệt, cập nhật callers và kiểm thử như child plan. Thiếu một quyết định thật sự phụ thuộc thì hỏi đúng mục đó, tiếp tục phần độc lập.

### Kết thúc phiên

- [ ] Tests/build liên quan đã chạy và có kết quả; Playwright interaction+screenshot; giới hạn fake/live ghi rõ. Không đánh done nếu thiếu gate.
- [ ] Evidence `docs/.sdd/evidence/YYYY-MM-DD-<child-id>.md`: checkout/branch + diff, files/contracts, AC, commands/count/exit, screenshot, test resources và phần còn dở. Test credentials chỉ từ môi trường/secret store, không paste vào evidence.
- [ ] Đổi dòng master sang `[x]` khi đủ gate hoặc `[-]` nếu dở; gắn evidence thực; checklist parent/UI chỉ cập nhật khi đủ toàn bộ yêu cầu.
- [ ] Ghi task kế tiếp, môi trường đã start/stop, migration đã apply ở DB test nào và pending gates; cập nhật docs canonical trong `.worktrees/t01`. Không tự commit/push/deploy.

**T10-A bank settings đạt local fixture acceptance18/11/2026; B02/T09 vẫn giữ gate đã đạt.** [Evidence T10-A — tham chiếu sau cleanup](../CURRENT-STATE.md); [final review PASS — tham chiếu sau cleanup](../CURRENT-STATE.md). SQL/API47/47, affected browser10/10, builds và controller MCP Admin/Sale/mobile/SQL đối chiếu đạt; source14hash khớp, runtime disposable đã dọn. **Master19/47child đạt,28child còn mở.** T10-A closed; **T10-B/C/D, B03/T10/UI05, T11/N4 và live acceptance vẫn mở.** Người dùng hoãn VietQR integration, chỉ thêm env placeholders mặc định tắt; account1–34 là bound ứng dụng, không claim QR/bank compatibility. Kế tiếp T10-B chỉ khi được yêu cầu; không tự thực thi B03 phần còn lại. Application vẫn tại `.worktrees/t01`, branch feat/pharmachat-completion-t01 với dirty baseline được giữ; root chỉ giữ Git/env/migrations và điều hướng tới canonical checkout. Không commit/push/merge/deploy hoặc thay stack người dùng. T10-C sẽ revalidate trong transaction và chứng minh frozen bank/order snapshots.

### Nên dùng phiên mới hay phiên này?

B01/B02 và T10-A đã hoàn tất. B03 còn T10-B/C/D; người dùng hoãn VietQR integration, chỉ tiếp tục khi được yêu cầu. Dùng batch + multi-agent17/11, giữ một implementer ghi app tại một thời điểm, review/evidence từng child và dependency T10-A → B → C → D.

Prompt dùng lại, chỉ thay ID khi đã hoàn tất child trước:

```text
Tiếp tục PharmaChat từ T10-B (VietQR deferred); chỉ implement child/batch được yêu cầu, không làm lại T10-A.
Đọc AGENTS.md, docs/.sdd/README.md và
docs/.sdd/plans/2026-10-29-session-task-plan.md;
đọc child detail/spec/evidence liên quan rồi xác minh git/worktree/code.
Implementation dự kiến tại .worktrees/t01; giữ nguyên local changes.
Kiểm thử và Playwright screenshot, cập nhật evidence/trạng thái/handoff.
Dừng sau B03; không tự commit/push/deploy hoặc gửi dữ liệu ra provider thật.
```

## 8. Kiểm chứng đợt cập nhật tài liệu29/10

- Có47 child IDs duy nhất; master và bốn child plans khớp hoàn toàn, đúng6 child T06 và đủ T07–T16.
- Mỗi child có2–5 checkbox steps, dependency, đầu ra/interfaces, cases/filter, Playwright screenshot và Done gate; chưa child mới nào được đánh hoàn thành.
- Đã kiểm173 local Markdown links trong13 tài liệu tạo/sửa, không có link thiếu file; dependency mặc định đi theo thứ tự, UTF-8 hợp lệ và không có chuỗi credential Cockpit trong tài liệu.
- Đồng bộ cùng13 tài liệu giữa root và `.worktrees/t01`; chỉ đổi docs/AGENTS, không sửa app, chạy software tests/Playwright, gọi provider hoặc thay stack trong đợt lập kế hoạch.


**Snapshot lịch sử B02 checkpoint17/11:** T09-A đã đạt; T09-B đang triển khai sau A, T09-C/T09/UI05 còn mở.16/47child đạt,31child chưa đóng. Handoff B01 phía trên là lịch sử; tiếp tục B02 liên tục trong batch đã ủy quyền. [Evidence A — tham chiếu sau cleanup](../CURRENT-STATE.md).

**Snapshot lịch sử B02 checkpoint sau B17/11:** A và B đã đạt; C đang tiếp tục trong batch được ủy quyền.17/47child đạt,30chưa đóng; T09/UI05 còn mở. [Evidence B — tham chiếu sau cleanup](../CURRENT-STATE.md).

**T10-A bank settings đạt local fixture acceptance18/11/2026; B02/T09 vẫn giữ gate đã đạt.** [Evidence T10-A — tham chiếu sau cleanup](../CURRENT-STATE.md); [final review PASS — tham chiếu sau cleanup](../CURRENT-STATE.md). SQL/API47/47, affected browser10/10, builds và controller MCP Admin/Sale/mobile/SQL đối chiếu đạt; source14hash khớp, runtime disposable đã dọn. **Master19/47child đạt,28child còn mở.** T10-A closed; **T10-B/C/D, B03/T10/UI05, T11/N4 và live acceptance vẫn mở.** Người dùng hoãn VietQR integration, chỉ thêm env placeholders mặc định tắt; account1–34 là bound ứng dụng, không claim QR/bank compatibility. Kế tiếp T10-B chỉ khi được yêu cầu; không tự thực thi B03 phần còn lại. Application vẫn tại `.worktrees/t01`, branch feat/pharmachat-completion-t01 với dirty baseline được giữ; root chỉ giữ Git/env/migrations và điều hướng tới canonical checkout. Không commit/push/merge/deploy hoặc thay stack người dùng. T10-C sẽ revalidate trong transaction và chứng minh frozen bank/order snapshots.


**Handoff T10-A18/11:** đã đóng riêng A; xem evidence và env placeholders. B03 còn B/C/D và UI05 chưa đạt. Không dùng kết quả local bank settings làm VietQR/live proof.
