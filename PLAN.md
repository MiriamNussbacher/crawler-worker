# PLAN: Crawl Worker

How to build the worker part of [SPEC.md](SPEC.md). Follows the rules in [CLAUDE.md](CLAUDE.md).

## Fixed context (decided in the API repo `../AltevaRCM`; don't change it here)

### Message contract (the JSON is the contract; each repo has its own copy of the record)
- Topic `crawl-jobs.requested`, 3 partitions, key = `jobId` (string).
- JSON in camelCase: `{ "jobId": "<guid>", "url": "<absolute http(s) url>", "maxDepth": 2, "requestedAt": "<ISO-8601 UTC>" }`
- `maxDepth` is 0–10 (validated by the API); the start page has depth 0.
- The API publishes after saving the job as `Pending`. Every later status change and timestamp belongs to the worker.
- The API has already validated and normalized `url`:
  - absolute http(s), no credentials (`user:pass@`), fragment stripped, at most 2048 chars;
  - not `localhost` and not a loopback, private, link-local, CGNAT or `0.0.0.0` IP literal (IPv4 or IPv6).
- **SSRF defense in depth (required):** the worker must repeat the internal-address check on the IP each hostname *resolves to* (DNS), for the start URL and every followed link, because a public-looking hostname can resolve to an internal IP.

### Infrastructure (the shared `docker-compose.yml` lives in `../AltevaRCM`)
- SQL Server 2022 at `localhost,1433`, database `Crawler`, user `sa`, local-dev password in that compose file.
- Kafka (`apache/kafka`, KRaft, single node) at `localhost:9092`. This is being added to the API repo's compose; check `../AltevaRCM/docker-compose.yml`.
- Seq: ingestion at `http://localhost:5341`, UI at `http://localhost:8081`.
- For delivery, the API repo's compose will build this worker from `../AltevaRCM.Worker`, so the worker needs a `Dockerfile`.
- Local secrets go in user-secrets (`ConnectionStrings:CrawlerDb`), never in appsettings.

### Database (owned by the API repo; exact DDL in [docs/schema.sql](docs/schema.sql); no migrations here)
- `CrawlJobs`:
  - `Id` bigint PK; `JobId` uniqueidentifier, unique; `Url`; `StartingDomain` (host of the input URL); `MaxDepth`;
  - `Status` nvarchar(20), enum as string: `Pending | Running | Completed | Failed | Canceled`;
  - `PagesCrawled` (progress);
  - `CreatedAt`, `StartedAt`, `CompletedAt` (datetime2, UTC); `FailureReason` nvarchar(1000) NULL.
- `Pages`:
  - one row per **discovered** URL per job, including links that are not crawled (external, beyond depth, over the page limit); for those, the crawl columns stay NULL;
  - columns: `CrawlJobId` FK, `Url` nvarchar(2048), `UrlHash` (persisted computed `HASHBYTES('SHA2_256', Url)`; never written by code), `Depth`, `TotalOutgoingLinks`, `InternalOutgoingLinks`, `DomainLinkRatio` decimal(5,4), `CrawledAt`;
  - **UNIQUE (CrawlJobId, UrlHash)**.
- `Edges`:
  - columns: `CrawlJobId`, `ParentPageId`, `ChildPageId`;
  - **UNIQUE (CrawlJobId, ParentPageId, ChildPageId)**;
  - the page FKs use NO ACTION.
- The API builds the tree from `Pages` + `Edges` by `CrawlJobId`.

### Conventions already used in the API repo
- Solution format `.slnx`, one project per layer, target `net10.0`.
- Serilog configured from the `Serilog` section in appsettings:
  - sinks: Console, rolling File (`logs/...-.log`), and Seq;
  - `Enrich: FromLogContext`;
  - `Properties.Application` set per service (`Crawler.Worker` here);
  - Serilog.AspNetCore pinned to 10.0.0, Serilog.Sinks.Seq 9.2.0.
- Placeholder names: `{JobId}` and `{Url}` (PascalCase, the same in both repos).
- EF Core packages pinned to 10.0.16.

## Scope

Only this repo. `../AltevaRCM` is read-only: the API's publisher, the compose file, the topic creation and any schema change are made there by the user. What the worker needs from the API repo is listed under "Needed from the API repo" below.

## Solution structure

`Crawler.Worker.slnx`, one project per layer (mirrors the API repo), all `net10.0`:

| Project | Contents | References |
|---------|----------|------------|
| `src/Crawler.Worker.Domain` | Entities `CrawlJob`, `Page`, `Edge`, enum `JobStatus`; pure rules (domain matching) | none |
| `src/Crawler.Worker.Messages` | `CrawlJobRequested` record (this repo's copy of the contract) | none |
| `src/Crawler.Worker.Repositories` | `CrawlerDbContext`, fluent `Configurations/` mapping the existing tables, repositories (job status/progress, idempotent page/edge writes). **No migrations.** | Domain |
| `src/Crawler.Worker.Services` | `IUrlNormalizer`, `IDomainLinkRatioCalculator`, `ILinkExtractor` (AngleSharp), `IPageFetcher` (HttpClient), `ICrawlEngine` (BFS), `ICrawlJobProcessor` (job lifecycle) | Domain, Messages, Repositories |
| `src/Crawler.Worker.Host` | Minimal web host: Kafka consumer `BackgroundService`, message retry + DLT publisher, `/health`, Serilog, DI in `Program.cs`, `Dockerfile` | all of the above |
| `tests/Crawler.Worker.Tests` | xUnit: unit tests + crawl integration test with HTML fixtures and a fake `HttpMessageHandler` | Services, Repositories |

## Key decisions

| Decision | Choice | Why |
|----------|--------|-----|
| Project settings | Repeated in each csproj (no `Directory.Build.props`); versions pinned inline | Same as the API repo |
| Test stack | xunit.v3 3.2.2, xunit.runner.visualstudio 3.1.5, Microsoft.NET.Test.Sdk 18.13.0, Moq 4.21.0, coverlet 6.0.4 | Same as the API repo |
| Host | `WebApplication` + `BackgroundService` consumer + `MapHealthChecks("/health")` (DB + Kafka checks) | Standard health checks and Serilog request logging |
| Message granularity | One message per job; BFS runs in-process | Matches the fixed contract; depth, max-pages and dedup stay simple |
| HTML parser | AngleSharp; HTML only if `Content-Type` is `text/html` | HTML5-compliant, handles `<base href>`, CSS selectors |
| Links followed | Same domain only; external links stored as uncrawled leaves | Keeps the crawl on the site and the page budget on it |
| "Within the starting domain" | Same host, ignoring a leading `www.` | Matches "the same site"; subdomains are external |
| Outgoing link count | Unique normalized URLs per page | Matches the Edges rows, so the ratio matches the tree |
| Normalization | Resolve relative links, strip fragment, http(s) only, lowercase scheme/host, drop default port, empty path → `/`. Query string and trailing slash kept | Never merges two URLs that may be different pages |
| Uncrawled links | Every discovered valid link gets a `Pages` row + `Edges` row; crawl columns NULL if not fetched (external, beyond depth, over the page limit) | Fixed by the schema |
| Idempotent writes | EF insert; on SQL error 2601/2627 re-read the existing row | The DB constraint is the single source of truth |
| Redelivery | `Completed`/`Failed`/`Canceled`: log, skip, commit. `Running`: re-run the BFS (idempotent writes reuse rows). `Pending`: normal run | Crash-safe without resume logic |
| Max pages | Config only: `Crawler:MaxPagesPerJob`, default 200 | No contract change |
| Cancel | In: the worker re-reads the job status during the crawl and stops if it is `Canceled` | Real cancel; the API's cancel endpoint is the API repo's job |
| HTTP retries | `Microsoft.Extensions.Http.Resilience` standard handler (5xx, 408, 429, network errors, timeouts; exponential backoff + jitter) | Built for .NET 10 |
| Message retries | In-process exponential backoff, max N attempts (config), then DLT | Simple; no extra topics |
| Transient vs poison | Transient: transient SQL errors (deadlock, timeout, connection), broker errors. Poison (DLT at once, no retry): bad JSON, missing/invalid fields, unknown `jobId` | Poison never succeeds on retry |
| DLT | Topic `crawl-jobs.requested.dlt`; original key + bytes; headers: error message, exception type, attempts, original topic/partition/offset. If the job exists, mark it `Failed` with a `FailureReason` | The UI shows the failure |
| `Status` mapping | `JobStatus` enum + `HasConversion<string>()` | Type-safe; same as the API repo |
| `UrlHash` | Not mapped; the DB computes it and enforces uniqueness | EF can never write it |
| Offsets | `EnableAutoCommit=false`; commit after the message is processed or dead-lettered | True at-least-once |
| Progress + cancel check | After every crawled page: update `PagesCrawled`, re-read `Status` | Live progress, fast cancel; cheap at 200 pages |
| `PagesCrawled` meaning | Pages fetched as HTML and parsed (the rows with `CrawledAt` set) | Matches the rows that have a ratio |
| Start page fails | Fetch error after retries, SSRF-blocked or not HTML → job `Failed` with a `FailureReason` | The UI shows why nothing was crawled |
| Other page fails | Keep it as an uncrawled row, log a `Warning` with `{JobId}` `{Url}`, continue | One bad link doesn't fail the job |
| Offset reset | `Earliest` | Jobs published before the worker's first start aren't lost |
| Long crawls | `MaxPollIntervalMs` = 30 min (config) | A long crawl must not get the consumer kicked from the group |
| Message retry policy | 3 attempts, backoff 2s then 4s, for any non-poison exception; then DLT + job `Failed` | Unknown bugs also end in the DLT instead of looping |
| SQL retries | EF `EnableRetryOnFailure` | A deadlock retries one statement, not the whole crawl |
| Concurrency | One message at a time; scale with more containers (≤ 3 partitions) | Simple offsets, no shared DbContext |
| DLT publish fails | Exception escapes, host stops, no commit; Docker restarts it and the message is redelivered | Never drops a message silently |
| Dockerfile | Repo root, `aspnet:10.0` (Debian), non-root, same layout as the API's | Compose builds from `../AltevaRCM.Worker` |
| Poison signal | The processor throws `PoisonMessageException` (unknown `jobId`); the consumer sends it to the DLT without retrying | One place for error routing |
| Crawl input | `url` and `maxDepth` come from the `CrawlJobs` row; the message only identifies the job | The DB is the source of truth |
| Status writes | Conditional `ExecuteUpdate … WHERE Status IN (…)`; `StartedAt` kept if already set; `PagesCrawled` reset to 0 on (re)start | Atomic; never overwrites an API cancel |
| Invalid start URL in the DB | Job `Failed` ("Invalid start URL"), message committed (not DLT) | The message is fine; the job's data isn't |
| Engine persistence | The engine writes through `IPageRepository` / `IEdgeRepository` / `ICrawlJobRepository` after every page | Live progress; simple |
| Max pages meaning | Limits HTTP fetches (PDFs and failed fetches count) | Caps network work, the point of a safety limit |
| Redirects | Row keeps the requested URL; links resolve against the final URL | Edges and rows stay consistent |
| Self-links | A page's link to its own URL is left out of its links, ratio and edges | Avoids parent = child edges in the tree |
| Integration test DB | Testcontainers SQL Server 2022 with `docs/schema.sql`; `dotnet test` needs Docker | Tests the real unique indexes |
| SSRF guard | `SocketsHttpHandler.ConnectCallback`: resolve DNS, reject loopback/private/link-local/CGNAT/unspecified IPs (v4 + v6), connect to the checked IP | Covers redirects and DNS rebinding |

## Needed from the API repo

- ~~Kafka in `docker-compose.yml`, with `kafka-init` creating `crawl-jobs.requested` (3 partitions) and `crawl-jobs.requested.dlt`~~ (done).
- A `crawler-worker` service built from `../AltevaRCM.Worker`.
- Optional: a cancel endpoint that sets `Status = Canceled` (the worker already honours it).

## Tasks

- [x] Interview the user on the open decisions, then fill in this plan
- [x] Solution, projects, project references (packages are added in the step that first needs them)
- [x] Domain entities + EF mapping of the existing tables (no migrations)
- [x] `IUrlNormalizer` + unit tests
- [x] `IDomainLinkRatioCalculator` + unit tests
- [x] Idempotent Pages/Edges repository methods; job progress + status read (lifecycle updates come with the processor)
- [x] `ILinkExtractor`, `IPageFetcher`, `ICrawlEngine` (BFS, depth, max pages, dedup, cancel check)
- [x] SSRF guard (`InternalAddressFilter` + `SafeSocketConnector`) + unit tests for the filter; wired into HttpClient in the Host step
- [x] Integration test: crawl local HTML fixtures through a fake `HttpMessageHandler`, against SQL Server in Testcontainers
- [x] `ICrawlJobProcessor`: lifecycle `Pending → Running → Completed/Failed`, redelivery rules + tests (real SQL, mocked engine)
- [x] Kafka consumer `BackgroundService`: manual commit, message retries, DLT publisher + handler tests; DI wiring in `Program.cs`
- [x] Dockerfile + .dockerignore at the repo root (image builds)
- [x] `/health` (DB + Kafka), Serilog (Console, File, Seq) with `{JobId}` log scopes
- [x] README (how to run, message schema, idempotency, retries, DLQ, limitations)
- [ ] Verify a full crawl end to end (local run so far: `/health` 200, messages consumed, jobs `Running → Failed` with reasons; `example.com` doesn't resolve on the dev machine)

## Verification

- `dotnet build`: zero warnings. `dotnet test`: all green.
- Produce the PLAN.md test message for a `Pending` job: it ends `Completed`, with the expected `Pages`, `Edges` and ratios.
- Produce the same message twice: row counts in `Pages`/`Edges` are unchanged.
- Produce malformed JSON: it lands in `crawl-jobs.requested.dlt` with error headers, and the consumer keeps going.
- `GET /health` returns 200 (503 with the DB or Kafka down).
- In Seq, filtering on `JobId` shows all of the job's lines.

## Open questions

- Consumer step: `AutoOffsetReset` `Earliest` or `Latest`. Two `Pending` test jobs from the API already sit in `crawl-jobs.requested` (partition 0); `Earliest` makes them the first end-to-end test.
- Canceled jobs: the worker leaves `CompletedAt` to the API's cancel endpoint. Should the worker set it when it stops a canceled crawl?
- Smaller details (retry counts and delays) are asked as each step comes up.
