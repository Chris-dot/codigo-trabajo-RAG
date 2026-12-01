# 0001. Build the backend in .NET

- **Status:** Accepted
- **Date:** 2026-11-30

## Context

Most RAG examples and frameworks are Python-first (LangChain, LlamaIndex). The project is a portfolio piece meant to show production engineering, and the author's professional stack is .NET on Azure.

## Decision

Build the API, ingestion and evaluation tooling in C# on .NET 10 (LTS), as an ASP.NET Core minimal API. Call LLM providers directly over HTTP rather than through an orchestration framework.

## Consequences

- ✅ Strong typing, mature DI, built-in health checks, rate limiting, OpenTelemetry and ProblemDetails.
- ✅ Shows RAG built from its parts (chunking, retrieval, fusion, prompting) instead of hidden behind a framework.
- ✅ Matches the target job market (.NET + Azure) and AZ-204 preparation.
- ❌ Fewer ready-made RAG libraries; some pieces (tokenizer for the embedding model, RRF) are written by hand.
- ❌ Most RAG tutorials and examples will need translating from Python.
