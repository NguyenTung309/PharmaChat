# PharmaChat — Batch and Multi-agent Implementation Plan

**26/11:** người dùng chọn riêng T11-A, đã đạt [local gate](2026-11-26-T11-A-handoff.md). B04 còn B/C/D; không tự mở rộng scope. Master22/47đóng,25mở; VietQR tiếp tục hoãn.

> Cleanup19/11/2026: xem [trạng thái và quy tắc kiểm chứng](../CURRENT-STATE.md). PASS/count cũ là lịch sử; tests/evidence/prototype cũ đã xóa. Các ca/lệnh kiểm thử trong plan là yêu cầu cần tạo lại khi triển khai. Vị trí lưu screenshot/log/evidence theo AGENTS hiện hành, ưu tiên thư mục ngoài repo thay các đường dẫn evidence lịch sử bên dưới.

> **For agentic workers:** phương thức thực thi người dùng yêu cầu ngày17/11/2026 là batch có multi-agent. Đọc [master ledger](2026-10-29-session-task-plan.md) để biết child đã đạt, rồi chỉ nạp detail của batch đang thực thi. Dùng `superpowers:subagent-driven-development`; dùng `dispatching-parallel-agents` cho công việc độc lập. Không coi việc lập batch hoặc spawn agent là implementation hoàn tất.

**Goal tại snapshot lập kế hoạch17/11:** gộp33 child còn lại thành10 batch có đầu ra nghiệp vụ, bảo toàn dependency và gates riêng từng child.

**Architecture:** một người điều phối sở hữu tích hợp, shared contracts, môi trường kiểm thử và trạng thái. Agent nhận một child hoặc nhiệm vụ hỗ trợ có phạm vi rõ; child phụ thuộc chỉ được triển khai sau khi đầu vào đã đạt. Trong dirty worktree dùng một implementer ghi code tại một thời điểm; chuẩn bị yêu cầu/tests và review chỉ đọc có thể chạy song song khi không phụ thuộc diff đang thay đổi.

**Tech Stack:** .NET8/SQL Server/Qdrant, Agent gRPC, React/TypeScript, SignalR WebSocket, xUnit/Playwright.

**Spec:** [Completion](../specs/2026-10-28-pharmachat-completion-design.md), [UI](../specs/2026-10-28-pharmachat-ui-spec.md).

**Child detail:** [RAG/learning](2026-10-29-session-tasks-rag-learning.md), [Sales/orders](2026-10-29-session-tasks-sales-orders.md), [Export/acceptance](2026-10-29-session-tasks-export-acceptance.md).

## Quyết định thực thi

- Yêu cầu mới thay mặc định một child mỗi phiên bằng **một batch được chọn** làm đơn vị triển khai/bàn giao. Không tạo33 agent đồng thời.
- Bảng batch là cách tổ chức công việc; master ledger tiếp tục là nguồn duy nhất cho child status/evidence. Không đánh lại số child hoặc thay business scope.
- Tài liệu này tổ chức phương thức; B01 đã được triển khai và nghiệm thu theo yêu cầu riêng của người dùng, không tự kích hoạt các batch khác. Khi người dùng yêu cầu chạy một batch, thực hiện liên tục các child trong batch đó theo thứ tự, không hỏi lại giữa các child đã nằm trong scope.
- Kết thúc batch khi đủ child gates; nếu thiếu môi trường/gate thì ghi trạng thái chưa đạt và điểm tiếp tục, không mở child phụ thuộc.
- Quyết định này được lưu trong project docs, không sửa bộ nhớ người dùng.

## Global Constraints

- Implementation tiếp tục ở `.worktrees/t01`, branch `feat/pharmachat-completion-t01`; giữ nguyên dirty baseline. Worktree mới chỉ từ HEAD42d09ba sẽ thiếu implementation chưa commit.
- SQL là authority; Qdrant phục vụ retrieval. Tenant, mode fences, request dedupe và verify/CAS giữ nguyên.
- Không browser polling hoặc Long Polling; dùng shared SignalR WebSocket và snapshot khi open/event/reconnect/focus/manual.
- Không commit/push/merge/deploy hoặc migrate/seed/reset stack người dùng. Test resources disposable, dùng `PHARMACHAT_SKIP_DOTENV=1`.
- Không gửi Meta/ghi Sheets/gọi paid provider live nếu chưa được ủy quyền đúng tài nguyên. B10 là gate live riêng; việc đồng ý multi-agent không cấp thêm quyền đó.
- Mỗi child vẫn cần tests/build liên quan, Playwright interaction/screenshot, review, evidence. Batch report không thay thế evidence từng child.

## Review Focus

- Agent ghi đè dirty baseline hoặc code của agent khác: snapshot trước task, một writer, ownership và diff riêng.
- Child sau dùng contract chưa đạt của child trước: kiểm gate master trước khi dispatch.
- Shared contracts/migrations bị đổi lệch callers: điều phối viên sở hữu quyết định API/DTO/schema và thứ tự migration.
- Test processes/browser/fixtures tranh cùng ports hoặc cleanup: một runtime/test owner, source freeze khi nghiệm thu.
- Batch được báo done từ vài tests hoặc thiếu live evidence: giữ riêng child/business/UI/live gates và count thực.

## 1. Bảng10 batch

Mũi tên là dependency/gate bên trong batch. Các batch chạy theo thứ tự; chuẩn bị chỉ đọc có thể sớm hơn.

| Batch | Children theo thứ tự | Số | Đầu ra / gate |
|---|---|---:|---|
| B01 | T08-D | 1 | Hoàn tất publish/restore/conflict/reconnect và T08/UI04 |
| B02 | T09-A → T09-B → T09-C | 3 | Facts có nguồn, cart SQL, Agent actions, checkout revalidation/mode fences |
| B03 | T10-A → T10-B → T10-C → T10-D | 4 | Bank/VietQR, atomic order + text/QR, lời khách báo trả; UI05 |
| B04 | T11-A → T11-B → T11-C → T11-D | 4 | Orders list/detail, Dashboard và realtime; UI06 |
| B05 | T12-A → T12-B → T12-C → T12-D → T12-E | 5 | Evidence/PII/reviewer/full-group Markdown, approve/publish và durable learning runner |
| B06 | T13-A → T13-B → T13-C → T13-D → T13-E | 5 | Settings/Run now/scheduler và suggestions/progress; UI07 |
| B07 | T14-A → T14-B | 2 | Excel toàn bộ filter, phone/formula safety và authorized download |
| B08 | T15-A → T15-B → T15-C → T15-D → T15-E | 5 | Sheets connection/snapshot/upsert/recovery và export UI; UI08 software |
| B09 | T16-A → T16-B → T16-C | 3 | Local full-stack E2E, recovery/security/backup restore và UI09 local |
| B10 | T16-D | 1 | Live providers, runbook và gate N6 khi đủ cấu hình/ủy quyền |
| **Tổng snapshot lập kế hoạch** | **Mỗi child chưa đạt tại snapshot xuất hiện đúng một lần** | **33** | **B01/B02 và T10-A đã đạt; hiện còn28 child mở. Không dùng số task làm phần trăm tiến độ hoặc cam kết thời gian** |

B01 giữ riêng vì là gate KB ngay trước commerce. B10 giữ riêng để kết quả local không bị hiểu thành live readiness. Batch lớn5 child có thể kéo dài nhiều phiên; khi tiếp tục, giữ child đang dở và evidence, không chạy lại từ đầu.

Các điểm không được vượt: T10-A đã đạt sau T09-C; T10-B hiện được người dùng hoãn VietQR integration; T12-A chờ T11-D; T14-A chờ cả Orders và T13-E. T15-B chỉ internal/test-host, T15-C mới mount endpoint và ready handler cùng thay đổi.

## 2. Mỗi agent nhận một task như thế nào?

Giới hạn công cụ hiện tại:4 slot gồm điều phối viên và tối đa3 agent đang chạy. Không hứa33 agent hoặc mọi child chạy song song.

| Vai trò | Nhiệm vụ và quyền |
|---|---|
| Điều phối viên | Chọn child sẵn sàng, ghi baseline/brief, chốt interfaces, cấp ownership, tích hợp và chạy gates; chỉ người này cập nhật master/index |
| Agent implementation | Sở hữu một child: production code cùng tests/callers/fixtures liên quan theo brief. Không commit hoặc spawn agent con |
| Agent chuẩn bị | Chỉ đọc spec/source, đề xuất test matrix/fixtures và contract của child kế tiếp; không implementation sớm hoặc sửa code của implementer |
| Agent review | Sau source freeze, review diff đúng baseline theo Standards + Spec; không dùng toàn dirty diff từ HEAD làm diff của child |

Không giữ cố định một agent cho mọi child. Sau child đạt, dispatch agent mới cho child kế tiếp với brief ngắn chứa files, contracts, tests và decisions đã chốt. Review/fix loop quay lại đúng implementer của task.

### Khi nào chạy song song?

- Được: hai điều tra độc lập; chuẩn bị test matrix ở file báo cáo riêng; review phần đã freeze; chuẩn bị child tiếp theo ở mức chỉ đọc.
- Trong checkout hiện tại, chỉ một implementer ghi production/tests tại một thời điểm. Không cho các agent cùng sửa Workspace, Program.cs, AppDbContext, types, migration hoặc shared fixture.
- Nếu một batch về sau có hai phần độc lập thực sự, chỉ dispatch nhiều writer khi đã có môi trường tách biệt cùng baseline đầy đủ, ownership rời nhau, interface cố định và kiểm tích hợp. Không tạo worktree từ HEAD cũ rồi cho rằng có đủ uncommitted implementation.
- Mỗi runtime, bộ SQL/Qdrant, Vite và Playwright MCP có một owner. Không cho agent khác restart/dọn/test cùng stack. Giữ source freeze trong lượt browser nghiệm thu.

## 3. B01 đã đóng

Trạng thái B01 được giữ trong master ledger. Tests/evidence và walkthrough cũ
đã xóa theo yêu cầu cleanup; xem [trạng thái hiện tại](../CURRENT-STATE.md).

## 4. Mở và bàn giao một batch

1. Người dùng chỉ định batch; kiểm master để bỏ qua child đã đạt và tiếp tục child đang dở.
2. Mỗi child có brief gồm mục tiêu, file ownership, exact contracts, test cases/commands và giới hạn live. Lưu báo cáo ở scratch riêng; không mang toàn bộ lịch sử chat sang từng agent.
3. Dispatch implementer khi dependency đủ. Agent hỗ trợ chạy độc lập theo bảng trên. Review trước khi chuyển child; không hỏi lại giữa các child trong batch đã được yêu cầu.
4. Sau child đạt, cập nhật đúng dòng master/evidence; parent/UI chỉ đổi tại gate sở hữu. Batch chỉ đạt khi mọi child và gate thuộc batch đạt.
5. Bàn giao children đã đạt/chưa đạt, test counts/exit, screenshots, fixture-vs-live, runtime cleanup và batch kế tiếp. Không tự mở batch ngoài phạm vi được yêu cầu.

## 5. Snapshot lập kế hoạch và kết quả thực thi

**Snapshot trước implementation:** Hai agent chỉ đọc đã phân tích dependency và ownership, điều phối viên tổng hợp thành10 batch. Không thay child status, không implementation B01, không test/build/browser mới hoặc thay stack trong đợt cập nhật phương thức này. Master vẫn có14 child đạt và33 child mở trong tập chia phiên29/10.


**T10-A bank settings đạt local fixture acceptance18/11/2026; B02/T09 vẫn giữ gate đã đạt.** [Evidence T10-A — tham chiếu sau cleanup](../CURRENT-STATE.md); [final review PASS — tham chiếu sau cleanup](../CURRENT-STATE.md). SQL/API47/47, affected browser10/10, builds và controller MCP Admin/Sale/mobile/SQL đối chiếu đạt; source14hash khớp, runtime disposable đã dọn. **Master19/47child đạt,28child còn mở.** T10-A closed; **T10-B/C/D, B03/T10/UI05, T11/N4 và live acceptance vẫn mở.** Người dùng hoãn VietQR integration, chỉ thêm env placeholders mặc định tắt; account1–34 là bound ứng dụng, không claim QR/bank compatibility. Kế tiếp T10-B chỉ khi được yêu cầu; không tự thực thi B03 phần còn lại. Application vẫn tại `.worktrees/t01`, branch feat/pharmachat-completion-t01 với dirty baseline được giữ; root chỉ giữ Git/env/migrations và điều hướng tới canonical checkout. Không commit/push/merge/deploy hoặc thay stack người dùng. T10-C sẽ revalidate trong transaction và chứng minh frozen bank/order snapshots.

## B02 — nghiệm thu18/11/2026 (bắt đầu17/11)

**T10-A bank settings đạt local fixture acceptance18/11/2026; B02/T09 vẫn giữ gate đã đạt.** [Evidence T10-A — tham chiếu sau cleanup](../CURRENT-STATE.md); [final review PASS — tham chiếu sau cleanup](../CURRENT-STATE.md). SQL/API47/47, affected browser10/10, builds và controller MCP Admin/Sale/mobile/SQL đối chiếu đạt; source14hash khớp, runtime disposable đã dọn. **Master19/47child đạt,28child còn mở.** T10-A closed; **T10-B/C/D, B03/T10/UI05, T11/N4 và live acceptance vẫn mở.** Người dùng hoãn VietQR integration, chỉ thêm env placeholders mặc định tắt; account1–34 là bound ứng dụng, không claim QR/bank compatibility. Kế tiếp T10-B chỉ khi được yêu cầu; không tự thực thi B03 phần còn lại. Application vẫn tại `.worktrees/t01`, branch feat/pharmachat-completion-t01 với dirty baseline được giữ; root chỉ giữ Git/env/migrations và điều hướng tới canonical checkout. Không commit/push/merge/deploy hoặc thay stack người dùng. T10-C sẽ revalidate trong transaction và chứng minh frozen bank/order snapshots.


## B03 checkpoint T10-A18/11

T10-A đã đạt [evidence — tham chiếu sau cleanup](../CURRENT-STATE.md); B/C/D chưa triển khai, UI05/T10/B03 vẫn mở. VietQR chỉ reserved env placeholders và mặc định tắt. Không tự chạy child tiếp theo vì người dùng hoãn tích hợp. Master19/47đạt,28mở.
