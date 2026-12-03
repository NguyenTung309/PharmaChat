# Trạng thái hiện hành — 26/11/2026

**Mới26/11:** [T11-A handoff](plans/2026-11-26-T11-A-handoff.md) đã đạt toàn bộ
phạm vi Orders list/query/cards/filter/paging và list→detail→back ở local fixture.
**22/47 child đóng,25 mở**.63 Orders SQL/API +5filter +223payment regression;
Playwright115+5 Admin/Sale1440/1280/390, builds đạt và review fixes RED→GREEN.
T11-B/C/D, toàn T11/UI06/B04 và export/UI08 vẫn mở. T10-B/VietQR tiếp tục hoãn;
không commit/push/deploy hoặc ghi DB/provider vận hành. Kết quả23/11 bên dưới là
lịch sử riêng của C/D, không phải count của T11-A.

**Mới23/11:** người dùng yêu cầu implement T10-C/D trước, giữ T10-B/VietQR làm sau.
[T10-C/D handoff](plans/2026-11-23-T10-CD-handoff.md): C đạt phạm vi order/snapshot/bank-text,
D đạt báo trả/evidence/detail/notification; **21/47 child đóng,26 mở**.
Backend223 assertions, Playwright65 Admin/Sale ở1440/1280/390; review đã sửa2 Important.
QR được ghi rõ chưa tích hợp; phần text+QR đầy đủ của C tiếp tục là gate T10-B.
T10/B03/UI05, T11/UI06 và live-provider vẫn mở. Không commit/push/deploy hoặc chạy
migration trên DB vận hành. Các đoạn19/11 dưới đây là lịch sử, không ghi đè kết quả mới.

## Snapshot sau cleanup19/11

Theo yêu cầu người dùng, đã xóa tests/harness, demo/prototype, evidence/reviews cũ,
SDD lịch sử và build/cache. Code sản phẩm duy nhất ở `.worktrees/t01`; giữ cấu hình,
migrations và dữ liệu vận hành. SQL/Qdrant không được migrate/reset trong cleanup.

Master ledger giữ trạng thái nghiệm thu đã ghi nhận trước cleanup: **19/47 child
đóng, 28 mở**; T10-A đóng, T10-B/C/D và các child sau còn mở. Các PASS/count cũ trong
plan là lịch sử, không phải kết quả chạy lại sau cleanup; evidence hỗ trợ đã được
xóa theo yêu cầu. Business/UI/live gates vẫn tách riêng.

T10-B đã có [phần chuẩn bị image/delivery/Inbox ngày19/11](plans/2026-11-19-T10-B-preparation-handoff.md),
nhưng child vẫn mở. Bước tiếp theo là tích hợp và nghiệm thu VietQR khi được yêu cầu;
`VietQr__Enabled=false` và các placeholders cấu hình giữ nguyên. Bank identity là
dữ liệu SQL theo tenant. Không coi việc cleanup là hoàn tất T10-B/B03 hoặc nghiệm
thu live-provider.

Kiểm chứng mới phần chuẩn bị:133 assertions backend SQL/API/Graph fake,32 Admin +32
Sale Playwright ở1440/1280/390, auth-refresh logout regression. Ảnh PNG fixture không
phải VietQR; T10-C/D chưa mở. Chi tiết build/review và artifacts ngoài repo ở handoff.

Các file tests lịch sử và lệnh `dotnet test` còn mô tả trong plan tương lai
là yêu cầu kiểm chứng cần tạo lại; bộ focused T10-B mới không phục hồi chúng. Đọc source
hiện hành, lập checks phù hợp và nghiệm thu lại mỗi thay đổi. UI hiện hành cùng
retained UI spec thay cho các prototype Stitch đã xóa. Tham chiếu acceptance lịch sử
được chuyển về ghi chú này; không dùng nó thay cho bằng chứng mới.

[Master ledger](plans/2026-10-29-session-task-plan.md) ·
[Batch plan](plans/2026-11-17-batch-multi-agent-plan.md) ·
[T10-B](plans/2026-11-18-T10-B-implementation-analysis.md)

## Kiểm chứng cleanup19/11/2026

- `dotnet build PharmaChat.sln -m:1`: đạt, 0 warnings/errors; sáu project sản phẩm.
- Frontend `npm run build`: đạt; còn cảnh báo bundle lớn hơn500 kB.
- Playwright MCP: login desktop1280/mobile390, required input/logo/layout đạt;
  không gửi login tới backend. Đây là frontend smoke, không phải nghiệp vụ E2E.
- 22file env/Git pointer/migrations giữ nguyên SHA256;159file C# sản phẩm còn lại
  giữ nguyên nội dung. Hai container SQL/Qdrant đang chạy giữ nguyên ID.
- Review độc lập code/build paths và docs đã xử lý hết finding;16docs còn lại,
  0local Markdown link hỏng; master giữ19/47child đóng,28mở.
- Outputs/dependencies đã dọn sau kiểm tra. Build tiếp cần restore và `npm ci`.
  Chưa build Docker image, chạy lại backend E2E hoặc kiểm chứng live-provider.
