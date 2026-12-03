# KB originals and document ingestion

> Cleanup19/11/2026: xem [trạng thái và quy tắc kiểm chứng](../.sdd/CURRENT-STATE.md). PASS/count cũ là lịch sử; tests/evidence/prototype cũ đã xóa. Các ca/lệnh kiểm thử trong plan là yêu cầu cần tạo lại khi triển khai. Vị trí lưu screenshot/log/evidence theo AGENTS hiện hành, ưu tiên thư mục ngoài repo thay các đường dẫn evidence lịch sử bên dưới.

T07-A supports one `.txt` or `.md` file per request, up to **10 MiB (10485760 bytes)**. Text must be valid UTF-8; an optional UTF-8 BOM is removed and CRLF becomes LF in the draft. Original bytes are retained unchanged. Ingestion does not call an LLM, embed, or publish knowledge.

T07-B extends this same flow to `.docx` and `.xlsx`. Office files become Markdown drafts: DOCX paragraphs/tables remain in source order; XLSX sheets have separate headings and sparse columns remain in place. T07-C adds `.csv` and `.pdf`, completing six accepted extensions. Original bytes, request deduplication and active knowledge follow the same rules for all six. Extraction never publishes a draft.

## CSV input

- MIME is `text/csv`; absent MIME or `application/octet-stream` is accepted. Encoding must be strict UTF-8, with an optional UTF-8 BOM. ANSI/UTF-16 are not guessed.
- Comma, semicolon and tab are candidates. Quoted delimiters, doubled quotes and multiline quoted fields are parsed with .NET `TextFieldParser`. More than one valid multi-column interpretation fails as `document_csv_ambiguous`. Malformed quotes and inconsistent row widths fail as `document_csv_invalid`; records are never repaired or shifted.
- Empty leading/middle/trailing cells, whitespace, leading zeroes and formulas remain literal. There is no SKU/price/date inference or formula execution. Backslashes/pipes are escaped for Markdown and cell newlines become `<br>`. Blank physical records are skipped by the platform parser; quoted empty cells are retained. An entirely empty table fails.
- Limits: **100000 cells**, **262144 characters per logical record** (including quotes and embedded newlines), **16 MiB UTF-8 Markdown**. Record/cell bounds are checked before the quoted-field parser to avoid costly allocation/copying of long records. Over-limit files fail as a whole with `document_resource_limit`.

## PDF input and isolated worker

- MIME is `application/pdf`; absent MIME or `application/octet-stream` is accepted. `PdfPig 0.1.16` (Apache-2.0) reads text in page/content order, using `## Trang N` boundaries, LF and NFC normalization. Accessibility `ActualText` is honored. No OCR, network, LLM, layout/table reconstruction, attachment or annotation extraction occurs.
- Limits: **200 pages**, **16 MiB UTF-8 Markdown**, aggregate **64 MiB decoded streams**, **65536 bytes per predictor row**. Flate is decoded in bounded chunks before buffer growth; PNG predictors and 8-bit TIFF predictor2 are supported. ASCII85/ASCIIHex expansion is checked before the library decoder. Unsupported codecs (including LZW/RunLength) and packed TIFF predictors fail with a visible resource/support error. Ordinary modern compressed xref PDFs are supported and tested.
- A page containing images, vector paths or unreadable glyphs without extractable text rejects the whole document, including mixed scan/text PDFs. Truly blank pages may be skipped while retaining original page numbers. Scan-only/all-empty returns exactly **Tệp PDF chưa có văn bản có thể trích xuất**. Encrypted PDFs, including an empty user password, fail as `document_protected`; corrupt PDFs fail as `document_pdf_invalid`.
- PdfPig also allocates outside stream decoders (font maps, xref/page structures and form replay). Every PDF therefore runs in `PharmaChat.DocumentWorker`, a separate .NET8 process with **256 MiB managed heap**, **30-second deadline**, bounded diagnostic pipes, and one worker at a time per host. Timeout/crash/heap exhaustion returns `document_resource_limit`; cancellation terminates the child. The heap cap excludes native/runtime/process overhead and is not an OS sandbox or total RSS limit. Per-file temporary directories are private and removed after the child exits. Provider/database credentials are not inherited.
- Build/publish targets copy the worker DLL, deps and runtimeconfig beside each API/Agent/test host; the host already supplies the shared dependencies. Docker build sources include the worker and targets. Retain these three entry files in deployment artifacts. A missing/unstartable worker is a retryable infrastructure failure, not a bad document.
- PDF rendering order is the library's content order, not a guarantee of visual multi-column layout fidelity. For unsupported/over-limit PDF structures, export a simpler text PDF or use TXT/MD. Failures retain the immutable original and previous active version.

## Office input and resource limits

- DOCX MIME: `application/vnd.openxmlformats-officedocument.wordprocessingml.document`; XLSX MIME: `application/vnd.openxmlformats-officedocument.spreadsheetml.sheet`. Missing MIME or `application/octet-stream` is accepted, then the actual Office package is checked by the worker. A specific MIME for the wrong extension is rejected before storing a document.
- Office upload remains 10 MiB. Separate limits cap expanded ZIP bytes at **64 MiB**, ZIP entries at **2048**, XLSX actual/rendered cells at **100000**, and Office Markdown output at **16 MiB UTF-8**. Sparse table padding counts toward the rendered-cell budget. Inputs exceeding a limit fail as a whole; content is not silently truncated.
- Before SDK DOM loading, XML parts are bounded to depth **128** and **1000000 elements**, with at most **100000 worksheet rows**. Aggregate merged-cell area is capped at **100000**. XML parts are identified using OPC content types, including parts with non-XML filename suffixes; ZIP CRC and actual decompressed bytes are checked.
- Password-encrypted Office, corrupt/mismatched packages and unsupported Office formats are rejected. Plain worksheet editing protection is different from file encryption. External resources are not fetched and macros/formulas are not executed.
- DOCX headings, paragraphs, tables and merged-cell positions are retained. Readable constructs that cannot be represented safely, including embedded fields/drawings/altChunk, fail instead of being silently dropped. Blank tables alone do not make a nonempty document.
- XLSX includes hidden sheets in workbook order, rich/shared/inline strings, booleans, invariant numbers and dates normalized using the workbook's 1900/1904 date system. Invalid dates, conflicting/overlapping merges and unsupported external-dependent formulas are rejected. The fictitious 1900-02-29 serial is rejected.
- XLSX formula cells use saved cached values, including a saved empty string. Recalculate and save in Excel before upload. A missing cached value fails ingestion; external-dependent expressions in cells or workbook defined names are rejected. The parser cannot prove the freshness of a cached result.
- Office errors are terminal for that upload: `document_protected`, `document_invalid_package`, `document_resource_limit`, or `document_formula_uncached`. The original remains downloadable; upload a corrected file with a new request ID. The previous active version stays active and the failed draft cannot deploy.

## Storage and deployment

- Configure `Documents:RootPath` / `Documents__RootPath` outside webroot. The default is `<API content root>/App_Data/kb-originals`.
- The API process identity must have exclusive write access to this directory and its parents. Generated tenant/key paths and reparse-point checks protect HTTP inputs; filesystem permissions prevent another local process replacing a path between checks.
- Docker Compose mounts the named `kb-originals` volume at `/app/var/kb-originals`. Preserve this volume across container replacement. Do not run `docker compose down -v` against retained data.
- Back up **SQL and the originals volume together**. Pause uploads and job workers for a consistent snapshot. Restoring SQL without its matching files makes downloads/ingestion fail with `document_missing`; never silently recreate originals from normalized text.
- Migration `0009_kb_workspace.sql` is append-only. The migration runner can apply it to a database already containing `0014_ai_usage_events.sql`; migration history is keyed by filename. Existing computed UTF-8 `content_checksum` and version-number uniqueness are reused.

## API and retry semantics

`POST /api/kb/modules/{moduleId}/documents` accepts multipart `file` and nonempty GUID `requestId`; staff authorization and module ownership are required. `202 {documentId,versionId,jobId}` means the original is on disk and SQL committed document, new draft and durable job. It does not mean ingestion or publication has finished.

Retry an uncertain response with the **same request ID, module, filename, MIME and bytes**. SQL serializes the request and returns the existing IDs. Reusing the ID for different input returns `409 document_conflict`. New requests and legacy draft creation share a module lock for version allocation.

`GET /api/kb/modules/{moduleId}/documents` returns authorized metadata, raw SHA256 and ingestion state. `GET /api/kb/modules/{moduleId}/documents/{documentId}/download` is an authenticated attachment; there is no public static-file URL or storage key in the DTO. The tenant/module/version/job chain is checked again on download.

The legacy `/api/kb/versions/{id}/upload` route is an adapter for an owned, unpublished manual draft. It now returns **202 and a new version ID** through this same durable flow. It does not overwrite the referenced draft. Legacy callers should provide `requestId` for safe retries; an omitted ID is generated for compatibility. New callers should use the module endpoint.

Worker phases are validating → extracting → saving → completed. `ready` means a full replacement draft is available for review. Invalid text becomes a `failed` draft/job with a sanitized error; its original remains downloadable. Pending/failed drafts cannot be edited or deployed. The current active version remains unchanged. Upload a corrected file as a new request after a terminal validation failure.

Business writes check the job fence and unexpired lease in the same SQL transaction. A ready marker recovers a crash after the content commit, including on the final attempt; replay cannot overwrite later manual draft edits. Published history is protected by a domain guard and SQL trigger, including archived published versions.

## Interrupted requests and orphan files

Caught failures remove the request's unreferenced original where SQL can prove it is safe. An uncertain SQL result retains the file. Abrupt process termination between disk write and SQL commit can leave an unreferenced generated file or `.tmp`; this never marks an upload accepted or modifies active knowledge.

For reconciliation, stop all upload writers/workers, take a backup, and read `(tenant_id, storage_key)` from `kb_documents`. Compare this set with the configured private root. Remove only old `.tmp` or generated keys absent from that SQL snapshot, after confirming the full resolved path remains inside that root. Never reconcile from a stale replica or while writers are active. No automatic retention/deletion of referenced originals is implemented in T07-A.

## Reproduce verification

Run the commands from the implementation worktree with Docker Desktop available:

```powershell
$env:PHARMACHAT_SKIP_DOTENV='1'
dotnet test tests/PharmaChat.Api.Tests --filter "FullyQualifiedName~DocumentStorageTests|FullyQualifiedName~DocumentTextExtractorTests|FullyQualifiedName~KbServiceTests|FullyQualifiedName~SelfLearningServiceTests"
dotnet test tests/PharmaChat.IntegrationTests --filter "FullyQualifiedName~KbDocumentTests|FullyQualifiedName~KbIngestionTests|FullyQualifiedName~KbVersionWriterTests|FullyQualifiedName~MigrationUpgradeTests"
powershell -NoProfile -File scripts/test-ai-ui.ps1 -Filter "FullyQualifiedName~KbDocument|FullyQualifiedName~KbManagementTests"
```

The UI runner uses real SQL, Qdrant, API, Agent, WebSocket and a private originals directory under its temporary results folder. Provider responses are fixtures. See [runtime instructions — tham chiếu sau cleanup](../.sdd/CURRENT-STATE.md), [T07-A evidence — tham chiếu sau cleanup](../.sdd/CURRENT-STATE.md) and [T07-B Office evidence — tham chiếu sau cleanup](../.sdd/CURRENT-STATE.md) for measured results and screenshots. T07-B passed142 unit,29 SQL and22 E2E cases; after MCP disconnected, a local Playwright scenario completed the remaining screenshot/download checks.

T07-C acceptance: [CSV/PDF and six-format evidence — tham chiếu sau cleanup](../.sdd/CURRENT-STATE.md),194/194 affected unit,40/40 SQL,31/31 E2E,1/1 CLI scenario and five reviewed screenshots. Windows API/Agent publish contains the worker; both Dockerfiles built and the public extraction seam passed text/scan smoke in new isolated Linux containers. Missing worker is checked as IOException in both Windows publish outputs. Live deployment/provider checks are separate.
