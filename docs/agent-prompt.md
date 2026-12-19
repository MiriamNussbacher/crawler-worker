# Task: build the Crawl Worker (Kafka consumer)

You are in `C:\Users\miria\AltevaRCM.Worker`, a new, empty repo for the **Crawl Worker**: the second service of a job-based web crawler (a .NET 10 home assignment). The Crawl API, the database schema and the shared docker-compose are in the sibling repo `C:\Users\miria\AltevaRCM`. You may read it for reference (e.g. how Serilog is set up in `src/Crawler.Api`), but **never modify it**.

## Read first, in this order
1. `CLAUDE.md`: the rules. It wins over any skill or habit of yours.
2. `SPEC.md`: the whole system's requirements. Your part is the worker.
3. `PLAN.md`: the facts already fixed (message contract, infrastructure, DB schema, conventions). Don't change them.
4. `docs/schema.sql`: the exact DDL of the tables you write to.
5. The skills in `.claude/skills/` (`sql-db-design`, `csharp-xunit`, `owasp-top-10`), and the `code-reviewer` agent for reviews.

## How to work with me
- **Ask before every decision.** Use AskUserQuestion: 2–3 options, each with a one-line pro/con, and your recommendation. Wait for my answer.
- Explain any new pattern or syntax before you write it, and work in small steps.
- **Interview me first**, then fill in `PLAN.md` (structure, decisions table, tasks, verification) and get my approval before coding.
- Keep `SPEC.md` and `PLAN.md` updated as decisions are made.
- Git: commit only when I ask, on a feature branch (not `main`).

## What the worker must do (from the assignment)
- Consume `crawl-jobs.requested` and crawl the job's URL up to `maxDepth`. Crawl HTML pages only.
- For each page, store:
  - the absolute URL;
  - its outgoing links (as `Pages` + `Edges` rows);
  - the Domain Link Ratio = links within the starting domain / total outgoing links. Ignore `mailto:`, `tel:` and non-http(s) links; with 0 links the ratio is 0.
- Normalize links:
  - resolve relative links;
  - strip fragments;
  - never process the same normalized URL twice per job.
- Apply a max-pages-per-job safety limit (a sensible default, e.g. 200).
- Use HTTP timeouts and retries.
- Move the job `Pending → Running → Completed`, or `Failed` with a reason. Set `StartedAt`/`CompletedAt` and update `PagesCrawled` as progress.
- **Event-driven robustness** (15% of the grade):
  - at-least-once delivery, so the worker is idempotent: the same message twice gives no duplicate Page/Edge rows;
  - retry transient failures;
  - send poison messages to a dead-letter topic.
- Observability:
  - structured Serilog logs with `{JobId}`, sent to Seq;
  - a `/health` endpoint.
- Tests:
  - unit tests for URL normalization and the Domain Link Ratio;
  - one integration-style test that crawls local HTML fixtures (no real internet).
- A `Dockerfile`, so the API repo's compose can build the worker from `../AltevaRCM.Worker`.
- README:
  - how to run;
  - message schema;
  - idempotency strategy;
  - retry policy and what counts as transient;
  - DLQ handling;
  - known limitations.

**Out of scope:**
- API endpoints;
- the API's Kafka publisher;
- the React UI;
- DB migrations (the schema belongs to the API repo);
- editing anything in `../AltevaRCM`.

## Decisions to ask me about (don't assume any of them)
- **Solution layout:** projects and layers, kept consistent with the API repo's one-project-per-layer style. Also, Worker Service template versus a minimal web host (for `/health`).
- **Message granularity:** one message per job (BFS in-process), or one message per page (fan-out through Kafka).
- **Which links are followed:** same domain only, or all http(s). All links count toward the ratio either way.
- **"Within the starting domain":** exact host, exact host ignoring `www.`, or host plus subdomains.
- **Counting outgoing links:** unique normalized URLs per page, or every `<a href>`.
- **Normalization details:** lowercasing, default ports, trailing slash, query strings.
- **HTML parser:** AngleSharp or HtmlAgilityPack. Also, the HTML-only check (Content-Type).
- **Idempotent writes:** catch unique violations 2601/2627, `MERGE`/`IF NOT EXISTS`, or something else. Let the DB enforce uniqueness.
- **Redelivery of a job that is already Running/Completed:** skip, resume, or restart.
- **Retries:**
  - HTTP: `Microsoft.Extensions.Http.Resilience` or hand-written;
  - message-level: in-process backoff or retry topics;
  - what is transient (timeouts, 5xx, 429, deadlocks) versus poison (bad JSON, unknown `jobId`, invalid URL).
- **DLQ:** topic name, headers (error, attempts), whether the job is marked `Failed`, and who creates the topic. Topics are created by the API repo's `kafka-init`; tell me which topics you need, and I'll add them there.
- **Offset commits:** manual commit after success, or auto-commit.
- **Max pages:** config only, or per job. Also, cancel-job support (optional): in or out.

## Before you can run it end-to-end
Kafka is being added to `../AltevaRCM/docker-compose.yml`. Start the infrastructure from there (`docker compose up -d`) and follow its README for the DB setup. Until the API publishes messages, test with `kafka-console-producer.sh` using the JSON in `PLAN.md`.

## Done when
- `dotnet build` gives zero warnings, and `dotnet test` passes.
- A test message moves a `Pending` job to `Completed`, with correct `Pages`, `Edges` and ratios.
- The same message produced twice creates no duplicate rows.
- A malformed message lands in the DLQ, and the consumer keeps running.
- `/health` returns 200.
- In Seq, filtering on `JobId` shows the job's lines.
