# PharmaChat — Agent Instructions

## Canonical checkout

Implement in `.worktrees/t01` relative to repository root; if already there, stay
there. Inspect `git worktree list` and `git status --short` before editing. Preserve
uncommitted product work. Root contains Git, environment and protected migrations;
it no longer contains a second runnable application.

## Implementation scope

From the canonical checkout, read `docs/.sdd/README.md` and
`docs/.sdd/CURRENT-STATE.md`, then `docs/.sdd/plans/2026-10-29-session-task-plan.md`
and `docs/.sdd/plans/2026-11-17-batch-multi-agent-plan.md`. Load the selected child
detail and its spec dependencies. UI changes also require the retained UI spec
and UI plan. Existing product components and those contracts are the references.

The selected batch is the execution boundary. Complete children in dependency
order with verification and independent review. Use one code writer in the dirty
worktree; independent read-only preparation/review may run in parallel. Keep
business, UI and live-provider gates separate. VietQR integration remains deferred.

## Cleanup decision and verification

On 19/11/2026 the user authorized deletion of tests, demos, historical evidence,
legacy docs and build/cache while keeping product code, env, migrations/data and
upcoming plans. Historical ledger status is retained, not re-certified by cleanup.
Future plans still require meaningful verification; recreate needed checks rather
than assuming deleted test projects or screenshots exist.

After implementation, build affected product projects. Use Playwright MCP to
navigate, interact and capture a screenshot of the affected UI before declaring
completion. Reuse port 3000 if it belongs to the intended app; otherwise start Vite
from `src/pharmachat-web`. Save temporary screenshots/logs outside the repository
unless requested as deliverables. If MCP is unavailable, use a suitable CLI check
and state the limitation. A frontend-only check does not certify backend/live flows.

Protect `.git`, `.env`, migrations and SQL/Qdrant/original-document storage. Run
verification against isolated resources; starting the normal API can migrate and
bootstrap its configured database. Commit/push/deploy and live writes require the
user's authorization.
