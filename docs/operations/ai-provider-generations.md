# Vận hành provider và generation RAG

> Cleanup19/11/2026: xem [trạng thái và quy tắc kiểm chứng](../.sdd/CURRENT-STATE.md). PASS/count cũ là lịch sử; tests/evidence/prototype cũ đã xóa. Các ca/lệnh kiểm thử trong plan là yêu cầu cần tạo lại khi triển khai. Vị trí lưu screenshot/log/evidence theo AGENTS hiện hành, ưu tiên thư mục ngoài repo thay các đường dẫn evidence lịch sử bên dưới.

## Quyền và dữ liệu

- Admin/Sale chỉ xem `/settings?tab=embedding` và job theo tenant. Website không có lệnh đổi provider, chạy thử hoặc reindex.
- Dev cấp cấu hình cho **cả API và Agent**, rồi khởi động lại có kiểm soát. Cấu hình SQL chỉ chứa danh tính generation, manifest/checksum và kết quả kiểm tra; không lưu API key.
- Giữ profile cũ khi cấp profile mới. Không đổi model/dimension của `initial` trong khi generation đang phục vụ còn dùng profile đó. Đổi key hoặc giá trong cùng profile không làm đổi danh tính vector.
- Generation fingerprint gồm provider, endpoint đã chuẩn hóa, model, dimension và `paragraph-1000-v1`; không gồm key/đơn giá. Thay thuật toán chia đoạn cần đổi phiên bản preprocessing.

## Cấu hình profile

Profile gốc vẫn đọc `Embedding__Provider`, `Embedding__BaseUrl`, `Embedding__ApiKey`, `Embedding__Model`, `Embedding__Dimension`, `Embedding__InputCostPerToken`.

Ví dụ tên biến cho profile mới `next` ở **hai host**:

```text
Embedding__CandidateProfileId=next
Embedding__Profiles__next__Provider=<provider>
Embedding__Profiles__next__BaseUrl=<endpoint>
Embedding__Profiles__next__Model=<model>
Embedding__Profiles__next__Dimension=<positive integer>
Embedding__Profiles__next__InputCostPerToken=<USD per input token>
Embedding__Profiles__next__ApiKey=<dedicated key, or empty for permitted shared LLM key>
```

API và Agent phải có cùng profile/fingerprint. Với Docker Compose, thêm các biến `Embedding__Profiles__next__...` và `Embedding__CandidateProfileId` vào environment của cả `pharmachat-api` và `pharmachat-agent` bằng override riêng của môi trường; file Compose gốc chỉ khai báo profile `initial`. Không commit file override chứa khóa. Không in `docker compose config` khi đầu ra có secrets.

Khóa chung chỉ áp dụng khi provider/endpoint trùng với LLM. API dùng `AgentService__ApiKey`, Agent dùng `Agent__ApiKey` cùng một giá trị; RPC `TestProvider` từ chối nếu thiếu khóa. Không gửi khóa trong payload RPC/job.

## Lệnh dev

Chạy từ checkout triển khai, với môi trường đúng tenant/database/provider. SQL migrations phải được áp dụng trước; command không tự migrate/seed, không chạy web host và không tự gọi provider khi khởi động thông thường.

```powershell
dotnet run --project src/api/PharmaChat.Api -- ai-provider-test --tenant-id <tenant-guid> --target embedding --host both --candidate-profile next
dotnet run --project src/api/PharmaChat.Api -- ai-provider-test --tenant-id <tenant-guid> --target llm --host both
dotnet run --project src/api/PharmaChat.Api -- ai-reindex --tenant-id <tenant-guid> --candidate-profile next
```

`--host` mặc định `api`; hỗ trợ `api|agent|both`. `--target` hỗ trợ `llm|embedding` (mặc định embedding). Kiểm tra embedding không dùng cache; mỗi host ghi actual attempt với purpose `provider_test`. Kiểm tra LLM chịu budget/reservation như lượt gọi thường. Lệnh không chứng minh đối soát hóa đơn provider.

`ai-reindex` chỉ enqueue SQL job và in `jobId/status`. Website mở `/settings?tab=embedding&jobId=<job-guid>`. Dedupe theo tenant/profile/fingerprint/expected active/source hash. Nếu job đã thất bại, sau khi dev sửa nguyên nhân có thể tạo lượt mới có kiểm soát:

```powershell
dotnet run --project src/api/PharmaChat.Api -- ai-reindex --tenant-id <tenant-guid> --candidate-profile next --retry-failed <failed-job-guid>
```

Tham số cuối phải trỏ đến job reindex thất bại của cùng tenant. Không chỉnh trạng thái SQL hoặc gửi lại job mù. Lệnh dev không có HTTP route công khai.

## Bootstrap và chuyển generation

1. Migration `0008_provider_generations.sql` chạy sau `0008_ai_usage.sql`, backfill active version deployed mới nhất của từng module và archive bản deployed thừa. SQL kiểm tra ownership của active pointer. Không đánh vector legacy là đã xác minh.
2. Với dữ liệu cũ, có active versions nhưng chưa có generation: truy xuất trả `unavailable`; Agent dùng lời chờ của Huyền và chuyển thông báo cho nhân viên theo luồng hiện hành. Không tìm legacy vectors, không fallback text/keyword. Đây là khoảng chưa sẵn sàng cần tính khi triển khai. Dev reindex `initial` để bootstrap.
3. Worker kiểm tra profile cũ/mới ở hai host, thực sự probe candidate tại API/Agent, embed các SQL-active versions vào collection riêng theo job/fence. Mọi embedding có context tenant/purpose/source và usage thực; output embedding luôn 0 token.
4. Worker xác minh dimension collection, số point, point IDs, tenant/version/generation/module/chunk/checksum. SQL transaction cuối so sánh active generation, source hash, fence và lease rồi mới ghi manifests + active pointer.
5. Lỗi/mất lease/nguồn thay đổi/conflict: không chuyển pointer. Có thể còn collection chưa active; chưa tự xóa. Collection cũ được giữ cho reader đã chụp snapshot cũ.
6. Nếu dừng sau transaction activation: generation lưu `operation_id`; replay không gọi provider. Claim lane `other` hoàn tất job đã áp dụng sau khi lease hết, kể cả attempt cuối, và tạo notification/audit qua cơ chế T03.

## Phát hành một nhóm — T07-D

Migration nối tiếp `0015_kb_publish_operations.sql` bổ sung operation snapshot và khóa draft. Chỉ áp dụng vào database được phép trong đợt triển khai; kiểm thử T07-D dùng database/container riêng.

- `POST /api/kb/versions/{id}/deploy` nhận `{requestId, expectedActiveVersionId, expectedChecksum}`. Lấy checksum từ version detail và active ID từ module detail, xem toàn bộ nội dung trước khi xác nhận thay nhóm. `expectedActiveVersionId` là `null` khi nhóm chưa phát hành.
- HTTP **202** trả `{operationId, jobId, versionId}` chỉ xác nhận enqueue. Theo dõi `/api/jobs/{jobId}` qua shared JobProgress; `activeVersionId` từ SQL mới là bản đang dùng. Không gọi paid probe trong request enqueue.
- Operation chụp tenant/module/version, toàn bộ Markdown/checksum, expected active, generation/profile revision, actor và request ID. Retry cùng request/snapshot trả cùng operation; request ID dùng với input khác trả409. Draft bị khóa khi job chưa kết thúc; bản từng phát hành luôn bất biến.
- Worker dùng `BuildAsync` và recorder purpose `kb_processing`, có operation/job/version/generation/attempt. Kiểm collection dimension, số point **của đúng tenant/generation/version**, deterministic IDs và từng metadata/hash/snippet trước activation. Không đếm toàn collection đang dùng chung.
- SQL transaction kiểm expected active/content/generation/config và lease fence, rồi ghi active pointer, archive bản cũ, manifest, audit `kb.published` và applied marker cùng transaction. Replay operation đã applied không embed lại. Job completion/notification/SignalR chỉ theo SQL đã commit.
- Conflict hoặc profile/generation không tương thích giữ active cũ; version báo `publishState=needs_review`. Job lưu mã ổn định như `publish_conflict`, `publish_profile_unavailable`, `publish_verification_failed`; không lưu raw provider body. Đóng xác nhận, làm mới và xem lại trước khi tạo request mới. Terminal failure mở khóa draft chưa từng phát hành; input operation cũ vẫn bất biến.
- Trước build, chỉ thay staged points của target chưa từng publish sau khi kiểm live fence/lease và eligibility; scoped delete chờ Qdrant `wait=true`. Draft sửa ngắn hơn sau lỗi không bị point cũ làm sai count. Applied marker luôn ưu tiên succeeded nếu completion/failure bị lỗi sau activation, kể cả last attempt; không báo failure cho bản đã commit.
- Giữ vectors/history cũ. Restore, compatibility adapter cho rollback và crash cleanup đầy đủ thuộc **T07-E**; endpoint rollback hiện từ chối, UI không cung cấp thao tác này. Không tự xóa collection hoặc đánh T07/UI04 hoàn thành tại T07-D.

## Quan sát

Job hiển thị giai đoạn, completed/total, attempts, lần thử tiếp theo và lỗi ổn định. **Không polling trình duyệt**: claim/progress/retry/terminal commit SQL rồi phát `JobChanged {jobId}` tới tenant sở hữu trên SignalR WebSocket; trang đọc lại đúng job theo event. Nút cập nhật, focus/reconnect và mở trang đọc snapshot SQL; URL giữ job qua refresh. Notification dùng NotificationsChanged, Inbox dùng ChatChanged; không fallback Long Polling. Kết quả kiểm tra thành công hiển thị thời điểm/host/target, không cam kết key vẫn hợp lệ ở thời điểm hiện tại.

Các lỗi generation được lưu theo allowlist: `generation_profile_unavailable`, `generation_source_changed`, `generation_verification_failed`, `generation_activation_conflict`, `usage_persistence_failed`; không lưu response body/key/nội dung khách hàng vào log. Lỗi lưu completion chỉ thử ghi SQL lại, không gửi lại provider trong cùng call. Worker không tự retry khi lỗi SQL xuất hiện trong bước có khả năng đã phát sinh usage.

Embedding thành công không có usage/rate được đánh `unknown`; không lấy dimension làm tokens và không khẳng định miễn phí. Cache dùng tenant/generation/fingerprint/hash(text); cache hit/stampede chỉ ghi một physical request. Dashboard tổng chi phí và lịch sử thuộc T06.4–5.
