# DocFlow

Event-driven document processing system — a learning / portfolio project.
A user uploads a document, processing runs asynchronously via **RabbitMQ + MassTransit**,
every state change is written to a **Kafka** audit log, and the UI gets live status updates over SignalR.

```
                ┌───────────────────────┐
 React (phase 5)│  docflow-web (Vite)   │◄──── SignalR (live statuses)
                └──────────┬────────────┘
                           │ REST
                ┌──────────▼────────────┐        ┌──────────────┐
                │   Documents.Api       │──EF───►│  SQL Server  │
                │ ASP.NET Core (.NET 10)│        │ (+ Outbox)   │
                └───┬──────────────┬────┘        └──────────────┘
      MassTransit   │              │  Confluent.Kafka
      (RabbitMQ)    │              │  topic: document-audit
                    ▼              ▼
   ┌──────────────────────┐   ┌─────────────────────┐
   │ Processing.Worker    │   │ Audit.Worker        │
   │ DocumentUploaded →   │   │ consumer group:     │
   │ DocumentProcessed    │   │ audit-writers       │
   └──────────────────────┘   └─────────────────────┘
```

## Requirements

- [.NET 10 SDK](https://dotnet.microsoft.com/download) (pinned in `global.json`)
- Docker Desktop (Compose v2+)

> **SQL Server needs at least 2 GB of RAM** for its container. On Docker Desktop check
> *Settings → Resources* (or the WSL 2 memory limit in `.wslconfig`), otherwise the container exits on startup.

## Quick start

```bash
# 1. Secrets for local infrastructure (.env is git-ignored)
cp .env.example .env          # then change the passwords

# 2. Infrastructure: SQL Server, RabbitMQ, Kafka, Kafka UI, Seq
docker compose up -d
docker compose ps             # sqlserver, rabbitmq, kafka should become "healthy"

# 3. Build, test, run the API
dotnet build
dotnet test
dotnet run --project src/DocFlow.Documents.Api
```

## Local URLs

| What | URL | Notes |
|---|---|---|
| Documents API health | http://localhost:5148/health | returns `Healthy` |
| RabbitMQ management UI | http://localhost:15672 | login from `.env` (`RABBITMQ_USER` / `RABBITMQ_PASSWORD`) |
| Kafka UI (kafbat) | http://localhost:8080 | cluster `docflow` |
| Seq UI | http://localhost:8081 | no auth in local dev |
| Seq ingestion | http://localhost:5341 | for the Serilog sink only, no UI |
| SQL Server | `localhost,1433` | user `sa`, password from `.env` |
| Kafka bootstrap (host apps) | `localhost:9092` | containers use `kafka:29092` |

Stop everything: `docker compose down` (add `-v` to also delete the data volumes).

## Solution layout

```
src/
  DocFlow.Contracts/          message records shared by all services
  DocFlow.Shared/             logging / health check extensions
  DocFlow.Documents.Api/      REST API, EF Core, outbox, Kafka producer
  DocFlow.Processing.Worker/  RabbitMQ consumers
  DocFlow.Audit.Worker/       Kafka consumer group → AuditLog
tests/
  DocFlow.Documents.Api.Tests/
  DocFlow.Processing.Worker.Tests/
  DocFlow.IntegrationTests/   Testcontainers
```

Build settings live in `Directory.Build.props` (nullable, warnings as errors, code style enforced in build);
NuGet versions are managed centrally in `Directory.Packages.props`.

## Roadmap

- [x] **Phase 0** — skeleton: solution, docker-compose infrastructure, `/health`
- [ ] **Phase 1** — RabbitMQ + MassTransit basic flow
- [ ] **Phase 2** — reliability: retry, redelivery, DLQ, transactional outbox, idempotency, CorrelationId logging
- [ ] **Phase 3** — Kafka audit log: partitions by key, consumer groups, manual offset commit
- [ ] **Phase 4** — tests (MassTransit Test Harness, Testcontainers) and GitHub Actions CI
- [ ] **Phase 5** — React + TypeScript front end with SignalR live statuses
