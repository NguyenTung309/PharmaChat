# Export và nghiệm thu pilot — kế hoạch task theo phiên

> Cleanup19/11/2026: xem [trạng thái và quy tắc kiểm chứng](../CURRENT-STATE.md). PASS/count cũ là lịch sử; tests/evidence/prototype cũ đã xóa. Các ca/lệnh kiểm thử trong plan là yêu cầu cần tạo lại khi triển khai. Vị trí lưu screenshot/log/evidence theo AGENTS hiện hành, ưu tiên thư mục ngoài repo thay các đường dẫn evidence lịch sử bên dưới.

> **For agentic workers:** REQUIRED SUB-SKILL: dùng `superpowers:subagent-driven-development` hoặc `superpowers:executing-plans` khi thực thi, theo đúng task được giao trong phiên. Mỗi task con có một deliverable và gate riêng; checklist chỉ đánh dấu sau khi chạy kiểm chứng.

**Goal:** Chia T14–T16/UI08–UI09 thành các phần nhỏ, thường một task con mỗi phiên, để xuất đơn an toàn và nghiệm thu pilot có bằng chứng.

**Architecture:** Tái dùng query đơn T11, SQL jobs T03, shared SignalR/JobProgress/notifications đã có. XLSX là download có xác thực; Sheets là bản sao do worker ghi từ snapshot SQL, không làm thay đổi nghiệp vụ đơn. Nghiệm thu local, recovery, UI và live có trạng thái riêng.

**Tech Stack:** .NET 8, EF Core/SQL Server, Open XML SDK, Google Sheets REST + Google Auth stable, React/TypeScript/TanStack Query, xUnit, Playwright MCP.

**Spec:** [Completion design, mục 11–14](../specs/2026-10-28-pharmachat-completion-design.md), [parent T14–T16](2026-10-28-pharmachat-completion-plan.md), [UI spec, mục 7/11–14](../specs/2026-10-28-pharmachat-ui-spec.md), [UI08–UI09](2026-10-28-pharmachat-ui-plan.md). Endpoint, quyền, semantics và acceptance của các tài liệu này là hợp đồng nguồn; tài liệu này chỉ tách việc thực hiện.

## 1. Mở phiên và hợp đồng chung

- Đọc [SDD index](../README.md), task đang được giao và evidence dependency; kiểm tra `git worktree list`, `git status --short`. Implementation hiện ở `.worktrees/t01`, branch `feat/pharmachat-completion-t01`; xác minh lại trước khi sửa và giữ nguyên local changes. Mọi path code bên dưới tính từ root worktree đang triển khai.
- Root master ledger là nguồn trạng thái. Tất cả task bên dưới đang là kế hoạch; viết tài liệu này không chạy ứng dụng, không đóng T14/T15/T16 hoặc UI08/UI09. Child gate backend đạt không tự đóng phần UI tương ứng.
- Một phiên mặc định nhận một task con; chỉ tiếp tục task khác khi user yêu cầu và dependency đã đạt. Sau phiên ghi evidence của task con, phần chưa kiểm chứng và task tiếp theo. Không tự commit/push/deploy.
- Tenant từ JWT/job scope; API `staff` theo parent spec. Admin/Sale cùng dùng export; credential nghiệp vụ Sheets luôn write-only. LLM/embedding/key/giá/cap vẫn dev-only qua môi trường, không dùng form Sheets để mở provider editor.
- Excel dùng **toàn bộ kết quả** `q/status/from/to`; `page/pageSize` chỉ điều khiển bảng. Orders một dòng/order; Items một dòng/item nối bằng order code. Giữ schema cột parent, phone chuỗi có số 0 đầu, amount/quantity số, timestamps VN rõ; dữ liệu người dùng không tạo `CellFormula`.
- Sheets export chỉ khi staff bấm nút. Backend snapshot danh sách ID/revision **và dữ liệu xuất** trong SQL, không lấy danh sách từ trang hiện tại khi chọn toàn bộ filter. Worker không đọc lại order mới nhất để ghép nửa cũ/nửa mới; SQL order giữ nguyên dù Sheets lỗi.
- Tái dùng `GET /api/jobs/{id}`, shared `JobProgress`, `NotificationPanel`, `signalRClient`; `JobChanged` đọc đúng job và `NotificationsChanged` đọc lại notification sau commit. Đọc snapshot khi mở trang/event/reconnect/focus/manual; không polling hay fallback Long Polling.
- Mỗi implementation task phải có Playwright MCP headless: navigate → thao tác liên quan → screenshot app thật. Backend chưa có UI mới dùng smoke màn phụ thuộc và assertion API/SQL/file riêng; screenshot smoke không thay evidence UI08. MCP không có thì dùng fallback Playwright test theo AGENTS, ghi rõ hạn chế và screenshot artifact thực có.
- Test dùng tài khoản/DB/storage riêng, dữ liệu test có nhãn; không đọc/ghi `.env`, không đưa credential/PII thật vào output/ảnh. Lệnh là hướng dẫn thực thi tương lai; match 0 tests hoặc skip không phải PASS.
- Evidence task con: `docs/.sdd/evidence/YYYY-MM-DD-<child-id>.md`, ảnh `docs/.sdd/evidence/screenshots/<child-id>-<state>-<viewport>.png`; ghi branch/hash/local-diff, requirement IDs, lệnh/exit code/test count, UI interaction, screenshot, fake/live boundary.

### Hợp đồng được dùng lại và phần sẽ được tạo

| Hợp đồng | Nguồn và consumer |
|---|---|
| Orders filter `q,status,from,to,page,pageSize`; UTC `[from,to)` từ date VN; chỉ hai payment states | T11-A..D/UI06; T14/T15 dùng query normalizer và projection cùng nguồn, không fork logic search/date/status |
| `GET /api/orders/export.xlsx` → authenticated binary, filename `pharmachat-orders-YYYYMMDD.xlsx` | Parent T14/UI spec 11.1; T14-B nối UI08-A |
| `OrderWorkbookWriter.Write(IReadOnlyList<OrderExportRow> orders, IReadOnlyList<OrderItemExportRow> items)` → `byte[]` | Parent T14; T14-A sở hữu row DTO/projection workbook theo đúng schema parent; T14-B gọi writer |
| `GET/PUT/DELETE /api/settings/google-sheets`, `POST /api/settings/google-sheets/test` | Parent T15; T15-A sở hữu request/read DTO. Read DTO chỉ metadata, `hasCredential`, revision và sanitized status |
| `POST /api/orders/export/google-sheets` → 202 + job ID | Parent T15; T15-B tạo internal selection/filter/request-key service; T15-C mount endpoint cùng handler sẵn sàng; T15-D chỉ submit contract này |
| `IJobHandler.Kind`, `HandleAsync(BackgroundJob,JobExecutionContext,CancellationToken)`; `SqlJobStore.Enqueue`, `ReportProgressAsync` và lease/fence | Đã có T03; T15-B/C mở rộng đúng store/worker đang dùng, không tạo queue khác |
| Job DTO đang có `id,kind,status,attempts,maxAttempts,nextRunAt,progressPhase,completedCount,totalCount,errorCode` | `Endpoints/JobEndpoints.cs`, `components/JobProgress.tsx`; T15-C/D chỉ bổ sung result counts/link đã tenant-check nếu cần, đồng bộ DTO/callers/tests |

Tên type mới bên dưới là **thiết kế sẽ tạo trong task sở hữu**, không phải xác nhận đã có code. Trước thực thi kiểm tra file thực tại T11/T13 đã hoàn thành; giữ một định nghĩa chung cho filter/export DTO.

### Dependency và coverage

| Task con | Dependency bắt buộc | UI/acceptance sở hữu |
|---|---|---|
| T14-A | T11-D, T13-E theo thứ tự roadmap | Writer và UI-AC-20 phần file |
| T14-B | T14-A | UI08-A, UI-AC-20 và lỗi download |
| T15-A | T14-B, T03 nền jobs | UI08-B, connection/metadata/test-write |
| T15-B | T15-A, T11-D | Internal snapshot/enqueue service, SQL/test-host; chưa mount endpoint |
| T15-C | T15-B | Endpoint + handler được bật cùng nhau; single writer/upsert/recovery |
| T15-D | T15-C | UI08-C, selection/dialog/job realtime |
| T15-E | T15-D | UI08-D, UI-AC-20–23 tích hợp export |
| T16-A | T15-E và T01–T13 đã đạt, gồm T06.5-D | Local end-to-end các ca nghiệp vụ spec 14 |
| T16-B | T16-A | Recovery/security/regression/restore |
| T16-C | T16-A, T16-B, UI01–UI08 | UI09, UI-AC-01–33 và AI-01–18 matrix |
| T16-D | T16-B, T16-C | Live provider + vận hành; gate cuối T16/N6 |

## 2. T14 — Excel toàn bộ filter

### T14-A — Writer XLSX có thể đọc lại và an toàn text

**Deps:** T11-D và T13-E. **Deliverable:** writer dùng projection đơn đã chốt, có readback chứng minh đúng schema và cell types; chưa có nút download tích hợp.

**Files:** Tạo `src/shared/PharmaChat.Infrastructure/Exports/OrderWorkbookWriter.cs`, `src/shared/PharmaChat.Infrastructure/Exports/OrderExportRows.cs`, `tests/PharmaChat.Api.Tests/Orders/OrderWorkbookTests.cs`. Sửa `src/shared/PharmaChat.Infrastructure/PharmaChat.Infrastructure.csproj` chỉ khi cần; dùng OpenXml T07 đã thêm. Đọc `src/api/PharmaChat.Api/Services/Orders/OrderQueryService.cs` do T11 sở hữu, không di chuyển query sang writer.

**Interfaces:** Consumes export row projection T11, schema parent mục 11. Produces `OrderExportRow`, `OrderItemExportRow` và `OrderWorkbookWriter.Write(...) -> byte[]` cho T14-B; DTO giữ code/timestamps/customer/bank description và Items source snapshots, không chứa credential.

- [ ] Viết `OrderWorkbookTests` với 2 orders/3 items; phone `0900123456`; tên/địa chỉ/description chứa `=HYPERLINK(...)`, `+1`, `-1`, `@SUM(...)`; expected hai worksheets đúng header/thứ tự cột, 2/3 dòng dữ liệu và join đúng code.
- [ ] Chạy RED filter bên dưới; implement writer OpenXml: customer/phone/address/transfer description là cells text, amount/quantity là numeric nguyên, ngày VN đúng; không tạo `CellFormula` từ input. Readback mở `SpreadsheetDocument` và assert mọi `CellFormula` trống, phone giữ nguyên, line totals/order totals không đổi.
- [ ] Chạy GREEN cùng filter, build project ảnh hưởng; Playwright mở Orders thật, tìm phone test và mở detail, chụp `T14-A-orders-smoke-1440.png`. File bytes/readback là evidence writer; ảnh này chỉ chứng minh UI phụ thuộc còn hoạt động.

**Lệnh:** từ worktree root:

```powershell
dotnet test tests/PharmaChat.Api.Tests/PharmaChat.Api.Tests.csproj --filter "FullyQualifiedName~OrderWorkbookTests"
dotnet build src/shared/PharmaChat.Infrastructure/PharmaChat.Infrastructure.csproj --no-restore
```

**Gate:** file mở/đọc lại được, đúng số dòng/schema/types và không formula; phone số 0 đầu còn nguyên. T14/UI08 còn mở tới T14-B.

### T14-B — Endpoint/download authenticated và UI08-A

**Deps:** T14-A. **Deliverable:** staff tải XLSX toàn bộ filter hiện tại, lỗi giữ filter và không ảnh hưởng đơn.

**Files:** Tạo `src/api/PharmaChat.Api/Endpoints/OrderExportEndpoints.cs`, `tests/PharmaChat.IntegrationTests/Orders/OrderWorkbookApiTests.cs`, `tests/PharmaChat.E2E.Tests/Orders/OrderExportUiTests.cs`. Sửa `Program.cs`, `Services/Orders/OrderQueryService.cs`, `src/pharmachat-web/src/lib/ordersApi.ts`, `features/orders/OrdersPage.tsx`; tạo/sửa `features/orders/OrderExportDialog.tsx` cùng helper filter của T11 nếu cần. Đồng bộ DTO hiện hữu thay vì tạo filter thứ hai.

**Interfaces:** Consumes T11 filter/tenant authority và T14-A writer; produces `GET /api/orders/export.xlsx`, authenticated blob download. Bỏ page giới hạn ở server; size/query limit cấu hình trả lỗi rõ, giữ nguyên bộ lọc khi vượt giới hạn, không truncate. UI summary ghi toàn bộ filter và timezone, không dùng checked IDs cho Excel.

- [ ] RED với 31 kết quả qua 2 trang, order 3 items, ngày biên VN; endpoint phải xuất đủ 31 orders và đúng Items. Assert 401/403 theo auth, tenant B không lấy A, filter invalid được reject, lỗi vượt giới hạn rõ và không sửa order/event count. Regression Excel độc lập checked selection thuộc T15-E sau khi T15-D tạo selection UI.
- [ ] Nối endpoint với cùng query schema T11 và writer; client tải binary qua authenticated request, filename đúng, revoke blob URL sau dùng; credentials nằm trong header, không trong public URL. Loading/error chỉ đúng tác vụ export.
- [ ] GREEN API/readback + E2E `Excel_ExportsAllFilteredRows_NotOnlyCurrentPage`; Playwright lọc q/status/ngày → chuyển trang → Xuất Excel → kiểm tra download file/readback khớp 31 rows → gây lỗi giới hạn → filters còn nguyên; chụp `UI08-excel-export-1440.png` và `T14-B-export-error-390.png`.

**Lệnh:**

```powershell
dotnet test tests/PharmaChat.IntegrationTests/PharmaChat.IntegrationTests.csproj --filter "FullyQualifiedName~OrderWorkbookApiTests|FullyQualifiedName~OrderReportingTests"
dotnet test tests/PharmaChat.E2E.Tests/PharmaChat.E2E.Tests.csproj --filter "FullyQualifiedName~OrderExportUiTests.Excel"
```

Chạy `npm run build` tại `src/pharmachat-web`. **Gate:** UI-AC-20 đạt với real API/SQL và file thực; đóng T14/UI08-A, giữ Sheets/UI08 tổng thể mở.

## 3. T15 — Kết nối và ghi Google Sheets bằng jobs

### T15-A — Connection encrypted write-only và UI08-B

**Deps:** T14-B, nền tenant/jobs T03. **Deliverable:** Save/đọc metadata/Test/Disconnect có quyền, credential được mã hóa và không trả lại; thao tác ghi thử tách rõ.

**Files:** Tạo `deploy/migrations/0013_google_sheets.sql` theo parent; trước tạo xác minh migration kế tiếp để tránh trùng số, không sửa script đã applied. Tạo `src/shared/PharmaChat.Domain/Integrations/GoogleSheetsConnection.cs`, `src/api/PharmaChat.Api/Services/Exports/GoogleSheetsCredentialProtector.cs`, `Endpoints/GoogleSheetsEndpoints.cs`, `src/shared/PharmaChat.Infrastructure/Exports/GoogleSheetsClient.cs`, `features/settings/GoogleSheetsSettings.tsx`, `tests/PharmaChat.IntegrationTests/Exports/GoogleSheetsConnectionTests.cs`. Sửa `AppDbContext.cs`, `Program.cs`, `features/settings/SettingsPage.tsx`, shared API/types, Infrastructure csproj để thêm Google Auth stable nếu cần.

**Interfaces:** Consumes parent `GET/PUT/DELETE /api/settings/google-sheets` và `POST .../test`. Produces read DTO `{spreadsheetId,tabName,hasCredential,revision,status}` và server-only protected credential. `test` metadata mặc định read-only; request `mode: metadata|test_write` + `expectedRevision` tách thao tác `Ghi thử` có nhãn vùng thử cố định, không ghi đơn thật. `PUT` bỏ credential nghĩa giữ secret đang có; `DELETE` xóa secret, tăng revision. Mọi endpoint kiểm tra `staff` và tenant.

- [ ] RED: Sale/Admin cùng tenant được nghiệp vụ settings; tenant khác/unauth không đọc; GET/PUT/test error/log không có private key/token; Save/open form không gọi Google; Test metadata không gọi write, chỉ explicit `test_write` ghi vùng kiểm tra; 403/header sai/duplicate `order_code` trả lỗi sanitized.
- [ ] Tạo protector dùng ASP.NET Core Data Protection với purpose riêng cho tenant/connection và key ring bền được vận hành cấu hình; kiểm tra decrypt qua restart cùng key ring và lỗi mất key ring rõ ràng. T06 chỉ có env resolver, không phải SQL credential store; không tái dùng provider config entity cũ hoặc secret giả trong source.
- [ ] Implement Google Auth service-account OAuth qua thư viện stable; validate Spreadsheet ID/tab và managed header/schema. UI credential write-only, Save/Test metadata/Ghi thử/Disconnect; hiển thị Editor/share guidance, test-write target/vùng thử rõ, masked state. Test fixture/HTTP fake có nhãn, không tự probe lúc mount.
- [ ] GREEN SQL/encryption/HTTP fake tests; Playwright Settings Google Sheets → save credential giả qua môi trường test → reload chỉ còn `hasCredential` → Test metadata → explicit Ghi thử → Disconnect; assert fake read/write counters, chụp `UI08-sheets-settings-1440.png` và `T15-A-disconnected-390.png` sau khi xóa text credential khỏi form.

**Lệnh:**

```powershell
dotnet test tests/PharmaChat.IntegrationTests/PharmaChat.IntegrationTests.csproj --filter "FullyQualifiedName~GoogleSheetsConnectionTests|FullyQualifiedName~MigrationUpgradeTests"
dotnet test tests/PharmaChat.E2E.Tests/PharmaChat.E2E.Tests.csproj --filter "FullyQualifiedName~OrderExportUiTests.SheetsConnection"
```

Tạo cases `SheetsConnection*` trong `OrderExportUiTests.cs`; chạy frontend build. **Gate:** credential encrypted/write-only, key ring restart pass, không có write khi chỉ mở/Save/Test metadata. Fake chứng minh software; Google auth/live-write vẫn chưa kiểm chứng.

### T15-B — Snapshot SQL selection/filter và request-key idempotency

**Deps:** T15-A, T11-D. **Deliverable:** internal snapshot/enqueue service tạo đúng một durable snapshot/job cho một logical request, được kiểm tra trên SQL/test-host tách biệt. Production chưa mount export endpoint và không có caller enqueue kind mới vào queue đang chạy; chưa gọi Google.

**Files:** Tạo `src/shared/PharmaChat.Domain/Integrations/GoogleSheetsExportSnapshot.cs`, `src/api/PharmaChat.Api/Services/Exports/GoogleSheetsExportService.cs`, `Services/Exports/GoogleSheetsExportContracts.cs`, `tests/PharmaChat.IntegrationTests/Exports/GoogleSheetsExportSnapshotTests.cs`. Sửa migration T15 nếu chưa applied, hoặc thêm script kế tiếp nếu schema đã applied; `AppDbContext.cs` cho persisted snapshot rows. Endpoint mounting, production service/handler registration thuộc T15-C. Dùng persisted rows cho dữ liệu snapshot, không nhồi toàn bộ filtered PII vào `BackgroundJob.PayloadJson` có giới hạn hiện tại.

**Interfaces:** Consumes T11 query authority + T15-A connection/revision. Produces internal `GoogleSheetsExportService.CreateAsync(Guid tenantId, GoogleSheetsExportRequest request, CancellationToken ct) -> Task<GoogleSheetsExportReceipt>`. Request chứa `{requestId,connectionRevision,scope}`; `scope` là discriminated union `{kind:selected,orderIds:Guid[]}` hoặc `{kind:filtered,filter:{q,status,from,to}}`, không nhận cả hai. Receipt chứa `{jobId,snapshotId,totalCount}`. Cùng tenant/requestId + cùng payload trả receipt cũ; cùng key khác payload tạo conflict được T15-C map thành 409. T15-C dùng contract này cho endpoint 202 và recovery timeout; B chỉ gọi service trực tiếp trong isolated SQL/test-host với workers tắt, không cung cấp production/debug endpoint hoặc placeholder handler.

- [ ] RED: selected IDs chỉ thuộc tenant, unique, nonempty và còn hợp lệ; filtered 31 rows phải snapshot đủ 31 bất kể page; invalid/cross-tenant IDs reject cả request. Sau enqueue thay customer/status/revision của source, snapshot export vẫn giữ bộ ID/revision/giá trị tại thời điểm nhận.
- [ ] Tạo snapshot header/rows và `google_sheets_export` job trong một transaction đọc nhất quán, với request-key unique và resource limit rõ. Pin connection revision/Spreadsheet ID/tab trong header; payload job chỉ refs. Trong isolated test, mô phỏng caller không nhận receipt rồi gọi lại cùng key phải trả job cũ; không nhận client totals/rows làm authority.
- [ ] GREEN SQL concurrency hai service calls cùng key → 1 snapshot/1 job; transaction fail → không orphan job/rows. Test connection revision/disconnect invalid bị từ chối trước tạo snapshot; case đổi sau enqueue/claim thuộc T15-C. Test-host không chạy JobWorker; production route map/DI không kích hoạt service mới và không enqueue unknown-kind jobs vào running queue.
- [ ] Playwright mở Orders → tìm/lọc/chuyển trang, kiểm tra list/detail còn hoạt động, chụp `T15-B-orders-snapshot-smoke-1440.png`. Snapshot chỉ tạo bằng internal service trong isolated integration fixture; ảnh smoke không đóng UI08-C. Kiểm tra export endpoint chưa mount và running queue không phát sinh kind mới; T15-C bật endpoint/handler cùng một thay đổi sẵn sàng.

**Lệnh:**

```powershell
dotnet test tests/PharmaChat.IntegrationTests/PharmaChat.IntegrationTests.csproj --filter "FullyQualifiedName~GoogleSheetsExportSnapshotTests"
dotnet build src/api/PharmaChat.Api/PharmaChat.Api.csproj --no-restore
```

**Gate:** internal service có durable snapshot nhất quán + idempotent creation pass trên isolated SQL, SQL order không đổi. Production chưa có export endpoint/caller enqueue; không tồn tại unknown-kind work trong queue đang chạy. Activation endpoint 202 + handler là gate riêng T15-C.

### T15-C — Worker upsert theo mã đơn, single writer và ambiguous recovery

**Deps:** T15-B. **Deliverable:** endpoint 202 và handler hoàn chỉnh được kích hoạt cùng một thay đổi; worker xuất snapshot, chống duplicate khi retry/row moved/two jobs, progress/result bền và lỗi tách khỏi đơn.

**Files:** Tạo `src/api/PharmaChat.Api/Services/Jobs/GoogleSheetsExportJobHandler.cs`, `Services/Exports/GoogleSheetsConnectionLeaseStore.cs`, `tests/PharmaChat.IntegrationTests/Exports/GoogleSheetsExportTests.cs`; bổ sung schema lease/dispatch/progress vào migration kế tiếp nếu cần. Sửa `OrderExportEndpoints.cs` để mount Sheets endpoint, `Program.cs` để đăng ký internal service/ready handler và bật route trong cùng thay đổi, `GoogleSheetsClient.cs`, `SqlJobStore.cs` error-code allowlist/terminal events có phạm vi, `JobWorker.cs` registration/lane nếu cần, `JobEndpoints.cs`, `NotificationService.cs`; chỉ mở rộng job result DTO khi consumer thực cần counts/link.

**Interfaces:** Consumes `GoogleSheetsExportService.CreateAsync`/request/receipt và snapshot T15-B, `IJobHandler`/job fence T03. Produces mounted `POST /api/orders/export/google-sheets` với staff/tenant authority và response 202 `{jobId,snapshotId,totalCount}`; conflict request key map 409, retry cùng key/payload trả receipt cũ. Route chỉ xuất hiện cùng ready handler registration. Produces `google_sheets_export` progress/result gồm `completedCount,totalCount,succeededCount,failedCount`, phase/attempt/next retry/sanitized error, sheet link tenant-checked; không thêm job status giả để hiển thị partial. Partial biểu diễn bằng counts thật và status phù hợp với retry/terminal outcome. Worker ghi `valueInputOption=RAW`, phone/text là string, money/quantity là number.

- [ ] RED HTTP fake + SQL: export hai lần cùng `order_code` không tăng row count; existing row bị di chuyển vẫn update đúng code; duplicate keys/header sai dừng rõ; timeout sau remote đã append phải read key rồi update/skip, không append lại; 403/429 giữ order/status/events nguyên.
- [ ] Mount endpoint và đăng ký `GoogleSheetsExportService`/ready handler cùng thay đổi, không để server tạo 202 jobs khi thiếu handler. API+running-worker test: staff submit → đúng handler claim, không `handler_not_registered`; cùng request key sau response timeout trả job cũ; khác payload 409, cross-tenant reject; đổi/disconnect connection sau enqueue báo revision/reconnect và không ghi target khác. Không dùng placeholder handler hay debug production endpoint.
- [ ] Implement connection write lease/fence + durable dispatch intent và key-map read trước từng đợt upsert; existing key update current row, missing key append. Hai jobs cùng connection serialize, job stale mất fence không được mở thêm dispatch. Tái claim/restart đọc durable progress và reconcile remote keys trước tiếp tục, không dùng row index cache làm authority.
- [ ] Kiểm tra late remote completion: SQL fence không fence được HTTP đang in-flight. Append timeout/outcome chưa rõ giữ connection ở trạng thái cần reconcile; nếu chưa thấy key mà request cũ vẫn có thể hoàn tất, không suy ra chưa ghi để append lại hoặc cho job2 ghi mù. Chỉ tiếp tục sau outcome xác định; nếu không xác định được thì giữ lỗi/cần đối chiếu rõ. Test remote append trễ sau timeout và stale worker để chứng minh không duplicate, không gọi ambiguous thành success.
- [ ] Persist counts/outcome/notification cùng SQL mutation rồi publish `JobChanged` đúng job và `NotificationsChanged`; disconnect/mất quyền dừng an toàn, reconnect phải khớp snapshot target/revision. GREEN focused tests; Playwright mở chuông thật → Xem trạng thái job fake-backed → nhận event progress/retry/failure → refresh/reopen; chụp `T15-C-worker-progress-1440.png` và `T15-C-reconcile-required-1440.png`.

**Lệnh:**

```powershell
dotnet test tests/PharmaChat.IntegrationTests/PharmaChat.IntegrationTests.csproj --filter "FullyQualifiedName~GoogleSheetsExportTests|FullyQualifiedName~JobRecoveryTests"
dotnet build src/api/PharmaChat.Api/PharmaChat.Api.csproj --no-restore
```

**Gate:** mounted endpoint 202 và ready handler cùng hoạt động, không phát sinh `handler_not_registered`; deterministic fake chứng minh upsert, moved rows, remote-already-wrote/late completion, hai jobs và lease recovery; ambiguous chưa xác định không bị resend. Chưa có Google live evidence, T15 chưa đóng.

### T15-D — Orders selection/dialog và progress realtime — UI08-C

**Deps:** T15-C. **Deliverable:** staff hiểu và chọn đúng phạm vi xuất, một submit duy nhất, job theo dõi được sau dialog đóng/reload/reconnect.

**Files:** Sửa `features/orders/{OrdersPage.tsx,OrderExportDialog.tsx}`, `lib/ordersApi.ts`, shared filter/types T11, `components/JobProgress.tsx`, `features/inbox/NotificationPanel.tsx` khi cần; tái dùng `lib/signalRClient.ts`. Thêm cases trong `tests/PharmaChat.E2E.Tests/Orders/OrderExportUiTests.cs`; tạo `tests/PharmaChat.E2E.Tests/Orders/OrderExportRealtimeTests.cs` cho event/network assertions.

**Interfaces:** Consumes T15-A masked connection, request shape T15-B và mounted endpoint 202/job DTO T15-C. Produces UI08-C: checkboxes keyed by order ID, dialog `Các đơn đã chọn (N)` / `Tất cả đơn theo bộ lọc (N)`, tên bảng/tab, nhãn xuất lại cập nhật theo mã; job refs giữ request key đến khi server đã đối chiếu timeout. Excel luôn dùng filter độc lập selection.

- [ ] RED E2E: chọn row/current page; đổi q/status/from/to/page/pageSize phải clear selection + thông báo ngắn. Selected count từ valid IDs, filtered count từ server result total; không kết nối dẫn Settings google-sheets và không tạo job; stale response của filter A không ghi đè dialog B.
- [ ] Nối submit một request key/snapshot; disable double click, timeout đối chiếu cùng key/payload thay vì generate key mới. Đóng dialog không hủy job; URL/state lưu ref đủ để reopen từ SQL qua notification/reload; thành công link đúng bảng, partial/failure có counts thật và hướng reconnect.
- [ ] Dùng shared JobProgress/NotificationPanel, bổ sung phase/error copy Sheets có sanitized code; WebSocket-only shared connection. JobChanged chỉ invalidate job ID đúng, NotificationsChanged cập nhật chuông; reconnect/focus/manual đọc bù snapshot; không tạo interval data fetch/HTTP Google trong browser.
- [ ] GREEN E2E + frontend build; Playwright selected export → đóng dialog → chuông mở job → reload → filtered export → mất/kết nối lại WebSocket → failure permission, thao tác bàn phím/focus. Ghi network trace khoảng idle xác nhận không có đọc job/notification/orders định kỳ; chụp `UI08-sheets-dialog-1440.png`, `UI08-export-job-390.png`, `UI08-sheets-failure-1440.png`.

**Lệnh:**

```powershell
dotnet test tests/PharmaChat.E2E.Tests/PharmaChat.E2E.Tests.csproj --filter "FullyQualifiedName~OrderExportUiTests.Sheets|FullyQualifiedName~OrderExportRealtimeTests"
```

Chạy `npm run build` tại web. **Gate:** UI-AC-21/22 và states UI-AC-23 đạt trên backend thật + Google HTTP fake; UI08 còn integration closure T15-E.

### T15-E — Khép tích hợp export, quyền và độc lập nghiệp vụ — UI08-D

**Deps:** T15-D. **Deliverable:** evidence export thống nhất giữa Orders, file, snapshot, worker, notification; T15/UI08 software gate hoàn chỉnh.

**Files:** Mở rộng `GoogleSheetsExportTests.cs`, `GoogleSheetsConnectionTests.cs`, `GoogleSheetsExportSnapshotTests.cs`, `OrderExportUiTests.cs`, `OrderExportRealtimeTests.cs`; tạo evidence T15-E và UI08. Chỉ sửa production files theo bug có assertion cụ thể, không lặp lại toàn bộ implementations task trước.

**Interfaces:** Consumes tất cả T14/T15 contracts; produces acceptance mapping UI-AC-20–23 và fake/live matrix cho T16. Counts được đối chiếu bằng order IDs/code từ SQL snapshot, không so mỗi số hiển thị.

- [ ] Integration scenario real API/SQL/worker + fake Google: 31 filtered orders/2 pages, selected subset 2 IDs, Excel cả 31; E2E `Excel_IgnoresCheckedSelection_AfterSheetsSelectionExists` chọn 2 rows qua selection UI T15-D → Xuất Excel → đọc file đủ 31 orders, không chỉ 2 checked IDs. Tiếp tục export Sheets subset rồi filtered; remote row moved, remote-already-wrote timeout, 429/backoff và disconnect giữa job. Assert row keys/counts/content snapshot, job counts/notification dedupe, order/payment events không đổi.
- [ ] Negative auth/regression: tenant khác không đọc connection/snapshot/job hoặc xuất ID người khác; cookie/token đổi clear cache/selection; credential/error bodies không vào DTO/log/job payload/ảnh. Sheets lỗi vẫn tải Excel, mở Inbox và checkout được; retry request key giữ job cũ.
- [ ] Chạy focused suites/lệnh bên dưới; Playwright hai roles thao tác flow selected/filtered, reopen notification/reconnect và Excel khi Sheets403; chụp `T15-E-export-independent-1440.png`, `T15-E-export-mobile-390.png`. Kiểm network không browser append/polling, không request data khi idle.
- [ ] Ghi evidence UI08/T15: software gate nào đạt, HTTP fake scenario nào, SQL thật, Google service-account OAuth/Editor/live write đã hoặc chưa xác minh. Khi chưa có live credential giữ nhãn **Google live NOT VERIFIED**; không chuyển fake thành chứng nhận Google hoạt động.

**Lệnh:**

```powershell
dotnet test tests/PharmaChat.Api.Tests/PharmaChat.Api.Tests.csproj --filter "FullyQualifiedName~OrderWorkbookTests"
dotnet test tests/PharmaChat.IntegrationTests/PharmaChat.IntegrationTests.csproj --filter "FullyQualifiedName~GoogleSheets|FullyQualifiedName~OrderWorkbookApiTests"
dotnet test tests/PharmaChat.E2E.Tests/PharmaChat.E2E.Tests.csproj --filter "FullyQualifiedName~OrderExportUiTests|FullyQualifiedName~OrderExportRealtimeTests"
```

**Gate:** T15/UI08 software acceptance đạt, không lỗi export làm đổi state đơn; live gate chuyển đúng T16-D. Không cần credential Google thật để đóng các task local/fake trước đó.

## 4. T16/UI09 — Nghiệm thu theo từng phiên

### T16-A — End-to-end nghiệp vụ local thật, providers xác định

**Deps:** T15-E và T01–T13 đạt gate, gồm T06.5-D/UI03-C. **Deliverable:** luồng bán hàng/tri thức/cost/export local chạy qua API/SQL/Qdrant/Agent/worker thật, chỉ external providers là fake xác định có nhãn.

**Files:** Tạo `tests/PharmaChat.E2E.Tests/Orders/EndToEndSalesTests.cs`; mở rộng `PlaywrightFixture.cs`, E2E `Auth/LoginTests.cs`, `Chat/ChatTests.cs`, `KnowledgeBase/KbManagementTests.cs` cho dữ liệu test riêng; tạo evidence T16-A. Dùng fixtures SQL/Qdrant/provider fake hiện có, không mock API nghiệp vụ trong browser acceptance.

**Interfaces:** Consumes T01–T15 APIs, sales proposal/checkout/payment-report authority và full-group publish; produces assertions state/count/source refs cho spec 14 cases 1–7/9. Fake counter ghi actual external attempts để đối chiếu cost; không gọi local fake là Meta/LLM live.

- [ ] Chuẩn bị Docker SQL/Qdrant, API5000, Agent nội bộ, Vite3000; kiểm health cả body/dependency và đúng build/worktree. Tài khoản test đã rotate password, bank/KB/product/policy fixtures rõ; chưa có live configs vẫn chạy local được.
- [ ] E2E real business: upload/publish → hỏi sản phẩm active → collect tên/phone/address/quantity → AI tự tạo đúng một order → text+QR cùng bank/amount/code → report-paid từ tin đúng → Orders/Dashboard/Excel/Sheets fake cùng IDs/counts. QR decode độc lập, payment state vẫn self-report; replay không nhân đơn/notification.
- [ ] E2E takeover giữa Agent turn → stale result không action/send, hai staff human gửi được → resume; thiếu facts/Qdrant/provider/budget lỗi không bịa giá/tồn/đơn. Learning giá/tồn đủ evidence full-group publish giữ phần cũ; evidence thiếu/mâu thuẫn/AI-only pending. Cost USD/unknown/legacy/reserved/source links đúng AI design.
- [ ] Chạy focused E2E; Playwright MCP xuyên flow thật, thao tác takeover/QR/report/export/job/learning/cost; ảnh `T16-A-kb-1440.png`, `T16-A-inbox-qr-1440.png`, `T16-A-order-detail-1440.png`, `T16-A-export-job-1440.png`. Ghi exact SQL/provider boundary và giữ N6 mở chờ B–D.

**Lệnh:**

```powershell
dotnet test tests/PharmaChat.E2E.Tests/PharmaChat.E2E.Tests.csproj --filter "FullyQualifiedName~EndToEndSalesTests|FullyQualifiedName~OrderExportUiTests"
```

**Gate:** từng business transition có assertion server/SQL và UI screenshot, local không dùng business API mocks; fake boundaries đầy đủ. Chưa chứng minh delivery khách thật/provider billing.

### T16-B — Recovery, security, migration/restore và regression

**Deps:** T16-A. **Deliverable:** recovery không mất/nhân state, restore trên bản sao hoạt động; suites hiện hành có kết quả mới, risk còn lại được nêu rõ.

**Files:** Mở rộng tests hiện có `IntegrationTests/Jobs/JobRecoveryTests.cs`, `Meta/DurableWebhookWorkerTests.cs`, `KnowledgeBase/EmbeddingGenerationTests.cs`, `Security/AuthorizationApiTests.cs`, `Isolation/TenantIsolationTests.cs`, `Persistence/MigrationUpgradeTests.cs`, các tests checkout/learning/Sheets đã tạo; không tạo suite trùng khi đã có test tương đương. Sửa deployment health/storage config, startup warnings hoặc code chỉ khi regression chứng minh lỗi; tạo `docs/pilot-operations.md` phần backup/recovery và evidence T16-B.

**Interfaces:** Consumes SQL lease/fence/request uniqueness/active generation và stored secret/key-ring contracts; produces restore/recovery checklist có assertions cho orders/KB/jobs/usage/export/secret nghiệp vụ. Provider credentials luôn từ môi trường dev cấp, không phục hồi SQL provider config thành runtime authority.

- [ ] Trên DB/storage/key ring bản sao: backup → restore → fresh/legacy/tracked migrations; assert row count/IDs/active refs/usage/jobs còn nguyên và Sheets secret giải mã được. Thiếu key ring báo lỗi rõ, không ghi đè credential; không thử restore đè dữ liệu đang dùng.
- [ ] Failure matrix có assertion: webhook replay/API restart sau ACK, stale lease, Meta timeout→unknown không resend mù, takeover stale action, crash vector trước SQL/active flip, hai publish cùng base, budget reserve race, report duplicate/negative/multiple orders, learning stale base, Sheets ambiguous/two jobs/moved rows. Lỗi external không rollback final order/payment state.
- [ ] Chạy serial build/full suites ở dưới, web build/audit; ghi match counts/skip/exit codes và version thực. Full suite chạy một lần khi rủi ro tích hợp đã sẵn sàng; nếu sửa lỗi thì rerun focused tests và gate bị ảnh hưởng, không gộp counts từ nhiều lần thành một full-pass mới.
- [ ] Playwright trước/sau restart → reopen đúng conversation/order/job qua chuông → kiểm source/active version và lỗi/unknown thật → chụp `T16-B-recovery-job-1440.png`, `T16-B-preserved-order-1440.png`. Ghi startup/health/dependency failure có thật và trạng thái còn mở; không xóa test để pass.

**Lệnh:** từ worktree root, serial:

```powershell
dotnet build PharmaChat.sln --no-restore
dotnet test tests/PharmaChat.Api.Tests/PharmaChat.Api.Tests.csproj --no-build --no-restore
dotnet test tests/PharmaChat.IntegrationTests/PharmaChat.IntegrationTests.csproj --no-build --no-restore
dotnet test tests/PharmaChat.E2E.Tests/PharmaChat.E2E.Tests.csproj --no-build --no-restore
git diff --check
```

Từ `src/pharmachat-web`: `npm ci`, `npm run build`, `npm audit` theo từng lệnh. **Gate:** full result trung thực, không P0 bảo mật/nghiệp vụ; restore thực trên bản sao đạt, key material tách secret; environment failure giữ đúng gate mở.

### T16-C — Ma trận responsive/visual/accessibility và UI09

**Deps:** T16-A/B, UI01–UI08 và T06.5-D. **Deliverable:** mỗi UI-AC-01–33/AI-01–18 có test/screenshot/evidence; UI09 đạt local theo scope đã duyệt.

**Files:** Tạo `tests/PharmaChat.E2E.Tests/UI/PilotAcceptanceUiTests.cs`, evidence `YYYY-MM-DD-UI09.md` và acceptance matrix trong đó. Sửa selectors/flows và component chỉ cho discrepancy có repro. Đọc UI spec, UI scope mapping và UI sản phẩm hiện hành; prototype đã xóa theo yêu cầu19/11/2026.

**Interfaces:** Consumes actual routes/state của UI01–UI08, shared brand/layout/token, UI spec scope và AI accounting rules. Produces matrix `requirement → viewport/role/state → automated assertion → screenshot → verified/not-verified`; UI09 local verification độc lập với N6 live T16-D.

- [ ] Ma trận route Inbox/Orders/detail/Dashboard/KB/learning/AI costs/Settings/bell/jobs; hai roles Admin/Sale; 1440×900,1280×800,390×844. Chứng minh page không overflow; chỉ table được scroll ngang; composer và actions cuối luôn tới được, mobile mở/đóng panel đúng.
- [ ] Loading/empty/error/offline/403/404/409/stale/reconnect; keyboard/IME/focus trap/return focus/accessible names; copy text/QR/download; không chỉ dùng màu cho trạng thái tiền. UI error fixture phải có nhãn test và ghi rõ phần state được fault-inject, không che business API bằng mock để gọi whole E2E đạt.
- [ ] Visual compare app với local references về brand/font/palette/density/panel/table/composer và đối chiếu keep/adapt/remove; kiểm mọi control có hành vi đúng scope, không thêm shipping/approval/clinical tool/menu giả để giống prototype. Trace AI-01–18, UI-AC-26–33 tới accounting/status/network tests; không có polling data requests khi idle.
- [ ] Playwright MCP thực hiện ma trận và chụp app thật `UI09-<route>-<state>-<1440|1280|390>.png`; chạy focused suite, ghi discrepancy và sửa trước đóng affected row. Tổng hợp screenshot/test links cho toàn bộ IDs, tạo lại bằng chứng cho từng gate vì historical evidence đã xóa; không trình bày counts cũ như kết quả mới.

**Lệnh:**

```powershell
dotnet test tests/PharmaChat.E2E.Tests/PharmaChat.E2E.Tests.csproj --filter "FullyQualifiedName~PilotAcceptanceUiTests"
```

Chạy web build nếu có sửa component. **Gate:** mỗi acceptance ID trong phạm vi có bằng chứng phù hợp, local UI09 đạt và có screenshot ba viewports/hai roles; N6 còn mở nếu T16-D live/ops chưa đạt. Thiếu một row phải ghi rõ, không dùng ảnh Stitch thay implementation evidence.

### T16-D — Live provider và vận hành, tổng hợp gate cuối

**Deps:** T16-B/C. **Deliverable:** runbook vận hành đúng bản build và live evidence trong phạm vi được phép; chỉ đóng T16/N6 khi đủ parent gate, không buộc credential thật cho các task trước.

**Files:** Sửa `README.md`, `docs/deployment.md`, `docs/user-guide.md`, `HUONG_DAN_DOCKER.md`, `docs/pilot-operations.md`, health/storage/Compose hướng dẫn nếu mâu thuẫn; tạo `docs/.sdd/evidence/YYYY-MM-DD-pilot-verification.md`. Cập nhật master ledger qua root owner và UI ledger theo evidence. Không tạo CI/deploy pipeline mới chỉ để hoàn tất tài liệu.

**Interfaces:** Consumes local verified build, isolated environment/data/key ring và provider/Page/Sheet test đã cấu hình, quyền thực hiện outbound/write thực tế. Produces live matrix cho completion/embedding/Meta inbound+text+image/Google OAuth+Editor+upsert, ops backup/restore và limits; phân biệt HTTP khỏe với nghiệp vụ thành công.

- [ ] Hoàn thiện runbook từ T16-B: env LLM/embedding/internal auth, ngân hàng và policies, Sheets/key ring, một API instance, tenant scope, active version/generation/tồn snapshot, self-report, failed/unknown retry/reconcile, notification/jobs, backup/restore. Rà hướng dẫn cũ còn Redis/RabbitMQ/Q&A/accuracy/provider editor để hướng người dùng về active docs, giữ lịch sử có nhãn.
- [ ] Khi có cấu hình và authorization hiện hành cho provider/Page/Sheet test: một completion thật + embedding thật, inbound/outbound text/image Meta, Google read metadata + write/re-export cùng code. Kiểm body/usage/model/provider message ID, ảnh khách test nhận được, key/row thực không duplicate; HTTP200/container Running không tự đạt. Chỉ ghi thử dữ liệu test trong target đã chỉ định, chụp UI sau thao tác không chứa secrets.
- [ ] Nếu thiếu credential/Editor/Page/khả năng kết nối, ghi từng dòng **NOT VERIFIED** hoặc **PARTIAL** và nguyên nhân; hoàn thành runbook/evidence phần độc lập, giữ T16-D/N6 mở. Không hỏi xin lại quyền đã có; chỉ cần input khi thiếu một cấu hình/quyết định thật sự phụ thuộc, không làm gate phê duyệt mới cho local work đã được giao.
- [ ] Playwright MCP mở runtime/Inbox/order/job/Sheets settings sau probes được phép → xác minh cùng logical flow/live refs → chụp `T16-D-live-inbox-1440.png`, `T16-D-live-export-1440.png` và trạng thái provider test thích hợp. Tổng hợp exact build/hash/local-diff/test results/screenshot/live boundaries, limitations self-report/stock snapshot/unknown. Giữ changes local, không tự commit/push/deploy.

**Lệnh:** Không có command production/live tự động trong kế hoạch này. Tái dùng công cụ dev test/reindex theo `docs/operations/ai-provider-generations.md` và runbook đã chuẩn bị, đối chiếu target nonsecret trước khi chạy; filter local cho regression phát sinh:

```powershell
dotnet test tests/PharmaChat.IntegrationTests/PharmaChat.IntegrationTests.csproj --filter "FullyQualifiedName~ProviderConfigTests|FullyQualifiedName~EmbeddingGenerationTests|FullyQualifiedName~GoogleSheetsExportTests"
```

**Gate:** parent spec 14 đầy đủ, no P0, local+live+restore evidence đạt và giới hạn ghi đúng. Chưa xác minh đủ live thì pilot chỉ **local verified / live partial**, không gọi T16/N6 hoàn thành.

### Handoff vận hành chỉ đọc — GPT/Cockpit

Context được bàn giao ngày 29/10: người dùng muốn GPT qua Cockpit tại `http://localhost:54460/v1`. Worktree hiện có official `OpenAI` SDK `2.1.0-beta.2`; resolver chỉ chấp nhận HTTP loopback trong môi trường `Test`. Model ID, đơn giá, native/Docker/VPS và cách dịch vụ truy cập Cockpit còn chưa chốt; `localhost` trong container trỏ về container đó. Vì vậy chưa có chứng cứ endpoint này là provider production hợp lệ, completion/embedding đều hoạt động hoặc usage có giá chính xác. Key đã nêu trong trao đổi không lưu trong plan/source/evidence và không được chép lại.

T16-D đọc context này để báo đúng hạn chế. Chỉ việc kiểm tra tương thích/cấu hình thực tế theo yêu cầu hiện hành mới được thực hiện; đoạn handoff không mở thêm task đổi SDK/provider/resolver hay deploy và không chặn T14–T16-C chạy bằng fixtures xác định.

## 5. Đối chiếu scope trước khi giao phiên

| Yêu cầu nguồn | Task có gate |
|---|---|
| XLSX toàn filter; hai sheets; text/formula/phone/money/timezone/auth/limit | T14-A/B, UI08-A |
| Credential encrypted/write-only; stable Google Auth; metadata vs explicit write test; disconnect | T15-A, UI08-B |
| Selected vs filtered IDs/revisions/values; durable snapshot; internal request retry dedupe | T15-B; production endpoint activation cùng ready handler ở T15-C |
| Endpoint 202 + ready handler; upsert code; moved rows; timeout already wrote/late write; two writers; durable result | T15-C |
| Selection reset on query/page/pageSize; dialog/counts; reopen; WebSocket jobs/notifications/no polling | T15-D, UI08-C |
| Export errors độc lập order/checkout/Excel; tenant/security; fake/live clarity | T15-E, UI08-D |
| T01–T15 real-local business integration, active RAG/QR/report/learning/AI USD | T16-A |
| Recovery/races/migrations/backup+restore/key ring/full regression | T16-B |
| UI-AC-01–33/AI-01–18; responsive/visual/states/roles/keyboard/screenshots | T16-C, UI09 |
| Live completion/embedding/Meta/Sheets, ops runbook và N6 tổng hợp | T16-D |

Đọc task con được chọn và dependency evidence trước mỗi phiên; đánh dấu checkbox chỉ sau khi deliverable và mọi gate của chính task đó đạt. Parent T14 đóng sau B, T15/UI08 software đóng sau E, T16/N6 đóng sau D đủ live; kết quả partial giữ trạng thái rõ trong master ledger.
