# T10-C/D execution — 23/11/2026

User authorization: implement T10-C and T10-D now; T10-B/VietQR later.

Ruling: the older B→C dependency is overridden for this execution. Create immutable orders and bank-text delivery only. QR availability is `not_integrated`; no synthetic QR, image job, or delivery success. T10-B, full UI05 and parent T10 remain open until QR acceptance. No live providers, production migrations, commit/push/deploy.

Canonical checkout: `.worktrees/t01`, preserve existing dirty product work. Baseline and temporary runtime/evidence are outside the repo at `%TEMP%/pharmachat-t10cd-20261123`. One writer; read-only contract preparation and final independent review.

## Tasks

1. C: additive migration after 0022, immutable order/item/event/source/bank snapshots; checked integer VND and PC+ULID. Reuse checkout only before catalog refresh, retain exact receipt conflict/replay barrier. Within current conversation/job/mode fence, validate sent quote and later consent, stage order+text/job+receipt+audit atomically. Legacy validated receipts remain inert. No manual create, no inventory deduction.
2. D: common payment-report service with actual inbound evidence and unambiguous order at evidence sequence. Reject negative/future/questions/other codes/old or foreign evidence. Serialize conversation→order; one transition/event/notification. Human route requires current human mode and expected mode revision; Agent uses existing fenced transaction.
3. UI/API: authorized detail, bounded cursor evidence, source preview and report dialog, snapshot totals/bank/delivery/disclaimer, Inbox/notification deep-links, existing realtime invalidation. No T11 list/dashboard.
4. Verification: meaningful RED→GREEN against isolated SQL, rollback/concurrency/tenant/auth/parser checks; affected builds, Playwright Admin/Sale desktop/mobile interaction and screenshots; independent review, focused fixes, handoff and ledger updates.

## Pre-flight shared interfaces

- C→D: immutable order IDs, source sequence, payment state and event uniqueness; D must not use mutable cart authority.
- C→delivery: reuse existing queue/text semantics, no generic third reply; QR intentionally absent.
- D→UI: typed OrderId notification and same detail/report route for future T11.

## Progress

- Baseline saved; no product changes before test RED.
- Schema RED reproduced before migration; checkout/claim tests expanded. Claim RED rejected unsafe third-person text after parser hardening (21 focused assertions).
- C/D implemented: snapshots/order/text/job/receipt and report/event/notification APIs/UI. SQL/API223 assertions reached fixture-ready; Playwright65 passed, Admin/Sale1440/1280/390. SQL after browser6/6/6 paid/events/notifications.
- Independent review0 Critical/2 Important. Fixed retry-captured reply and typed instruction OrderId; RED→GREEN artifacts outside repo. Extra browser RED→GREEN: native dialog focus restoration; mobile bounded scroll confirmed.
- Ruling: latest20 profile references stay bounded; direct SQL-authorized instruction OrderId retains historical links. Full list/history remains T11; cost is that T11 search/list is still unavailable.
- Ruling: conservative direct payment-claim grammar requires clarification for unsupported phrasing; never override actual source semantics from a staff-selected target.
- Reviewer declined VietQR/full UI05/UI06/T11/live/deploy and pending ledger. These remain open as explicitly deferred scopes, not acceptance claims.
- Handoff: [T10-CD](2026-11-23-T10-CD-handoff.md). Final build/cleanup results appended below after execution.

- Final: solution build0 warnings/errors; frontend build passes (existing bundle warning). Accepted backend223 and browser65 including durable notification reads. Owned API/Vite/SQL removed; ports3000/5000/14439 free, private fixture connection removed, owned screenshots/logs moved outside repo. Existing migrations unchanged; master21 closed/26 open;0 broken SDD links.
