# PharmaChat — SDD hiện hành

Đọc [trạng thái sau cleanup](CURRENT-STATE.md) trước khi tiếp tục. Code ứng dụng ở
`.worktrees/t01`; chỉ giữ một bản SDD ở checkout này. Master **22/47 child đóng,25 mở**.
[T11-A26/11](plans/2026-11-26-T11-A-handoff.md) đạt Orders list/query/cards/filter/
paging và back query; T11-B/C/D, toàn T11/UI06/B04 và export/UI08 còn mở.
[T10-C/D23/11](plans/2026-11-23-T10-CD-handoff.md) đã đạt local acceptance theo yêu cầu
làm C/D trước: orders/bank text và báo trả/detail/notification. [T10-B preparation](plans/2026-11-19-T10-B-preparation-handoff.md)
giữ nguyên; VietQR/full T10/UI05 vẫn mở, thực hiện B khi được yêu cầu.

## Trình tự triển khai

1. [Master ledger](plans/2026-10-29-session-task-plan.md) và [batch/multi-agent](plans/2026-11-17-batch-multi-agent-plan.md).
2. [Completion design](specs/2026-10-28-pharmachat-completion-design.md) và [business plan](plans/2026-10-28-pharmachat-completion-plan.md).
3. UI: [spec](specs/2026-10-28-pharmachat-ui-spec.md) và [plan](plans/2026-10-28-pharmachat-ui-plan.md).
4. Child detail: [sales/orders](plans/2026-10-29-session-tasks-sales-orders.md), [RAG/learning](plans/2026-10-29-session-tasks-rag-learning.md), [export/acceptance](plans/2026-10-29-session-tasks-export-acceptance.md).
5. Đợt sắp tới: [B03 analysis](plans/2026-11-18-B03-implementation-analysis.md), [T10-B analysis](plans/2026-11-18-T10-B-implementation-analysis.md).

## Tham chiếu vận hành

- [AI usage/cost design](specs/2026-10-28-ai-usage-cost-design.md)
- [Provider generations](../operations/ai-provider-generations.md)
- [KB document storage](../operations/kb-documents.md)

Tests, evidence, reviews và prototypes cũ đã xóa theo yêu cầu19/11/2026. Trạng thái
ledger là lịch sử được giữ lại; kiểm chứng mới phải được thực hiện cho thay đổi mới.
