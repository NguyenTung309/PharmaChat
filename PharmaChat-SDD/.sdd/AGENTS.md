# AGENTS.md — Context for AI Coding Agents

> PharmaChat: AI Agent Chat cho cong ty duoc pham
> Cap nhat: 2026-09-09 (sau brainstorming 25 cau)
> Path: .sdd/AGENTS.md

---

## Project Overview

PharmaChat la he thong AI Agent Chat su dung RAG de tu van ban hang 24/7 cho cong ty duoc pham (Huyen Song Khoe). AI 100% tu dong, KHONG co human fallback. Tich hop Meta Business Suite (Facebook Messenger, Instagram DM) chi cho chat. Su dung Claude Sonnet 4.6 + text-embedding-3-large + Qdrant.

## Tech Stack

- Backend: .NET 8, C# 12, ASP.NET Core minimal APIs, EF Core 8, SQL Server 2022
- Agent Service: .NET 8 gRPC, Microsoft Semantic Kernel
- AI: Claude Sonnet 4.6 (LLM) + text-embedding-3-large (embedding, 3072 dim)
- Vector Store: Qdrant Docker
- Frontend: React 19 + Vite + TypeScript + Tailwind
- Auth: ASP.NET Core Identity + JWT
- Real-time: SignalR
- Deploy: Docker Compose (1 VPS 8GB RAM)

## Key Files

- .sdd/CONTEXT.md — Business context, 25 decisions from brainstorming
- .sdd/constitution.md — Tech stack, coding standards, security policies
- .sdd/specs/ — 7 SPEC files (EARS notation)
- .sdd/TASKS.md — 24 tasks with dependencies
- docs/DESIGN_DOCUMENT.md — Full system design
- deploy/migrations/0001_init.sql — Database DDL (source of truth)

## Coding Rules

1. Domain layer: ZERO external dependencies (no EF, no MediatR)
2. All entities: snake_case in DB, PascalCase in C#
3. Soft delete via deleted_at + EF Core global query filter
4. Multi-tenant: tenant_id on EVERY tenant-scoped table
5. JWT: 15 min lifetime, refresh via httpOnly cookie
6. Webhook: HMAC-SHA256 verification with FixedTimeEquals
7. PII: Never log raw phone/email/message content
8. SQL: Parameterized only (EF Core or Dapper)
9. LLM: Never hardcode model name - resolve from llm_configs table
10. Compliance: Always append medical disclaimer for product mentions
11. AI Persona: "Chuyen gia Duoc si", nu 30-35, than thien + chuyen nghiep
12. AI: KHONG bao loi "minh khong chac chan" — luon tra loi confident
13. RAG: text-embedding-3-large (3072 dim) + Qdrant cosine search
14. Memory: Contact memory + toan bo chat history + vector search
15. Self-learning: FAQ + Pattern detection + Admin toggle

## Task Workflow

1. Pick a task from .sdd/TASKS.md (check dependencies first)
2. Read the relevant SPEC from .sdd/specs/
3. Write test first (TDD)
4. Implement
5. Run tests
6. Commit with SPEC reference

## Branch Naming

- feat/<scope> — new features
- fix/<scope> — bug fixes
- chore/<scope> — maintenance

## PR Requirements

- CI green (build + test)
- One human reviewer
- Linked SPEC ID in PR description
- Updated docs if public contract changed
