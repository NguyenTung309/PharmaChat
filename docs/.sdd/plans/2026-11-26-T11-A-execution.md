# T11-A Orders list implementation plan

User approved the preceding analysis and authorized complete T11-A on26/11. Execute inline with Superpowers executing-plans/TDD; one writer, independent read-only final review. No further design approval is needed.

**Goal:** real tenant-authorized `/orders` query/filter/cards/table/paging and list→detail→back with preserved URL. T11-B/C/D, QR, dashboard, export/selection and live writes stay outside scope.

**Spec:** sales/orders child plan T11-A; UI spec7.1/7.2 and UI plan UI06 query contract. Preserve canonical dirty checkout and existing C/D contracts. External baseline/artifacts: `%TEMP%/pharmachat-t11a-20261126`.

## Shared interfaces and rulings

- GET `/api/orders`: q/status/from/to/page/pageSize; UTC half-open range; sizes10/25/50/100, default25 and30VN days including today. Absent from/to defaults together; malformed API parameters return400. Frontend malformed URL values normalize safely; reversed valid dates remain field errors without a request.
- `OrderQueryService.GetAsync(OrdersQuery,ct)` returns items/total/page/pageSize/from/to and summary(totalOrders,awaitingPayment,customerReportedPaid,customerReportedPaidValueVnd). Counts before status; table after status. Snapshot name/phone, product preview/count only; no full address/raw snapshot in list.
- Materialize one parameterized SQL cohort before summary/status/page and project items only for selected page. Explicit tenant predicate; sums decimal(38,0) returned as strings; stable created_at DESC,id DESC. No schema change is required by this task.
- Ruling: valid out-of-range page clamps to last page (or1 when empty), with response page reflected in URL; malformed URL page defaults1. Cost: an obsolete page link moves to the remaining last page.
- Keep existing PaymentStatus alias; export OrderPaymentStatus, OrdersQuery, OrderExportFilter from ordersApi. Existing BigInt formatter and shared shell are reused.
- Add a bounded list-query back link to existing detail using only allowed filter keys, no arbitrary return URL. Full detail expansion remains T11-B.

## Tasks

1. RED real SQL fixture + actual GET handler: missing list route fails200 assertion. Add search/snapshot/wildcard/date/status/cohort/large-money/pagination/auth checks in `tests/PharmaChat.Orders.Checks`; pure filter tests with Node built-ins. Do not restore deleted historical test projects.
2. Implement OrderQueryService, DTOs and GET handler. SQL expectations: one order3items count1; page2 summary equal page1; excluded endpoint of `[from,to)`; wrong tenant0; decimal sum above long exact. Run focused checks GREEN.
3. Implement orderFilters.ts and OrdersPage/OrderFilters, route/sidebar/header, direct detail back link. Test default VN dates, strict malformed/overflow values, long ranges, status/sizes, normalized URL roundtrip. Query key includes tenant+all filters, consume AbortSignal; debounce300ms and merge rapid URL changes. Loading/empty/error/offline never display fabricated zeros.
4. Build product projects/frontend, run existing payment regression harness and new focused API checks against own SQL only. Playwright Admin/Sale1440/1280/390: URL/search/status/date/pageSize/page/refresh/reset/detail/back, race/empty/error/offline and no forbidden controls; screenshots outside repo. Independent review and RED→GREEN fixes. Final ledger/status/handoff and owned-runtime cleanup.

## Review focus

- JSON PascalCase and code binary collation; literal wildcard search and phone leading0.
- Aggregates before joins/status/paging, overflow beyond bigint, same materialized cohort.
- UTC/VN boundaries and invalid dates/URL numeric overflow; no AI Usage366-day cap.
- Stale/aborted requests, rapid debounced search with status/back changes; safe detail return path.
- Tenant/auth boundaries, stale/offline data honesty and keyboard/mobile behavior.

## Progress

- Baseline copied before edits, canonical branch/worktree verified. Only T11-A authorized.
- Task1 complete: missing GET route produced the intended RED;5 filter assertions RED before implementation, then5 GREEN. Fixture default-cohort assertions use q=Khách to separate fixed2026 boundary fixtures from the rolling current30day period.
- Task2 complete:61 SQL/API assertions GREEN; one paid and one awaiting order each have3items, wildcard fixtures include an unrelated row, and VND aggregate exceeds bigint.
- Task3 complete: Orders list, shared filters/types/navigation/back link implemented; no new dependency or migration.
- Final review fix pass: two Important findings (mobile dates too narrow; invalid local date not synchronized after same-range reset/preset/history). Added5 browser edge assertions and observed all5 RED before fixes. Tùy chọn initially snapped back; treated as a functional preset requirement and fixed in the same local-state change.
- Task4 verification complete: final63 Orders SQL/API,5filter,223payment regression,115main+5edge Playwright. Product solution0warnings/errors; frontend build passed with retained bundle warning. Independent final review0Critical/2Important/1Minor; all findings fixed, no deferred minor. Migration20/20 hashes match baseline.
- Ruling: keep existing linked worktree/branch and uncommitted changes; no commit/integration menu because publication/merge is outside the authorized child. Keep external baseline and handoff as the record, rather than commit history or an in-repo scratch workspace.
- Ruling: Tùy chọn behavior is part of the promised preset contract despite review Minor grading; fixed alongside local-date synchronization. Cost if left: chosen option immediately contradicts the displayed control.
- Cleanup complete: owned API/Vite stopped, browser closed, SQL container+fixture volume removed after checking exact container ID, private connection deleted;0listeners3000/5000/14439. Browser artifacts moved outside repo; retained external baseline for preserved dirty-work audit. No publication/integration or live writes.
