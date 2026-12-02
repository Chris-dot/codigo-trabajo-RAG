# RAG App: Código del Trabajo Assistant (Project Plan)

A production-grade Retrieval-Augmented Generation (RAG) application that answers questions about the Chilean Código del Trabajo, with cited sources. It runs at **$0/month**.

> **Status:** Stage 0 (Foundation) in progress
> **Goal:** A portfolio project that looks and behaves like production software. Free tiers only, nothing to pay for maintenance.

---

## Quick Start

**Requirements:** [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0), Docker Desktop. An IDE that supports .NET 10: Visual Studio 2026, VS Code with C# Dev Kit, or Rider.

```bash
# Everything in containers: Postgres + pgvector and the API
docker compose up --build
# Liveness:  http://localhost:8080/health
# Readiness: http://localhost:8080/health/ready   (checks Postgres + pgvector)
```

Or run the API from your IDE against the containerized database:

```bash
docker compose up -d db
dotnet run --project src/Rag.Api        # opens /health/ready
dotnet test                              # unit + integration tests
dotnet run --project tests/Rag.Evals     # validates the golden set
```

**Secrets** (LLM keys, cloud connection strings) go in user-secrets, never in the repo:

```bash
dotnet user-secrets --project src/Rag.Api set "ConnectionStrings:Postgres" "<supabase-or-neon-connection-string>"
```

The database schema is in `db/migrations/`. Docker applies it on the first start, and `rag-ingest migrate` (or `ingest`) applies any pending migration to any database, Supabase / Neon included.

### Load the Código del Trabajo

```bash
# 1. Source PDF: see data/README.md (save as data/raw/codigo-del-trabajo.pdf)
# 2. Embedding model, ~475 MB, once:
powershell -ExecutionPolicy Bypass -File scripts/download-model.ps1   # Windows
./scripts/download-model.sh                                            # macOS / Linux
# 3. Parse, chunk, embed and store (unchanged chunks are skipped on later runs):
docker compose up -d db
dotnet run --project src/Rag.Ingestion.Cli -c Release -- ingest data/raw/codigo-del-trabajo.pdf
```

Use `--connection "<connection string>"` or the `RAG_CONNECTION_STRING` variable to load a cloud database instead of the local one.

---

## Table of Contents

- [Quick Start](#quick-start)
- [Tech Stack](#tech-stack)
- [Repository Structure](#repository-structure)
- [Stage 0: Foundation](#stage-0-foundation)
- [Stage 1: Document Ingestion](#stage-1-document-ingestion)
- [Stage 2: Retrieval and Evaluation](#stage-2-retrieval-and-evaluation)
- [Stage 3: Answer Generation](#stage-3-answer-generation)
- [Stage 4: Making the API Production-Grade](#stage-4-making-the-api-production-grade)
- [Stage 5: Frontend](#stage-5-frontend)
- [Stage 6: Observability](#stage-6-observability)
- [Stage 7: Infrastructure and CI/CD](#stage-7-infrastructure-and-cicd)
- [Stage 8: Presentation](#stage-8-presentation)
- [Priorities](#priorities)

---

## Tech Stack

| Layer | Choice | Why |
|---|---|---|
| LLM (primary) | Groq (free tier) | Fast; returns 429 at the limit instead of charging |
| LLM (fallback) | Gemini (free tier) | Automatic fallback when Groq is rate-limited or down |
| Embeddings | `multilingual-e5-small` (384 dims) via ONNX Runtime, in-process | Free, no rate limits, handles Spanish |
| Vector store | Postgres + pgvector (Supabase / Neon free tier) | Hybrid search (vector + full-text) in one database |
| Backend | ASP.NET Core minimal API, Docker | Answers streamed to the browser (SSE) |
| Backend hosting | Azure Container Apps (scale to zero) | Monthly free allowance |
| Frontend | React (Vite) or Blazor on Azure Static Web Apps (free plan) | |
| CI/CD | GitHub Actions + GHCR | |
| Infrastructure as code | Bicep | |
| Observability | OpenTelemetry → Application Insights / Aspire dashboard | |

> ⚠️ Free-tier limits change often. Check current limits for each provider when you sign up.

---

## Repository Structure

```
src/
  Rag.Api/               # ASP.NET Core minimal API
  Rag.Core/              # Domain, interfaces (IChatProvider, IEmbedder, IRetriever)
  Rag.Infrastructure/    # Postgres, Groq/Gemini clients, ONNX embedder
  Rag.Ingestion/         # Chunking + parsing
web/                     # React (Vite) or Blazor
tests/
  Rag.UnitTests/
  Rag.IntegrationTests/  # Testcontainers + pgvector
  Rag.Evals/             # Golden-set evaluation
infra/                   # Bicep
docs/adr/                # Architecture decision records
```

---

## Stage 0: Foundation



- [ ] Create the repo with `main` protected and pull requests required.
- [x] Set up the solution layout shown above.
- [x] Add `docker-compose.yml` with `pgvector/pgvector:pg16` + the API, so `docker compose up` runs everything.
- [ ] Create accounts: Groq, Google AI Studio (Gemini), Supabase or Neon, Azure.
- [ ] Keep secrets in **user-secrets** locally and in **Container Apps secrets** in the cloud. Never commit keys.
- [x] Write the first ADRs:
  - [x] Why .NET
  - [x] Why pgvector over a dedicated vector database
  - [x] Why embeddings run locally

✅ **Done when:** `docker compose up` starts Postgres and a `/health` endpoint that returns `200`.

---

## Stage 1: Document Ingestion


- [x] **Get the corpus:** download the Código del Trabajo from BCN (Biblioteca del Congreso Nacional) as PDF or HTML.
- [x] **Parse it into clean text:** PdfPig for PDFs (the BCN PDF was enough; no HTML parser needed). Strip headers, footers and page numbers.
- [x] **Split by structure:**
  - One chunk per *artículo*.
  - Split long articles into pieces of ~400–500 tokens with ~50 tokens of overlap.
  - Keep metadata with each chunk: `libro`, `título`, `artículo`, `página`, `source_url`.
- [x] **Embedding model:** `multilingual-e5-small` exported to ONNX, run with `Microsoft.ML.OnnxRuntime` behind an `IEmbedder` interface.
  - Prefix documents with `"passage: "` and questions with `"query: "`.
- [x] **Create the schema:**

```sql
create extension if not exists vector;

create table documents (
  id uuid primary key,
  title text,
  source_url text,
  status text,
  created_at timestamptz default now()
);

create table chunks (
  id uuid primary key,
  document_id uuid references documents(id),
  content text not null,
  metadata jsonb,
  embedding vector(384),
  tsv tsvector generated always as (to_tsvector('spanish', content)) stored
);

create index on chunks using hnsw (embedding vector_cosine_ops);
create index on chunks using gin (tsv);
```

- [x] **Make ingestion repeatable:** hash each chunk's content and skip unchanged chunks on re-runs.

✅ **Done when:** one CLI command loads the whole Código into Postgres, and running it again changes nothing.

---

## Stage 2: Retrieval and Evaluation


- [ ] **Vector search:** top 20 chunks by cosine distance.
- [ ] **Keyword search:** top 20 chunks by `ts_rank` using `websearch_to_tsquery('spanish', ...)`. This catches exact terms like *"artículo 159"* or *"finiquito"*.
- [ ] **Merge with Reciprocal Rank Fusion (RRF):** `score = Σ 1 / (60 + rank)` and keep the top 5–8.
- [ ] **Write the golden set first, before tuning anything:** `evals/golden.json` with ~30 questions, each listing the article(s) that answer it.
  - Example: *"¿Cuántos días de vacaciones me corresponden?"* → **Art. 67**
- [ ] **Build an eval runner** that measures **Recall@5** and **MRR** for:
  - [ ] Vector-only
  - [ ] Keyword-only
  - [ ] Hybrid (RRF)
- [ ] Embeddings run locally, so this eval is deterministic and free and can run on **every PR**.
- [ ] **Record the results** in the README (e.g. *"Hybrid: Recall@5 0.87 vs vector-only 0.71"*).

✅ **Done when:** `dotnet run --project tests/Rag.Evals` prints a metrics table, and hybrid beats both single methods.

---

## Stage 3: Answer Generation


- [ ] **`IChatProvider` interface** with `StreamAsync(messages, ct)`.
  - [ ] `GroqProvider`
  - [ ] `GeminiProvider`
- [ ] **`FallbackChatProvider`:** Groq first, switch to Gemini on 429 / 5xx / timeout.
  - [ ] Polly retries with backoff + circuit breaker.
- [ ] **Prompt design** (kept in versioned files, not inline strings):
  - Answer only from the provided context.
  - Cite chunks as `[1]`, `[2]`, …
  - Answer in Spanish.
  - Reply *"no encontré esto en el Código"* when the context doesn't cover the question.
- [ ] **Citations:** map `[n]` markers back to chunk metadata and return them as structured data (artículo, excerpt, URL).
- [ ] **Streaming:** `POST /api/chat` sends server-sent events: `token` → `citations` → `done`.
- [ ] *(Optional)* **Answer quality eval:** an LLM-as-judge check that answers are backed by the cited context. Run it manually or nightly, not on every PR, to save free-tier quota.

✅ **Done when:** asking a question with curl streams an answer with correct citations, and fallback still works when the Groq key is deliberately broken.

---

## Stage 4: Making the API Production-Grade


- [ ] **Upload pipeline:**
  - `POST /api/documents` saves the file and queues it on a `Channel<T>`, processed by a `BackgroundService`.
  - `GET /api/documents/{id}` returns its status: `queued → parsing → embedding → ready / failed`.
- [ ] **Rate limiting:** built-in `AddRateLimiter` with a per-IP token bucket, to protect the free LLM quota.
- [ ] **Answer caching:** normalize the question, hash it, and store answers in Postgres with a time limit.
- [ ] **Validation and errors:**
  - [ ] `ProblemDetails` responses everywhere
  - [ ] Request size limits
  - [ ] FluentValidation
- [ ] **Tests:**
  - [ ] Unit tests: chunking, RRF, citation parsing
  - [ ] Integration tests: Testcontainers with real pgvector
- [ ] **API docs:** OpenAPI + Scalar UI.

✅ **Done when:** test coverage on Core/Infrastructure is reasonable, and too many requests get a clean `429` instead of a crash.

---

## Stage 5: Frontend


- [ ] **Chat UI** that renders streamed tokens as they arrive.
- [ ] **Citation chips** that open a side panel showing the source article.
- [ ] **Documents page** with upload and live status updates.
- [ ] **Loading, error, empty and rate-limited states,** each with a clear message.
- [ ] **Mobile-responsive layout.**
- [ ] **Example questions** to click on the landing screen so visitors can try it instantly.

✅ **Done when:** someone who has never seen the app gets a cited answer within 10 seconds of opening it.

---

## Stage 6: Observability


- [ ] **OpenTelemetry custom spans:**
  - `embed_query`
  - `vector_search`
  - `keyword_search`
  - `rrf`
  - `llm_generate`
- [ ] Tag spans with the provider used, tokens, and cache hits.
- [ ] Export to **Azure Monitor / Application Insights** (free data allowance; check the current limit) or to the **.NET Aspire dashboard** locally.
- [ ] **Structured logging** with Serilog + a correlation ID on every request.

✅ **Done when:** you can open one request's trace and see where the time went.

---

## Stage 7: Infrastructure and CI/CD


- [ ] **Dockerfile:** multi-stage build that includes the ONNX model in the image (no download on cold start); chiseled or alpine base image.
- [ ] **Bicep:**
  - [ ] Container Apps environment + app (scale 0–1)
  - [ ] Static Web App
  - [ ] Log Analytics
  - [ ] Secrets
  - *(Postgres stays on Supabase / Neon.)*
- [ ] **GitHub Actions on PR:**
  - [ ] Build
  - [ ] Unit + integration tests
  - [ ] Retrieval eval with a minimum threshold (fail if Recall@5 drops below the baseline)
  - [ ] Linting
- [ ] **GitHub Actions on merge to `main`:**
  - [ ] Push the image to GHCR
  - [ ] Deploy the Bicep
  - [ ] Deploy the frontend
- [ ] **Cold starts:** show a *"warming up…"* state in the UI and document the scale-to-zero tradeoff in an ADR.

✅ **Done when:** merging a PR deploys automatically, and a PR that hurts retrieval quality is blocked.

---

## Stage 8: Presentation


- [ ] **Final README:**
  - [ ] One-line pitch
  - [ ] GIF demo at the top
  - [ ] Link to the live demo
  - [ ] Architecture diagram (Mermaid)
  - [ ] Eval results table
  - [ ] "Cost: $0/month" breakdown
  - [ ] "Production considerations" section (what would change with a budget: managed vector database, paid model tier, auth)
- [ ] **ADRs** for the key decisions in `docs/adr/`.
- [ ] **Write-up** on LinkedIn or dev.to, e.g. *"What I learned building a hybrid-search RAG over Chilean labor law."*
- [ ] **Pin the repo** on GitHub and add it to the CV with the measured result (*"hybrid retrieval improved Recall@5 from X to Y"*).

---

## Priorities

| Priority | Stages |
|---|---|
| 🔴 Core | 1 (Ingestion), 2 (Retrieval and Evaluation), 3 (Generation), 7 (Infrastructure and CI/CD) |
| 🟡 Important | 0 (Foundation), 4 (Production API), 5 (Frontend), 8 (Presentation) |
| 🟢 After launch | 6 (Observability), answer-quality eval |

> Stage 2's evaluation work makes the biggest difference to how the project is perceived. Don't skip it.

**Total estimate:** ~6–8 weekends.
