# Crawler Worker

The **Crawl Worker** (Service B) of the job-based web crawler. It consumes crawl jobs from Kafka, crawls the site breadth-first, and writes pages, parent → child edges and the Domain Link Ratio per page to SQL Server. The Crawl API, the database schema, the React UI and the shared `docker-compose.yml` live in the sibling repo [crawler-api](https://github.com/MiriamNussbacher/crawler-api) (`../AltevaRCM`).

```
React UI ──► Crawl API ──(crawl-jobs.requested)──► Kafka ──► Crawl Worker ──► SQL Server
                 │                                                 │              ▲
                 └──────────── reads jobs / pages / edges ─────────┼──────────────┘
                                                                   └──(poison)──► crawl-jobs.requested.dlt
```

## Prerequisites

- .NET 10 SDK
- Docker (for the infrastructure, and for `dotnet test`: the integration tests start SQL Server in a container)
- The API repo checked out next to this one as `../AltevaRCM`

## How to run

### Option A: everything in Docker

The API repo's compose file builds this worker from `../AltevaRCM.Worker` (the [Dockerfile](Dockerfile) is at this repo's root):

```bash
cd ../AltevaRCM
docker compose up -d --build
```

### Option B: infrastructure in Docker, worker on the host

```bash
# 1. SQL Server, Kafka (+ topics), Seq and the database migrations, from the API repo
cd ../AltevaRCM
docker compose up -d

# 2. The connection string, kept out of the repo in user-secrets
#    (the local-dev sa password is in ../AltevaRCM/docker-compose.yml)
cd ../AltevaRCM.Worker
dotnet user-secrets set "ConnectionStrings:CrawlerDb" \
  "Server=localhost,1433;Database=Crawler;User Id=sa;Password=<sa password>;TrustServerCertificate=True" \
  --project src/Crawler.Worker.Host

# 3. Run the worker
dotnet run --project src/Crawler.Worker.Host
```

- Health: `GET http://localhost:5011/health` returns 200 with `database` and `kafka` checks, or 503 when either is down.
- Logs: console, `src/Crawler.Worker.Host/logs/crawler-worker-<date>.log`, and Seq at http://localhost:8081 (filter `JobId = '<guid>'`).
- Create a job through the API (`POST /api/crawl-jobs { "url": "...", "maxDepth": 1 }`) and watch it move `Pending → Running → Completed`.

### Run the tests

```bash
dotnet test
```

79 tests: unit tests (URL normalization, Domain Link Ratio, internal-address filter, message handling) and integration tests that crawl local HTML fixtures through a fake `HttpMessageHandler` (no internet) against a real SQL Server 2022 container with the production schema ([docs/schema.sql](docs/schema.sql)). Docker must be running.

## Configuration

| Key | Default | Meaning |
|-----|---------|---------|
| `ConnectionStrings:CrawlerDb` | (user-secrets / env var) | SQL Server connection string |
| `Kafka:BootstrapServers` | `localhost:9092` | Kafka brokers (`kafka:9092` inside compose) |
| `Kafka:GroupId` | `crawler-worker` | Consumer group |
| `Kafka:Topic` / `Kafka:DeadLetterTopic` | `crawl-jobs.requested` / `crawl-jobs.requested.dlt` | Topics |
| `Kafka:MaxAttempts` | `3` | Attempts per message before the DLT |
| `Kafka:InitialRetryDelay` | `00:00:02` | First retry delay; doubles each retry |
| `Kafka:MaxPollIntervalMs` | `1800000` | Must exceed the longest crawl |
| `Crawler:MaxPagesPerJob` | `200` | Safety limit on HTTP fetches per job |

In Docker, set them as environment variables, e.g. `ConnectionStrings__CrawlerDb`, `Kafka__BootstrapServers=kafka:9092`.

## Architecture & Key Decisions

One project per layer, like the API repo:

| Project | Responsibility |
|---------|----------------|
| `Crawler.Worker.Domain` | Entities (`CrawlJob`, `Page`, `Edge`, `JobStatus`) and the "same site" rule (`StartingDomain`) |
| `Crawler.Worker.Messages` | `CrawlJobRequested`, this repo's copy of the message contract |
| `Crawler.Worker.Repositories` | EF Core mapping of the API's existing tables (**no migrations here**) and idempotent writes |
| `Crawler.Worker.Services` | URL normalizer, link extractor (AngleSharp), Domain Link Ratio, page fetcher, internal-address guard, BFS crawl engine, job processor |
| `Crawler.Worker.Host` | Minimal web host: Kafka consumer (`BackgroundService`), retries, DLT, `/health`, Serilog, all DI in `Program.cs` |
| `tests/Crawler.Worker.Tests` | xUnit v3 unit + integration tests |

Crawling rules:

- **One message per job.** The worker crawls breadth-first in-process from depth 0 up to the job's `maxDepth`.
- **HTML only:** a page is parsed only if its `Content-Type` is `text/html`.
- **Same site only is followed.** "Same site" = the start URL's host, ignoring a leading `www.` (`blog.example.com` is external). External links are still stored and counted.
- **Every discovered link gets a `Pages` row and an `Edges` row.** Links that are not fetched (external, beyond `maxDepth`, over the page limit, non-HTML, failed) keep their crawl columns `NULL`.
- **Normalization:** resolve relative links (and `<base href>`), strip `#fragment`, keep only http(s), lowercase scheme and host, drop default ports; query string and trailing slash are kept. Links with credentials or longer than 2048 characters are ignored. A page's link to itself is left out.
- **Domain Link Ratio** = internal / total over the page's *unique* normalized links, rounded to 4 decimals (`decimal(5,4)`); 0 links → 0.
- **Max pages:** at most `Crawler:MaxPagesPerJob` HTTP fetches per job; the rest stay as uncrawled rows.
- **Source of truth:** the crawl uses `url` and `maxDepth` from the `CrawlJobs` row; the message only identifies the job.
- **Job lifecycle:** `Pending/Running → Running` (sets `StartedAt` once, resets `PagesCrawled`) → `Completed`, or `Failed` with a `FailureReason` (e.g. the start page returns 404, is not HTML, or resolves to an internal address). `PagesCrawled` is updated after every parsed page, so the UI shows live progress.
- **Cancel:** after every page the worker re-reads the status and stops if the API set `Canceled`. All status changes are conditional `UPDATE … WHERE Status IN (…)`, so a cancel is never overwritten.
- **SSRF defense:** a `SocketsHttpHandler.ConnectCallback` resolves DNS and refuses loopback, private, link-local (incl. `169.254.169.254`), CGNAT, unspecified, multicast and reserved IPv4/IPv6 addresses, then connects to the exact IP it checked. This covers every followed link, every redirect and DNS rebinding.

## Event-Driven Design (Kafka)

### Message schema

Topic `crawl-jobs.requested`, 3 partitions, key = `jobId` (string), value = JSON in camelCase:

```json
{ "jobId": "01a2904b-e452-7c2e-9d3a-1f6a5b2c3d4e", "url": "https://example.com/docs", "maxDepth": 2, "requestedAt": "2026-12-19T21:53:42.48Z" }
```

The API publishes it after saving the job as `Pending`. Every later status change belongs to the worker.

### Delivery and offsets

At-least-once: auto-commit is off, and the offset is committed only after the message is processed **or** dead-lettered. A crash at any point means redelivery, never a lost job. A new consumer group starts from the earliest offset. Messages are handled one at a time; scale out by running more worker containers (up to one per partition).

### Idempotency strategy

The same message may arrive twice, so every write is safe to repeat, and the database enforces uniqueness:

- `Pages`: `UNIQUE (CrawlJobId, UrlHash)` (a persisted `HASHBYTES('SHA2_256', Url)` column, never written by code).
- `Edges`: `UNIQUE (CrawlJobId, ParentPageId, ChildPageId)`.
- Writes read the rows that already exist, insert the rest in one batch, and if SQL Server rejects the batch with a unique violation (error 2601/2627, e.g. two deliveries racing) fall back to row-by-row inserts that reuse the existing row.
- Redelivery of a job that is `Completed`, `Failed` or `Canceled` is skipped. A job still `Running` (the worker crashed mid-crawl) is crawled again; the existing rows are reused, so no duplicates appear.

The integration test `Crawl_SameJobTwice_CreatesNoDuplicateRows` crawls the same job twice and checks the row counts.

### Retry policy (what counts as transient)

| Layer | What is retried | How |
|-------|-----------------|-----|
| HTTP (per page) | 5xx, 408, 429, network errors, timeouts | `Microsoft.Extensions.Http.Resilience` standard handler: exponential backoff with jitter, per-attempt and total timeouts. Blocked internal addresses are not retried. A page that still fails is kept as an uncrawled row and the crawl continues (only a failing start page fails the job). |
| SQL (per statement) | Deadlocks, timeouts, dropped connections | EF Core `EnableRetryOnFailure` |
| Message (whole job) | Any exception that is not poison | 3 attempts, waiting 2s then 4s, then the DLT |

Poison (never retried, straight to the DLT): empty value, invalid JSON, missing contract fields, missing/empty `jobId`, unknown `jobId`.

### DLQ handling

Poison messages, and messages that fail all attempts, are published to **`crawl-jobs.requested.dlt`** with the original key and value plus headers:

| Header | Value |
|--------|-------|
| `dlt-error` | Exception message (max 1000 chars) |
| `dlt-exception-type` | Exception type name |
| `dlt-attempts` | Attempts made |
| `dlt-original-topic` / `dlt-original-partition` / `dlt-original-offset` | Where the message came from |
| `dlt-failed-at` | UTC timestamp |

If the key is a known job, the job is marked `Failed` with a reason, so the UI shows the failure. The consumer then commits and moves on. If the DLT itself can't be written (Kafka down), the worker logs the error and stops **without** committing; Docker restarts it and the message is redelivered.

Inspect the DLT:

```bash
docker exec -it altevarcm-kafka-1 /opt/kafka/bin/kafka-console-consumer.sh \
  --bootstrap-server localhost:9092 --topic crawl-jobs.requested.dlt --from-beginning --property print.headers=true
```

### Observability

Serilog (console, rolling file, Seq) with `Enrich.FromLogContext`. Every line written while handling a message carries `JobId`, `KafkaPartition` and `KafkaOffset` from a log scope, so in Seq `JobId = '<guid>'` shows one job's whole story. Kafka client errors are routed into the same logs.

## Time-Boxed Trade-Offs

- **Built first:** URL normalization and the Domain Link Ratio with unit tests, then idempotent persistence and the BFS engine with the fixture integration test, then the job lifecycle, then Kafka (retries, DLT), then health and logging.
- **Cut:** retry topics (in-process backoff instead), per-job page limits (config only), parallel consumption inside one process, resuming a crashed crawl from where it stopped (it restarts and reuses rows instead).
- **Next:** robots.txt and a per-host politeness delay; a response size limit; a test for the 2601/2627 race path; resuming crashed crawls; CI running `dotnet test`.

## Known Limitations

- One job at a time per worker; a long crawl holds its partition (`MaxPollIntervalMs` is 30 min, so a stuck worker is noticed late).
- A redelivered `Running` job re-fetches pages it already crawled.
- No robots.txt, rate limiting or politeness delay; no response body size limit.
- Redirects are followed even to another domain (the address guard still applies); the row keeps the URL that was requested.
- When the worker stops a canceled crawl it leaves `CompletedAt` to the API.
- The address guard doesn't cover every reserved range (e.g. NAT64 `64:ff9b::/96`).
- The 2601/2627 fallback only runs when two deliveries race; no test reaches it yet.
- `dotnet test` needs Docker.
