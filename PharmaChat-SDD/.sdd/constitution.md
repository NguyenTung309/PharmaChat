# PharmaChat — Project Constitution

> Trang thai: DRAFT (v0.1) — ratify trong team review truoc khi merge main.
> 1 khi ratified, file nay **immutable** tru khi co RFC duoc approve.
> Path: .sdd/CONSTITUTION.md

---

## ARTICLE 1 — TECH STACK (immutable once ratified)

- **Backend**: .NET 8, C# 12, ASP.NET Core minimal APIs, EF Core 8 + Microsoft.EntityFrameworkCore.SqlServer.
- **AI / RAG**: Microsoft Semantic Kernel (orchestrator + RAG). Anthropic Claude Sonnet 4.6 qua IChatCompletionService.
- **LLM Config**: Cau hinh qua llm_configs table — **khong hardcode**. Primary: Claude Sonnet 4.6. Fallback: DeepSeek V4.
- **Database**: **Microsoft SQL Server 2022**. DDL trong deploy/migrations/0001_init.sql la source of truth. EF Core map toi — khong dung EnsureCreated hoac auto-generate schema.
- **Vector store**: SQL Server FTS (FULLTEXT) cho Phase 1. Qdrant la upgrade path khi can vector similarity.
- **Frontend**: React 19 + Vite + TypeScript + Tailwind.
- **Auth**: ASP.NET Core Identity + JWT Bearer.
- **Real-time**: SignalR (chat hub).
- **Observability**: Serilog (structured JSON).
- **Deploy**: Docker Compose (1 VPS 8GB RAM).

> Them dependency bat buoc can RFC truoc khi implement.

---

## ARTICLE 2 — CODING STANDARDS

- **Layout**: Clean Architecture — Domain → Application → Infrastructure → Api.
- **Domain**: zero external dependencies — khong EF, khong MediatR. Pure C#.
- **Naming**: PascalCase cho types, camelCase cho locals, snake_case cho SQL columns/tables.
- **Immutability**: ecord / init setters preferred. Aggregates expose mutations as methods, not public setters.
- **Soft delete**: Core entities carry deleted_at. EF Core global query filter.
- **Enums**: Stored as string in DB via HasConversion<string>(). Khong magic numbers.
- **Nullability**: Enabled project-wide. TreatWarningsAsErrors=true.
- **File size**: 400 LOC typical, 800 max. Split when split is natural.
- **No magic numbers** outside *Constants.cs hoac config sections.
- **Logging**: Always inject ILogger<T> via constructor DI.

---

## ARTICLE 3 — SECURITY POLICIES (non-negotiable)

- **No secrets in source.** Dung ppsettings.{env}.json placeholders + env vars + secret manager.
- **PII protection**: contacts.phone, contacts.email, raw message content KHONG duoc log. Chi log sanitized metadata.
- **Conversation purge**: Raw content purged sau **30 ngay**. Hashed audit record giu lai.
- **SQL**: Parameterized only — EF Core or Dapper. Khong string-concat SQL.
- **HTTPS / TLS 1.3** enforced on all public endpoints.
- **Webhook HMAC**: Meta webhook phai verify HMAC-SHA256 signature truoc khi deserialize. Fail → 401.
- **JWT**: Short-lived (15 min), refresh via httpOnly cookie. Lockout sau 5 failed logins.
- **Rate limiting**: Per-tenant on /api/*, per-IP on /webhook/*.
- **Stack traces**: Khong expose to client. Error responses use { errorCode, message, requestId }.

---

## ARTICLE 4 — GIT WORKFLOW

- Branch off main. Naming: eat/<scope>, ix/<scope>, chore/<scope>.
- Conventional commits: <type>(<scope>): <summary> — body explains *why*, not what.
- Squash on merge. PR must reference SPEC ID (SPEC-01, UC-A07, etc.).
- No force-push to main.
- Never --no-verify.

---

## ARTICLE 5 — TESTING REQUIREMENTS

- **TDD** on Domain + Application — write test first, then implementation.
- **Coverage floor**: 80% on Domain and Application. Reported in CI.
- **Test types**: xUnit (unit), Testcontainers (integration).
- Integration tests run against real SQL Server container — no mocks for DB.
- Every bug fix MUST include a regression test.

---

## ARTICLE 6 — AI AGENT RULES

- Agent reads prompts from kb_versions table — **khong hardcode prompts in code**.
- Agent traces written to gent_traces (immutable append-only).
- LLM monthly budget hard-cap **** at provider console + soft alert at 80%.
- LLM model used per request resolved from llm_configs — never hardcoded.
- Auto-escalation to human when KB confidence < threshold or detected sensitive intent.
- Compliance gate: bat buoc disclaimer, block Rx advice, escalation for severe symptoms.

---

## ARTICLE 7 — REVIEW PROCESS

- All PRs require:
  1. CI green (build, test, lint, dotnet format clean, 0 warnings).
  2. One human reviewer approval.
  3. Linked SPEC / UC ID.
  4. Updated docs/ if public contract changed.
- Security-sensitive PRs require 2 human approvers.
- DDL changes require review of deploy/migrations/ AND EF Core configuration alignment.

---

Ratified by: ___________________ (date: ____)
