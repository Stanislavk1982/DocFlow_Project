# DocFlow: instructions for Claude Code

## Purpose
Learning/portfolio project. The owner (senior .NET dev) must be able to explain every line
in an interview. Prefer clarity over cleverness.

## Workflow (gated)
1. Before coding a phase step: short plan (files, classes, why) → wait for approval.
2. Implement in small commits (one checklist item = one commit, Conventional Commits).
3. After each step: run `dotnet build` and `dotnet test`; show results.
4. After each step: 3–5 line explanation "what this does and what an interviewer may ask about it".
5. Reviewer pass before finishing a phase: check idempotency, error handling, logging with CorrelationId.

## Tech rules
- .NET 10, nullable enabled, warnings as errors, file-scoped namespaces.
- MassTransit **8.x only** (v9 is commercially licensed). RabbitMQ transport.
- Kafka via Confluent.Kafka directly (no MassTransit Rider). Manual offset commit.
- EF Core + SQL Server; MassTransit EF Core transactional outbox in Documents.Api.
- Messages live in DocFlow.Contracts as immutable records; never change a published contract — add a new one.
- Every consumer must be idempotent.
- Tests: xUnit, MassTransit Test Harness for consumers, Testcontainers for integration.
- Frontend (phase 5): React + TypeScript + Vite, TanStack Query, @microsoft/signalr. Functional components + hooks, no class components. Keep it simple, no state-management library unless needed.
- No secrets in repo; use .env / user-secrets.

## Current phase
Phase 2 (Phases 0-1 done; update this line as phases complete).