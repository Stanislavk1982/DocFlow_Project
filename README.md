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

# 3. App secrets (same values as in .env), once per machine
dotnet user-secrets set "ConnectionStrings:DocumentsDb" "Server=localhost,1433;Database=DocFlow;User Id=sa;Password=<MSSQL_SA_PASSWORD>;TrustServerCertificate=True" --project src/DocFlow.Documents.Api
dotnet user-secrets set "RabbitMq:Username" "<RABBITMQ_USER>" --project src/DocFlow.Documents.Api
dotnet user-secrets set "RabbitMq:Password" "<RABBITMQ_PASSWORD>" --project src/DocFlow.Documents.Api
dotnet user-secrets set "RabbitMq:Username" "<RABBITMQ_USER>" --project src/DocFlow.Processing.Worker
dotnet user-secrets set "RabbitMq:Password" "<RABBITMQ_PASSWORD>" --project src/DocFlow.Processing.Worker

# 4. Database schema (dotnet-ef is a local tool, pinned in dotnet-tools.json)
dotnet tool restore
dotnet ef database update --project src/DocFlow.Documents.Api

# 5. Build, test, run (two terminals)
dotnet build
dotnet test
dotnet run --project src/DocFlow.Documents.Api --launch-profile http
dotnet run --project src/DocFlow.Processing.Worker
```

Instead of user-secrets you can use environment variables: `ConnectionStrings__DocumentsDb`, `RabbitMq__Username`, `RabbitMq__Password`.
Migrations are applied explicitly, not on startup: several instances would race each other,
and the app would need DDL permissions in production.

## Local URLs

| What | URL | Notes |
|---|---|---|
| Documents API (Scalar UI) | http://localhost:5148/scalar | Development only; OpenAPI at `/openapi/v1.json` |
| Liveness | http://localhost:5148/health | process is up, no dependency checks |
| Readiness | http://localhost:5148/health/ready | SQL Server + RabbitMQ bus; 503 when a dependency is down |
| RabbitMQ management UI | http://localhost:15672 | login from `.env` (`RABBITMQ_USER` / `RABBITMQ_PASSWORD`) |
| Kafka UI (kafbat) | http://localhost:8080 | cluster `docflow` |
| Seq UI | http://localhost:8081 | no auth in local dev |
| Seq ingestion | http://localhost:5341 | for the Serilog sink only, no UI |
| SQL Server | `localhost,1433` | user `sa`, password from `.env` |
| Kafka bootstrap (host apps) | `localhost:9092` | containers use `kafka:29092` |

Stop everything: `docker compose down` (add `-v` to also delete the data volumes).

## Phase 1: basic message flow

```
POST /documents ─► SQL: Document (Uploaded) ─► Publish DocumentUploaded
                                                     │ RabbitMQ
                                                     ▼
                                Processing.Worker: DocumentUploadedConsumer
                                (1-3 s fake work)  ─► Publish DocumentProcessed
                                                     │ RabbitMQ
                                                     ▼
                     Documents.Api: DocumentProcessedConsumer ─► SQL: Document (Processed)
```

| Endpoint | Result |
|---|---|
| `POST /documents` (multipart, field `file`, max 10 MB) | `202 Accepted`, `Location: /documents/{id}`; 400 ProblemDetails on validation errors |
| `GET /documents?take=50` | latest first, `take` 1..100 |
| `GET /documents/{id}` | 200 or 404 ProblemDetails |

202 instead of 201: the resource exists, but processing is asynchronous, so the client polls `Location`.

### RabbitMQ topology created by MassTransit

Observed in the management UI (*Exchanges*, *Queues*, bindings on each exchange):

| Exchange (fanout, durable) | Bound to | Created by |
|---|---|---|
| `DocFlow.Contracts:DocumentUploaded` | exchange `document-uploaded` | message type (publisher and consumer) |
| `document-uploaded` | queue `document-uploaded` | receive endpoint of `DocumentUploadedConsumer` |
| `DocFlow.Contracts:DocumentProcessed` | exchange `document-processed` | message type |
| `document-processed` | queue `document-processed` | receive endpoint of `DocumentProcessedConsumer` |

Takeaways:
- **Publish goes to the message-type exchange**, named after the .NET type (`Namespace:Type`). The publisher knows nothing about queues.
  Renaming a contract type or its namespace breaks routing, which is one more reason never to change published contracts.
- **Fanout everywhere**: routing is done by exchange-to-exchange bindings, not routing keys. A new subscriber
  (for example, a second service consuming `DocumentUploaded`) gets its own queue bound to the same type exchange
  and receives a copy of every event.
- **One queue per consumer endpoint**, named by the kebab-case formatter from the consumer class.
  Two instances of the same worker share one queue (competing consumers): each message goes to one of them.
- A message published while no queue is bound is dropped: the type exchange has no destination.
- `*_error` / `*_skipped` queues appear only after the first faulted / unroutable message (phase 2).
- Queues are `classic`. Quorum queues (replicated) are worth considering for production.

### Manual test

Requests are in [`DocFlow.Documents.Api.http`](src/DocFlow.Documents.Api/DocFlow.Documents.Api.http) (Rider / VS Code REST Client), or use `/scalar`.

1. Upload `samples/sample.pdf`: response is `202` with status `Uploaded`.
2. After 1-3 seconds `GET /documents/{id}`: status `Processed`, `pageCount`, `detectedLanguage` filled.
3. **Decoupling demo:** stop Processing.Worker, upload a document. In RabbitMQ UI the queue `document-uploaded`
   shows *Ready = 1* and the document stays `Uploaded`. Start the worker: the queue drains, status becomes `Processed`.
4. **Readiness demo:** `docker compose stop rabbitmq` → `/health/ready` returns `503 Degraded`, `/health` stays `200`.

### Known reliability gaps (fixed in phase 2)

| Where | Problem |
|---|---|
| `POST /documents`: `SaveChanges` then `Publish` | **Dual write.** A crash or broker outage between the two calls leaves the document `Uploaded` forever. A client retry after a 500 creates a duplicate document. |
| Both consumers | **No retry**: any transient error (SQL timeout, deadlock) sends the message straight to `*_error`. |
| `DocumentUploadedConsumer` | **At-least-once delivery**: a crash after `Publish` but before the ack means redelivery and a second `DocumentProcessed` with different random values. The event also leaves before the consumer completes (no outbox). |
| `DocumentProcessedConsumer` | No idempotency, no status-transition guard, no concurrency token: duplicates and late events overwrite state. Unknown document: message acked and lost. |
| Logs | `CorrelationId` is only in message bodies and some log lines, not in a log scope across services. |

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
- [x] **Phase 1** — RabbitMQ + MassTransit basic flow
- [ ] **Phase 2** — reliability: retry, redelivery, DLQ, transactional outbox, idempotency, CorrelationId logging
- [ ] **Phase 3** — Kafka audit log: partitions by key, consumer groups, manual offset commit
- [ ] **Phase 4** — tests (MassTransit Test Harness, Testcontainers) and GitHub Actions CI
- [ ] **Phase 5** — React + TypeScript front end with SignalR live statuses
