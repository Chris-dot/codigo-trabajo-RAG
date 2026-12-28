# Architecture Decision Records

Short records of the decisions that shape this project: the context, what was decided, and what it costs.

| # | Decision | Status |
|---|---|---|
| [0001](0001-dotnet-backend.md) | Build the backend in .NET | Accepted |
| [0002](0002-pgvector-for-vector-storage.md) | Use Postgres + pgvector instead of a dedicated vector database | Accepted |
| [0003](0003-local-embeddings-onnx.md) | Run embeddings in-process with ONNX Runtime | Accepted |
| [0004](0004-hybrid-retrieval-bm25-weighted-rrf.md) | Hybrid retrieval: BM25 in Postgres, weighted RRF, exact article lookup | Accepted |
| [0005](0005-llm-providers-openai-compatible-fallback.md) | LLM providers: one OpenAI-compatible client, Groq first, Gemini as fallback | Accepted |

New ADRs: copy the format below, use the next number, and never rewrite an accepted ADR. Supersede it with a new one.
