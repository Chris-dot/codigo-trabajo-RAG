# 0003. Run embeddings in-process with ONNX Runtime

- **Status:** Accepted
- **Date:** 2026-11-30

## Context

Every document chunk and every question must be embedded. Hosted embedding APIs have free-tier rate limits, add network latency, and make the retrieval evaluation depend on an external service. The corpus is in Spanish.

## Decision

Use `multilingual-e5-small` (384 dimensions) exported to ONNX and run it inside the API process with `Microsoft.ML.OnnxRuntime`, behind the `IEmbedder` interface. Ship the model file inside the Docker image. Follow the model's convention of prefixing passages with `"passage: "` and questions with `"query: "`.

## Consequences

- ✅ No cost, no rate limits, no external dependency for embeddings.
- ✅ Deterministic embeddings, so the retrieval evaluation can run on every pull request.
- ✅ Good multilingual quality for its size.
- ❌ Larger container image and higher memory use: the official fp32 export is ~470 MB. An int8-quantized copy (~120 MB) can be produced at image build time in Stage 7, if retrieval quality holds up in the evals.
- ❌ Embedding runs on CPU, so bulk ingestion is slower than a GPU-backed API.
- ❌ The tokenizer must be wired up in .NET to match the model exactly. A CI job (`embedding-parity`) compares token ids and embeddings with Hugging Face's reference implementation on every pull request.
