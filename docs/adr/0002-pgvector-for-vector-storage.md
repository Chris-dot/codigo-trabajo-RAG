# 0002. Use Postgres + pgvector instead of a dedicated vector database

- **Status:** Accepted
- **Date:** 2026-11-30

## Context

Retrieval needs similarity search over embeddings and keyword search over text (articles are often found by exact terms like "artículo 159" or "finiquito"). The project must cost $0/month. Options considered: Pinecone, Qdrant Cloud, Azure AI Search, Postgres + pgvector.

## Decision

Store documents, chunks and embeddings in Postgres with the pgvector extension, hosted on a free Supabase or Neon tier. Use an HNSW index for vector search and a generated `tsvector` column with a GIN index (Spanish configuration) for full-text search. Merge both with Reciprocal Rank Fusion in application code.

## Consequences

- ✅ Hybrid search in one database and one query round-trip per method.
- ✅ Chunks, metadata, document status and the answer cache share one transactional store.
- ✅ Same image locally (`pgvector/pgvector`) and in the cloud; integration tests run against real pgvector via Testcontainers.
- ✅ Free tiers are enough for a corpus the size of the Código del Trabajo.
- ❌ At very large scale, a dedicated vector database would offer better recall/latency tuning and filtering.
- ❌ Free-tier hosts may pause idle databases; the first request after a pause is slow.
