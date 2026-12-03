# PharmaChat — đặc tả UI để triển khai từ prototype Stitch

> Cleanup19/11/2026: xem [trạng thái và quy tắc kiểm chứng](../CURRENT-STATE.md). PASS/count cũ là lịch sử; tests/evidence/prototype cũ đã xóa. Các ca/lệnh kiểm thử trong plan là yêu cầu cần tạo lại khi triển khai. Vị trí lưu screenshot/log/evidence theo AGENTS hiện hành, ưu tiên thư mục ngoài repo thay các đường dẫn evidence lịch sử bên dưới.

**Tổ chức implementation29/10:** đã duyệt [bảng task theo phiên](../plans/2026-10-29-session-task-plan.md), mặc định một child task/phiên. T06 đã đủ sáu child; task kế tiếp T07-A; T07–T16/UI04–UI09 có breakdown tương ứng. Spec này giữ hợp đồng nghiệp vụ/UI; trạng thái và task tiếp theo lấy từ bảng29/10, không từ lịch gộp cũ.

Ngày: 2026-10-28. Cập nhật30/10, phiên bản: 1.5 — Dashboard chi phí AI, provider read-only/dev env. **UI01–UI02 và UI03-A/B/C đã triển khai/nghiệm thu; UI04–UI09 còn mở**. UI03-C/AC-26–33 được kiểm chứng tại [T06.5-D — tham chiếu sau cleanup](../CURRENT-STATE.md); các contract bên dưới không thay đổi.

**Nghiệp vụ:** [Completion design](2026-10-28-pharmachat-completion-design.md). **Thực hiện:** [UI implementation plan](../plans/2026-10-28-pharmachat-ui-plan.md). **Mở phiên mới:** [SDD index](../README.md).

**Bổ sung đã duyệt:** [AI usage/cost design](2026-10-28-ai-usage-cost-design.md) và [plan T06.1–5/UI03 — tham chiếu sau cleanup](2026-10-28-ai-usage-cost-design.md). Tài liệu đó chốt schema/accounting/API và UI cost; phần provider/ngân sách read-only ở đây thay thế quyền chỉnh/test cũ.

## 1. Quyết định đã chốt và cách dùng tài liệu

- Người dùng xác nhận Stitch là prototype. Dùng bố cục, phong cách, màu sắc và logo làm tham chiếu; chức năng và dữ liệu tuân theo completion design.
- Chỉ triển khai thành phần thuộc phạm vi PharmaChat. Những hành động có trong ảnh nhưng chưa được duyệt không tự trở thành yêu cầu sản phẩm.
- Luồng kết thúc ở **khách báo đã thanh toán**: AI tư vấn → thu thập thông tin → tạo đơn khi khách muốn thanh toán → text ngân hàng + QR → khách báo đã trả → thông báo, quản lý/thống kê và xuất đơn.
- Mọi nhãn tiền phải phân biệt lời khách báo với xác minh ngân hàng. Không thêm bước sale duyệt đơn vào luồng AI.
- Có thể triển khai UI trong phiên sau. Tài liệu này cùng UI plan là hợp đồng tiếp nối; không cần nhớ nội dung chat hoặc truy cập lại Stitch để biết quyết định.
- Các kích thước, cách chia component, debounce và breakpoint dưới đây là mặc định triển khai UI, không phải mở rộng nghiệp vụ. Điều chỉnh để tránh tràn, giữ khả năng đọc và thao tác; ghi lý do nếu thay bố cục chính.
- Admin/Sale đều xem chi phí AI và status LLM/embedding. Không role nào chỉnh model/key/giá/ngân sách, bấm Test provider hoặc Reindex trên website; dev quản lý qua môi trường/công cụ nội bộ. Chỉ USD trong dashboard chi phí AI.
- Khi prototype mâu thuẫn nghiệp vụ, dùng bảng đối chiếu mục 3. Khi thực tế API khác contract dự kiến, cập nhật API/caller/test trong task sở hữu; không thay bằng dữ liệu giả để hoàn tất màn hình.

## 2. Tham chiếu thiết kế hiện hành

Prototype Stitch đã xóa theo yêu cầu19/11/2026. Dùng UI sản phẩm hiện hành,
tokens/layout và bảng đối chiếu phạm vi bên dưới làm tham chiếu triển khai.
Logo sản phẩm thực tế vẫn ở `src/pharmachat-web/public/brand`.

## 3. Đối chiếu từng cụm prototype với phạm vi

| Thành phần trong prototype | Cách triển khai PharmaChat | Task |
|---|---|---|
| Logo Pharma AI, sidebar xanh, header sáng | Giữ phong cách, dùng SVG gốc, tên Pharma AI và phụ đề AI Sales Assistant | UI01 |
| Hội thoại đa kênh | Đặt nhãn `Hội thoại`; trong pilot chỉ Facebook Messenger, có ngữ cảnh Page thật | T05 / UI02 |
| Menu Khách hàng / Sắp ra mắt | Bỏ menu; hồ sơ khách nằm trong hội thoại | UI01 |
| Menu Sản phẩm | Đổi thành `Kho tri thức`; danh mục/giá/tồn lấy từ RAG, không làm CRUD kho hàng riêng | T08 / UI04 |
| Menu Đơn hàng / Báo cáo | `Đơn hàng` và `Thống kê đơn`, dùng SQL thật | T11 / UI06 |
| Tìm bệnh nhân/đơn thuốc/hoạt chất ở header | Tìm theo ngữ cảnh trang; Inbox tìm tên/SĐT, Orders tìm mã/tên/SĐT; trang không có tìm kiếm thì ẩn ô | UI01–UI06 |
| Copilot Active / AI ON trên toàn ứng dụng | Hiển thị trạng thái kết nối cập nhật; mode AI chỉ hiển thị theo hội thoại được chọn | UI01–UI02 |
| Chuông thông báo | Dùng thông báo bền T03, có chưa đọc/đã đọc và liên kết đối tượng | UI01 / UI02 / UI08 |
| Avatar bác sĩ, tên/giấy phép giả | Dùng displayName/role đang đăng nhập; avatar chữ cái nếu chưa có ảnh thật | UI01 |
| Tab Tôi xử lý | Đổi thành `Nhân viên tiếp quản`; human mode dùng chung, không nhận chủ sở hữu độc quyền | UI02 |
| Kênh Zalo/Hotline/Shopee/Web/Instagram | Bỏ khỏi bộ lọc, badge và fixture nghiệm thu của pilot | UI02 / UI06 |
| Bắt đầu nhập là tự tiếp quản | Chỉ cho nhập/gửi sau khi bấm `Tiếp quản` và server xác nhận human mode | T05 / UI02 |
| Tạm dừng AI riêng | Không thêm mode paused; dùng đúng ai/human và hai hành động chuyển mode | T05 / UI02 |
| Độ tin cậy 94%/96%, fit score | Bỏ nhãn và progress giả; thể hiện trạng thái xử lý/dữ liệu nguồn thực | UI02 |
| Thanh tra cứu dược thư, gợi ý câu mẫu, Tạo câu trả lời AI | Không thêm copilot sinh nháp thủ công/canned replies hoặc công cụ lâm sàng mới | UI02 |
| Đính kèm, camera, tải/soi ảnh toa thuốc | Không xây Rx/OCR hoặc media composer mới; giữ hiển thị nội dung hiện có và ảnh QR thuộc checkout | T10 / UI05 |
| Đồng bộ CRM / hạng khách hàng / hồ sơ bệnh nhân | Đổi thành hồ sơ khách và bộ nhớ thực; bỏ đồng bộ CRM, loyalty, phân hạng và dữ liệu giả | UI02 |
| Tạo đơn thuốc/báo giá thủ công, chuyển BS chuyên khoa | Hiển thị giỏ/đơn do luồng AI tạo và đường mở đơn; không thêm nút tạo đơn thủ công hoặc quy trình bác sĩ | UI05–UI06 |
| Tổng đơn / AI khởi tạo chờ duyệt / đang vận chuyển / doanh thu | Thay bằng tổng đơn, chờ khách thanh toán, khách báo đã thanh toán, giá trị đơn khách báo đã thanh toán | UI06 |
| Tạo đơn hàng mới | Bỏ CTA; tạo đơn qua Agent + validation server khi khách muốn thanh toán | T09–T10 |
| Duyệt nhanh / chờ dược sĩ / duyệt hàng loạt / Rx Safety Guard | Bỏ toàn bộ quy trình phê duyệt đơn/toa; compliance hiện có vẫn thực thi ở backend | UI06 |
| Đóng gói, giao hàng, hoàn thành, hủy, in vận đơn, lộ trình | Bỏ status/tab/action tương ứng, kể cả bảng hãng giao hàng và KPI đúng hẹn | UI06 |
| COD / VNPay / đã đối soát / ngân hàng đã nhận | Chỉ chuyển khoản với bank text + QR và hai payment states đã chốt | UI05–UI06 |
| Xuất XLSX | Giữ, xuất theo filter thật, hai worksheet Orders/Items | T14 / UI08 |
| Google Sheets chưa có trong prototype | Bổ sung CTA, chọn phạm vi xuất và tiến trình job theo yêu cầu đã chốt | T15 / UI08 |
| Giá, tồn, số đơn, phần trăm tăng trưởng, ảnh nhân vật mẫu | Dùng dữ liệu thật/fixture test có nhãn; không giữ số liệu mẫu trên production | Mọi UI task |

## 4. Token và quy tắc hiển thị chung

### 4.1 Màu, chữ, khoảng cách

| Token | Giá trị / cách dùng |
|---|---|
| Primary | `#16805B`: CTA chính, selected item, liên kết quan trọng |
| Sidebar / primary hover | `#126B4D`; pressed `#0F543C` |
| Primary tint | `#E8F5EF`: human bubble, selected row, nền phụ nhấn xanh |
| Canvas / surface | `#F8FAFC` / `#FFFFFF` |
| Surface phụ | `#EFF4FF`: khối memory, form/read-only snapshot; không dùng thay toàn bộ nền |
| Border | `#E5E7EB`, divider nhẹ `#F1F5F9` |
| Text / secondary / placeholder | `#1F2937` / `#64748B` / `#94A3B8` |
| Success | `#16805B`, nền `#E8F5EF` |
| Warning | `#B45309`, nền `#FEF3C7`: chờ, retry, cần kiểm tra |
| Error | `#DC2626`, nền `#FEE2E2`: lỗi đã biết |
| Neutral | `#475569`, nền `#F1F5F9`: lịch sử/thông tin |
| Body | Be Vietnam Pro, 14px/22px, weight 400; tên/chữ nhấn 500–600 |
| Heading trang | 24px/32px, weight 600; mobile 20px/28px |
| Heading vùng / label | 16px/24px và 12px/18px; tiếng Việt đầy đủ dấu |
| Mã đơn, thời gian, tiền | Tabular numbers; JetBrains Mono 12px/18px cho code nếu có font, fallback monospace |
| Spacing | 4, 8, 12, 16, 24, 32px; page padding 24px desktop, 16px tablet, 12px mobile |
| Radius | Control 6px, card 8px, bubble 12px, status pill 9999px |
| Elevation | Border 1px là chính; popover/modal shadow nhẹ, tránh shadow nặng mọi card |

Dùng Tailwind 4 qua build đang có; token tập trung ở `src/index.css` bằng `@theme`/CSS variables. Dùng `lucide-react` đã cài, không thêm thư viện icon thứ hai. Font được đóng gói trong `public/fonts` khi triển khai, có license tương ứng và fallback sans-serif; việc mất mạng tới Google Fonts không làm mất nội dung. Không thêm dark mode chỉ vì prototype có class dark.

### 4.2 Bố cục responsive

| Viewport CSS | Navigation | Inbox | Orders/Settings/KB |
|---|---|---|---|
| ≥1440px | Sidebar 240px; header 64px bên phải | List 320px, thread co giãn tối thiểu 480px, profile 320px | Nội dung co giãn; toolbar có thể xuống dòng |
| 1024–1439px | Rail 72px, icon có tooltip/accessible name | List 288px + thread; profile mở drawer 320px khi bấm | Table scroll trong container khi cần; cột thao tác luôn truy cập được |
| 768–1023px | Rail 72px | List 280px; thread ≥360px; profile drawer | Cards chia 2 cột; toolbar xuống hàng |
| <768px | Menu drawer có nút mở/đóng | Mỗi lần list hoặc thread; có `Quay lại hội thoại`, giữ lựa chọn qua URL | Cards 1 cột; table scroll hoặc row card đầy đủ trường; detail xếp dọc |

- Dùng `100dvh`/min-height phù hợp. Message list, conversation list và profile có scroll độc lập; composer nằm ngoài vùng scroll message, không che tin cuối.
- Chỉ table được scroll ngang khi nội dung rộng; không cho toàn trang tràn ngang. Dialog/drawer giới hạn theo viewport và có scroll bên trong.
- Drawer/modal có tiêu đề, focus trap, Escape và trả focus về nút đã mở. Không đóng làm mất draft mà không báo.
- Button cao tối thiểu 36–40px desktop, vùng bấm tối thiểu 44px trên mobile. Focus ring nhìn rõ, không chỉ dùng màu để phân biệt trạng thái.
- Kiểm tra ít nhất 1440×900, 1280×800 và 390×844 bằng Playwright. Ảnh prototype không thay thế screenshot ứng dụng thật.

## 5. Shell, navigation và quyền

| Vùng / route đích | Thành phần | Hành vi và nguồn dữ liệu |
|---|---|---|
| Brand | SVG 32–36px; tên Pharma AI; phụ đề AI Sales Assistant | Logo link về Inbox; SVG có alt/accessible label, không thay bằng emoji |
| `/` | Hội thoại | Active nav từ router; chọn hội thoại bằng `?conversationId=<uuid>`; reload/deep link khôi phục lựa chọn sau kiểm tra quyền |
| `/orders` | Đơn hàng | Search/filter/page trong URL; badge chỉ có nếu server trả count đúng |
| `/dashboard` | Thống kê đơn | Khoảng ngày và nhãn thống kê theo mục 8 |
| `/ai-costs` | Chi phí AI | Admin/Sale; summary/chart/breakdown/history USD, filters trong URL và nguồn conversation/job; mục10.1 |
| `/knowledge-base` | Kho tri thức | Nhóm, nội dung, phiên bản và đề xuất; không có trang Products riêng |
| `/settings` | Cấu hình | Các tab được phép ở mục 10; `?tab=` có allowlist |
| Footer | Tên, role, chữ cái avatar, đăng xuất | Lấy authStore; không dùng nhân vật mẫu. Đăng xuất xóa auth/query cache và nội dung tenant cũ |
| Header | Tiêu đề/breadcrumb; search đúng trang; kết nối; chuông | Tái dùng NotificationPanel T03, một bản trong shell; không nhân đôi subscriber/query hoặc SignalR |

Sale và Admin dùng chung các màn nghiệp vụ, AI cost và read-only provider status. Không user nào chỉnh/test/reindex LLM/embedding hoặc ngân sách qua website/API; quyền ngân hàng/learning/Sheets giữ theo task riêng. Kiểm tra quyền backend vẫn bắt buộc. `/admin?tab=cost` redirect `/ai-costs` khi route mới đã nối; các tab cũ khác dẫn tới màn tương ứng, không rơi về Inbox im lặng.

Trong triển khai từng đợt, chỉ mount navigation/action khi route/backend tương ứng đã hoạt động. UI plan ghi task còn chờ; không dùng nút không làm gì, số liệu demo hoặc `Sắp ra mắt` để tính là hoàn thành.

### Trạng thái dùng chung

| Trường hợp | UI bắt buộc |
|---|---|
| Loading lần đầu | Skeleton đúng vùng, có accessible loading text; không hiện số 0 như dữ liệu thật |
| Refetch | Giữ dữ liệu đang xem, chỉ báo cập nhật nhẹ; không mất filter, scroll hoặc input draft |
| Không có dữ liệu | Nêu lý do theo trang, ví dụ `Chưa có đơn hàng trong khoảng đã chọn`; không thêm CTA ngoài scope |
| Filter không khớp | `Không tìm thấy kết quả`, nút `Xóa bộ lọc` |
| Lỗi API | Thông điệp đã làm sạch + `Thử lại`; giữ dữ liệu/form nếu có; không in exception/token/SQL |
| 401 | Xử lý refresh/auth hiện có rồi đăng nhập lại; xóa dữ liệu tenant khỏi cache khi logout |
| 403/404 | Báo không có quyền/không tìm thấy, không làm lộ tài nguyên tenant khác |
| 409 | Nạp lại revision/state, giữ nội dung người dùng nhập và giải thích cần kiểm tra lại |
| Mất realtime | Banner `Đang kết nối lại, dữ liệu có thể chưa mới`; REST vẫn dùng được, có refresh |

## 6. Inbox — thành phần và trạng thái cụ thể

### 6.1 Danh sách hội thoại

| ID | Thành phần | Hợp đồng hiển thị/tương tác |
|---|---|---|
| IN-01 | Heading `Hội thoại`, count, refresh | Count từ server, không từ độ dài trang đang tải; refresh vô hiệu trong lúc cùng request đang chạy |
| IN-02 | Search `Tìm tên khách hàng, SĐT…` | Debounce 300ms; đổi query bỏ request cũ/không nhận kết quả cũ; giữ số 0 đầu SĐT |
| IN-03 | Tabs `Tất cả`, `AI tự động`, `Nhân viên tiếp quản` | Dựa `replyMode`, không dùng open/closed để đoán mode. Counts sau search/Page nhưng trước mode filter |
| IN-04 | Nguồn Messenger / Page | Chỉ nguồn thực đang kết nối; có thể chọn tất cả Page hoặc Page cụ thể; không thêm kênh chưa hỗ trợ |
| IN-05 | Conversation row | Avatar chữ cái, tên, tin cuối rút gọn, thời gian, mode, badge thông báo chưa đọc nếu có; selected row nền xanh nhạt |
| IN-06 | Cần nhân viên | Chỉ badge khi có notification escalation/delivery cần xử lý do server trả; không tự suy từ confidence hoặc chỉ đọc chữ trong tin |
| IN-07 | Danh sách dài | T05 dùng page/pageSize, mặc định 50; nút `Tải thêm hội thoại` khi còn kết quả. Sắp lastMessageAt giảm dần, ID làm tie-breaker; incoming mới refetch các page đang xem và dedupe ID, không làm chọn nhầm row |

Hiển thị tên Page ở context để phân biệt khách giữa Page; không gộp contact/conversation chỉ vì tên hoặc PSID giống. Tìm kiếm không đưa nội dung chat/PII vào URL ngoài trường tìm người dùng đã nhập; không log query PII.

### 6.2 Header hội thoại và composer

**Implementation T05/UI02:** đã đạt gate mode/draft/409/hai staff và MCP; xem evidence liên kết đầu tài liệu. Mode APIs dùng `expectedRevision=modeRevision`; reply thêm `expectedModeRevision`. Profile và return-confirmation dùng native dialog với focus loop; profile modal đóng khi viewport chuyển sang desktop1440px. Các mục cart/order/QR vẫn chờ T09–T11/UI05–UI06.

| Trạng thái server | Header | Composer | Hành động |
|---|---|---|---|
| Chưa chọn hội thoại | `Chọn hội thoại để bắt đầu` | Không có composer hoạt động | Chọn một row |
| `replyMode=ai` | Badge `AI tự động`, nút `Tiếp quản` | Textarea và gửi disabled; banner `Bấm Tiếp quản để gửi tin nhắn` | Chỉ gọi takeover khi người dùng bấm nút |
| Đang takeover | Spinner trong đúng nút | Giữ disabled, chặn double submit | Chờ server; lỗi giữ mode cũ và cho thử lại |
| `replyMode=human` | Badge `Nhân viên tiếp quản`, nút `Giao lại AI` | Enabled cho mọi staff cùng tenant | Nhập/gửi qua durable sender hiện có |
| Đang return-to-AI | Nút đang lưu | Chặn gửi mới cho tới khi biết mode cuối | Server xác nhận mới hiện AI mode |
| Mode đổi từ phiên staff khác | Nạp mode/revision mới | Nếu về AI thì khóa; giữ draft riêng của hội thoại, không gửi tự động | Hiện thông báo nội bộ ngắn về mode mới |

- Mỗi transition mang expected `modeRevision`; API trả authoritative mode/revision/actor/time. `assignedTo` không phải khóa quyền gửi.
- Return-to-AI khi có draft hiển thị xác nhận `Bản nháp sẽ được giữ, AI sẽ tiếp tục trả lời`; giữ draft theo conversation, không biến draft thành message khi quay lại.
- Enter gửi; Shift+Enter xuống dòng; đang IME composition không gửi. Tin chỉ khoảng trắng không gửi. Giữ giới hạn length hiện hành của API và hiển thị lỗi trường trước gửi.
- Gửi dùng một `clientRequestId` cho một ý định; khi timeout không rõ kết quả phải đối chiếu request ID trước khi tạo ý định mới. Không tạo hai optimistic bubbles khi outbox/SignalR trả tin thật.
- Đổi hội thoại trong lúc gửi chỉ cập nhật hội thoại gốc; draft A không tràn sang B. API từ chối `takeover_required` thì refresh mode, giữ draft và hiện CTA Tiếp quản.
- Không có nút Pause, tự takeover khi focus/gõ, AI generate draft hoặc nút upload toa/ảnh mới trong composer.

### 6.3 Thread và delivery

| Loại | Trình bày |
|---|---|
| Khách | Trái, nền trắng/xám nhạt; tên khách và timestamp |
| AI | Bubble trắng có accent xanh 3px; nhãn nội bộ `Dược sĩ Huyền · AI`; không confidence score |
| Nhân viên | Phải, nền xanh nhạt; displayName thật + nhãn nhân viên |
| Sự kiện mode | System row gọn, actor/time nếu server có; không gửi thành tin khách |
| Agent đang xử lý | `Dược sĩ Huyền đang soạn phản hồi…` khi server báo processing; dừng khi xong/lỗi/mode đổi |
| Thanh toán | Text ngân hàng và ảnh QR là hai message có trạng thái riêng; liên kết mã đơn tới detail |
| Nội bộ | Lý do escalation/provider/budget nằm ở notification/panel, không chèn vào bubble gửi khách |

| Delivery state | Nhãn nội bộ |
|---|---|
| queued / pending | `Đang chờ gửi` |
| sending / running | `Đang gửi` |
| sent | `Đã gửi tới Meta` — không suy thành khách đã nhận/đọc |
| retry_wait | `Sẽ thử lại`, hiển thị next attempt khi có |
| failed | `Gửi thất bại`, lỗi ngắn đã làm sạch và hướng kiểm tra Page/kết nối |
| delivery_unknown | `Chưa xác định kết quả gửi`, không tự phát lại |
| suppressed | `Đã dừng do chuyển chế độ` trong lịch sử nội bộ nếu server trả |

Badges delivery áp dụng outbound; inbound `received` chỉ hiển thị tin và timestamp, không gắn trạng thái đã gửi. Giữ endpoint/status mapping thực tế T04, không tự đổi enum backend chỉ để đặt nhãn. Retry thủ công chỉ xuất hiện khi có contract backend cho phép và kiểm soát nguy cơ trùng; hiện chưa có API retry thì hiển thị trạng thái/hướng kiểm tra, không tạo nút giả. QR failed không làm gửi lại text đã sent hoặc tạo đơn mới.

Tự scroll khi đang gần đáy; nếu staff đang đọc tin cũ thì hiện `Có tin nhắn mới` và nút xuống cuối. Dùng sequence/revision/request ID hiện có, một SignalR connection; reconnect join lại và refetch snapshot, không suy database state từ animation/timer.

### 6.4 Hồ sơ và bộ nhớ bên phải

- Header `Hồ sơ & bộ nhớ`, nút đóng/mở. Dữ liệu lấy từ conversation detail đã authorize; tên/SĐT hiện có, thiếu thì `Chưa cung cấp`.
- Nhóm read-only: bối cảnh khách cung cấp, sản phẩm quan tâm, yêu cầu hiện tại, tóm tắt hội thoại. Bệnh nền/triệu chứng nếu có phải thể hiện là thông tin từ hội thoại, không thành kết luận khám bệnh.
- Không hiển thị tuổi/giới tính/khách thân thiết/tổng chi tiêu nếu contract hiện tại không có dữ liệu phù hợp; không suy diễn để giống ảnh.
- Khi T09 có cart: mục `Thông tin nhận hàng` và `Giỏ đang tư vấn`, hiển thị trường còn thiếu, quantity và nguồn facts đã kiểm chứng; chưa phải đơn để cộng Dashboard.
- Khi T10 có order: mã, total, hai trạng thái thanh toán và nút `Mở đơn hàng`; không có nút tạo/duyệt đơn thủ công.
- Ở T11, deep-link đến đơn/hội thoại dùng IDs thật; nếu chưa có order thì `Chưa có đơn hàng`, không tạo row mẫu.

## 7. Trang đơn hàng

### 7.1 Header và KPI

- Heading `Quản lý đơn hàng`; mô tả `Theo dõi đơn do AI tạo và lời xác nhận thanh toán của khách`.
- CTA khi task tương ứng đã hoàn tất: `Xuất Excel`, `Xuất Google Sheets`. Bỏ `Tạo đơn hàng mới`.
- Bốn cards theo cùng search/khoảng ngày, **không bị thu hẹp bởi tab trạng thái**: Tổng đơn đã tạo; Chờ khách thanh toán; Khách báo đã thanh toán; Giá trị đơn khách báo đã thanh toán.
- Giá trị card cuối bằng tổng total của cohort khách báo đã thanh toán, label bổ sung `Chưa xác minh giao dịch ngân hàng`. Không dùng chữ doanh thu thực thu, COD, vận chuyển hoặc phần trăm tăng trưởng chưa có truy vấn.

### 7.2 Search, filter, bảng và selection

| Thành phần | Quy tắc |
|---|---|
| Search | `Tìm mã đơn, tên khách, SĐT…`, debounce 300ms, reset page về 1 |
| Date range | Mặc định 30 ngày tính cả hôm nay theo Asia/Ho_Chi_Minh, end date không trước start; có Hôm nay/7 ngày/30 ngày/Tùy chọn |
| Status tabs | `Tất cả`, `Chờ khách thanh toán`, `Khách báo đã thanh toán`; số đếm cùng cohort với cards |
| Advanced filters | Không có hãng giao hàng, loại toa, người duyệt, kênh không hỗ trợ. Giữ search/status/date đã đủ phạm vi |
| Refresh / reset | Refresh giữ query; `Xóa bộ lọc` về mặc định và page 1 |
| Pagination | Page size mặc định 25, các lựa chọn 10/25/50/100; server total; newest created first, ID làm tie-breaker |
| URL | Persist q/status/from/to/page/pageSize; query không hợp lệ trở về giá trị an toàn và hiển thị đúng control |
| Selection | Dùng order IDs; checkbox hàng và chọn tất cả **trang hiện tại** cho Sheets. Đổi search/status/date/page/pageSize thì clear selection và báo ngắn |
| Không có lựa chọn | Sheets cho chọn `Tất cả đơn theo bộ lọc`; không tự hiểu chọn tất cả mọi đơn trong tenant |

Cards/status counts dùng q/from/to trước status filter; bảng, Excel và Sheets-filter dùng thêm status. UI hiển thị rõ tổng kết quả bảng để staff hiểu phạm vi xuất.

| Cột | Nội dung |
|---|---|
| Chọn | Checkbox có accessible name chứa mã đơn; chỉ phục vụ export đã có contract |
| Mã đơn & thời gian | Mã `PC...` từ server, timestamp VN; click mở detail |
| Khách hàng | Tên nhận hàng, SĐT chuỗi, liên kết hội thoại; không lộ địa chỉ đầy đủ trên mọi row |
| Sản phẩm | Tên hàng đầu, quantity/unit, `+n sản phẩm` nếu nhiều; mở detail để xem đủ |
| Tổng thanh toán | VND nguyên đồng, format vi-VN; dòng phụ `Chuyển khoản ngân hàng` |
| Trạng thái | Chỉ hai badge theo enum ở dưới |
| Thao tác | `Chi tiết`, `Mở hội thoại`; không duyệt/ship/hủy/sửa tiền/in vận đơn |

```ts
export type OrderPaymentStatus = 'awaiting_payment' | 'customer_reported_paid'
export const paymentStatusLabels: Record<OrderPaymentStatus, string> = {
  awaiting_payment: 'Chờ khách thanh toán',
  customer_reported_paid: 'Khách báo đã thanh toán',
}
```

### 7.3 Chi tiết `/orders/:id`

Desktop hai cột, mobile xếp dọc; breadcrumb/quay lại giữ query danh sách. Các khối bắt buộc:

1. Header: mã đơn, ngày tạo, payment badge, nút mở hội thoại.
2. Khách hàng: snapshot tên/SĐT/địa chỉ dùng khi tạo; read-only, không lấy profile mới ghi đè order cũ.
3. Items: product code, name, unit, quantity, unit price, line total; expandable nguồn group/version/chunk/checksum/timestamp tồn công bố.
4. Tổng kết: subtotal, shipping fee, discount, total từ server; không có input sửa tiền hoặc recalc khác backend.
5. Thanh toán: bank/account/name, số tiền, transfer description và ảnh QR cùng snapshot; copy tài khoản/mã/nội dung, preview QR có đóng được bằng bàn phím.
6. Trạng thái gửi: text và QR riêng; lỗi delivery không thay business payment state.
7. Khách báo đã trả: thời điểm, actor/source, trích đoạn tin nguồn được authorize; lời chú thích chưa xác minh ngân hàng luôn hiện gần badge.
8. Export/job liên quan: trạng thái xuất Sheets nếu có; lỗi xuất không đổi payment state.

`Ghi nhận khách báo đã thanh toán` chỉ mở cho order awaiting và staff được phép, phục vụ human mode. Modal chọn một tin inbound của đúng hội thoại làm evidence, xem mã/amount/order đang chọn, xác nhận lời khách báo; không có ô checkbox “Ngân hàng đã xác nhận”. Server vẫn xác minh evidence/tenant/transition. Thiếu source message thì chưa cho submit. Duplicate request refresh về cùng state; không tăng count hoặc notification. Nếu lời khách phủ định/mơ hồ/nhắc đơn khác thì báo rõ cần kiểm tra, không tự chuyển paid.

Amount/bank/QR của đơn đã tạo là bất biến. Khách đổi cart phải đi luồng checkout mới theo completion design; UI không thêm edit-order shortcut.

## 8. Dashboard thống kê đơn

- Route `/dashboard`, cùng header/filter ngày VN, bốn cards như Orders nhưng chỉ theo date range của Dashboard.
- Biểu đồ `Đơn tạo theo ngày`: count distinct order ID theo created_at VN; ngày không có đơn là 0; loading/error không giả 0. Có bảng dữ liệu thay thế/accessible summary.
- Summary chờ/báo đã thanh toán lấy **cohort đơn được tạo trong khoảng lọc**; một order ba items vẫn count 1 và total một lần.
- Khối riêng `Lượt khách báo thanh toán trong kỳ` đếm theo reported_paid_at, ghi rõ có thể gồm đơn tạo ngoài kỳ. Không trộn với count của cohort.
- Card click mở `/orders` với date/status tương ứng. Không drill-down sang vận chuyển hay doanh thu ngân hàng.
- Realtime invalidation/refetch cập nhật cards/biểu đồ sau order/payment event đã commit. Không tăng count trực tiếp từ việc nhận một websocket event có thể lặp.

## 9. Kho tri thức và đề xuất học từ hội thoại

### 9.1 Workspace nhóm/nội dung/phiên bản — T08

Desktop trái danh sách nhóm, phải workspace; mobile chọn nhóm rồi xem nội dung. Header `Kho tri thức`, search tên/mã nhóm, `Tạo nhóm`. Form nhóm có code/name/description theo API; validate required/unique; không thêm tự phân loại.

| Vùng | Nội dung và hành động |
|---|---|
| Nhóm | Tên/mã, active version hoặc `Chưa phát hành`, trạng thái job nếu đang chạy |
| Nội dung | Phân biệt rõ đang xem Active hay Draft; active read-only, draft editor Markdown escaped text |
| Tài liệu | Tên gốc, định dạng, size, checksum, version, thời gian; download qua endpoint có quyền |
| Upload | Một file vào nhóm đã chọn; accept `.docx,.xlsx,.csv,.pdf,.txt,.md`, giới hạn 10 MiB; không multiple/drag nhiều file |
| Cảnh báo thay thế | Trước upload/publish: `Phiên bản mới thay toàn bộ nội dung đang dùng của nhóm` |
| Phiên bản | Version number, state, actor/time nếu có; đánh dấu active rõ, không dùng accuracy score |
| Compare | Chọn hai versions cùng nhóm; from/to và added/removed rõ; diff text deterministic, không gọi LLM |
| Publish | Xác nhận nhóm/version/base active; nhận 202 job ID, hiển thị tiến trình; chỉ đổi Active theo server sau commit |
| Restore | Chọn version đã từng publish, xem trước và xác nhận thay cả nhóm; enqueue cùng publish pipeline |
| Đề xuất | Tab/panel riêng ở T13, không giả lập đã có trong T08 |

Chuyển nhóm/version khi draft chưa lưu phải cho Lưu/Discard/Ở lại. Capture module ID trước mutation; response của nhóm cũ không thay nội dung nhóm mới. Lỗi file ảnh-only/locked/empty/oversize hiện cạnh uploader; file cũ/active không mất khi ingestion lỗi. Nếu base changed trả 409 thì giữ draft và yêu cầu so sánh lại. Không có bulk upload, Q&A test, sinh câu hỏi hoặc bảng điểm.

### 9.2 Suggestions và Markdown — T12/T13

- Danh sách state `pending`, `approved`, `publishing`, `deployed`, `rejected`; filter theo nhóm/state, count từ server.
- Detail gồm phạm vi tri thức, nhóm đích, lý do đề xuất, đoạn nguồn đã kiểm soát quyền, evidence refs/hiệu lực, conflict/thiếu bằng chứng, reviewer/actor/time và base active version.
- Preview **tài liệu `.md` đầy đủ của nhóm sau merge** và diff; không chỉ một mẩu Q&A thay cả nhóm. Không đưa transcript, phone/address hoặc PII vào nội dung KB.
- Pending có Sửa nội dung/Duyệt/Từ chối theo API. Từ chối cần reason; duyệt chỉ sang publishing sau validation và enqueue thành công. Không gắn nhãn deployed trước khi publish active.
- Auto-review áp dụng mọi nhóm khi bật và đủ điều kiện evidence, kể cả giá/tồn; UI không tự duyệt dựa vào confidence hoặc frequency.
- Khi source/base đổi, hiển thị lý do chờ và cho xem diff/nguồn mới; không tự merge đè active từ client.
- Giao diện learning controls mô tả ở Settings; nút Run now dùng cùng durable job, không tạo hai đường chạy.

## 10. Cấu hình và các màn hiện hữu

Route `/settings?tab=<key>`. Tab không hợp lệ mở tab hợp lệ đầu tiên; quyền tab theo API. Cả Admin/Sale được xem llm/embedding read-only, không gửi mutation provider. Các màn auth/đổi mật khẩu giữ nghiệp vụ T01 và dùng token chung; không để redesign bỏ bước bắt buộc đổi mật khẩu.

| Tab | Trường / thao tác / kết quả |
|---|---|
| `llm` | Admin/Sale chỉ xem provider/model, đơn giá USD/token (gồm Giá input cache tùy chọn), revision và keyConfigured; ghi rõ do dev cấu hình môi trường; không input key/Save/Test hoặc gọi paid probe |
| `embedding` | Admin/Sale chỉ xem provider/model/dimension/đơn giá, credentialSource không chứa khóa, active/candidate profile/generation và job; không Save/Test/Reindex; lỗi giữ generation đang dùng |
| `bank` | BIN, bank name, account number, account name; validation field và Save; read-only summary ngân hàng đang dùng; không hiển thị QR giả chưa có amount/order |
| `learning` | Enable, manual/auto, chu kỳ 12 giờ mặc định, next/last run, Run now; đổi mode giải thích auto áp dụng mọi nhóm khi đủ evidence |
| `google-sheets` | Spreadsheet ID, managed tab, service-account credential write-only; Save/Test/Disconnect; link bảng, hasCredential, lỗi quyền/header schema; test ghi thử là hành động riêng có xác nhận vùng test |
| Meta/users/cost hiện có | Giữ Meta/users theo quyền; cost cũ chuyển `/ai-costs`, budget API T02 giữ compatibility và nhãn scope LLM UTC; không tạo dashboard ngân hàng/marketing |

Quy tắc secret write-only/để trống giữ secret chỉ áp dụng form nghiệp vụ còn được phép như Sheets/Meta, không áp dụng provider LLM/embedding vốn không có form ghi. Disconnect/reset có backend policy. Submit pending disable đúng form, tránh double-save; lỗi400 cạnh trường, lỗi mạng giữ input không đưa secret vào URL/log/screenshot. Không lấy React state làm bằng chứng đã lưu settings.

### 10.1 Dashboard Chi phí AI — UI03

Hợp đồng chi tiết và công thức theo [AI usage/cost design mục7–8](2026-10-28-ai-usage-cost-design.md#7-hợp-đồng-đọc-dữ-liệu); đây là chức năng được duyệt thêm, không suy ra từ ảnh Stitch.

| Vùng | Control / dữ liệu / hành vi |
|---|---|
| Header | Chi phí AI, updatedAt, Làm mới GET; mô tả usage × đơn giá, chưa đối soát hóa đơn |
| Filters | Today/7/30 ngày/Tháng này/Tùy chọn; ngày VN inclusive -> UTC exclusive end; provider/model/purpose/kind/outcome/costQuality; đổi filter reset page1 |
| Cards | Total USD tách known/estimated/legacy, actual calls, input/output tokens kèm thiếu usage, average trên runtime calls có giá |
| Budget | Tháng UTC hiện tại/phạm vi LLM, spent/reserved/cap/remaining; chỉ xem, không đổi theo report date filters hoặc lấy total AI so cap LLM |
| Trend | Chi phí ngày VN, known/estimated/legacy và chỉ báo unknown; có bảng text thay thế |
| Breakdown | Sáu purpose và legacy; provider/model; số liệu toàn tập filtered, không chỉ current page |
| History | Thời gian/purpose/kind/model/tokens/USD/outcome/quality/source, sort newest first, page25/50, tổng rows |
| Row expand | Attempt/operation IDs, đơn giá snapshot và reason estimated/unknown; không raw prompt/response hoặc PII |
| Source/job | Conversation link đúng tenant; jobId mở shared JobProgress. Back/reload giữ filters. Nguồn mất quyền hiện rõ, không làm mất row chi phí |

URL `/ai-costs?fromDate=YYYY-MM-DD&toDate=YYYY-MM-DD&purpose=...&page=1&pageSize=25`; optional filters còn lại cùng tên API, bỏ rỗng. Mặc định30 ngày gồm hôm nay, max366 ngày; tiền6 decimals card/8 detail, số nhỏ dương không render thành0. Provider/model dropdown từ report metadata/config public, không gọi provider.

TanStack Query key có tenant+normalized filters; response cũ không đè kỳ mới. **Không polling**: tải khi mở/đổi bộ lọc, focus/reconnect hoặc bấm Làm mới; T06.5 thêm invalidation theo sự kiện usage đã commit trên SignalR dùng chung, không thêm connection. Loading skeleton, empty có nhãn, error Retry, snapshot cũ có stale badge nếu refetch lỗi. Không lấy lỗi làm dữ liệu0. Không controls sửa cap/giá/config, paid Test/Reindex hoặc export chi phí. Table scroll riêng ở390px, cards xuống dòng, chart có text/keyboard accessible.

JobProgress đọc `/api/jobs/{id}` khi mở, nhận `JobChanged {jobId}` đúng job qua WebSocket, focus/reconnect hoặc cập nhật thủ công. Không refetchInterval/setInterval hay timeout polling. SQL claim/progress/retry/terminal commit trước khi phát sự kiện tới tenant sở hữu; heartbeat lease không phát progress giả. Refresh khôi phục từ jobId. LLM/embedding status không chứa key/suffix/hash, không paid probe khi mở màn. Auth logout xóa query cache theo quy tắc shell.

## 11. Export, notification và job UI

### 11.1 Excel — T14

- Nút `Xuất Excel` dùng cùng q/status/from/to của danh sách, **toàn bộ kết quả lọc**, không chỉ trang hiện tại. Dialog/summary ghi phạm vi, số đơn nếu API trả và nhãn thời gian VN.
- Loading đúng nút, xử lý authenticated binary download; filename `pharmachat-orders-YYYYMMDD.xlsx`; lỗi giữ filters. Nếu vượt giới hạn cấu hình thì báo rõ, không âm thầm cắt rows.
- Workbook Orders/Items theo completion design; phone text có số 0 đầu, amounts numeric VND và chống formula injection. Không cần preview Excel engine trong web.

### 11.2 Google Sheets — T15

- Nút `Xuất Google Sheets` mở dialog: `Các đơn đã chọn (N)` hoặc `Tất cả đơn theo bộ lọc (N)`, tên bảng/tab và mô tả xuất lại cập nhật theo mã đơn.
- Chưa kết nối: dẫn tới Settings tab google-sheets, không gửi job; kết nối lỗi không chặn Orders/Excel.
- Submit snapshot selection/filter một lần, nhận job ID 202; panel hiển thị số đơn, hoàn thành/thất bại, phase, attempt/next retry và lỗi ngắn.
- Đóng dialog không hủy job. Refresh/restart/mở notification vẫn xem được job từ SQL. Timeout tạo job đối chiếu request key trước gửi lại.
- Thành công có link tới bảng; partial/failure hiển thị số lượng thật. Retry upsert thuộc worker/backend, không dùng browser append trực tiếp.

### 11.3 Notification/job dùng chung

- Chuông có unread badge từ API; mở panel phân trang, loại/thời điểm/read status, đường mở conversation/order/job; `Đánh dấu đã đọc` chỉ cập nhật sau server xác nhận hoặc rollback khi lỗi.
- Dòng `Có đơn hàng khách báo đã thanh toán` link đúng order; không ghi `Đã nhận tiền`.
- Job panel dùng `GET /api/jobs/{id}` theo tenant; pending/running/retry_wait/succeeded/failed/delivery_unknown/suppressed chỉ hiển thị khi loại job hỗ trợ. Không gom unknown thành failed hoặc succeeded.
- Có phase, completed/total, attempt, next attempt, sanitized error; progress indeterminate nếu server chưa biết total, không giả 100% bằng timer.
- Quyết định29/10: **không polling ở trình duyệt**, gồm Inbox/jobs/notifications/cost. SignalR chỉ dùng WebSockets, không fallback Long Polling. NotificationsChanged đọc lại thông báo; JobChanged đọc đúng job; ChatChanged đọc đúng hội thoại. Khi mất kết nối hiển thị reconnect, đọc bù SQL khi reconnect/focus/mở trang hoặc cập nhật thủ công. Keepalive/retry kết nối không phải request đọc dữ liệu theo chu kỳ.

## 12. Contract dữ liệu và tích hợp

Các endpoint T03/T04 đã có trong worktree; mode/orders/settings/KB mới dưới đây là **contract dự kiến của task tương ứng**, không phải tuyên bố API đã triển khai.

| API / dữ liệu | Hiện có / chủ sở hữu | UI tiêu thụ |
|---|---|---|
| `GET /api/chat/conversations`, `GET .../{id}`, `POST .../{id}/reply` | Hiện có T04; T05 bổ sung mode/filter/count/paging và cập nhật mọi callers/tests đang dùng array | List/thread, requestId/revision/delivery, contact/memory |
| `POST .../{id}/takeover`, `POST .../{id}/return-to-ai` | T05 | Expected modeRevision → authoritative mode/revision |
| `GET /api/notifications`, `POST .../{id}/read`, `GET /api/jobs/{id}` | T03 hiện có | Chuông, tiến trình, deep links |
| `ChatChanged`/realtime outbox | T04 hiện có | Invalidate/refetch SQL snapshot; một connection qua useInboxRealtime/shared client |
| `/api/kb/modules`, versions/documents/compare/deploy/restore | Một phần hiện có; T07/T08 hoàn thiện | Workspace, draft/version/diff và job |
| `GET /api/settings/ai-runtime` | T06.1/3 | Metadata LLM/embedding read-only, API/Agent revision/status và generation/job; không credential |
| `GET /api/ai-usage/report` | T06.4 | USD summary/series/breakdown/history, budget LLM riêng và sourceLinks đúng quyền |
| `/api/settings/bank`, learning/google-sheets | T10/T13/T15 | Forms nghiệp vụ theo quyền và masked DTO; không đồng nghĩa có provider editor |
| `GET /api/orders`, `GET .../{id}`, `POST .../{id}/report-payment` | T10/T11 | List/detail/report evidence |
| `GET /api/dashboard/orders` | T11 | Metrics tách cohort và reported-at event |
| `GET /api/orders/export.xlsx`, `POST .../export/google-sheets` | T14/T15 | Download / durable export job |

Inbox list sau T05 dùng `search`, `replyMode` (vắng nghĩa tất cả), `pageId` (internal ID thuộc tenant; vắng là tất cả Page Messenger), `page` và `pageSize` mặc định 50, tối đa 100. Response `{items,total,page,pageSize,modeCounts:{all,ai,human}}`; total sau mode filter, modeCounts sau search/Page nhưng trước mode filter. Backend validate Page quyền tenant và chỉ lấy Messenger cho pilot. Đổi search/Page/mode reset page; cập nhật callers/tests cũ đang đọc array cùng task, không âm thầm cast response mới thành array.

Order list query chuẩn: `q`, `status`, `from`, `to`, `page`, `pageSize`; from/to là ISO UTC theo khoảng `[start,end)`, UI chuyển date VN ở một helper chung. `status` vắng nghĩa tất cả; chỉ chấp nhận hai enum. Cùng query schema dùng list/export; `page` chỉ điều khiển bảng, không giới hạn toàn bộ export. Dashboard query chỉ from/to, không âm thầm lấy search của Orders.

Order list response cần `items`, `total`, `page`, `pageSize`, và counts/value theo q/from/to trước status filter. Không tính totals/counts từ rows trang hiện tại. Detail cần ID/conversationId/customer snapshot/items/source snapshots/payment state/bank snapshot/delivery/evidence timestamps. Những fields này được bổ sung tại T10/T11 và định nghĩa chung trong ordersApi/types, không dùng `any` hoặc cast một shape mock để né type check.

TanStack Query keys bao gồm query đã normalize và tenant identity hiện tại. Khi đổi auth phải clear dữ liệu cũ. UI giữ AbortSignal khi có thể, reject response cũ theo query identity; không để request A thay dữ liệu B sau đổi filter/selection.

## 13. Tiêu chí nghiệm thu UI và truy vết

UI01–UI02 và UI03-A/B/C đã có evidence riêng; UI04–UI09 còn **chờ triển khai/kiểm chứng**. UI-AC-26–33 đã được đối chiếu trong [T06.5-D — tham chiếu sau cleanup](../CURRENT-STATE.md); chỉ các phần tương ứng theo evidence mới được coi là đạt.

| ID | Điều kiện quan sát được | Chủ sở hữu / evidence |
|---|---|---|
| UI-AC-01 | Logo/token/font/nav thống nhất, không menu ngoài phạm vi, không route giả | UI01: shell desktop/mobile |
| UI-AC-02 | 1440/1280/390px không tràn page, composer/tác vụ cuối luôn thao tác được | UI01/UI02/UI06: ba viewport |
| UI-AC-03 | Sale dùng nghiệp vụ; Admin/Sale cùng đọc AI cost/status và không sửa provider/budget; auth cache không lộ tenant cũ | UI01/UI03: hai roles + API auth tests; provider gate sửa theo quyết định mới |
| UI-AC-04 | Mode ai khóa input; phải bấm Tiếp quản và server xác nhận mới gửi | UI02: takeover screenshot + SQL/API regression |
| UI-AC-05 | Staff khác gửi được human; stale Agent/action không commit sau takeover | T05/UI02: concurrency + hai browser contexts |
| UI-AC-06 | Mode/draft A không ảnh hưởng B; 409 không mất draft hoặc tự gửi | UI02: switching/conflict E2E |
| UI-AC-07 | Incoming/optimistic/outbox reconnect không trùng bubble hoặc lùi revision | UI02: sent/reconnect screenshot |
| UI-AC-08 | Sent/failed/unknown/retry và processing đúng, không fake delivered/read | UI02: delivery matrix |
| UI-AC-09 | Memory/profile chỉ dữ liệu thật; không clinical tool/confidence/loyalty giả | UI02: empty + populated panel |
| UI-AC-10 | Text/QR cùng snapshot; mỗi phần có delivery; không sửa amount sau tạo | UI05: QR + order context |
| UI-AC-11 | Orders chỉ hai states; không approve/manual create/shipping/COD/VNPay | UI06: list/actions screenshot |
| UI-AC-12 | Search/status/date/page URL và counts đúng server, SĐT giữ số 0 | UI06: query + navigation E2E |
| UI-AC-13 | Detail giữ customer/price/source snapshot; back phục hồi query | UI06: detail/evidence screenshot |
| UI-AC-14 | Staff report bắt buộc source tin đúng đơn; duplicate không tăng count | UI06/T10: report modal + integration test |
| UI-AC-15 | Dashboard distinct order/amount, ranh ngày VN, cohort khác report events | UI06: deterministic SQL fixtures |
| UI-AC-16 | Một file/sáu formats/10MiB; đầy đủ thay cả nhóm; lỗi giữ active | UI04: upload/progress/error |
| UI-AC-17 | Active read-only; draft/compare/restore và conflict không ghi sai nhóm | UI04: diff/restore screenshots |
| UI-AC-18 | Learning có evidence, full-group .md preview và pending reasons; không score gate | UI07: suggestion/diff screenshot |
| UI-AC-19 | Learning settings/Run now/schedule bền, không double-run | UI07/T13: SQL + UI |
| UI-AC-20 | Excel đúng toàn bộ filter, hai sheets, text/formula safety | UI08/T14: download + workbook readback |
| UI-AC-21 | Sheets selection/filter rõ, upsert không trùng, lỗi không đổi đơn | UI08/T15: HTTP fake + SQL + progress |
| UI-AC-22 | Chuông/read/deep links và job status bền qua refresh/restart | UI01/UI08: notifications/job screenshot |
| UI-AC-23 | Loading/empty/error/offline/403/404/409 có hành vi rõ, không mock production | Mỗi UI task, tổng hợp UI09 |
| UI-AC-24 | Bàn phím/IME/focus/dialog/accessible names đủ; tiền không chỉ phân biệt bằng màu | UI02/UI06/UI09: keyboard checks |
| UI-AC-25 | Brand assets sản phẩm, UI spec và quyết định scope đủ để tiếp tục phiên mới | UI09 + tài liệu bàn giao |
| UI-AC-26 | Admin/Sale thấy Chi phí AI, USD; không controls/API sửa provider/đơn giá/cap hoặc Test/Reindex | T06.1/UI03: hai roles + API negative tests |
| UI-AC-27 | Filters URL/reload/Back/page và response race đúng; summary/chart không sum current page | T06.4/5: SQL fixture + E2E |
| UI-AC-28 | Known/estimated/unknown/legacy/reserved khác nhau; lịch sử giữ giá lúc gọi, không gán thiếu usage thành0 | T06.2/4/UI03: accounting fixture + screenshot |
| UI-AC-29 | Ngày báo cáo VN đúng; card cap LLM UTC tách khỏi tổng AI và khoảng lọc | T06.4/UI03: boundary fixture |
| UI-AC-30 | Conversation/job links đúng quyền, Back giữ query, nguồn mất quyền không lộ tenant khác | T06.4/5: source navigation tests |
| UI-AC-31 | Runtime status/keyConfigured/candidate/active/job thật; không key/suffix/hash/paid probe | T06.1/3/UI03: status và reindex failure screenshot |
| UI-AC-32 | Dashboard loading/empty/error/stale/mobile/chart text và keyboard đủ; chỉ table scroll ngang | UI03:1440/1280/390 và state screenshots |
| UI-AC-33 | Legacy cost redirect đúng; Refresh/event/cache/reconnect không tăng provider calls/ghi trùng usage; không request đọc dữ liệu định kỳ | T06/UI03: provider counter + E2E idle và WebSocket |

Evidence lưu `docs/.sdd/evidence/YYYY-MM-DD-UIxx.md`, ảnh `UIxx-<page>-<state>-<viewport>.png`; fixture phải là dữ liệu test, ảnh không chứa secret/PII khách thật. T04 có 347 tests là bằng chứng lịch sử T04, không phải kết quả test lại cho redesign.

## 14. Bàn giao và giới hạn phiên hiện tại

- UI01/UI02 và UI03-A/B/C có runtime read-only, SQL-active vector status, shared job/URL/WebSocket và failure giữ active cũ; UI03-C được nghiệm thu tại T06.5-D. UI01–UI04 đã ghi nhận đạt; UI05–UI09 còn mở.
- Implementation và SDD duy nhất ở `.worktrees/t01`, branch `feat/pharmachat-completion-t01`; root README điều hướng về đó. Giữ local changes; không mirror docs sang root. T10-A đã ghi nhận đóng, tiếp theo T10-B khi được yêu cầu; VietQR vẫn hoãn.
- Khởi động task từ UI plan và completion plan, giữ task business và UI status riêng. Làm UI dần theo dependency; chưa có backend thì task UI còn chờ, không đóng bằng mock.
- Live Meta/LLM/Sheets, migration dữ liệu người dùng và deployment cần cấu hình/ủy quyền tương ứng; không phải điều kiện để giữ được thiết kế hoặc triển khai UI với môi trường test tách biệt.
