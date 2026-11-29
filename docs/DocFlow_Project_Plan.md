# DocFlow: учебный проект с брокерами сообщений (план и спецификация)

> **Как пользоваться.** Создай репозиторий `docflow` на GitHub и положи этот файл в корень. Блок «CLAUDE.md» в конце скопируй в отдельный файл `CLAUDE.md`, тогда Claude Code будет работать по этим правилам.
> Делай фазы по порядку. Каждая фаза заканчивается рабочим состоянием и коммитом, поэтому проект можно показывать после любой из них.

---

## 1. Зачем этот проект

| Цель | Что закрывает |
|---|---|
| RabbitMQ + MassTransit | В вакансиях (Gemicle и др.) брокеры обязательны |
| Kafka (producer/consumer, consumer groups) | То же, плюс вопросы на собеседовании про партиции и offset |
| Outbox, retry, DLQ, идемпотентность | Стандартные вопросы senior-уровня про надёжную доставку |
| React + TypeScript фронт (фаза 5) | Чтобы подаваться на Full Stack вакансии с реальным примером |
| Docker Compose, GitHub Actions, тесты | Показывает инженерную культуру |

**Предметная область** близка к твоему опыту в iQbusiness: обработка документов. Пользователь загружает документ, дальше идёт асинхронная обработка (извлечение метаданных, проверка), а статус обновляется в UI в реальном времени. На собеседовании это легко связать с реальным опытом: «я работал с enterprise document management platform, и в пет-проекте переосмыслил обработку через события».

---

## 2. Архитектура

```
                ┌───────────────────────┐
  React (фаза 5)│  docflow-web (Vite)   │◄──── SignalR (live статусы)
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
   │ consumer: Document-  │   │ consumer group:     │
   │ Uploaded → обработка │   │ audit-writers       │
   │ → DocumentProcessed  │   │ → таблица AuditLog  │
   └──────────┬───────────┘   └─────────────────────┘
              │ DocumentProcessed / DocumentFailed
              ▼
   ┌──────────────────────┐
   │ Notifications (в Api │
   │ или отдельный сервис)│──► SignalR hub ──► фронт
   └──────────────────────┘
```

**Почему два брокера в одном проекте** (это частый вопрос, ответ стоит выучить):
- **RabbitMQ** нужен для *команд и рабочих задач*. Здесь важны маршрутизация, retry и DLQ, а каждое сообщение должен обработать один consumer.
- **Kafka** нужна для *журнала событий*: аудит, аналитика, повторное чтение истории (replay). Несколько независимых consumer group читают одни и те же события, и порядок сохраняется внутри партиции.

---

## 3. Стек и версии

| Слой | Технология | Комментарий |
|---|---|---|
| Backend | .NET 10 (LTS), ASP.NET Core Minimal API или Controllers | Controllers тебе привычнее, это нормально |
| ORM / БД | EF Core + SQL Server 2022 (Docker) | Знакомый стек |
| Шина | **MassTransit 8.x** + RabbitMQ 4 (management image) | **Важно:** MassTransit v9 стал коммерческим. Бери 8.x, он под open-source лицензией |
| Kafka | Apache Kafka (KRaft, без ZooKeeper) + **Confluent.Kafka** напрямую | Без MassTransit Rider, чтобы руками понять producer/consumer/offset |
| Real-time | SignalR | Пригодится и для фронта |
| Тесты | xUnit, MassTransit Test Harness, Testcontainers | Testcontainers поднимают RabbitMQ/Kafka/SQL в тестах |
| Наблюдаемость | Health checks, Serilog → Seq; OpenTelemetry (опционально) | Seq бесплатный, удобен для демонстрации |
| Frontend (фаза 5) | React 19 + TypeScript + Vite, TanStack Query, `@microsoft/signalr` | React встречается в израильских Full Stack вакансиях чаще всего |
| Инфраструктура | Docker Compose, GitHub Actions | |

---

## 4. Структура решения

```
docflow/
├─ CLAUDE.md
├─ README.md                  ← схема, как запустить, скриншоты
├─ docker-compose.yml
├─ .github/workflows/ci.yml
├─ src/
│  ├─ DocFlow.Contracts/      ← сообщения (record'ы), общие для всех сервисов
│  ├─ DocFlow.Documents.Api/
│  ├─ DocFlow.Processing.Worker/
│  ├─ DocFlow.Audit.Worker/
│  └─ DocFlow.Shared/         ← расширения для логирования, health checks
├─ tests/
│  ├─ DocFlow.Documents.Api.Tests/
│  ├─ DocFlow.Processing.Worker.Tests/
│  └─ DocFlow.IntegrationTests/   ← Testcontainers
└─ web/                       ← фаза 5: React-приложение
```

### Контракты сообщений (`DocFlow.Contracts`)

```csharp
public record DocumentUploaded(Guid DocumentId, string FileName, long SizeBytes,
                               string ContentType, Guid CorrelationId, DateTime UploadedAtUtc);

public record DocumentProcessed(Guid DocumentId, int PageCount, string DetectedLanguage,
                                Guid CorrelationId, DateTime ProcessedAtUtc);

public record DocumentProcessingFailed(Guid DocumentId, string Reason,
                                       Guid CorrelationId, DateTime FailedAtUtc);

// Kafka (JSON в топике document-audit, ключ = DocumentId)
public record AuditEvent(Guid DocumentId, string EventType, string? UserId,
                         DateTime OccurredAtUtc, string PayloadJson);
```

---

## 5. Фазы

### Фаза 0. Каркас (≈1–2 часа)
- [ ] Solution, проекты, `Directory.Build.props` (nullable, warnings as errors)
- [ ] `docker-compose.yml`: SQL Server, RabbitMQ (порты 5672 и 15672), Kafka (KRaft), Kafka UI (provectuslabs/kafka-ui), Seq
- [ ] Health checks `/health` в Api
- [ ] README: как запустить (`docker compose up -d`, `dotnet run`)

**Готово, когда** `docker compose up` поднимает инфраструктуру, а RabbitMQ UI открывается на `localhost:15672`.

### Фаза 1. RabbitMQ + MassTransit, базовый поток (≈3–4 часа)
- [ ] `POST /documents` сохраняет запись (статус `Uploaded`) и публикует `DocumentUploaded`
- [ ] `GET /documents`, `GET /documents/{id}` отдают статус
- [ ] `Processing.Worker`: `DocumentUploadedConsumer` имитирует обработку (Task.Delay, случайное число страниц, язык), публикует `DocumentProcessed`, Api обновляет статус на `Processed`
- [ ] Посмотреть в RabbitMQ UI, какие exchange и queue создал MassTransit (fanout exchange по типу сообщения), и записать вывод в README

**Готово, когда** после загрузки документа через Swagger его статус через пару секунд становится `Processed`.

### Фаза 2. Надёжность (≈3–4 часа). Это главное для собеседований
- [ ] **Retry**: `UseMessageRetry(r => r.Intervals(...))`; плюс **redelivery** (отложенная повторная доставка)
- [ ] **DLQ**: если файл называется `fail*.pdf`, бросать исключение; после всех retry сообщение должно попасть в очередь `*_error`. Посмотреть его в UI
- [ ] Публиковать `DocumentProcessingFailed`, статус `Failed`
- [ ] **Transactional Outbox** (MassTransit EF Core Outbox): запись в БД и публикация события атомарны. Проверить: выключить RabbitMQ, загрузить документ, включить RabbitMQ, событие уходит
- [ ] **Идемпотентность** consumer'а: таблица `ProcessedMessages(MessageId)` или проверка статуса. Повторная доставка не должна обрабатывать документ второй раз
- [ ] `CorrelationId` в логах всех сервисов (Serilog + Seq)

**Готово, когда** можешь продемонстрировать retry, DLQ, outbox (с выключенным брокером) и повторную доставку без дублей.

### Фаза 3. Kafka, журнал аудита (≈3–4 часа)
- [ ] Топик `document-audit` с **3 партициями**, ключ = `DocumentId`. Объяснить себе: все события одного документа попадают в одну партицию, поэтому их порядок сохраняется
- [ ] Producer в Api: `IProducer<string, string>`, `Acks = All`, `EnableIdempotence = true`
- [ ] `Audit.Worker`: consumer group `audit-writers`, **ручной commit offset** после записи в БД (`EnableAutoCommit = false`)
- [ ] Запустить 2 экземпляра Audit.Worker и посмотреть в Kafka UI, как распределились партиции (rebalance)
- [ ] Второй consumer group `audit-stats` (например, считает документы по дням), чтобы показать: одни события читают независимые группы
- [ ] `GET /documents/{id}/audit` отдаёт историю событий

**Готово, когда** история документа видна через API, а при двух воркерах партиции делятся между ними.

### Фаза 4. Тесты и CI (≈2–3 часа)
- [ ] Unit: consumer'ы через **MassTransit Test Harness** (`harness.Consumed.Any<DocumentUploaded>()`)
- [ ] Integration: **Testcontainers** (RabbitMQ, Kafka, MsSql), полный сценарий upload → processed → audit
- [ ] GitHub Actions: build, test, бейдж в README

### Фаза 5. Фронтенд, Full Stack (≈1–2 выходных)
- [ ] `web/`: Vite + React + TypeScript
- [ ] Страница **Upload**: drag & drop, вызов `POST /documents`
- [ ] Страница **Documents**: таблица со статусами, TanStack Query для загрузки и кеша
- [ ] **Live-статусы через SignalR**: хаб `/hubs/documents`, сервер шлёт `DocumentStatusChanged`, строка таблицы обновляется без перезагрузки
- [ ] Страница **Document details**: таймлайн аудита из Kafka (`/documents/{id}/audit`)
- [ ] CORS в Api, `.env` с адресом API
- [ ] Dockerfile для web (nginx) и сервис в compose
- [ ] Опционально: Playwright, один e2e-тест «загрузил и увидел Processed»

**Готово, когда** открываешь `localhost:5173`, загружаешь файл и видишь, как статус сам меняется `Uploaded → Processing → Processed`.

### Фаза 6. Опционально, если останется время
- [ ] **Saga / State Machine** (MassTransit) для многошаговой обработки: проверка → извлечение → индексация, с компенсацией при ошибке
- [ ] **JWT-аутентификация** (опираешься на свой реальный опыт с OAuth2/JWT и кастомными claims): роли `Uploader` и `Viewer`, плюс логин во фронте
- [ ] **.NET Aspire** вместо ручного compose для локальной оркестрации и дашборда
- [ ] Деплой на Azure Container Apps (Azure у тебя уже есть в опыте)

---

## 6. Чек-лист вопросов для собеседования

Чем дальше продвигаешься по фазам, тем на большее количество вопросов сможешь ответить по своему коду.

**RabbitMQ / MassTransit**
1. Типы exchange: direct, fanout, topic, headers. Какой использует MassTransit для Publish?
2. Publish или Send: в чём разница? (событие для всех подписчиков или команда в одну очередь)
3. At-most-once, at-least-once, exactly-once: что даёт RabbitMQ и почему нужна идемпотентность
4. Что такое DLQ, когда сообщение туда попадает, как его переиграть
5. Retry или redelivery: в чём разница
6. Transactional Outbox: какую проблему решает (dual write) и как
7. Prefetch count и concurrency consumer'а
8. Как гарантировать порядок в RabbitMQ (почти никак при нескольких consumer'ах; single active consumer)

**Kafka**
1. Topic, partition, offset, consumer group
2. Как ключ сообщения влияет на партицию и порядок
3. Сколько consumer'ов в группе работают параллельно (не больше числа партиций)
4. Rebalance: когда происходит и чем опасен
5. Auto commit или manual commit; что будет при падении между обработкой и commit
6. `acks=all` и idempotent producer
7. Retention: Kafka хранит сообщения после чтения, в отличие от RabbitMQ

**Когда что выбирать**
- RabbitMQ: очереди задач, сложная маршрутизация, низкая задержка, команды
- Kafka: поток событий, большой объём, replay, несколько независимых читателей, event sourcing и аналитика

---

## 7. Как честно указать в резюме и на собеседовании

Пиши как **пет-проект**, со ссылкой на GitHub. Не записывай брокеры или React в коммерческий опыт.

> **DocFlow (pet project, GitHub).** Event-driven document processing system: ASP.NET Core (.NET 10), RabbitMQ + MassTransit (retries, dead-letter queues, transactional outbox, idempotent consumers), Kafka audit log (partitioning by key, consumer groups, manual offset commits), SignalR live updates, React + TypeScript front end, Docker Compose, Testcontainers, GitHub Actions.

Пунктами про фронт дополняй только после того, как сделаешь фазу 5.

На вопрос «Have you worked with Kafka/RabbitMQ?» отвечай так:
> "Not in production yet. In my last role the messaging part was handled by another team. To close that gap I built DocFlow, where I implemented retries, DLQ, transactional outbox and a Kafka audit log with consumer groups. I can walk you through the code."

Ответ должен совпадать с реальностью. Если в прошлой роли было иначе, переформулируй: например, «we didn't use a message broker in that system».

---

## 8. Блок для `CLAUDE.md` (скопируй в отдельный файл)

```markdown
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
Phase 0 (update this line as phases complete).
```

---

## 9. Минимальный план на ближайшие выходные

| Когда | Что |
|---|---|
| Суббота | Фаза 0 и фаза 1: RabbitMQ работает, статусы меняются |
| Воскресенье, утро | Фаза 2: retry, DLQ, outbox, идемпотентность |
| Воскресенье, вечер | Пройти чек-лист RabbitMQ из раздела 6 вслух. Повторить шпаргалку к CML (понедельник, 12:00) |
| Следующие выходные | Фазы 3 и 4 (Kafka и тесты) |
| Потом | Фаза 5 (фронт) |
