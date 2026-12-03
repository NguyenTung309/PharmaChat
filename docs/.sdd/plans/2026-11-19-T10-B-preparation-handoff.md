# T10-B preparation — bàn giao 19/11/2026

## Phạm vi và trạng thái

Yêu cầu triển khai batch kế tiếp tiếp tục B03 ở T10-B, giữ quyết định hoãn VietQR.
Đã triển khai phần chuẩn bị image/delivery/Inbox. **T10-B chưa đóng; master vẫn
19/47 child đóng, 28 mở. T10-C/D, T10/UI05/B03 và live acceptance còn mở.**

Không có QR renderer/provider, public image route/grant, transport production,
order/checkout producer hoặc nút tạo đơn/upload ảnh. `VietQr__Enabled=false` và
env hiện có không thay đổi. Ảnh nghiệm thu là PNG tổng hợp, không phải VietQR.

## Thay đổi sản phẩm

- Migration mới `0022_payment_delivery.sql`: SQL PNG bất biến, checksum/size bounds,
  tenant/conversation FKs, message asset ID và dependency giữa hai jobs. Không sửa
  migration cũ; chỉ chạy migration trong SQL container disposable.
- `PaymentImageAsset` kiểm PNG có giới hạn; `PaymentInstructionSnapshot` giữ money
  dạng decimal string và bank/code/description bất biến. `PaymentInstructionDelivery`
  stage text + image + assets/jobs trong transaction caller, chưa nối Agent checkout.
- `GET /api/payment-images/{assetId}?conversationId=...` cần staff, kiểm tenant và
  conversation từ SQL, trả PNG/no-store/nosniff. Snapshot list/thread chỉ đọc metadata
  ảnh, không kéo toàn PNG hoặc trả raw message metadata.
- `MetaService.SendImageAsync` dùng chung outcome classifier với text. Queue claim,
  FIFO và locked BeginDispatch kiểm parent text cùng tenant/conversation, sequence
  trước image và succeeded/sent. Blocked image không chặn tin sau. Unknown không
  replay; retry ảnh không gửi lại text; takeover giữ fence/suppression hiện có.
- `IPaymentImageTransport` chưa có production registration. Không resolve được
  transport thì fail known trước dispatch, không dùng JWT-private URL làm Graph URL.
- Inbox có private Blob download/checksum, preview/keyboard/Escape/focus, copy từ
  snapshot, lỗi/thử tải lại ảnh và delivery riêng. Đổi hội thoại/đăng xuất hủy tải và
  revoke Blob. Image history vào LLM chỉ là caption an toàn.
- API refresh bị trì hoãn không được khôi phục credential sau logout hoặc ghi đè
  phiên khác. Download hỗ trợ AbortSignal, dùng cùng authenticated API client.

## Kiểm chứng mới

Focused checks được tạo lại sau cleanup trong `tests/PharmaChat.PaymentDelivery.Checks`;
không phục hồi hoặc lấy PASS của bộ tests lịch sử làm bằng chứng mới.

- Console checks: **133 assertions PASS**, gồm PNG/money/projection, SQL queue hai
  workers, dispatch/fence/takeover, retry/unknown, transactional staging/rollback,
  immutable snapshot/asset, private HTTP authorization và Graph fake classifier.
- Migration runner: fresh, 0021 → 0022 và rerun; giữ bank leading zeros,
  cart revision, lịch sử messages và sales receipts. Không tự sinh payment data.
- Playwright MCP: **32 assertions Admin + 32 Sale**, 1440/1280/390; preview, keyboard,
  focus, copy/clipboard failure, loading error/retry, late response khi đổi hội thoại,
  actual logout và Blob revocation. Cùng SQL/API thật trong fixture; Graph giả.
- Refresh logout race: RED credential bị khôi phục, GREEN sau session guard.
- Final review độc lập:0 Critical,2 Important; cả hai đã sửa trong một lượt với
  regression RED→GREEN. Delayed second401 dùng lại refresh cùng phiên, vẫn chặn
  response sau logout; preview giữ mở khi snapshot refetch cùng asset,0GET ảnh mới.
  `refresh-concurrency.js`, `refresh-race.js`, `preview-refetch.js` đều PASS.
  Browser suite sau fix chạy lại Admin32/32 và Sale32/32; không cộng các lần rerun.
- `dotnet build PharmaChat.sln -m:1`:PASS,0 warnings/errors sau restore. Frontend
  build sau fix:PASS; còn cảnh báo bundle >500kB có trước. Không build Docker image.

Logs, baseline snapshot, reviewer package và ảnh nằm ngoài repository tại
`C:\Users\Admin\AppData\Local\Temp\pharmachat-t10b-20261119`.
Ảnh `Admin-`/`Sale-T10-B-thread-*.png` và `*-preview-*.png` đã được xem trực quan.
Các lỗi 503/clipboard denied/Blob revoked trong browser fault checks là chủ ý.

Hash18 migration trước lượt triển khai không đổi; backend source khớp snapshot
review/133 checks. Chỉ hai file frontend nêu trên đổi sau review, đã qua regression
và browser/build cuối. Không dùng final review trước fix như một lượt re-review.

## Quyết định và giới hạn

- Giữ phần chuẩn bị bên trong T10-B, không thêm child ID hoặc tăng completion count.
- Dùng SQL ảnh nhỏ có private route, một transport seam chưa bind; không tạo asset
  framework hoặc public fallback. Chi phí: sender production chưa gửi ảnh thanh toán
  cho đến khi tích hợp/verify QR và transport.
- Dùng focused assert runner thay bộ suites đã xóa. Đây không phải nghiệm thu lại
  toàn bộ T01–T09 hoặc live provider; tests mới chỉ chứng minh phạm vi trên.
- Review ban đầu đã phát hiện snapshot query kéo cả PNG; query assertion RED→GREEN
  xác nhận projection không còn chọn cột bytes. Dedupe enqueue không hạ sent về queued.
- PNG giới hạn non-interlaced 8-bit grayscale/RGB/RGBA, tối đa 1MiB/2048×2048;
  QR encoder sau này phải xuất profile được hỗ trợ hoặc mở rộng kèm decoder tests.

## Điểm tiếp tục

Khi người dùng yêu cầu tích hợp VietQR: chốt profile/account/amount/code28, renderer
hoặc vendor, independent PNG decode/payload/CRC, một transport Meta được duyệt và
enabled/disabled gates. Sau full T10-B acceptance mới mở T10-C. Live Meta/bank scan
vẫn thuộc gate riêng; không coi PNG fixture hoặc HTTP200 là chứng minh VietQR.

Không commit/push/merge/deploy hoặc migrate/reset/seed DB người dùng.

Runtime fixture SQL/API/Vite thuộc lượt này được dọn sau nghiệm thu; hai container
SQL/Qdrant có trước được giữ. Build outputs/dependencies đã được tạo lại để verify,
không phải application/runtime được publish.
