# 0004. Hybrid retrieval: BM25 in Postgres, weighted RRF, exact article lookup

- **Status:** Accepted
- **Date:** 2026-12-07

## Context

Questions arrive in everyday Chilean Spanish ("¿me pueden despedir estando embarazada?"), while the law uses its own vocabulary ("fuero maternal", "término del contrato"). Some questions name an article directly ("¿qué dice el artículo 22?"). The plan was vector search plus Postgres full-text search, merged with Reciprocal Rank Fusion (RRF).

The first measurement on the golden set (45 questions, `tests/Rag.Evals`) showed hybrid search **below** vector search alone:

| Method | Recall@1 | Recall@5 | MRR@10 |
|---|---|---|---|
| vector | 0.344 | 0.733 | 0.534 |
| keyword (`ts_rank_cd`, stems OR-ed) | 0.233 | 0.322 | 0.299 |
| hybrid (RRF, equal weights) | 0.333 | 0.633 | 0.482 |

Postgres' `ts_rank` / `ts_rank_cd` have no inverse document frequency: a match on "trabajador" (in hundreds of chunks) counts as much as a match on "finiquito". With equal weight in the fusion, that noise displaced good vector results. Questions naming an article missed it because many other articles cite it.

## Decision

1. **Keyword search ranks with BM25** (k1 = 1.2, b = 0.75), computed in SQL over the existing Spanish `tsvector` column. Document frequencies come from the GIN index per query term; document length is the chunk's number of distinct stems. No extension or extra service is needed.
2. **Weighted RRF** with keyword weight **0.5** (vector 1.0).
3. **Exact article lookup**: when the question names an article, its chunks are returned first.

Measured with the same golden set:

| Method | Recall@1 | Recall@3 | Recall@5 | Recall@10 | MRR@10 |
|---|---|---|---|---|---|
| vector | 0.344 | 0.633 | 0.733 | 0.822 | 0.534 |
| keyword (BM25) | 0.344 | 0.522 | 0.589 | 0.611 | 0.471 |
| hybrid, keyword weight 1.0 | 0.478 | 0.644 | 0.678 | 0.756 | 0.585 |
| hybrid, keyword weight 0.5 | 0.522 | 0.667 | 0.700 | 0.800 | 0.622 |
| hybrid, keyword weight 0.25 | 0.456 | 0.622 | 0.700 | 0.800 | 0.582 |
| **hybrid, keyword weight 0.5 + article lookup (default)** | **0.544** | **0.667** | 0.700 | 0.800 | **0.637** |

## Consequences

- ✅ BM25 nearly doubles keyword Recall@5 (0.322 → 0.589).
- ✅ The default ranks the right article first far more often than vector alone (Recall@1 0.544 vs 0.344; MRR 0.637 vs 0.534). The answer generator (Stage 3) reads the top results in order, so the first positions matter most. The article lookup adds the last step (0.522 → 0.544 Recall@1).
- ✅ Everything stays in Postgres; the CI `retrieval-eval` job re-measures it on every pull request and fails below Recall@5 0.65.
- ❌ At Recall@5 and Recall@10, vector alone is still slightly ahead (0.733 vs 0.700, about 1.5 of 45 questions). Most remaining misses are vocabulary gaps (*vacaciones* vs *feriado*, *horas extra* vs *horas extraordinarias*, *almorzar* vs *colación*). Query rewriting with the LLM (Stage 3) is the planned fix, to be measured with the same evaluation.
- ❌ 45 questions is a small set: differences of one or two questions are within noise, and the weight was chosen on the same set it is measured on. A held-out set of new questions should confirm the choice.
- ❌ BM25 document length uses distinct stems, not token counts.
