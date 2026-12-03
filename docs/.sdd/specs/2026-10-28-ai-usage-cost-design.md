# PharmaChat — thống kê toàn bộ chi phí AI và cấu hình do dev quản lý

> Cleanup19/11/2026: xem [trạng thái và quy tắc kiểm chứng](../CURRENT-STATE.md). PASS/count cũ là lịch sử; tests/evidence/prototype cũ đã xóa. Các ca/lệnh kiểm thử trong plan là yêu cầu cần tạo lại khi triển khai. Vị trí lưu screenshot/log/evidence theo AGENTS hiện hành, ưu tiên thư mục ngoài repo thay các đường dẫn evidence lịch sử bên dưới.

**Tổ chức implementation29/10:** đã duyệt [bảng task theo phiên](../plans/2026-10-29-session-task-plan.md), mặc định một child task/phiên. T06 đã chia sáu child (đã đóng); T07–T16/UI04–UI09 có breakdown tương ứng. Spec này giữ hợp đồng nghiệp vụ/UI; trạng thái và task tiếp theo lấy từ bảng29/10, không từ lịch gộp cũ. Cập nhật tài liệu không hoàn thành thêm task implementation.

Ngày thiết kế: 2026-10-28. Hợp đồng giữ nguyên; trạng thái sau cleanup19/11/2026: T06/UI03 đã ghi nhận đóng. T10-A là child đóng gần nhất; T10-B tiếp theo khi được yêu cầu, VietQR deferred. Xem master ledger và CURRENT-STATE; kết quả cũ chưa được chạy lại sau cleanup.

**Parent:** [Completion design](2026-10-28-pharmachat-completion-design.md). **UI:** [UI spec](2026-10-28-pharmachat-ui-spec.md). **Tasks:** [T06/UI03 chi tiết — tham chiếu sau cleanup](2026-10-28-ai-usage-cost-design.md). **Entry point:** [SDD index](../README.md).

## 1. Quyết định đã chốt và thứ tự ưu tiên

Tài liệu này bổ sung dashboard chi phí và **thay thế** các yêu cầu trước đây cho Admin sửa/test LLM, Sale sửa embedding hoặc người dùng sửa ngân sách trên website. Những phần khác của pilot, T01–T05 và UI01–UI02 giữ evidence riêng.

| Nội dung | Quyết định người dùng đã xác nhận |
|---|---|
| Phạm vi | Toàn bộ chi phí LLM và embedding do PharmaChat thực sự gọi, chia riêng chức năng |
| Người xem | Admin và Sale cùng tenant đều xem, lọc và mở nguồn có quyền |
| Cấu hình | Không user nào, kể cả Admin, sửa ngân sách, LLM, embedding hoặc đơn giá trên website; chỉ dev quản lý bằng môi trường |
| Tiền tệ | Chỉ USD; không tỷ giá hoặc VNĐ trong dashboard này |
| Mức chi tiết | Tổng quan, biểu đồ, phân bổ và lịch sử từng lượt gọi |
| Liên kết | Lượt tư vấn mở hội thoại; xử lý tài liệu/reindex mở job khi có tham chiếu |
| API key | Có thể dùng chung LLM/embedding khi cùng provider/endpoint và key thực sự được phép gọi embedding; có key embedding riêng thì ưu tiên key riêng |
| Website | Chỉ đọc trạng thái cấu hình/generation/tiến trình; không Save/Test/Reindex hay chỉnh giá/hạn mức cho LLM/embedding |

Không tự nhập usage từ hoạt động bên ngoài PharmaChat dù dùng cùng API key. Chi phí là số tính từ usage và bảng giá đã cấu hình, **chưa đối soát với hóa đơn/provider billing**. Lượt dev kiểm tra qua công cụ của PharmaChat phải được ghi nhận; gọi curl bên ngoài không tự xuất hiện trong ledger.

## 2. Hiện trạng đã kiểm tra

- `CostMonitor.tsx` và `CostEndpoints.cs` hiện chỉ đọc tháng UTC hiện tại qua `GET /api/admin/costs/{tenantId}`; có spent/reserved/cap/remaining và policy staff.
- T02 có `llm_monthly_budgets`, `llm_budget_reservations`, `llm_usage_records`; decimal, reservation và settlement chống trùng. Không coi `charged_usd` dự phòng là hóa đơn thực tế.
- `llm_usage_records` chưa có provider/model/token/purpose/source refs. Không thể tạo biểu đồ theo model bằng dữ liệu chưa lưu.
- T06.1 đưa chat LLM/self-learning về resolver chung/canonical `Llm`; T06.2 thêm SQL ledger/pricing. T06.3 đã instrument embedding dưới cache, SQL-active generation/manifests và dev test/reindex; không dùng nhánh `OpenAI` cũ để điều khiển runtime. File map thực tế và giới hạn được ghi ở evidence T06.3 và hướng dẫn vận hành.
- `IEmbeddingProvider` nằm trong `OpenAiEmbeddingProvider.cs`, hiện trả vector, không trả usage. Cache embedding và retry trong KB cần được đưa vào quy trình ghi nhận.
- Entity/bảng LLM/embedding cũ không có nghĩa website settings đã hoàn chỉnh. Theo quyết định mới, chúng không còn là nguồn cấu hình runtime; không xóa dữ liệu lịch sử chỉ để đổi thiết kế.

## 3. Mặc định kỹ thuật để có thể triển khai

Các mặc định dưới đây là cách thực hiện thiết kế, không phải lựa chọn người dùng đã phát biểu riêng:

- Mở rộng SQL usage hiện có bằng ledger `ai_usage_attempts`; giữ bảng T02 cho kiểm soát ngân sách và compatibility.
- Giữ hạn mức **LLM theo tháng UTC** của T02. Tổng chi phí AI có cả embedding nhưng card hạn mức phải ghi `Phạm vi: LLM`, `Kỳ: UTC`; không lấy tổng AI làm numerator của hạn mức LLM. Không mở rộng hard cap sang embedding trong task dashboard này.
- Ngày báo cáo và giờ trên lịch sử dùng `Asia/Ho_Chi_Minh`; lưu UTC. UI chuyển ngày VN thành khoảng UTC `[from,to)`. Card ngân sách tháng hiện tại độc lập với khoảng lọc lịch sử.
- Mặc định kỳ 30 ngày gồm hôm nay; tối đa 366 ngày/query. Page size 25, chọn 25/50, server tối đa 100. Lịch sử sắp `started_at DESC, attempt_id DESC`.
- Refetch 30 giây khi trang hiển thị, refetch khi focus/reconnect, nút Làm mới; không dựng SignalR connection thứ hai hoặc phát token-stream để cập nhật chi phí.
- Số tiền/rate tính bằng decimal; DTO mới trả tiền dưới dạng chuỗi thập phân, không cộng tiền ở browser. Card 6 chữ số thập phân, chi tiết tới 8; số dương rất nhỏ hiện `< $0.000001`, không làm người xem hiểu là miễn phí.

## 4. Phân loại chi phí

| `purpose` ổn định | Nhãn | Nguồn có thể mở |
|---|---|---|
| `sales_chat` | Tư vấn bán hàng | Conversation; message/turn nếu có |
| `self_learning` | Đánh giá hội thoại / đề xuất tri thức | Job; conversation chỉ khi xác định được một nguồn phù hợp |
| `provider_test` | Kiểm tra cấu hình | Lượt kiểm tra do dev chạy trong công cụ hệ thống |
| `rag_query` | Embedding tìm kiếm | Conversation hoặc operation liên quan |
| `kb_processing` | Xử lý / phát hành / khôi phục tài liệu | Job và KB version |
| `embedding_reindex` | Tạo lại vector | Job và generation |

`kind = llm | embedding` độc lập với purpose: provider_test có thể gọi cả hai loại, nhưng mỗi actual call chỉ có một purpose. T07/T12 triển khai luồng mới phải sử dụng cùng bộ ghi usage, không tạo đường không được thống kê.

Một lượt Agent có thể tạo hai bản ghi: embedding câu hỏi và completion. Không cộng thêm một dòng tổng Agent vào tổng tiền. Chỉ đọc Qdrant hoặc phân tích tần suất không gọi provider thì không tạo lượt có phí.

## 5. Cấu hình bằng môi trường và bảo vệ khóa

### 5.1 Nguồn cấu hình thống nhất

Tạo resolver ở Infrastructure để API và Agent dùng cùng quy tắc, không tham chiếu API DbContext. Thứ tự: environment do dev cung cấp > cấu hình test rõ ràng; production không âm thầm dùng model/đơn giá từ nhánh `OpenAI` cũ khi `Llm` đã cấu hình. File appsettings chỉ chứa defaults không bí mật và fixtures phù hợp môi trường test.

| Biến .NET dự kiến | Ý nghĩa |
|---|---|
| `Llm__Provider`, `Llm__BaseUrl`, `Llm__Model`, `Llm__ApiKey` | Provider chat và credential |
| `Llm__MaxInputTokens`, `Llm__MaxOutputTokens` | Giới hạn request, dùng cho reservation |
| `Llm__InputCostPerToken`, `Llm__OutputCostPerToken` | USD/token; giữ đơn vị hiện có, không nhập USD/triệu token vào biến per-token |
| `Llm__CachedInputCostPerToken` | Tùy chọn, USD/cached input token; không âm và không lớn hơn giá input chuẩn. Alias `LLM_CACHED_INPUT_COST_PER_TOKEN`; canonical được ưu tiên. Thiếu rate khi có cached usage thì dùng giá chuẩn và gắn estimated |
| `Embedding__Provider`, `Embedding__BaseUrl`, `Embedding__Model`, `Embedding__Dimension`, `Embedding__ApiKey` | Profile embedding ban đầu; key có thể dùng chung theo mục 5.2 |
| `Embedding__InputCostPerToken` | USD/input token; không tính phí output vector như completion tokens |
| `Embedding__Profiles__<profileId>__<field>` | Profile bổ sung do dev cung cấp trong giai đoạn chuyển model; fields giống provider/baseUrl/model/dimension/apiKey/inputCostPerToken |
| `Embedding__CandidateProfileId` | Profile mới chờ kiểm tra/reindex; không phải active pointer |
| `CostTracker__MonthlyCapUsd`, `CostTracker__TenantCaps__<tenantId>`, `CostTracker__AlertThreshold` | Giữ ý nghĩa T02: hạn mức USD, tenant override, ngưỡng cảnh báo |

Profile ban đầu ánh xạ từ `Embedding__*` để tránh bắt dev khai báo hai bộ khi chỉ dùng một model. Khi chuyển generation, phải giữ cả profile cũ và mới ở API/Agent cho đến khi không còn reader/job cần profile cũ. Thiếu profile active thì retrieval unavailable; không lấy model mới truy vấn vector cũ.

Validate provider/model không trống, HTTPS ở môi trường thật, dimension nguyên dương, giá không âm và giới hạn token hợp lệ. HTTP chỉ cho fake/local test rõ ràng. Base URL không chứa userinfo, query credential hoặc fragment. Thiếu giá không tự biến thành giá 0; không gửi paid request thiếu cấu hình cần thiết. LLM vẫn phải tính được `MaximumRequestUsd > 0` như gate T02.

Thay môi trường cần restart/recreate đúng API/Agent/worker. Không yêu cầu hot reload env. Mỗi external attempt chụp config/pricing snapshot không bí mật và dùng snapshot đó xuyên suốt.

Dev thay cap phải triển khai cùng cấu hình cho API/Agent trước nhận traffic. Khi startup, reconcile cap tháng UTC hiện tại từ env cho tenant, giữ nguyên spent/reserved và các tháng cũ; không đợi phát sinh paid call mới cập nhật nhãn cap. Hạ cap dưới spent+reserved thì remaining0 và chặn reservation mới theo T02, không sửa lại chi phí hoặc hủy settlement của request đã dispatch. Không user API nào được truyền cap.

### 5.2 Dùng chung API key

1. Embedding key riêng có giá trị: dùng key đó.
2. Nếu không có, chỉ dùng LLM key khi provider ID và endpoint chuẩn hóa trùng nhau. Endpoint chuẩn hóa xét scheme/host/port/base path, bỏ trailing slash; không chỉ so tên provider.
3. Nếu dev để trống embedding endpoint thì chỉ được kế thừa endpoint LLM theo cùng cấu hình dùng chung; không lấy key LLM gửi sang endpoint khác. Provider không hỗ trợ embedding phải trả lỗi cấu hình có thể hiểu được.
4. Key dùng chung không đồng nghĩa dùng chung model. Test thật do dev chạy mới chứng minh key/model/endpoint hỗ trợ embedding.
5. DTO chỉ có `keyConfigured`, `credentialSource = dedicated | llm_shared | missing`; không trả giá trị, độ dài, suffix/hash khóa hoặc endpoint chứa credential.

Agent internal auth key độc lập, không tái sử dụng LLM key. Provider keys chỉ ở môi trường runtime, không ghi vào SQL config, job payload, usage, logs hoặc ảnh. Data Protection/key ring vẫn áp dụng cho các secret nghiệp vụ SQL khác như Meta/Sheets khi cần; không thêm luồng SQL mã hóa provider key trái quyết định mới.

### 5.3 Hoạt động do dev thực hiện

Thêm command mode vào API executable, dùng DI chung trước `app.Run`, không mở endpoint quản trị cho user:

```powershell
# Command contract dự kiến, chưa tồn tại; credentials lấy từ môi trường, không nằm trong args.
dotnet run --project src/api/PharmaChat.Api -- ai-provider-test --tenant-id <test-tenant-id> --target llm
dotnet run --project src/api/PharmaChat.Api -- ai-provider-test --tenant-id <test-tenant-id> --target embedding --host both
dotnet run --project src/api/PharmaChat.Api -- ai-reindex --tenant-id <test-tenant-id> --candidate-profile <profile-id>
```

Command test phải rõ ràng mới gọi provider, tạo usage `provider_test` và dùng budget LLM khi applicable. `--host api|agent|both` mặc định api; host agent qua gRPC nội bộ được bảo vệ bằng Agent API key, không JWT user hoặc HTTP settings. Mỗi host test actual riêng có usage riêng. Dev kiểm cả hai host với candidate trước chuyển generation; config fingerprint giống nhau chưa chứng minh hai host có cùng credential hợp lệ. Command reindex enqueue SQL job T03 với dedupe key tenant/generation/source snapshot; không tự reindex chỉ vì mở trang. Chỉ dùng dữ liệu test được phép khi kiểm tra. Command không nhận API key trên command line và không in raw response.

## 6. Ledger từng actual attempt

### 6.1 Schema đề xuất

Migration mới `0008_ai_usage.sql` tạo bảng `ai_usage_attempts`; không sửa migration T02 đã được áp dụng.

| Fields | Ràng buộc / ý nghĩa |
|---|---|
| `tenant_id`, `attempt_id` | Khóa chính ghép; ID nội bộ sinh một lần trước mỗi actual dispatch |
| `logical_operation_id`, `attempt_number` | Nhóm các lần retry; attempt mới là lượt gọi mới, number không dùng làm khóa trùng duy nhất |
| `kind`, `purpose`, `origin` | Enum ở trên; origin `runtime | legacy` |
| `provider`, `model`, `runtime_host`, `config_revision`, `pricing_revision`, `embedding_generation_id` | Snapshot không chứa secret; host api/agent hoặc null với legacy, generation nullable cho LLM |
| `conversation_id`, `message_id`, `job_id`, `kb_version_id` | Nullable, phải xác minh quyền/ownership trước ghi và trước trả deep link |
| `budget_request_id`, `budget_maximum_usd` | Nullable, nối reservation T02; mỗi runtime attempt LLM dùng một reservation riêng, retry actual mới không dùng lại reservation đã settle |
| `started_at`, `dispatch_started_at`, `completed_at`, `updated_at` | UTC; thời gian báo cáo dùng started_at, legacy dùng recorded_at |
| `outcome`, `cost_quality` | Outcome `started | succeeded | failed | unknown`; quality `pending | usage_priced | estimated | unknown | legacy` |
| `input_tokens`, `output_tokens`, `cached_input_tokens` | Nullable bigint không âm; cached là phần con của input, không cộng lần hai |
| `input_rate_usd`, `output_rate_usd`, `cached_input_rate_usd` | Decimal snapshot USD/token; cached rate nullable |
| `calculated_usd`, `error_code`, `provider_request_id`, `legacy_request_id`, `legacy_is_estimated` | Cost nullable; legacy flag giữ is_estimated cũ; error code allowlist; request ID giới hạn độ dài, không có payload provider |
| `start_hash`, `completion_hash` | SHA-256 metadata đã chuẩn hóa để phát hiện ghi lặp cùng dữ liệu hoặc conflict; không hash prompt, transcript hoặc credential |

Money `decimal(28,12)`, rates `decimal(28,16)`; T02 budget vẫn `decimal(18,8)`, làm tròn bảo thủ đúng một lần khi chuyển sang budget. Index tenant/time/attempt ID và tenant/purpose/model/time. Unique filtered indexes `(tenant_id, legacy_request_id)` và `(tenant_id, budget_request_id)` khi ID có giá trị; không FK cascade xóa usage khi xóa conversation/job. Khi nguồn không còn truy cập, link không render, usage vẫn còn.

Không lưu prompt, transcript, câu trả lời, tên/điện thoại/địa chỉ khách hoặc raw exception trong ledger. Outcome provider không đồng nghĩa delivery Meta; AI result bị suppress sau takeover vẫn có usage nếu đã gọi model.

### 6.2 Vòng đời và idempotency

```text
validate context/config -> SQL transaction: reserve nếu LLM + persist started attempt
-> mark dispatch started -> actual external call
-> persist result + settle budget phù hợp trong cùng SQL transaction
```

- `TryBeginAsync` reserve và insert attempt trong cùng transaction; thiếu budget trả false và không dispatch. SQL insert lỗi rollback cả reserve, không giữ ngân sách cho việc chưa bắt đầu. Không bắt đầu external call khi chưa lưu được attempt/reservation cần thiết.
- Persisted dispatch_started_at còn null chứng minh chưa dispatch theo protocol: có thể fail/cancel preflight và giải phóng reservation, không tính là actual provider call. MarkDispatch là single-use: ghi timestamp và outcome/quality unknown trước callback. Sau marker, crash/timeout phải xử lý unknown dù chưa chứng minh provider nhận request; không cho preflight_cancelled giải phóng reservation khi marker đã lưu, kể cả caller nhận lỗi SQL chưa biết commit thành công.
- Completion cùng attempt và cùng dữ liệu lặp lại là no-op; input khác cho attempt đã hoàn tất là conflict có audit lỗi nội bộ, không cộng thêm tiền.
- Retry gửi request mới sinh attempt ID mới, dùng cùng logical operation. Tắt SDK auto-retry không được quan sát, hoặc instrument được từng physical retry trước khi bật; không vừa retry SDK vừa retry worker mà bỏ sót chi phí.
- Crash/timeout sau khi có thể đã dispatch: outcome unknown, giữ reservation theo T02. Không gán cost 0 hoặc hoàn tiền ngân sách khi chưa có bằng chứng. Khôi phục không tự gọi lại provider chỉ để lấy số token.
- Completion dùng usage đầy đủ nhưng lỗi nghiệp vụ downstream vẫn ghi chi phí provider. Nếu persist completion lỗi, retry ghi nhận với cùng attempt, không gọi lại model để sửa lỗi SQL.
- `AiUsageCall` dùng chung cho SDK chat và HTTP self-learning: completion có token độc lập giới hạn5s mỗi lần, tối đa3 lần với lỗi SQL; không dùng request đã cancel để bỏ mất usage vừa nhận. Cảnh báo spent+reserved theo AlertThreshold vẫn ghi sau transaction commit, không cảnh báo lặp khi completion idempotent.
- Cache nội bộ hit không tạo actual attempt; đặt recorder ở phía gọi provider bên trong cache. Cache key phải gồm tenant và embedding generation/profile để không chia sẻ sai dữ liệu hoặc quy chi phí sang tenant khác.

### 6.3 Tính phí và chất lượng dữ liệu

```text
LLM = uncached_input * input_rate + cached_input * cached_rate + output * output_rate
Embedding = input_tokens * embedding_input_rate
```

Chỉ dùng cached rate nếu provider cung cấp cached token count và dev cấu hình rate tương ứng. Nếu không, dùng giá input chuẩn và gắn estimated khi thông tin discount chưa đủ. Không tính reasoning/cached token là phần cộng thêm nếu đã nằm trong tổng usage provider.

`usage_priced` = usage provider đầy đủ + rates snapshot hợp lệ; đây vẫn là giá hệ thống tính. `estimated` = có quy tắc ước tính/rate chưa phản ánh đủ chiết khấu, hiển thị riêng. `unknown` = chưa đủ căn cứ tính; cost null, không phải 0. Known rejected-before-dispatch không được tính thành external call. Ngân sách dự phòng charged của T02 không được đưa vào calculated_usd như tiền provider đã tính.

### 6.4 Dữ liệu cũ

Backfill từng `llm_usage_records` chưa được đại diện bởi legacy_request_id hoặc runtime budget_request_id thành một row origin legacy, legacy_request_id unique, started_at = recorded_at. Dùng reported_usd làm số cũ đã ghi nhận; is_estimated giữ trong legacy_is_estimated. Không dùng charged_usd dự phòng làm giá thực. Model/provider/purpose/token không suy đoán; nhóm `legacy` tách riêng, không gán cho sales_chat. Khi reported_usd=0 nhưng is_estimated=1 và không có usage, cost để null. Legacy không đi vào số lượt actual call mới hoặc average per-call; hiển thị số legacy rows và phần tiền legacy riêng. Không backfill ngược chi phí embedding lịch sử chưa được lưu.

## 7. Hợp đồng đọc dữ liệu

### 7.1 Runtime status — staff read-only

`GET /api/settings/ai-runtime`: provider/model, profile/dimension, configured/active/candidate revision, keyConfigured/credentialSource, pricing public, status `ready | incomplete | unavailable`, generation/job ID và thông báo đã làm sạch. Ready chỉ nói đủ cấu hình, không chứng minh key/provider live. `lastProviderTestStatus`/`lastProviderTestAt` lấy từ provider_test cùng config revision hoặc not_tested; đó là lịch sử test, không bảo đảm key hiện tại giống key đã test. Dev kiểm lại sau rotation/restart. API lấy metadata Agent qua gRPC read-only để phân biệt API config và Agent thực tế; Agent mất kết nối không giả vờ hai host đồng bộ.

Không có route user ghi cấu hình, test provider, enqueue reindex hoặc cập nhật ledger. Các URL write trước đây chưa triển khai không được mount; request PUT/PATCH/POST vào chúng bị 404/405 với cả Admin/Sale và không có side effect.

### 7.2 Dashboard

`GET /api/ai-usage/report?from=<UTC>&to=<UTC>&provider=<id>&model=<id>&purpose=<enum>&kind=<enum>&outcome=<enum>&costQuality=<enum>&page=1&pageSize=25`

- Policy staff; tenant lấy từ JWT, không nhận tenant query làm authority. Invalid enum/date/page trả400, unauthenticated401.
- Tất cả filters optional trừ from/to do UI luôn gửi sau normalize. Legacy chỉ xuất hiện ở All hoặc purpose legacy; backend chấp nhận giá trị báo cáo legacy nhưng không cho runtime ghi purpose legacy.
- Provider/model filter options từ dữ liệu tenant và cấu hình public, không gọi provider để nạp dropdown.
- SQL materialize filtered rows một lần cho report, sau đó tính summary/chart/breakdown/page từ cùng tập; không sum items trang hiện tại, không fan-out N query theo mỗi row. Monthly budget lấy riêng với nhãn kỳ/phạm vi.

```json
{
  "currency": "USD",
  "timezone": "Asia/Ho_Chi_Minh",
  "asOf": "<UTC timestamp>",
  "summary": {
    "knownUsd": "0.120000000000", "estimatedUsd": "0.010000000000",
    "legacyUsd": "0.020000000000", "totalRecordedUsd": "0.150000000000",
    "externalCallCount": 12, "pricedCallCount": 10, "unknownCostCount": 2,
    "pendingCallCount": 0, "legacyRowCount": 1, "legacyUnknownCostCount": 0,
    "inputTokens": 1000, "outputTokens": 100,
    "unknownTokenCallCount": 2, "averagePricedCallUsd": "0.013000000000"
  },
  "series": [{"date": "2026-10-28", "knownUsd": "0.12", "estimatedUsd": "0.01", "legacyUsd": "0.02", "unknownCostCount": 2}],
  "byPurpose": [], "byModel": [],
  "filterOptions": {"providers": [], "models": [], "purposes": []},
  "budget": {"scope": "llm", "monthUtc": "2026-10", "spentUsd": "0.13", "reservedUsd": "0.03", "capUsd": "200", "remainingUsd": "199.84"},
  "items": [], "total": 13, "page": 1, "pageSize": 25
}
```

Ví dụ là fixture minh họa, không phải dữ liệu chạy thật. `totalRecordedUsd = known + estimated + legacy`; không gồm reservation/unknown. `averagePricedCallUsd = (known + estimated) / pricedCallCount`, legacy không nằm trong mẫu số/tử số average. Provider-call count gồm runtime đã dispatch, kể cả failed/unknown; không suy từ số tin chat hoặc số job. Token totals cộng phần được ghi nhận, kèm unknownTokenCallCount; thiếu usage không âm thầm biến thành đủ token.

Không có priced runtime calls thì averagePricedCallUsd=null và UI hiện `—`; không chia0 hoặc dùng legacy thay mẫu số. Report rỗng có counts0/total0, không có nghĩa những rows unknown đang tồn tại là miễn phí.

`unknownCostCount` là runtime đã dispatch và kết thúc failed/unknown nhưng chưa tính được tiền; `pendingCallCount` là runtime đang dispatch chưa có kết quả; legacy thiếu tiền có legacyUnknownCostCount riêng. Legacy dùng legacy_is_estimated để hiển thị thêm nhãn ước tính. Breakdown rows có `{key,label,knownUsd,estimatedUsd,legacyUsd,externalCallCount,unknownCostCount}`; model key gồm provider+model. FilterOptions có provider IDs/labels, model IDs kèm provider và purpose enum/labels, lấy trong tenant từ dữ liệu trong kỳ + cấu hình public, không giới hạn bởi page hoặc selected provider/model.

Mỗi item gồm metadata tại mục 6, nhãn chất lượng, sanitized error code và `sourceLinks` đã kiểm tra quyền. Job link `/settings?tab=embedding&jobId=<id>` cho reindex; các job khác mở JobProgress chung tại `/ai-costs?jobId=<id>`; conversation link `/?conversationId=<id>`. Nguồn khác tenant không trả link hoặc ID chi tiết.

Giữ endpoint legacy `GET /api/admin/costs/{tenantId}` và DTO số hiện có cho T02/callers cũ; không đổi ý nghĩa costUsd thành tổng AI. UI cũ `/admin?tab=cost` chuyển tới `/ai-costs` bằng router replace khi route mới thật sự được mount.

## 8. Đặc tả UI03 mở rộng

### 8.1 Route và bộ lọc

`/ai-costs`: tên Chi phí AI, Admin/Sale đều thấy. `/dashboard` tiếp tục là thống kê đơn, không gộp số đơn và chi phí AI.

URL chứa `fromDate`, `toDate` dạng ngày VN bao gồm hai đầu, provider/model/purpose/kind/outcome/costQuality/page/pageSize; API dùng to exclusive sau chuyển ngày kết thúc +1. Preset Today/7 ngày/30 ngày/Tháng này/Tùy chọn. Unknown filter bị normalize hoặc400 có nhãn rõ, không crash. Đổi filter reset page1; Back/reload giữ bộ lọc; response cũ không ghi đè query mới.

### 8.2 Các vùng và hành vi

| Vùng | Nội dung / hành vi |
|---|---|
| Header | Chi phí AI, khoảng thời gian, cập nhật lúc, Làm mới; mô tả ngắn chi phí theo usage/bảng giá, chưa đối soát billing |
| Cards | Tổng USD (tách known/estimated/legacy), lượt actual provider, input/output tokens kèm thiếu usage, trung bình lượt có giá |
| Monthly budget | Scope LLM/tháng UTC, spent/reserved/cap/remaining từ T02; không bị đổi kỳ bởi bộ lọc 7 ngày hoặc nhầm tổng AI là spent của cap |
| Trend | Series theo ngày VN, ngày rỗng là0 khi không có attempt, unknown có chỉ báo; bảng text thay thế cho biểu đồ |
| Breakdown | Theo sáu chức năng + legacy và theo provider/model; số tiền/nhãn bằng text, không chỉ dựa màu |
| History | Thời gian, purpose/kind, provider/model, tokens, USD, outcome, quality, nguồn; page25/50 và tổng records |
| Row details | Mở rộng ngay trong row: attempt/operation ID, rates snapshot, estimated/unknown reason; không thêm prompt hoặc raw response |
| Source | Link conversation/job khi có quyền; mở nguồn rồi Back giữ query; job hiển thị phase/count/attempt/error thật |

Không có nút đổi giá, model, key, cap, Test provider hoặc Reindex. Nút Làm mới chỉ GET số liệu. Không phát triển Excel/Sheets cho chi phí trong task này; export đơn thuộc T14/T15.

### 8.3 Runtime/embedding status

`/settings?tab=llm|embedding` là màn read-only cho cả Admin/Sale: provider/model, trạng thái keyConfigured, đơn giá, config revision; embedding thêm dimension/active/candidate/generation/job. Không render input credential. Nếu chưa configured hoặc Agent chưa sẵn sàng, hiện thông tin cho người vận hành liên hệ dev; không gọi paid probe khi mở trang.

JobProgress dùng `GET /api/jobs/{id}` T03 khi mở, có sự kiện `JobChanged` qua WebSocket, focus/reconnect hoặc người dùng cập nhật. **Không polling trình duyệt** theo quyết định29/10; notifications và chi phí cũng không tự đọc theo chu kỳ. Refresh/restart tải lại từ jobId có quyền. Unknown/unauthorized tab normalize tới tab hợp lệ; các tab ngân hàng/learning/Sheets vẫn theo task của chúng, không đổi quyền vì quyết định provider read-only.

### 8.4 Trạng thái và responsive

- Loading skeleton không gắn số0; empty ghi chưa có dữ liệu trong kỳ; request lỗi có Retry, không dùng số liệu demo.
- Background refetch lỗi vẫn giữ snapshot gần nhất, gắn stale/updatedAt; offline không hiển thị số cũ như vừa cập nhật.
- 401 theo auth flow; 403/404 source hiển thị không còn truy cập được, không tiết lộ tenant khác.
- 1440/1280/390px: cards xuống dòng; table scroll trong vùng, không tràn toàn trang. Controls có label, focus rõ, keyboard/IME hoạt động; biểu đồ có text alternative.

## 9. Embedding generation dưới cấu hình môi trường

SQL lưu active profile/generation, manifest, checksum và job; **không lưu credential để làm nguồn cấu hình provider**. Generation fingerprint gồm provider/endpoint/model/dimension/preprocessing version, không gồm key hoặc đơn giá. Đổi key/giá không tự reindex; đổi model/dimension không tự active.

Bootstrap dữ liệu cũ chưa có generation/metadata đáng tin: nếu có active versions nhưng chưa có generation đã kiểm chứng thì retrieval unavailable, không giả no_hits hoặc tìm vector cũ không filter. Dev phải chạy reindex khởi tạo trên môi trường kiểm soát; tài liệu triển khai phải nêu khoảng chưa sẵn sàng đó. Không suy đoán model/dimension lịch sử. Startup/GET status không tự chạy paid probe để bootstrap.

```text
dev cấp profiles active + candidate cho API/Agent và restart có kiểm soát
-> dev command kiểm tra candidate, enqueue reindex job
-> worker embed mọi SQL-active version vào collection mới
-> kiểm count/checksum + host capability/config fingerprint
-> SQL CAS expected active/config/manifests
-> query mới dùng generation mới; reader cũ dùng snapshot/profile cũ tới khi kết thúc
```

Candidate không có đủ trên một host hoặc active version thay đổi giữa job: không switch, giữ active cũ và thông báo. Chỉ cleanup vector/profile cũ sau khi reader/job cũ không còn cần. Cache theo tenant/generation. Qdrant filter tenant/module/SQL-active version/generation và hậu kiểm vẫn bắt buộc như completion design.

## 10. Tiêu chí nghiệm thu và truy vết

| ID | Điều kiện phải chứng minh | Task |
|---|---|---|
| AI-01 | Sáu purpose ghi nhận riêng; một provider attempt không bị cộng như tổng Agent thêm lần nữa | T06.2–3 |
| AI-02 | Admin/Sale đều GET; cả hai không ghi config/budget/test/reindex qua HTTP | T06.1/UI03 |
| AI-03 | API/Agent/self-learning dùng cùng resolver/rates; restart áp dụng env; status không giả đồng bộ | T06.1 |
| AI-04 | Shared key chỉ cùng provider+endpoint; dedicated ưu tiên; khác endpoint không nhận key LLM | T06.1 |
| AI-05 | Rate/model snapshot giữ nguyên lịch sử khi env đổi; USD decimal đúng rounding | T06.2 |
| AI-06 | Begin/complete bền; double-complete không double-spend; retry actual mới là attempt mới | T06.2–3 |
| AI-07 | Timeout/crash unknown không thành miễn phí; reservation giữ theo T02; SQL retry không gọi lại provider | T06.2 |
| AI-08 | Cache hit/stampede không nhân usage; tenant/generation cache khác nhau | T06.3 |
| AI-09 | Embedding usage lấy từ phản hồi, dimension đúng, output không tính token vector | T06.3 |
| AI-10 | SQL active-only và generation switch lỗi giữ bản cũ, không trộn profile mới/vector cũ | T06.3 |
| AI-11 | Summary/chart/breakdown đúng toàn tập filters, không chỉ trang hiện tại | T06.4 |
| AI-12 | Boundary ngày VN và cap UTC hiển thị đúng; cap scope LLM không lẫn total AI | T06.4/UI03 |
| AI-13 | Legacy backfill idempotent, không bịa model/token, không cộng charged dự phòng như invoice | T06.2/4 |
| AI-14 | Source links đúng tenant; xóa/khóa nguồn không làm mất ledger hoặc lộ dữ liệu | T06.4/UI03 |
| AI-15 | Không secret/PII/raw response trong ledger/status/log/screenshot; GET không gọi paid probe | T06.1–5 |
| AI-16 | Bộ lọc/reload/Back/race, Admin/Sale và ba viewport có screenshot Playwright | T06.5/UI03 |
| AI-17 | Dev test tạo provider_test; dev reindex có durable job/progress; user không enqueue được | T06.3/UI03 |
| AI-18 | Takeover suppress/send retry không xóa hoặc nhân cost đã phát sinh; không tạo model call chỉ để vẽ dashboard | T06.2/5 |

Tham chiếu UI-AC-26–33 trong UI spec. Không đóng T06/UI03 bằng việc viết tài liệu, tests fake hoặc ảnh prototype. Evidence triển khai sau phải ghi rõ SQL/Qdrant thật, provider fake/live, counts/exit codes, screenshots và giới hạn billing chưa đối soát.
