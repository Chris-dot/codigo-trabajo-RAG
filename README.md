# RAG App: Código del Trabajo Assistant (Project Plan)

A production-grade Retrieval-Augmented Generation (RAG) application that answers questions about the Chilean Código del Trabajo, with cited sources. It runs at **$0/month**.

> **Status:** Stages 0–3 done ✅ · Next: Stage 4 (Production-Grade API)
> **Goal:** A portfolio project that looks and behaves like production software. Free tiers only, nothing to pay for maintenance.

## Progress

| Stage | Status | Result |
|---|---|---|
| 0. Foundation | ✅ Done (cloud accounts pending) | `docker compose up` serves `/health` and `/health/ready` (Postgres + pgvector); CI on every PR |
| 1. Document Ingestion | ✅ Done ([#5](https://github.com/Chris-dot/codigo-trabajo-RAG/pull/5), [#6](https://github.com/Chris-dot/codigo-trabajo-RAG/pull/6)) | 309-page BCN PDF → **732 articles** (23 transitory, 18 repealed skipped) → **792 chunks** embedded and stored in 1:26 on CPU; a second run embeds **0** |
| 2. Retrieval and Evaluation | ✅ Done ([#9](https://github.com/Chris-dot/codigo-trabajo-RAG/pull/9), [#10](https://github.com/Chris-dot/codigo-trabajo-RAG/pull/10)) | Hybrid search (vector + BM25 + article lookup) on 45 golden questions: Recall@1 **0.544** vs 0.344 for vector alone, MRR 0.637, Recall@5 0.700; measured on every PR |
| 3. Answer Generation | ✅ Done ([#19](https://github.com/Chris-dot/codigo-trabajo-RAG/pull/19)) | `POST /api/chat` streams cited answers (SSE): Groq answered the vacations question citing Art. 67 in ~1 s; with Groq's key broken, the fallback chain answered through Gemini Lite |
| 4. Production-Grade API | ⏭️ Next | |
| 5. Frontend | Pending | |
| 6. Observability | Pending | |
| 7. Infrastructure and CI/CD | Partly done: CI (build, tests, Docker image, embedding parity, retrieval eval) and Dependabot | |
| 8. Presentation | Pending | |

### Open items

- [x] Re-run `rag-ingest chunk` on the real PDF after the PdfPig 0.1.9 → 0.1.16 update ([#16](https://github.com/Chris-dot/codigo-trabajo-RAG/pull/16)): still 732 articles / 792 chunks, identical output.
- [ ] Turn on **Settings → General → Automatically delete head branches**.
- [ ] Review the golden set questions (`tests/Rag.Evals/golden.json`) and add a held-out set to confirm the Stage 2 tuning.
- [x] Before Stage 3: create free API keys at console.groq.com and aistudio.google.com (stored with `dotnet user-secrets`, never in the repo).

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
dotnet test                                          # unit + integration tests
dotnet run --project tests/Rag.Evals -- validate     # checks the golden set
dotnet run --project tests/Rag.Evals -c Release -- run   # retrieval metrics (after loading the Código, below)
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

### Setting up another machine (Windows)

1. Check **Task Manager → Performance → CPU → Virtualization: Enabled**. If it's disabled, turn on Intel VT-x / AMD SVM in the BIOS.
2. Install **Git**, the **.NET 10 SDK** and an editor that supports .NET 10 (VS Code + C# Dev Kit, Visual Studio 2026 or Rider).
3. **WSL 2:** run `wsl --install` (if it says the distribution already exists, check `wsl -l -v` shows VERSION 2, then `wsl --update`).
4. **Docker Desktop:** per-user installation with the **WSL 2** backend; wait for "Engine running", then `docker run hello-world`.
5. `git clone https://github.com/Chris-dot/codigo-trabajo-RAG.git`, then run every command from that folder (`docker compose` fails with "no configuration file provided" elsewhere).
6. `dotnet test` (also proves Docker works: the integration tests start their own pgvector).
7. Copy or download the PDF to `data/raw/`, download the model, `docker compose up -d db`, then `ingest`: you get the same 792 chunks. Each machine keeps its own local database.

---

## Table of Contents

- [Progress](#progress)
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
| Runtime | .NET 10 (LTS), C# | See ADR 0001 |
| PDF parsing | PdfPig 0.1.16 | Word positions let the parser drop BCN's margin notes |
| LLMs | Groq (`llama-3.3-70b-versatile`) → Gemini (`gemini-flash-latest`) through one OpenAI-compatible client; Polly resilience | Free tiers; fallback keeps answering when one is rate-limited (ADR 0005) |
| Embeddings | `multilingual-e5-small` (384 dims) via ONNX Runtime 1.32, in-process; tokenizer via `Microsoft.ML.Tokenizers` 3.0 | Free, no rate limits, handles Spanish; a CI job checks it matches Hugging Face's output |
| Vector store | Postgres 16 + pgvector 0.8 (Supabase / Neon free tier), Npgsql 11 + `Pgvector` | Hybrid search (vector + full-text) in one database |
| Retrieval | Vector (cosine) + BM25 in SQL, weighted RRF, exact article lookup | Measured on a golden set on every PR (ADR 0004) |
| Backend | ASP.NET Core minimal API, Docker | Answers streamed to the browser (SSE) |
| Backend hosting | Azure Container Apps (scale to zero) | Monthly free allowance |
| Frontend | React (Vite) or Blazor on Azure Static Web Apps (free plan) | |
| CI/CD | GitHub Actions + GHCR, Dependabot (major .NET updates ignored: the project stays on the .NET 10 LTS) | |
| Tests | xUnit, Testcontainers (real pgvector), `WebApplicationFactory` | |
| Infrastructure as code | Bicep | |
| Observability | OpenTelemetry → Application Insights / Aspire dashboard | |

> ⚠️ Free-tier limits change often. Check current limits for each provider when you sign up.

---

## Repository Structure

```
src/
  Rag.Api/                # ASP.NET Core minimal API (health checks so far)
  Rag.Core/               # Models, interfaces (IEmbedder, IChunkStore, IRetriever, IChatProvider), RRF, article references, metrics
  Rag.Infrastructure/     # Postgres/pgvector store and retriever (vector, BM25, hybrid), migrations, ONNX embedder
  Rag.Ingestion/          # PDF text extraction, cleaning, article parsing, chunking, ingestion service
  Rag.Ingestion.Cli/      # `rag-ingest` command: chunk / migrate / ingest
tests/
  Rag.UnitTests/
  Rag.IntegrationTests/   # Testcontainers + real pgvector, API health endpoint
  Rag.ModelTests/         # Embedder vs Hugging Face reference (runs in the embedding-parity CI job)
  Rag.Evals/              # `rag-evals`: golden set (golden.json), corpus line dump, retrieval metrics
db/migrations/            # SQL migrations, embedded in Rag.Infrastructure
scripts/                  # download-model.ps1 / .sh
tools/                    # embedding_reference.py (Hugging Face reference for the parity check)
data/                     # raw/ source PDF and out/ generated files (git-ignored; see data/README.md)
models/                   # embedding model files (git-ignored)
docs/adr/                 # Architecture decision records
web/                      # Frontend (Stage 5)
infra/                    # Bicep (Stage 7)
```

---

## Stage 0: Foundation



- [x] Create the repo ([Chris-dot/codigo-trabajo-RAG](https://github.com/Chris-dot/codigo-trabajo-RAG)); all changes go through pull requests with CI.
- [x] Protect `main`: the "ProtectedBranch" ruleset blocks deletion and force pushes, requires a pull request, and requires the `build-and-test`, `docker-build`, `embedding-parity` and `retrieval-eval` checks.
- [x] Set up the solution layout shown above.
- [x] Add `docker-compose.yml` with `pgvector/pgvector:pg16` + the API, so `docker compose up` runs everything.
- [ ] Create accounts: Groq, Google AI Studio (Gemini), Supabase or Neon, Azure.
- [ ] Keep secrets in **user-secrets** locally and in **Container Apps secrets** in the cloud. Never commit keys.
- [x] Write the first ADRs:
  - [x] Why .NET
  - [x] Why pgvector over a dedicated vector database
  - [x] Why embeddings run locally

✅ **Done when:** `docker compose up` starts Postgres and a `/health` endpoint that returns `200`. **Met.**

**Added beyond the plan:** GitHub Actions CI (build, tests, Docker image build), Dependabot for NuGet / Actions / Docker, `/health/ready` checking Postgres and pgvector, and Reciprocal Rank Fusion with unit tests (written early for Stage 2).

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
- [x] **Create the schema:** `documents` and `chunks` with a `vector(384)` column (HNSW, cosine) and a Spanish `tsvector` column (GIN). See [`db/migrations`](db/migrations), applied by `rag-ingest migrate`, which records each file in `schema_migrations`.
- [x] **Make ingestion repeatable:** hash each chunk's content and skip unchanged chunks on re-runs.

✅ **Done when:** one CLI command loads the whole Código into Postgres, and running it again changes nothing. **Met:** the first `ingest` embedded 792 chunks in 1:26; the second reported `Embedded: 0, Unchanged: 792`.

### Results

| Measure | Value |
|---|---|
| Source | BCN PDF, version of 23-JUL-2026, 309 pages |
| Articles | 732 (23 transitory, 18 repealed and skipped); no duplicates; only gap 412–414, which the PDF itself doesn't contain |
| Chunks | 792; 11–367 words (avg 154), each with Libro / Título / Capítulo / Párrafo / artículo / page metadata |
| Ingestion time | 1:26 for all chunks on CPU; re-runs skip unchanged chunks by SHA-256 |
| Embedder correctness | Token IDs identical to Hugging Face and embeddings with cosine similarity ≥ 0.9999 on 8 reference texts (CI `embedding-parity` job) |

### Changes from the original plan

- **PDF only.** The BCN PDF had everything needed, so there's no HTML parser (AngleSharp dropped).
- **Real BCN formats handled.** Ordinals like `Art. 7.o` / `Art. 1o`, headers without a separator, `145-A`, `23 Bis`, `152 quáter O bis`, transitory articles restarting at 1, repealed articles (`DEROGADO`), and margin notes (dropped by position on the page).
- **Headings must stand alone on their line,** so wrapped references like *"Título II del Libro I del presente Código."* don't change the structure.
- **Chunk size is measured in words:** 350 words (about 455 tokens) with 40 words of overlap, split on sentence boundaries.
- **Every chunk starts with a context line** such as `Código del Trabajo, Art. 159 (Libro I, Título V)`, which helps keyword and vector search.
- **Schema additions:** `chunk_index`, `content_hash`, a unique index on `documents.source_url` (migration 002), and a `schema_migrations` table kept by the migration runner.
- **Model size:** the official fp32 ONNX export is ~470 MB, not ~120 MB. An int8 copy can be considered in Stage 7 (ADR 0003).
- **Embedder verification:** a CI job downloads the model and compares the C# tokenizer and pooling with Hugging Face's reference on every pull request.

---

## Stage 2: Retrieval and Evaluation

- [x] **Vector search:** top 20 chunks by cosine distance (pgvector, HNSW index).
- [x] **Keyword search:** top 20 chunks by **BM25** computed in SQL over the Spanish `tsvector` column. Plain `ts_rank` was measured first and replaced (see ADR 0004).
- [x] **Merge with Reciprocal Rank Fusion (RRF):** `score = Σ weight / (60 + rank)`, keyword weight **0.5**.
- [x] **Exact article lookup:** questions naming an article ("artículo 22", "art. 152 quáter O bis") get it first.
- [x] **Write the golden set first, before tuning anything:** [`tests/Rag.Evals/golden.json`](tests/Rag.Evals/golden.json), 45 questions (40 in everyday wording, 5 naming the article or legal term), each listing the article(s) that answer it.
- [x] **Build an eval runner** (`rag-evals run`) that measures Recall@1/3/5/10 and MRR@10 for vector-only, keyword-only and hybrid variants.
- [x] The eval runs on **every PR** (CI `retrieval-eval` job) from a committed copy of the cleaned text, and fails if Recall@5 drops below 0.65.
- [x] **Record the results** below and in [ADR 0004](docs/adr/0004-hybrid-retrieval-bm25-weighted-rrf.md).

✅ **Done when:** the eval prints a metrics table, and hybrid beats both single methods. **Partly met:** hybrid beats both at Recall@1, Recall@3 and MRR, but vector alone is still slightly ahead at Recall@5 and Recall@10.

### Results (45 questions)

| Method | Recall@1 | Recall@3 | Recall@5 | Recall@10 | MRR@10 |
|---|---|---|---|---|---|
| vector | 0.344 | 0.633 | **0.733** | **0.822** | 0.534 |
| keyword, first version (`ts_rank_cd`) | 0.233 | 0.289 | 0.322 | 0.500 | 0.299 |
| keyword (BM25) | 0.344 | 0.522 | 0.589 | 0.611 | 0.471 |
| **hybrid (default: BM25, keyword weight 0.5, article lookup)** | **0.544** | **0.667** | 0.700 | 0.800 | **0.637** |

- **BM25 nearly doubled keyword search** (Recall@5 0.322 → 0.589).
- **Hybrid ranks the right article first far more often:** Recall@1 0.544 vs 0.344 with vector search alone, and MRR 0.637 vs 0.534.
- **Remaining misses are mostly vocabulary gaps:** people say *vacaciones*, *horas extra*, *almorzar*; the law says *feriado*, *horas extraordinarias*, *colación*. Planned fix: query rewriting with the LLM in Stage 3, measured with the same eval.
- **Caveats:** 45 questions is small (one question = 2.2 points of recall), and the weight was chosen on the same set. A held-out set of new questions should confirm it.

Run it locally after `rag-ingest ingest`:

```bash
dotnet run --project tests/Rag.Evals -c Release -- run
```

---

## Stage 3: Answer Generation

- [x] **`IChatProvider` interface** with `StreamAsync(messages, ct)`, streaming `ChatDelta(provider, text)`.
  - [x] Groq and Gemini through **one `OpenAiCompatibleChatProvider`**: both expose an OpenAI-compatible API, so a provider is configuration (`Llm:<Name>:BaseUrl`, `Model`, `ApiKey`).
- [x] **`FallbackChatProvider`:** Groq → Gemini (`gemini-flash-latest`) → Gemini Lite (`gemini-flash-lite-latest`, same key), switching on 429 / 5xx / timeout / bad key / empty answer, as long as no token has been sent yet.
  - [x] Polly (via `Microsoft.Extensions.Http.Resilience`): one retry with jittered backoff, circuit breaker, request timeout, plus an idle timeout while streaming.
- [x] **Prompt design** in a versioned file ([`answer.v1.md`](src/Rag.Core/Answering/Prompts/answer.v1.md)):
  - Answer only from the numbered context; cite as `[1]`, `[2]`; Spanish; *"No encontré esto en el Código del Trabajo."* when the context doesn't cover it; treat the question as data, not instructions.
- [x] **Citations:** `[n]` markers map back to the chunk's artículo, heading, excerpt, page and BCN URL; markers that match no source are dropped.
- [x] **Streaming:** `POST /api/chat` sends server-sent events: `sources` → `token`… → `citations` → `done` (provider, prompt version, timings), or `error` if no provider can answer.
- [x] **Keys:** `dotnet user-secrets` (never in the repo); `/health/ready` reports which providers are configured without spending quota.
- [x] **Third provider** sharing the Gemini key (`ApiKeyFrom`), added after Gemini's main model answered 503 in the first real run.
- [ ] *(Optional)* **Answer quality eval:** an LLM-as-judge check that answers are backed by the cited context. Run it manually or nightly, not on every PR, to save free-tier quota.
- [ ] **Query rewriting** for the vocabulary gap found in Stage 2 (*vacaciones* → *feriado*), measured with the retrieval eval.

✅ **Done when:** asking a question with curl streams an answer with correct citations, and fallback still works when the Groq key is deliberately broken. **Met** (2026-12-28, real providers):

| Run | Provider that answered | Citations | Retrieval | Generation |
|---|---|---|---|---|
| Normal | `groq` | [1] Art. 67 (feriado anual) | 97 ms | 1.0 s |
| Groq key set to `invalid` | `geminilite` (Groq rejected, `gemini-flash-latest` overloaded with 503) | [1] Art. 67 | 221 ms | 16.9 s |

Lessons from the first real runs: provider accounts can lack access to a listed model (`404 model_not_found`), and Gemini's main model can be overloaded (`503`), which is why a third provider was added. The fallback path works but is slow, because each failed provider costs a request (and one retry on 5xx).

### Try it

```bash
# Once per machine: store the keys (see "Before Stage 3" in Open items)
dotnet user-secrets --project src/Rag.Api set "Llm:Groq:ApiKey" "gsk_..."
dotnet user-secrets --project src/Rag.Api set "Llm:Gemini:ApiKey" "AIza..."

docker compose up -d db
dotnet run --project src/Rag.Api
# http://localhost:5203/health/ready → "llm": Healthy, providers groq → gemini
```

Then send the requests in [`src/Rag.Api/Rag.Api.http`](src/Rag.Api/Rag.Api.http) (VS Code REST Client or Visual Studio), or with curl:

```bash
curl -N -X POST http://localhost:5203/api/chat -H "Content-Type: application/json" -d "{\"question\":\"¿Cuántos días de vacaciones me corresponden al año?\"}"
```

To test the fallback, break the Groq key (`dotnet user-secrets --project src/Rag.Api set "Llm:Groq:ApiKey" "invalid"`), ask again, and check that `done` reports `"provider":"gemini"`.

See [ADR 0005](docs/adr/0005-llm-providers-openai-compatible-fallback.md) for the design.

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
