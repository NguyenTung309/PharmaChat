# RAG và learning — Implementation Plan theo phiên

> Cleanup19/11/2026: xem [trạng thái và quy tắc kiểm chứng](../CURRENT-STATE.md). PASS/count cũ là lịch sử; tests/evidence/prototype cũ đã xóa. Các ca/lệnh kiểm thử trong plan là yêu cầu cần tạo lại khi triển khai. Vị trí lưu screenshot/log/evidence theo AGENTS hiện hành, ưu tiên thư mục ngoài repo thay các đường dẫn evidence lịch sử bên dưới.

> **For agentic workers:** REQUIRED SUB-SKILL: dùng `superpowers:executing-plans` để thực hiện từng task. Các bước dùng checkbox. Một task con là một đơn vị triển khai, kiểm chứng và review; mặc định mỗi phiên làm một task con. Giữ cách thực thi người dùng đã chọn cho roadmap.

**Goal:** Chia T07, T08, T12 và T13 thành 19 đầu ra có thể kiểm chứng riêng, giữ nguyên phạm vi nghiệp vụ và ledger UI04/UI07.

**Architecture:** Kế thừa KB CRUD/version, SQL jobs, active-only Qdrant/generation, usage recorder và self-learning đã có. Upload tạo full-group draft; publish/restore và learning dùng cùng pipeline SQL CAS sau khi vector được kiểm chứng. UI đọc SQL snapshot và dùng shared SignalR WebSocket để invalidation.

**Tech Stack:** .NET 8/EF Core/SQL Server, Qdrant, React/TypeScript/TanStack Query, xUnit và Playwright MCP.

**Spec:** [Completion design, mục 7/8/13](../specs/2026-10-28-pharmachat-completion-design.md), [UI spec, mục 9/10 và UI-AC](../specs/2026-10-28-pharmachat-ui-spec.md).

**Kế hoạch cha:** [T07/T08/T12/T13](2026-10-28-pharmachat-completion-plan.md), [UI04/UI07](2026-10-28-pharmachat-ui-plan.md). [Ledger toàn roadmap theo phiên](2026-10-29-session-task-plan.md) quản lý thứ tự và trạng thái. Đọc [index hiện hành](../README.md), [audit kế thừa — tham chiếu sau cleanup](../CURRENT-STATE.md) và [evidence T06.3 — tham chiếu sau cleanup](../CURRENT-STATE.md) trước khi thực hiện.

**Baseline 29/10 (lịch sử):** Đây là tài liệu phân rã, chưa triển khai task con, chưa chạy test hay chụp ảnh ứng dụng cho các task bên dưới. T06.1–3/UI03-A/B đã có evidence riêng; không triển khai lại generation/reindex T06.3. Code nền được kiểm tra tại `.worktrees/t01`; các path source/test dưới đây tính từ checkout triển khai, không phải yêu cầu chép code vào root `main`.

**Cập nhật30/10:** T07-A đã triển khai và kiểm chứng; xem [evidence — tham chiếu sau cleanup](../CURRENT-STATE.md). Storage, extractor TXT/MD, KbDocument và KbIngestionJobHandler đã có. File map và đề xuất dưới đây mô tả baseline29/10; đối chiếu code trước khi tạo file mới. Task kế tiếp T07-B; T07/UI04 còn mở.

**Cập nhật31/10:** T07-B đã hoàn thành đầy đủ child gates; [evidence — tham chiếu sau cleanup](../CURRENT-STATE.md): unit142/142, SQL29/29, E2E22/22, CLI1/1 và5ảnh đã xem; review3finding đã sửa/rereview sạch. Extractor/uploader hiện nhận TXT/MD/DOCX/XLSX. Task kế tiếp **T07-C**; T07/T08/UI04 vẫn mở.

**Cập nhật02/11:** T07-A..E/pipeline T07 và T08-A đã đạt; [evidence T08-A/9ảnh — tham chiếu sau cleanup](../CURRENT-STATE.md), unit16/16, SQL/HTTP32/32 +10/10 +13/13, SQL/Qdrant28/29 +Docker retry1/1, Playwright71/72 +transport retry1/1, builds/re-review đạt. Task kế tiếp **T08-B**; T08/UI04 vẫn mở.

**B01/T08-D hoàn thành100%17/11; T08/UI04 đã đóng.** [evidence B01/T08-D — tham chiếu sau cleanup](../CURRENT-STATE.md); [Standards/Spec review — tham chiếu sau cleanup](../CURRENT-STATE.md). Confirmation snapshot cố định; 409 → review Active mới → revalidate → confirmation/request mới; retry khi response không rõ giữ nguyên request/body, failed/needs_review có recovery, group/request fences và hủy review không khóa controls. Unit48/48; backend32/32 (29 SQL/Qdrant thật +3 mocked); UI/runtime85/85 trước sửa P2,57/57 sau sửa; review RED2/2 → GREEN10/10. Solution build0warning/error, frontend exit0 (chunk warning hiện có); MCP1440/1280/390,18ảnh và review đạt. Runtime/state/container test đã dọn;26container có sẵn giữ nguyên ID/trạng thái/ports. Không migration mới, không commit/push/deploy/live provider. **Tiếp theo B02 (T09-A → T09-B → T09-C), chưa triển khai.** Master15/47child đạt,32child còn mở; app code vẫn tại `.worktrees/t01`.

## Ràng buộc áp dụng cho mọi task

- Giữ ID T07/T08/T12/T13 và KB-01–04, LEARN-01, JOB-01, AI-01–18; task con không đóng parent hoặc UI task khi các phần khác còn thiếu.
- Sáu loại `.docx`, `.xlsx`, `.csv`, `.pdf`, `.txt`, `.md`; một file vào nhóm đã chọn; tối đa **10 MiB = 10 × 1024 × 1024 bytes** ở cả client và server. PDF chỉ trích text, chưa OCR.
- Upload tạo version chứa toàn bộ nội dung file. Mỗi version thay toàn bộ nhóm; bản từng publish bất biến. Restore chỉ chọn bản từng publish. Archive giữ history/file/version được đơn tham chiếu và loại nhóm khỏi retrieval.
- SQL là nguồn active/job/evidence/settings. Qdrant là đường retrieval KB duy nhất. Dùng active-version/generation resolver và manifest T06.3; lỗi resolver không bỏ filter hoặc đổi sang LLM/SQL search.
- Publish chụp expected active, content checksum và embedding generation; kiểm đủ vectors/count/dimension/metadata rồi SQL transaction CAS active + manifest + audit + kết quả operation. Conflict/failure giữ active cũ; retry cùng operation không tạo version/notification trùng.
- Mọi external embedding dùng recorder T06, purpose `kb_processing`, tenant/job/version/generation context; learning LLM dùng purpose `self_learning`. Actual attempts được ghi riêng; cache hit không tính thành provider call mới. Không tạo provider/key/model riêng cho learning.
- Learning chỉ dùng evidence có nguồn, còn hiệu lực và đúng tenant. AI answer hay lời khách tự nêu giá/tồn không làm bằng chứng duy nhất; frequency chỉ ưu tiên. Bỏ PII trước reviewer khi không cần và khỏi Markdown trước publish.
- Manual mặc định; conditional auto áp dụng mọi nhóm kể cả giá/tồn khi đủ điều kiện. Review/schema/source/base conflict giữ pending có lý do. Approved khác deployed; deployed chỉ sau SQL activation.
- Dùng shared `JobProgress`, `JobChanged`, `NotificationsChanged` và WebSocket-only hiện có. Đọc snapshot khi mở trang, event, reconnect/focus hoặc làm mới thủ công; không thêm browser polling, timer refetch hay Long Polling. Tên `JobUpdated` cũ trong parent T08 được hiểu là `JobChanged` hiện hành theo index.
- Phạm vi vẫn loại bulk upload, classify, Q&A test, sinh câu hỏi, accuracy/confidence scoreboard, retrieval fallback và nghiệp vụ ngoài pilot. Test phần mềm vẫn bắt buộc.
- Trước mỗi phiên kiểm tra worktrees/status/diff, giữ local changes. Không đọc `.env`, secrets hoặc transcript khách thật để viết fixture. Không tự commit/push/deploy hay bật learning trên dữ liệu vận hành để test.
- Migration `0009_kb_workspace.sql` và `0012_learning_evidence.sql` là tên dự kiến của parent. Đối chiếu thứ tự thực tế trước tạo; dùng số tiếp theo nếu đã bị chiếm và cập nhật tài liệu. Migration đã apply chỉ được nối thêm script mới, không sửa lại nội dung.

## File map đã đối chiếu

| Có sẵn trong `.worktrees/t01` | Cách kế thừa |
|---|---|
| `src/api/PharmaChat.Api/Endpoints/{KbEndpoints.cs,KbDtos.cs}`; `Services/KbService.cs` | CRUD nhóm/version; upload hiện chỉ TXT/MD, deploy đồng bộ, rollback chọn số version thấp hơn; cần nâng cấp, không xây lại CRUD |
| `src/shared/PharmaChat.Domain/KnowledgeBase/{KbModule.cs,KbVersion.cs,KbSuggestion.cs}`; API `Persistence/AppDbContext.cs` | Module đã có `ActiveVersionId`; version/suggestion còn thiếu metadata, invariants và publish lifecycle mới |
| `src/shared/PharmaChat.Infrastructure/Kb/KbDeployService.cs`; `Rag/{SqlEmbeddingGenerationStore.cs,EmbeddingContracts.cs,IVectorStore.cs,QdrantVectorStore.cs}` | Đã có `BuildAsync`, deterministic point IDs, active resolver, manifests, generation CAS; T07 bổ sung CAS theo base/job cho publish từng nhóm |
| API `Services/Jobs/{JobHandler.cs,SqlJobStore.cs,JobWorker.cs,EmbeddingReindexJobHandler.cs}`; `Services/NotificationService.cs` | Lease/fence, SQL progress/recovery, notifications/audit và phát `JobChanged` sau commit; không tạo worker framework khác |
| API `Services/{SelfLearningService.cs,SelfLearningWorker.cs}`; `Endpoints/SelfLearningEndpoints.cs` | Đã có phân tích, suggestion/edit/approve/reject. Analyze còn frequency/customer-only; approve còn Q&A-only draft và embed draft. Worker class chưa đăng ký lịch; T12/T13 thay đúng phần thiếu |
| Web `features/admin/{KbManagement.tsx,SelfLearning.tsx}`, `features/settings/SettingsPage.tsx`, `components/JobProgress.tsx`, `lib/{apiClient.ts,types.ts,signalRClient.ts}` | Tái dùng callers, roles, shell, progress và styles. Settings hiện mới có tabs LLM/embedding; thêm learning cùng các tab nghiệp vụ khác theo task chủ sở hữu |
| `tests/PharmaChat.Api.Tests/KnowledgeBase/{KbServiceTests.cs,SelfLearningServiceTests.cs}`; `tests/PharmaChat.IntegrationTests/KnowledgeBase/{KbApiTests.cs,KbDeployQdrantTests.cs,EmbeddingGenerationTests.cs}`; `tests/PharmaChat.E2E.Tests/KnowledgeBase/KbManagementTests.cs` | Giữ regressions tương thích; sửa test cũ cố ý chấp nhận Q&A-only/approve-success-khi-materialize-lỗi khi hành vi mới thay thế |

**File mới là đề xuất, chưa có:** Infrastructure `Documents/{DocumentStorage.cs,DocumentTextExtractor.cs}`; Domain `KnowledgeBase/{KbDocument.cs,SuggestionEvidence.cs,LearningSettings.cs}`; API `Services/Jobs/{KbIngestionJobHandler.cs,KbPublishJobHandler.cs,LearningJobHandler.cs}`, `Services/Learning/{SuggestionReviewer.cs,SuggestionMaterializer.cs,LearningRunService.cs}`, `Endpoints/LearningSettingsEndpoints.cs`; Web `features/kb/{KnowledgeBasePage.tsx,KnowledgeBaseWorkspace.tsx,KnowledgeBaseDialogs.tsx,VersionDiff.tsx,SuggestionsPanel.tsx}`, `features/settings/LearningSettings.tsx`, `lib/kbApi.ts`. Test/fixture mới được ghi ở task sở hữu. Tạo file cùng tính năng sử dụng, không tạo sẵn lớp rỗng.

## Contracts dùng chung giữa các phiên

Các HTTP paths sau giữ đúng completion design mục 13. DTO được mở rộng cùng toàn bộ callers/tests; các trường bổ sung dưới đây là kế hoạch, không tuyên bố endpoint đã có.

| Mã | Consumed / produced contract |
|---|---|
| C1 Upload | `POST /api/kb/modules/{id}/documents`: một multipart file, request ID, module tenant hiện tại → 202 gồm document ID, draft version ID và job ID. Original metadata: tenant/group/version, generated storage key, original name, MIME/extension, bytes, SHA256, actor/time. Không dùng tên upload làm path |
| C2 Extract/storage | Parent `DocumentTextExtractor.ExtractAsync(Stream source, string fileName, CancellationToken ct)` → normalized Markdown hoặc typed error. HTTP/ingestion validate MIME/size trước gọi extractor; storage nhận tenant + generated key, ngoài webroot/persistent volume. Ngưỡng expanded ZIP/cell count phải được pin và test trong task extractor |
| C3 Version | Một `KbModule` có active ID hoặc null; version có full content/checksum/base, actor/time, source metadata, generation và trạng thái operation. Version number unique `(module_id, version)` trong SQL. Edit chỉ draft chưa bị publish operation khóa |
| C4 Publish/restore | `POST /api/kb/versions/{id}/deploy` và `/restore` → 202/job ID; request ID + expected active/checksum theo optimistic concurrency của parent. Immutable operation snapshot lưu tenant/module/version/checksum/expectedActive/generation; worker dùng `IJobHandler.HandleAsync(BackgroundJob, JobExecutionContext, CancellationToken)` và fence T03. Rollback cũ là compatibility adapter đến restore hợp lệ, không chọn draft theo số thứ tự |
| C5 Vector | Có sẵn `KbDeployService.BuildAsync(Guid version, string content, string module, AiUsageContext context, EmbeddingGenerationSnapshot generation, CancellationToken ct, Func<int,Task>? progress = null)` → chunk hashes. Resolver `ResolveActiveSnapshotAsync(tenantId,moduleCodes,ct)` và `ReadPointsAsync`/collection validation dùng cùng generation; publish bổ sung expected-active/checksum/fence CAS, không thay generation engine |
| C6 Compare | `GET /api/kb/modules/{id}/compare?from=...&to=...`: hai version cùng module/tenant → from/to IDs, full content, checksums và text diff deterministic. Không LLM; lỗi khác nhóm/tenant không tiết lộ nội dung |
| C7 Reviewer | Suggestion có target group, base version/checksum, evidence refs/actor/time/hiệu lực, proposed changes, reviewer/model/config revision/reason. Reviewer trả `{sufficientEvidence,noConflict,compliant,piiRemoved,evidenceIds,reason}`; server kiểm refs/schema/tenant và target/hiệu lực. Kết quả đủ điều kiện khác với hành động auto publish |
| C8 Materializer | `SuggestionMaterializer.BuildFullContent(string activeContent, IReadOnlyList<ReviewedChange> changes)` → full-group Markdown. `ReviewedChange` là kiểu mới trong task T12-C, chứa phần thay đổi đã review và source refs; chỉ tạo từ kết quả C7 đã xác minh. Output có tiêu đề/phạm vi/tri thức/điều kiện/ngoại lệ/hiệu lực/tham chiếu, không transcript/PII; metadata kỹ thuật lưu ngoài nội dung tri thức |
| C9 Suggestion state | Existing `/api/admin/suggestions` list/update/approve/reject vẫn là cửa vào của staff; bổ sung evidence/base/reason/full preview và `pending → approved → publishing → deployed`, hoặc `rejected` có reason. Approve thành công chỉ khi validation/materialization/enqueue thành công; job lỗi không gắn deployed. List filter nhóm/state và counts từ server; đồng bộ DTO với callers trong task sử dụng |
| C10 Settings/run | `GET/PUT /api/settings/learning` lưu `{enabled,mode:manual|auto,intervalHours:12,nextRunAt,lastRunAt}` cùng revision/audit. `POST /api/settings/learning/run` → job ID; một tenant một run active. Scheduler unique `(tenant,scheduled_slot)`, manual request ID riêng, Run now không tự dời scheduled slot. Run snapshot chụp settings revision/mode; đổi mode chỉ tác động run mới |

## Cách kiểm chứng và đóng task

Mỗi task có 2–5 bước checkbox; các test case dưới đây là yêu cầu cho lần triển khai tương lai. Các ký hiệu lệnh tránh chép lại project paths:

```powershell
# Chạy tại checkout triển khai. Thay <filter> bằng filter ghi ở task.
dotnet test tests/PharmaChat.Api.Tests/PharmaChat.Api.Tests.csproj --filter "<filter>"
dotnet test tests/PharmaChat.IntegrationTests/PharmaChat.IntegrationTests.csproj --filter "<filter>"
dotnet test tests/PharmaChat.E2E.Tests/PharmaChat.E2E.Tests.csproj --filter "<filter>"
# Frontend build: workdir src/pharmachat-web, chạy npm run build.
```

- **U/I/E** dưới đây lần lượt chọn ba project trên. Test names mới là tên dự kiến để người thực hiện thêm đúng ca, không phải tên test đã có. Chỉ chạy suite rộng hơn khi resolving regression cụ thể hoặc gate parent yêu cầu.
- SQL uniqueness/CAS/lease/restart dùng SQL Server test thật; vector/manifest/count/dimension/retrieval dùng Qdrant test thật. EF InMemory/fake provider không thay bằng chứng SQL/Qdrant.
- Mỗi implementation task phải mở trang ảnh hưởng bằng Playwright MCP headless, thao tác được nêu và chụp screenshot. Reuse Vite3000/API5000 phù hợp checkout; không có screenshot thì task còn mở. Không yêu cầu gọi provider/Meta thật để qua child gate với fixtures xác định.
- Evidence dự kiến `docs/.sdd/evidence/YYYY-MM-DD-<child-id>.md`, ghi tests/exit code, SQL/Qdrant hay fake, screenshot path và giới hạn kiểm chứng. Ghi file ảnh theo child ID để không ghi đè ảnh của phiên khác.

## T07 — Ingestion và publish/restore jobs (5 task)

### T07-A — Một file TXT/MD, lưu bản gốc và tạo draft theo job

**Phụ thuộc:** T06.5-D; nền T03/T06.3 đã đạt. **Trace:** KB-01/02, JOB-01; phần UI-AC-16/22/23.

**Files:** tạo `deploy/migrations/0009_kb_workspace.sql`, `src/shared/PharmaChat.Domain/KnowledgeBase/KbDocument.cs`, Infrastructure `Documents/{DocumentStorage.cs,DocumentTextExtractor.cs}`, API `Services/Jobs/KbIngestionJobHandler.cs`; sửa KbEndpoints/KbDtos/KbService, KbVersion/KbModule/AppDbContext/Program và Web `features/admin/KbManagement.tsx`, `lib/types.ts`. Tạo `tests/PharmaChat.Api.Tests/KnowledgeBase/{DocumentTextExtractorTests.cs,DocumentStorageTests.cs}`, `tests/PharmaChat.IntegrationTests/KnowledgeBase/KbDocumentTests.cs`, fixtures `tests/fixtures/kb/{sample.txt,sample.md}`.

**Đầu ra / interfaces:** C1–C3 chạy được cho TXT/MD: một file → original immutable + full draft + ingestion job; original download chỉ qua endpoint có kiểm tenant/module/version. Migration chứa metadata, checksum, published-history marker và unique version number cần cho parent; operation snapshot dùng durable job hiện có. Uploader tối thiểu ngay trên KB UI hiện có, hiển thị nhóm đích/cảnh báo replacement, lỗi và `JobProgress`.

- [x] Viết/chạy RED: `Extract_TxtMd_Utf8AndEmpty`, `Storage_GeneratedKeyAndTenantBoundary`, `Upload_DeduplicatesRequestAndAllocatesUniqueVersion`; khẳng định retry request không tạo document/version trùng, file rỗng/UTF-8 sai/10MiB+1 bị reject, metadata SHA256 đúng.
- [x] Implement C1 upload/document storage/authorized download và ingestion TXT/MD; khóa ownership theo module, lưu file ngoài webroot/persistent volume; request tenant khác và tên `../x.md` không thoát storage hoặc lộ file. Nội dung draft là toàn file mới, không append active.
- [x] Nối uploader một file vào nhóm đã chọn và progress hiện có; client/server dùng cùng 10MiB. File lỗi để draft/error có thông tin, active cũ nguyên vẹn; giữ route/callers legacy có kiểm soát.
- [x] GREEN U filter `FullyQualifiedName~DocumentStorageTests|FullyQualifiedName~DocumentTextExtractorTests`; I `FullyQualifiedName~KbDocumentTests`; build phần sửa. MCP chọn nhóm A, upload TXT rồi MD riêng, làm mới/xem metadata/download, thử oversize; chụp `T07-A-upload.png`.

**Done:** upload/download TXT/MD có SQL/job/file thật, dedupe/tenant/unique version và ảnh tương tác đạt. **Ranh giới:** chưa tuyên bố đủ sáu types, durable publish hoặc workspace UI04; T07-B/C mở rộng chính extractor/uploader này.

**Evidence30/10:** [T07-A đã đạt — tham chiếu sau cleanup](../CURRENT-STATE.md): unit72/72,42 integration cases riêng biệt,15 E2E,5 MCP screenshots; parent T07/UI04 vẫn mở.

### T07-B — DOCX và XLSX có cấu trúc, giới hạn giải nén

**Phụ thuộc:** T07-A. **Trace:** KB-02; UI-AC-16/23.

**Files:** sửa Infrastructure `Documents/DocumentTextExtractor.cs`, `PharmaChat.Infrastructure.csproj`, ingestion validation và uploader ở T07-A; mở rộng DocumentTextExtractorTests/KbDocumentTests; tạo fixtures `tests/fixtures/kb/{sample.docx,sample.xlsx}` và file lỗi tương ứng.

**Đầu ra / interfaces:** C2 thêm DOCX paragraph/table và XLSX tất cả sheets/cột rỗng; C1/C3 và lỗi typed giữ cùng contract. Đọc implementation/license/callers extractor Clawbot được parent chỉ định trước khi port phần cần dùng; thêm/pin `DocumentFormat.OpenXml` phiên bản stable được kiểm chứng, không kéo batch/classify packages. Package này chưa có trong Infrastructure hiện tại.

- [x] RED `Extract_DocxParagraphAndTable`, `Extract_XlsxAllSheetsAndEmptyColumns`, `Extract_OfficeRejectsLockedCorruptAndExpansionLimit`; assert vị trí cột/sheet giữ đúng, không biến ô trống thành lệch dữ liệu giá/tồn.
- [x] Implement parser Office vào extractor chung; pin ngưỡng expanded ZIP và cell count hữu hạn bằng constants cùng tests tại ngưỡng và ngưỡng+1; reject locked/corrupt/MIME sai trước tạo content có thể publish.
- [x] Mở accept/validation UI cho DOCX/XLSX qua cùng một-file flow; hiển thị typed error cạnh uploader và không đụng active khi parse lỗi.
- [x] GREEN U `FullyQualifiedName~DocumentTextExtractorTests`; I `FullyQualifiedName~KbDocumentTests`; build phần sửa. MCP DOCX và screenshot đạt; transport đóng giữa phiên nên DOCX/XLSX/download/error/mobile còn lại được kiểm bằng Playwright CLI1/1 theo fallback AGENTS. Đã chụp/xem `T07-B-office.png` cùng4ảnh khác; chi tiết trong evidence.

**Done:** fixture Office hợp lệ giữ đủ dữ liệu và file độc hại/hỏng bị chặn có lỗi khả kiến. **Ranh giới:** CSV/PDF ở T07-C; không tự suy SKU/giá, phân loại nhóm hoặc làm checkout parser T09.

### T07-C — CSV quoted cells và PDF text; hoàn tất sáu định dạng

**Phụ thuộc:** T07-B. **Trace:** KB-01/02; UI-AC-16/23.

**Files:** sửa extractor/csproj/ingestion/uploader của T07-A/B; mở rộng tests; tạo `tests/fixtures/kb/{sample.csv,sample.pdf}` và scan-only/corrupt/locked fixtures.

**Đầu ra / interfaces:** C2 đủ sáu types. CSV dùng quoted-field parser (`TextFieldParser` theo parent), xử lý delimiter/encoding hợp lệ và reject trường hợp mơ hồ; PDF dùng `PdfPig` stable được pin sau kiểm chứng. C1 vẫn một file; accept cuối cùng đúng sáu extensions, không `multiple`.

- [x] RED `Extract_CsvQuotedCommaNewlineAndEncoding`, `Extract_CsvAmbiguousDelimiterRejected`, `Extract_PdfTextScanLockedCorrupt`; assert quoted comma/newline không tách sai cells, text PDF đủ, scan-only trả đúng “Tệp PDF chưa có văn bản có thể trích xuất”.
- [x] Implement CSV/PDF và validation MIME/extension/size; scan-only/empty/locked/hỏng chỉ error, không OCR/LLM hoặc kích hoạt nội dung rỗng.
- [x] Hoàn tất uploader sáu loại, cảnh báo “Phiên bản mới thay toàn bộ nội dung đang dùng của nhóm”; errors không mất file/active cũ và retry một request không tạo version khác.
- [x] GREEN U `FullyQualifiedName~DocumentTextExtractorTests`; I `FullyQualifiedName~KbDocumentTests`; build phần sửa. MCP upload sáu fixtures lần lượt vào một nhóm, kiểm group/version đích và lỗi scan-only; chụp `T07-C-six-formats.png` và `T07-C-pdf-error.png`.

**Done:** đủ sáu fixtures thật, matrix lỗi file và UI một-file/10MiB đều đạt. **Ranh giới:** extraction không tự publish; activation thuộc T07-D, workspace/diff đầy đủ thuộc T08.

**Evidence31/10:** [T07-C — tham chiếu sau cleanup](../CURRENT-STATE.md): unit194/194, SQL40/40, E2E31/31, CLI1/1,5ảnh đã xem, Windows/Linux packaging và review đạt. Bàn giao T07-D; parent T07/UI04 vẫn mở.

### T07-D — Durable publish với expected-active/checksum/generation CAS

**Phụ thuộc:** T07-C, T03/T06.3. **Trace:** KB-03/04, JOB-01, AI-01–18; UI-AC-16/22/23.

**Files:** tạo API `Services/Jobs/KbPublishJobHandler.cs`, `tests/PharmaChat.IntegrationTests/KnowledgeBase/KbPublishRecoveryTests.cs`; sửa KbService/KbEndpoints/KbDtos/KbVersion, Infrastructure KbDeployService/SqlEmbeddingGenerationStore/QdrantVectorStore khi cần, Program và existing KB deploy UI/tests. Dùng schema T07-A; thêm migration nối tiếp nếu phát hiện thiếu invariant, không sửa script đã apply.

**Đầu ra / interfaces:** C4 deploy 202 + operation/job immutable; C5 build/chunk/recording được tái dùng. SQL CAS kiểm expected active, content checksum, generation/config và lease fence trong transaction activation; lưu manifest/audit/operation applied cùng transaction. UI tối thiểu chỉ đổi Active khi snapshot server đã commit.

- [x] RED SQL+Qdrant `Publish_EmbedFailureKeepsActive`, `Publish_TwoOperationsSameBaseOneWins`, `Publish_ContentOrGenerationChangedNeedsReview`, `Publish_StaleFenceCannotActivate`; assert không draft leak qua retriever và không nhận 202 thành deployed.
- [x] Chụp/khóa publish input, enqueue cùng request ID; handler gọi `BuildAsync` với `AiUsageContext(...,"kb_processing",JobId,KbVersionId,AttemptNumber)` và active generation, xác minh chunk count/IDs/hash/metadata/dimension trước SQL CAS. Profile không tương thích hoặc generation đã đổi giữ active cũ.
- [x] Thay deploy đồng bộ bằng 202; cập nhật toàn bộ callers/tests và minimal `JobProgress`. Persist operation applied để retry sau SQL commit nhận kết quả cũ; notify/audit sau commit, không success sớm hoặc nuốt lỗi.
- [x] GREEN I `FullyQualifiedName~KbPublishRecoveryTests|FullyQualifiedName~KbDeployQdrantTests`; U `FullyQualifiedName~KbServiceTests`; build. MCP publish draft có full preview, xem progress/success, thử provider fake fail và base conflict; chụp `T07-D-publish.png`/`T07-D-conflict.png`.

**Evidence01/11:** [T07-D hoàn thành — tham chiếu sau cleanup](../CURRENT-STATE.md): unit33/33, final SQL publish25/25 +jobs14/14 +callers12/12, E2E38/39 +transport rerun1/1, CLI1/1 với48frame JobChanged và4ảnh đã xem; builds/review đạt. T07-E/T08/UI04 giữ mở.

**Done:** CAS/manifest/fence/usage/progress đã được kiểm trên SQL+Qdrant; failure/conflict không thay active. **Ranh giới:** T07-E sở hữu restore/crash cleanup; không đổi profile/generation provisioning hay lặp lại reindex T06.3.

### T07-E — Restore bản từng publish và recovery không mất active/history

**Phụ thuộc:** T07-D. **Trace:** KB-03/04, JOB-01; UI-AC-17/22/23.

**Files:** sửa KbPublishJobHandler/KbService/KbEndpoints, version state/history DTO, SqlEmbeddingGenerationStore và vector cleanup nếu cần; mở rộng KbPublishRecoveryTests/KbApiTests/KbManagement UI và tests.

**Đầu ra / interfaces:** C4 `/restore` dùng cùng operation pipeline, chỉ target có bằng chứng từng publish; `/rollback` cũ delegate có kiểm soát. Resume/retry operation giữ checksum/version/point IDs; old-reader snapshot vẫn đọc được, cleanup sau commit không xóa history hoặc source được đơn tham chiếu.

- [x] RED `Restore_RejectsNeverPublishedDraft`, `Publish_CrashAfterUpsertRetriesWithoutDuplicates`, `Publish_CrashAfterSqlCommitReturnsAppliedResult`, `Restore_OldReaderAndCleanupFailureKeepServing`; assert operation/notification/version không nhân đôi và stale worker không ghi sau fence mới.
- [x] Implement restore validation/compatibility và recovery tại các ranh crash trước upsert, sau upsert, sau SQL activation, trước broadcast. Retry generation không còn tương thích chuyển needs_review; cho operation mới chụp base hiện tại, không âm thầm đổi input operation cũ.
- [x] Giữ vectors cũ tới khi readers dùng snapshot cũ kết thúc; cleanup lỗi chỉ báo vận hành/retry riêng, không rollback active mới. Archive group loại retrieval nhưng giữ versions/files/history. UI hiện có chọn bản từng publish, xác nhận replacement, xem lỗi/recovery bằng progress.
- [x] GREEN I `FullyQualifiedName~KbPublishRecoveryTests|FullyQualifiedName~KbApiTests`; build. MCP publish v1/v2, restore v1, refresh/reconnect trong job, thử restore draft bị từ chối và cleanup fail vẫn active đúng; chụp `T07-E-restore-recovery.png`.

**Evidence01/11:** [T07-E hoàn thành100% — tham chiếu sau cleanup](../CURRENT-STATE.md): unit37/37 +extractors152/152; SQL/Qdrant39/39 +crash2/2 +fairness1/1, jobs14/14, HTTP13/13, documents32/32; final Playwright16/16,4ảnh đã xem, builds/review đạt. Migration0016 chỉ DB test.

**Done:** publish/restore đủ gate T07, six formats và recoverability có evidence; parent T08/UI04 vẫn mở. **Ranh giới:** không xóa version/file để dọn history, không tự sửa order snapshots; UX workspace/compare thuộc T08.

## T08 / UI04 — Workspace có thể dùng và review riêng (4 task)

### T08-A — Route Kho tri thức, chọn nhóm và metadata thật

**Phụ thuộc:** T07-E. **Trace:** KB-01, UX-01; UI04, UI-AC-16/17/23.

**Files:** tạo Web `features/kb/{KnowledgeBasePage.tsx,KnowledgeBaseWorkspace.tsx,KnowledgeBaseDialogs.tsx}`, `lib/kbApi.ts`, `tests/PharmaChat.E2E.Tests/KnowledgeBase/KbWorkspaceTests.cs`; sửa App/AdminLayout/KbManagement/types và API list/detail DTO nếu thiếu active/actor/count.

**Đầu ra / interfaces:** route `/knowledge-base`; C1/C3/C4 API được consume qua kbApi, module/version/job trong query keys. Hai vùng nhóm/workspace desktop, mobile chọn nhóm rồi nội dung; search tên/mã, tạo/sửa/archive nhóm theo API hiện có, Content/Documents/Versions hiển thị dữ liệu thật. Legacy KB route chuyển có kiểm soát, giữ deep links được hỗ trợ.

- [x] RED E `Workspace_CreateSearchSelectAndArchiveGroup`, `Workspace_EmptyActiveNullAndSaleAccess`; assert unique/required errors, “Chưa phát hành”, tenant khác không hiện, archive loại retrieval và vẫn giữ history phía server.
- [x] Implement route/navigation/group forms và read-only active/history/docs overview; cập nhật DTO/callers có `ActiveVersionId`/version count thật thay giá trị hardcode. Dùng tokens/shell UI01 và trạng thái loading/empty/error/403/404.
- [x] Nối uploader/progress T07 vào workspace để trang dùng được ngay; capture group ID trước mutation, response nhóm cũ không đổi selected group mới. Chưa có Suggestions panel cho tới T13.
- [x] GREEN E `FullyQualifiedName~KbWorkspaceTests`; U `FullyQualifiedName~KbServiceTests`; I `FullyQualifiedName~KbApiTests`; frontend build. MCP Sale tạo/tìm/chọn hai nhóm, upload và đổi nhóm khi request đang chạy ở desktop/mobile; chụp `T08-A-workspace.png`.

**Evidence02/11:** [T08-A hoàn thành100% và9ảnh — tham chiếu sau cleanup](../CURRENT-STATE.md); [Standards/Spec review — tham chiếu sau cleanup](../CURRENT-STATE.md). Unit16/16; SQL/HTTP32/32 +10/10 +13/13; SQL/Qdrant28/29 +Docker-init retry1/1; final Playwright71/72 +chunked-transport retry1/1. Hai đợt lỗi/rerun được ghi riêng, không skip/assertion weakening. Builds/re-review đạt; runtime đã dọn, không migration mới, stack người dùng giữ nguyên.

**Done:** workspace có nhóm và dữ liệu thật, đủ flow đọc/upload tối thiểu và không ghi sai nhóm. **Ranh giới:** editor unsaved guard ở B, diff ở C, hoàn thiện operation UX/gate UI04 ở D.

### T08-B — Editor draft, tài liệu gốc và unsaved-change guard

**Phụ thuộc:** T08-A. **Trace:** KB-01/03; UI04, UI-AC-16/17/23/24.

**Files:** sửa KnowledgeBaseWorkspace/Dialogs/kbApi/types, KbService/KbEndpoints/KbDtos phần edit/docs/download nếu thiếu; mở rộng KbWorkspaceTests/KbDocumentTests/KbServiceTests.

**Đầu ra / interfaces:** C3 draft editable, active/ever-published read-only, create new draft để sửa nội dung đã publish; C1 document metadata/download đúng version. Guard Lưu/Discard/Ở lại cho đổi nhóm/version khi có thay đổi; optimistic concurrency giữ input khi 409.

- [x] RED `Workspace_UnsavedSaveDiscardStay`, `Workspace_PublishedReadOnlyAndOperationLocked`, `Workspace_DownloadOriginalHasTenantBoundary`; assert late save response không ghi vào group mới, server từ chối edit publish snapshot đang chạy.
- [x] Implement draft editing/save/create-draft và guard; render Markdown escaped text hoặc renderer an toàn đã có, không `dangerouslySetInnerHTML` cho upload. Hiển thị version/checksum/source/actor/time và lỗi lưu cạnh form.
- [x] Hoàn tất Documents tab với original name/type/size/checksum/version/time và authorized download; upload file mới tạo full draft riêng, không append editor active hoặc thay original immutable.
- [x] GREEN E `FullyQualifiedName~KbWorkspaceTests`; U `FullyQualifiedName~KbServiceTests`; I `FullyQualifiedName~KbDocumentTests`; frontend build. MCP sửa draft, dùng đủ ba lựa chọn guard, download original và thử edit active; chụp `T08-B-draft-documents.png`.

**Evidence02/11:** [T08-B hoàn thành100%/12ảnh — tham chiếu sau cleanup](../CURRENT-STATE.md), [Standards/Spec review — tham chiếu sau cleanup](../CURRENT-STATE.md). Unit16/16; SQL/HTTP89/89; Qdrant32/32; Playwright95/96 trước sửa transport harness +focused1/1 và stability1/1 +1/1 sau sửa, không skip hoặc hạ assertion. Builds đạt; migration0017 chỉ DB test, runtime đã dọn,6container người dùng giữ nguyên. **Tiếp theo T08-C; T08/UI04 còn mở.**

**Done:** editor/documents có hành vi ownership/concurrency rõ và không mất draft do điều hướng. **Ranh giới:** không tự merge full versions bằng client; from/to compare thuộc C.

### T08-C — Compare hai full versions cùng nhóm

**Phụ thuộc:** T08-B. **Trace:** KB-03; UI04, UI-AC-17/23.

**Files:** tạo Web `features/kb/VersionDiff.tsx`, `tests/PharmaChat.Api.Tests/KnowledgeBase/KbCompareTests.cs`; sửa KbService/KbEndpoints/KbDtos, kbApi/workspace/dialogs, KbWorkspaceTests/KbApiTests.

**Đầu ra / interfaces:** C6 route dùng đúng query `from`/`to`, trả full contents/checksums + deterministic added/removed diff; query key gồm tenant/module/from/to. Same-version compare là no-change có nhãn, không lỗi hay bịa diff.

- [x] RED U/I `Compare_SameGroupFullContentsAndStableDiff`, `Compare_CrossGroupOrTenantDenied`, `Compare_SameVersionNoChange`; E `Workspace_CompareLabelsAndSelectionIsolation`. Assert empty/Unicode/newline content không mất phần không đổi và không gọi LLM.
- [x] Implement server compare và UI chọn from/to cùng nhóm, nhãn nguồn/version/checksum và added/removed có text accessible. Đổi nhóm reset compare IDs; request cũ không thay diff mới, invalid/deleted version hiện lỗi rõ.
- [x] GREEN U `FullyQualifiedName~KbCompareTests`; I `FullyQualifiedName~KbApiTests`; E `FullyQualifiedName~KbWorkspaceTests`; frontend build. MCP so sánh draft/active và hai bản từng publish, đảo from/to, đổi nhóm khi compare đang tải; chụp `T08-C-version-diff.png`.

**Done:** compare deterministic từ SQL versions đúng tenant và UI không nhầm hai nguồn. **Ranh giới:** diff chỉ đọc; publish/restore confirmation và conflict UX do D sở hữu.

**Evidence02/11:** [T08-C hoàn thành100%,9ảnh — tham chiếu sau cleanup](../CURRENT-STATE.md); [Standards/Spec review và P1 resource fix — tham chiếu sau cleanup](../CURRENT-STATE.md). Unit48/48 (32compare), HTTP30/30 (17SQL), browser54/54, realSQL/Qdrant2/2; builds đạt, không thêm migration. T08-D và parent T08/UI04 vẫn mở.

### T08-D — Publish/restore UX, conflict/reconnect và đóng UI04

**Phụ thuộc:** T08-C, T07-D/E. **Trace:** KB-01–04, JOB-01, UX-01; UI04, UI-AC-16/17/22/23/24.

**Files:** sửa workspace/dialogs/VersionDiff/kbApi, shared JobProgress chỉ phần nhãn phase/error KB, KbWorkspaceTests/KbManagementTests và các contract test bị đổi.

**Đầu ra / interfaces:** C4 confirmations hiển thị group/version/base và replacement warning; job ID giữ được qua URL/refresh, C6 dùng để xem lại khi 409. Succeeded chỉ là signal đọc lại authoritative active; failed/needs_review giữ active cũ và draft có thể review lại.

- [x] RED E `Workspace_PublishRestoreAndConflictKeepsDraft`, `Workspace_RefreshReconnectJobAndGroupSwitch`, `Workspace_KeyboardMobileAndNoBulkQaControls`; assert 202 chưa đổi active, old-job event không refresh nhầm nhóm, restore chỉ bản từng publish.
- [x] Hoàn thiện confirm/pending/disable đúng mutation, job/error/retry-needs-review và reopen preview từ base mới. Dùng JobChanged đúng job/reconnect/focus/manual refresh; không thêm timer hoặc tự resubmit mutation khi mạng không rõ kết quả.
- [x] GREEN T07 focused failures/recovery và E `FullyQualifiedName~KbWorkspaceTests|FullyQualifiedName~KbManagementTests`; frontend build. MCP Sale create→six uploads riêng→edit→compare→publish→restore, refresh/reconnect, conflict/failure tại 1440/1280/390px, keyboard/focus; chụp `UI04-workspace.png`, `UI04-version-diff.png`, `UI04-publish-failure.png`.
- [x] Ghi evidence từng phần KB/UI và cập nhật parent T08/UI04 chỉ khi đủ T07-A..E/T08-A..D; vẫn giữ Suggestion slot chưa hoàn thành cho tới T13.

**Evidence17/11:** [evidence B01/T08-D — tham chiếu sau cleanup](../CURRENT-STATE.md); [Standards/Spec review — tham chiếu sau cleanup](../CURRENT-STATE.md). T08-D/T08/UI04 đạt; xem bảng kết quả và giới hạn fixture/live tại evidence.

**Done:** toàn bộ UI04 đạt gate, không bulk/classify/Q&A/accuracy control và không mất active/draft. **Ranh giới:** không làm learning controls, sales facts/cart hoặc AI provider editor.

## T12 — Evidence, reviewer, full-group materialization (5 task)

### T12-A — Evidence từ đoạn hội thoại có kết luận và loại PII

**Phụ thuộc:** T11-D; kế thừa T08-D/T06.3. **Trace:** LEARN-01, CHAT-02; phần UI07/UI-AC-18/23.

**Files:** tạo `deploy/migrations/0012_learning_evidence.sql`, Domain `KnowledgeBase/SuggestionEvidence.cs`, `tests/PharmaChat.Api.Tests/KnowledgeBase/SuggestionEvidenceTests.cs`, `tests/PharmaChat.IntegrationTests/KnowledgeBase/SuggestionEvidenceApiTests.cs`; sửa KbSuggestion/AppDbContext, SelfLearningService/SelfLearningEndpoints, Web `features/admin/SelfLearning.tsx` và types; giữ SelfLearningServiceTests/tenant integration. Migration chứa evidence/base/review/publish metadata và settings SQL theo C10 mà T13 sẽ dùng.

**Đầu ra / interfaces:** C7 evidence model có source document/message, staff actor/time, target/base/checksum, scope/hiệu lực và reason; lấy đoạn hỏi→ngữ cảnh→trả lời cuối→đính chính. Existing suggestions UI đọc được nguồn có quyền/pending reason; KB preview không chứa transcript/PII. Đây là nâng đầu vào/inspection, chưa tự approve hoặc publish candidate.

- [ ] RED `Evidence_UsesResolvedSegmentAndLaterCorrection`, `Evidence_DropsGreetingOrderPrivateDataAndPii`, `Evidence_CrossTenantReferenceDenied`; assert staff correction có source actor/time, unresolved đoạn chỉ pending, duplicate câu hỏi không biến thành proof.
- [ ] Thay customer-only/frequency-only candidate input bằng segment có ngữ cảnh; lưu refs/metadata đúng tenant, redact phone/address và PII không cần thiết trước gửi LLM. Lời AI/khách tự khẳng định chỉ là context; không ghi thành verified evidence.
- [ ] Mở rộng DTO/inspection UI tối thiểu gồm target/base/source/hiệu lực/reason; link nguồn đi qua quyền hội thoại/tài liệu, không copy transcript vào Markdown. Giữ candidate pending tới bước review/materialization hợp lệ, không tạo draft Q&A hoặc embed chỉ vì phát hiện candidate.
- [ ] GREEN U `FullyQualifiedName~SuggestionEvidenceTests|FullyQualifiedName~SelfLearningServiceTests`; I `FullyQualifiedName~SuggestionEvidenceApiTests`; build. MCP mở suggestion seeded từ staff correction, đọc nguồn/PII-redacted pending reason và thử source không có quyền; chụp `T12-A-evidence.png`.

**Done:** evidence có thể kiểm tra độc lập, nguồn/PII không bị lẫn với tri thức đã xác nhận. **Ranh giới:** policy reviewer ở B, full `.md` ở C, approve/publish ở D; không bật auto trên dữ liệu thật.

### T12-B — Reviewer có cấu trúc và deterministic policy cho mọi nhóm

**Phụ thuộc:** T12-A. **Trace:** LEARN-01, CHAT-02, AI-01–18; UI07/UI-AC-18/23.

**Files:** tạo API `Services/Learning/SuggestionReviewer.cs`, `tests/PharmaChat.Api.Tests/KnowledgeBase/SuggestionReviewTests.cs`; sửa SelfLearningService/KbSuggestion/DTO/inspection UI, runtime/usage callers nếu cần; không tạo provider config mới.

**Đầu ra / interfaces:** C7 reviewer result đúng sáu trường parent; persist reviewer/model/config revision/reason và deterministic refs/schema/tenant/target/hiệu lực validation. “Đủ điều kiện auto” là kết quả review; mode/run ở T13 quyết định có thực hiện auto. Manual có thể sửa/refine và review lại, không override thiếu evidence bằng nút approve.

- [ ] RED `Review_AiOnlyOrCustomerPriceStaysPending`, `Review_StaffCorrectionAutoEligibleForAllGroups`, `Review_PrivateQuoteHistoricalStockConflictOrExpiredPending`, `Review_InvalidSchemaUnknownRefOrTenantMismatchPending`; matrix gồm nhóm sản phẩm/giá/tồn, SKU/đơn vị/phạm vi/hiệu lực và compliance/PII.
- [ ] Implement reviewer qua env resolver/SQL budget/usage T06 (`self_learning`, tenant/job/source context), server hậu kiểm result. Reviewer lỗi/budget/provider unavailable/không rõ thông tin để pending có reason; frequency/confidence không thay evidence và không fallback tự sáng tác answer.
- [ ] Hiển thị result/reason/evidence/conflict tối thiểu trong inspection UI; giữ quyền staff và nguồn riêng tenant, không biến score thành control. Retry reviewer tạo usage actual attempt mới nhưng không suggestion duplicate.
- [ ] GREEN U `FullyQualifiedName~SuggestionReviewTests|FullyQualifiedName~SelfLearningServiceTests`; focused usage/tenant tests phần sửa; build. MCP mở bộ đủ/thiếu evidence, giá riêng/tồn cũ, xem pending reason và all-group eligibility; chụp `T12-B-review-reasons.png`.

**Done:** reviewer không tự dùng câu AI làm proof, conditional eligibility đúng cho mọi nhóm và lỗi fail pending có reason. **Ranh giới:** B chưa materialize/publish; không thêm threshold accuracy hoặc nhóm bị cấm auto.

### T12-C — Materialize tài liệu `.md` đầy đủ và diff theo active base

**Phụ thuộc:** T12-B, T08-C. **Trace:** LEARN-01, KB-03; UI07/UI-AC-18/23.

**Files:** tạo API `Services/Learning/SuggestionMaterializer.cs`, `tests/PharmaChat.Api.Tests/KnowledgeBase/SuggestionMaterializerTests.cs`; sửa suggestion DTO/metadata, original storage adapter T07-A và inspection UI để consume VersionDiff; tạo test fixtures Markdown có nhiều mục.

**Đầu ra / interfaces:** C8 định nghĩa `ReviewedChange` cùng file materializer, chỉ nhận changes có C7 evidence hợp lệ; `BuildFullContent(...)` giữ mọi phần không đổi. Preview/full draft có base version/checksum, full output checksum, evidence diff; source `.md` bất biến theo output version qua DocumentStorage, metadata kỹ thuật ngoài tri thức. Preview không embed hoặc kích hoạt.

- [ ] RED `Materialize_ChangesAAndPreservesB`, `Materialize_ConditionsExceptionsValidityAndRefs`, `Materialize_NoTranscriptPiiOrUnreviewedChanges`, `Materialize_StaleBaseNeedsReview`; active A=150000/B=200000, change A=160000 phải giữ B=200000 trong cả preview và source `.md`.
- [ ] Implement pure full-content materializer và server preview từ authoritative active/base. Pin sections/phạm vi/điều kiện/ngoại lệ/hiệu lực/refs theo spec; conflict hoặc base đổi giữ pending, không client merge hoặc append Q&A thay nhóm.
- [ ] Hiện full-group Markdown + deterministic diff trước/sau trong UI tối thiểu cùng target/base/checksum; storage tạo file version bất biến khi materialize được chấp nhận, không xuất transcript/actor/model metadata vào phần tri thức và không embed draft.
- [ ] GREEN U `FullyQualifiedName~SuggestionMaterializerTests|FullyQualifiedName~SuggestionReviewTests`; storage tests phần sửa; build. MCP xem full `.md`/diff A đổi B giữ nguyên, thử base mới và preview không có PII; chụp `T12-C-full-markdown.png`.

**Done:** materializer/full preview có invariant giữ cả nhóm và stale-base safety được kiểm riêng. **Ranh giới:** chưa gắn deployed; state/mutation/enqueue chung thuộc D.

### T12-D — Duyệt/từ chối và lifecycle publish đúng trạng thái

**Phụ thuộc:** T12-C, T07-D/E. **Trace:** LEARN-01, KB-03, JOB-01; UI07/UI-AC-18/22/23.

**Files:** sửa SelfLearningService/SelfLearningEndpoints/KbSuggestion, SuggestionMaterializer/KbPublishJobHandler/NotificationService integrations và old SelfLearning UI; tạo `tests/PharmaChat.IntegrationTests/KnowledgeBase/LearningPublishTests.cs`; cập nhật SelfLearningServiceTests cũ chấp nhận success khi materialize lỗi.

**Đầu ra / interfaces:** C9 approve/edit/reject dùng request ID và expected base/revision; reject reason required. Approve chỉ lưu decision rồi materialize/enqueue thành công mới publishing; C4 operation liên kết suggestion/output version/job. Sau SQL activation mới deployed; embedding fail hoặc CAS conflict không báo “đã học xong”.

- [ ] RED SQL+Qdrant `Learning_ApprovePublishesFullGroupOnlyAfterActivation`, `Learning_EmbedFailureKeepsOldActiveAndNotDeployed`, `Learning_BaseChangedReturnsPendingAndRequiresReview`, `Learning_DoubleApproveAndRejectReason`; assert không Q&A-only replacement, không embed lúc mới approve, không lost update/manual-auto race.
- [ ] Thay đường `CreateKbDraftFromSuggestionAsync` cũ bằng reviewer/materializer + shared publish handler; persist approval/publishing/output version/job/error riêng. Materialize/enqueue lỗi trả kết quả thất bại rõ, không catch rồi `true`; re-review khi source/base đổi.
- [ ] Nối minimal edit/approve/reject-reason/full diff/job UI và notifications dedupe theo suggestion/job; audit manual/auto reviewer/evidence/output. Signal chỉ phát sau SQL commit, active cũ vẫn phục vụ khi failure.
- [ ] GREEN I `FullyQualifiedName~LearningPublishTests`; U `FullyQualifiedName~SelfLearningServiceTests|FullyQualifiedName~SuggestionMaterializerTests`; build. MCP manual sửa/duyệt/từ chối có reason, xem publishing→deployed hoặc failed/pending conflict; chụp `T12-D-review-publish.png`/`T12-D-publish-failed.png`.

**Done:** manual evidence-backed approval dùng pipeline chung, lifecycle và error không bị trộn, retry không publish kép. **Ranh giới:** run orchestration ở E, settings/scheduler ở T13; không định nghĩa đường deploy riêng cho learning.

### T12-E — Durable learning runner và conditional auto theo run snapshot

**Phụ thuộc:** T12-D, T03/T06.3. **Trace:** LEARN-01, JOB-01, AI-01–18; UI07/UI-AC-18/22/23.

**Files:** tạo API `Services/Jobs/LearningJobHandler.cs`, `Services/Learning/LearningRunService.cs`, `tests/PharmaChat.IntegrationTests/KnowledgeBase/LearningRunTests.cs`; sửa Program, SelfLearningService/SelfLearningEndpoints/old Run now UI và JobProgress phase/error mapping.

**Đầu ra / interfaces:** một run service enqueue SQL learning job, một handler chạy evidence→review→materialize/publish. Payload chụp tenant/source window/settings revision/mode; mode chưa có lựa chọn lưu là manual theo C10. Existing `/api/admin/suggestions/analyze` chuyển thành compatibility adapter cùng run service, 202/job ID, không phân tích trực tiếp. T13 run endpoint chỉ consume service này.

- [ ] RED SQL `LearningRun_RetryNoDuplicateSuggestionsOrPublish`, `LearningRun_ManualKeepsPendingAutoOnlyEligibleAllGroups`, `LearningRun_LeaseRecoveryAndModeSnapshot`, `LearningRun_RecordsEveryActualLlmAttempt`; assert crash resume không auto lại suggestion đã xử lý và policy mode mới không đổi run cũ.
- [ ] Implement handler/service theo T03 fence/lease/checkpoint; capture source/decision per suggestion và cùng C7/C8/C4 pipeline. Auto đủ điều kiện kể cả giá/tồn; mọi reviewer/source/schema/base lỗi giữ pending/reason; single-tenant active-run invariant không chờ client lock.
- [ ] Chuyển old Analyze button dùng job ID/JobProgress và same run service; notification pending-review/run failure/publish failure dedupe, không trả count giả như đã hoàn tất khi chỉ enqueue. Không đăng ký SelfLearningWorker lịch in-memory cũ.
- [ ] GREEN I `FullyQualifiedName~LearningRunTests|FullyQualifiedName~LearningPublishTests`; U `FullyQualifiedName~SuggestionReviewTests`; build. MCP Run now fixture manual rồi auto theo snapshot test đã lưu, refresh/reconnect/job failure và xem suggestion result; chụp `T12-E-learning-job.png`.

**Done:** core runner kiểm chứng độc lập bằng SQL job và UI tối thiểu, dùng recorder/mode snapshot, không song song hai engine learning. **Ranh giới:** settings API/form và scheduled enqueue thuộc T13; không tự bật lịch trước settings có persistence.

## T13 / UI07 — Settings, Run now, schedule và giao diện learning (5 task)

### T13-A — Learning settings SQL, revision và form tối thiểu

**Phụ thuộc:** T12-E. **Trace:** LEARN-01; UI07/UI-AC-19/23.

**Files:** tạo Domain `KnowledgeBase/LearningSettings.cs`, API `Endpoints/LearningSettingsEndpoints.cs`, Web `features/settings/LearningSettings.tsx`, `tests/PharmaChat.IntegrationTests/KnowledgeBase/LearningSettingsTests.cs`; sửa AppDbContext/Program/SettingsPage/types; dùng settings table migration T12-A.

**Đầu ra / interfaces:** C10 GET/PUT persisted settings; default manual, intervalHours12, enable/disable/mode/revision/audit/next-last snapshot. Form `/settings?tab=learning` dùng staff policy; trạng thái enabled/nextRunAt phản ánh lịch đã persisted, không khẳng định scheduler đang chạy khi task C chưa đăng ký.

- [ ] RED SQL `Settings_DefaultManualTwelveHoursAndRestart`, `Settings_StaffTenantAndRevisionConflict`, `Settings_ModeChangeAuditedFutureRunsOnly`; assert GET không gọi LLM và 409 không làm mất form input.
- [ ] Implement tenant-scoped GET/PUT validation/revision/audit và bind run service snapshot T12-E tới persisted settings. Giữ provider LLM/embedding read-only; learning mode là policy nghiệp vụ, không cho sửa model/key/pricing/cap.
- [ ] Nối form enable/manual/auto/interval12/last-next/error vào SettingsPage, giải thích auto mọi nhóm khi đủ evidence; save pending disable đúng form và reload đọc lại SQL. Không dùng React state làm bằng chứng đã lưu.
- [ ] GREEN I `FullyQualifiedName~LearningSettingsTests|FullyQualifiedName~LearningRunTests`; frontend/backend build. MCP Sale save/manual→auto/disable, refresh/restart rồi đọc lại, thử stale tab 409; chụp `T13-A-settings-persisted.png`.

**Done:** settings SQL có revision/audit và form dùng được qua refresh/restart. **Ranh giới:** Run now endpoint/idempotency UX ở B, due scheduler đăng ký ở C; không biến nextRunAt thành client countdown polling.

### T13-B — Run now một đường chạy, một tenant một run active

**Phụ thuộc:** T13-A, T12-E. **Trace:** LEARN-01, JOB-01; UI07/UI-AC-19/22/23.

**Files:** sửa LearningSettingsEndpoints/LearningRunService/old Analyze adapter, LearningSettings/SelfLearning UI, JobProgress; mở rộng LearningRunTests và tạo `tests/PharmaChat.E2E.Tests/KnowledgeBase/LearningUiTests.cs`.

**Đầu ra / interfaces:** C10 `POST /api/settings/learning/run` trả job ID, same active run khi đang chạy; manual request ID riêng, không đổi scheduled slot. Settings và KB Run now dùng cùng service/job, compatibility Analyze không tạo engine thứ hai. Không tự thay `enabled` hoặc mode khi staff bấm Run now; run chụp policy đã lưu.

- [ ] RED SQL/E `RunNow_ConcurrentClicksReturnSameActiveJob`, `RunNow_RequestRetryAndLegacyAnalyzeShareService`, `RunNow_DoesNotShiftScheduleAndCapturesRevision`; assert hai tabs/hai staff không tạo hai run và lỗi mạng không tự resubmit.
- [ ] Mount canonical run route, unique/transaction active-run guard trong SQL cùng request dedupe; đối chiếu adapter Analyze và cập nhật mọi callers/DTO còn mong count synchronous. Run mới chụp settings, job hiện tại giữ mode revision cũ.
- [ ] Nối Run now/progress lên settings và KB, lưu job ID để reload/URL mở lại; disable/request pending chỉ UX, server vẫn chống trùng. UI chỉ đọc snapshot theo event/open/reconnect/focus/manual.
- [ ] GREEN I `FullyQualifiedName~LearningRunTests`; E `FullyQualifiedName~LearningUiTests`; build. MCP click Run now từ Settings rồi KB/hai tab, refresh và reconnect, xác nhận cùng job ID và scheduled time không đổi; chụp `T13-B-run-now.png`.

**Done:** canonical/manual/legacy triggers cùng một durable run và active-run SQL gate có bằng chứng race. **Ranh giới:** B không tự tạo lịch lặp; scheduled slot/restart thuộc C.

### T13-C — Scheduler SQL 12 giờ, dedupe slot và restart recovery

**Phụ thuộc:** T13-B. **Trace:** LEARN-01, JOB-01; UI07/UI-AC-19/22/23.

**Files:** sửa API `Services/SelfLearningWorker.cs`, LearningRunService/LearningSettings/Program; tạo `tests/PharmaChat.IntegrationTests/KnowledgeBase/LearningScheduleTests.cs`; cập nhật settings UI status/last-next nếu cần.

**Đầu ra / interfaces:** đăng ký worker thật chỉ enqueue due SQL job; C10 unique `(tenant,scheduled_slot)` + active-run guard + SQL lease/fence. Enqueue thành công persist `next_run_at = slot + 12h`; duplicate slot trả job cũ; crash phục hồi job. Run now dùng request key khác và không dời slot; lastRunAt phản ánh run execution được persist, không thời gian trình duyệt.

- [ ] RED fake clock + SQL `Schedule_RestartSameSlotOneJob`, `Schedule_DisabledNoEnqueue`, `Schedule_ManualRunAndDueSlotNeverConcurrent`, `Schedule_CrashEnqueueAndNextRunCommitAtomic`; assert next slot đúng 12h, không lost slot khi đang có active manual run và không chạy bù thành nhiều run song song.
- [ ] Thay vòng worker phân tích trực tiếp bằng due-row transaction/unique enqueue qua same service; cập nhật nextRunAt atomically cùng scheduled job và dùng checkpoint T12-E. Nếu một run khác active, giữ slot due để xét lại sau khi run kết thúc, không tự đánh dấu đã chạy slot chưa enqueue.
- [ ] Register scheduler theo host pattern test hiện có; fake clock/due loop thuộc server, không browser timer. UI bỏ copy cứng “00:00/12:00”, đọc SQL next/last và trạng thái job thực tế; notifications dùng event keys bền.
- [ ] GREEN I `FullyQualifiedName~LearningScheduleTests|FullyQualifiedName~LearningRunTests`; build. MCP với clock/DB test cho một slot due, disable/enable, restart worker/API và refresh settings thấy một run/next time đúng; chụp `T13-C-scheduler-restart.png`.

**Done:** scheduler đã đăng ký và chứng minh SQL dedupe/restart/enable/mode; không chỉ tồn tại class worker. **Ranh giới:** không thêm cron/framework mới, không tùy ý đổi mặc định12h hoặc chạy live data để chứng minh lịch.

### T13-D — Suggestions panel, evidence và toàn bộ full-group review UI

**Phụ thuộc:** T13-C, T12-A..E, T08-D. **Trace:** LEARN-01, KB-03; UI07/UI-AC-18/22/23/24.

**Files:** tạo Web `features/kb/SuggestionsPanel.tsx`; sửa KnowledgeBaseWorkspace/VersionDiff/kbApi/types/old SelfLearning route, SelfLearningEndpoints/DTO queries phần filter/count/detail, LearningUiTests và focused API list/ownership tests.

**Đầu ra / interfaces:** C9 list state `pending/approved/publishing/deployed/rejected`, filter nhóm/state/count server; detail target/scope/base/evidence/hiệu lực/reviewer/actor/time/reason; C8 full `.md` + diff. Pending edit/approve/reject qua API; source/base đổi hiện reason/diff mới, không client overwrite. Old learning route chuyển có kiểm soát vào panel, không tồn tại hai Run now khác semantics.

- [ ] RED E `Suggestions_FilterServerCountsAndAllStates`, `Suggestions_EvidenceFullMarkdownAndRejectReason`, `Suggestions_BaseConflictNoOverwrite`, `Suggestions_SourcePermissionAndNoPii`; assert approved không gắn deployed, file full-group giữ phần B không đổi và error không mất edit input.
- [ ] Implement panel/filters/detail/preview/actions theo UI spec9.2, giữ minimum controls đã làm ở T12 như implementation để tái sử dụng. Query keys tenant/group/state/suggestion/job; late response không đổi group hiện tại; 403/404/409/offline có hành vi rõ.
- [ ] Dùng shared progress/notification deep links nguồn có quyền; pending reason thật từ server, auto mọi nhóm có giải thích evidence; loại bỏ confidence/frequency làm gate và accuracy/QA controls còn sót trên UI cũ.
- [ ] GREEN E `FullyQualifiedName~LearningUiTests`; I `FullyQualifiedName~LearningPublishTests|FullyQualifiedName~SuggestionEvidenceApiTests`; frontend build. MCP manual edit/approve/reject reason, auto đủ/thiếu evidence và base conflict ở desktop/mobile/keyboard; chụp `T13-D-suggestion-evidence.png`/`T13-D-full-markdown-diff.png`.

**Done:** người dùng review đề xuất/full group thực sự được, thấy đúng state/reason/source và không suy deployed từ approve. **Ranh giới:** D không đổi reviewer/materializer policy để phù hợp UI; lỗi nghiệp vụ sửa tại service chủ sở hữu và thêm regression tương ứng.

### T13-E — Kết nối settings/progress/notifications và nghiệm thu UI07

**Phụ thuộc:** T13-D; T13-A/B/C và T12-A..E. **Trace:** LEARN-01, JOB-01, UX-01; UI07, UI-AC-18/19/22/23/24.

**Files:** sửa LearningSettings/SettingsPage/SuggestionsPanel/shared JobProgress/NotificationPanel/deep-link handling khi còn thiếu; mở rộng LearningUiTests/LearningScheduleTests/LearningPublishTests để cover recovery liên màn, không tạo subsystem mới.

**Đầu ra / interfaces:** C7–C10 liên tục từ settings→run→pending/manual/auto→publish/result→notification; mode saved áp dụng run mới, pending source/base có lý do; deep links mở đúng group/suggestion/job sau refresh/restart. Browser không polling; SQL remains authoritative khi mất event.

- [ ] RED targeted `LearningUi_RestartReconnectPreservesSettingsAndJob`, `LearningUi_NotificationDedupAndDeepLink`, `LearningUi_AutoModeRevisionDoesNotChangeRunningJob`; assert failed publish giữ old active, duplicate event không tạo notification/action trùng và unknown/offline không retry mutation mù.
- [ ] Hoàn thiện loading/empty/error/offline/403/404/409, job phase/error copy, next/last run và return focus liên Settings/KB/notifications; sửa phần wiring còn thiếu dựa trên failures trên, không viết lại core đã qua gate.
- [ ] GREEN I `FullyQualifiedName~LearningScheduleTests|FullyQualifiedName~LearningRunTests|FullyQualifiedName~LearningPublishTests`; U `FullyQualifiedName~SuggestionReviewTests|FullyQualifiedName~SuggestionMaterializerTests`; E `FullyQualifiedName~LearningUiTests`; frontend/backend build liên quan. MCP Sale/Admin tại 1440/1280/390px: save mode, Run now, manual review, conditional auto giá/tồn đủ và thiếu evidence, restart/reconnect, notification/deep link; chụp `UI07-learning-settings.png`, `UI07-suggestion-evidence.png`, `UI07-full-markdown-diff.png`.
- [ ] Ghi evidence phân biệt SQL/Qdrant/provider fake và phần live chưa kiểm chứng; chỉ đóng T12/T13/UI07 khi đủ gate của toàn bộ children. Bàn giao T14 giữ roadmap parent, không tự ghi Sheets/Meta hoặc bật learning live.

**Done:** UI07 và T12/T13 có evidence end-to-end trong phạm vi test; settings/scheduler/state/progress đều bền, không chỉ UI mock. **Ranh giới:** không thay T16/live acceptance, không thêm QA benchmark hay gate ngoài spec.

## Thứ tự phiên và phụ thuộc chéo

| Nhánh | Thứ tự mặc định một task/phiên | Đầu vào ngoài file này | Bàn giao |
|---|---|---|---|
| T07 | A → B → C → D → E | T06.5-D; T03/T06.3 dùng lại | T08-A; T09 dùng sources/full-group semantics sau T08-D |
| T08/UI04 | A → B → C → D | T07-E | T09-A theo ledger chính; T12 dùng C6/VersionDiff/storage/publish |
| T12 | A → B → C → D → E | T11-D; T06.3 recorder/resolver; T07 publish; T08 diff | T13-A |
| T13/UI07 | A → B → C → D → E | T12-E; UI shell/jobs/notifications đã có | T14-A theo ledger chính; T16 nghiệm thu toàn pilot |

Phụ thuộc kỹ thuật trực tiếp T12-C→T08-C, T12-D→T07-D/E và T13-D→T08-D vẫn được ghi dù roadmap đã đi qua. Chưa đủ dependency thì child ở pending dependency; đây không tạo yêu cầu phê duyệt mới cho phần đã được người dùng cho phép. Lịch cũ gom T07/T08 hoặc T12/T13 thành một phiên được thay bằng các phiên con ở bảng này; IDs parent và phạm vi không đổi.

## Coverage và tự review tài liệu

| Nguồn / yêu cầu | Children sở hữu bằng chứng khi triển khai |
|---|---|
| Completion §7: KB-01/02, một file/sáu types/10MiB/normalized Markdown/original storage/tenant | T07-A/B/C; T08-A/B; UI-AC-16/23 |
| Completion §7: immutable full-group versions, active null, archive/history, restore published | T07-A/D/E; T08-A/B/D; UI-AC-17 |
| Completion §7: CAS expected-active/content/generation, vectors verified, lease/retry/crash/old readers | T07-D/E; T08-D; KB-03/04/JOB-01/UI-AC-22 |
| Completion §13: documents 202, deploy/restore202, compare `from`/`to`, compatibility | T07-A/D/E; T08-C/D; cập nhật DTO/callers cùng task |
| Completion §8: resolved conversations, staff/document evidence, PII/compliance/hiệu lực, AI-only/private quote/historical stock | T12-A/B; T13-D; LEARN-01/CHAT-02/UI-AC-18 |
| Completion §8: all-group conditional auto, pending reason, reviewer/model/config, deterministic refs/schema | T12-B/E; T13-A/D/E; LEARN-01/AI-01–18 |
| Completion §8: full-group source `.md`, preserve unchanged content, base conflict, draft not embedded, deployed after activation | T12-C/D/E; T13-D/E; UI-AC-18/22 |
| Completion §8/§13: manual/auto/enable persisted,12h,next/last,Run now,SQL schedule/dedupe/restart | T13-A/B/C/E; UI-AC-19/22 |
| UI spec §9.1: group/content/documents/versions, unsaved guard, same-group compare, 409/reconnect | T08-A/B/C/D; UI04/UI-AC-16/17/22/23/24 |
| UI spec §9.2/§10: suggestion states/filter/server counts/evidence/full preview/actions and settings controls | T12 minimal inspection/actions; T13-A/B/D/E hoàn thiện UI07/UI-AC-18/19/22/23/24 |
| T06.3/AI design: same active generation/recorder/caching/attempt context, no provider editor/reindex rewrite | T07-D/E; T12-B/E; T13-E integration regression |
| Legacy audit TASK-07/09/19/20 | File map và mọi task sửa đúng phần thiếu; không đặt lại tiến độ KB/Admin/learning cũ về 0 |

**Review focus đã gắn test:** file MIME/encoding/expansion độc hại (T07-A/B/C); hai publish hoặc generation đổi giữa job (T07-D/E); request trễ sau đổi nhóm/unsaved editor (T08-A/B/C/D); private quote/tồn cũ/AI-only/evidence PII (T12-A/B/C/D); manual Run now đụng scheduled slot/restart/mode revision (T12-E/T13-A/B/C/E).

**Kết quả tự review plan:** 19 child có dependency, scope/files, interfaces, 2–5 bước, cases/filter, MCP interaction/screenshot, done và ranh giới kế tiếp. C1–C10 khớp parent contracts; generation T06.3 là dependency đã có, không bị phân rã lại. Không có task yêu cầu chạy test/ảnh ngay trong đợt viết tài liệu này, không có checkbox implementation được tự đánh dấu hoàn thành.
