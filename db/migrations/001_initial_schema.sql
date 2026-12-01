-- 001_initial_schema.sql
-- Runs automatically on the first start of the local Postgres container
-- (mounted into /docker-entrypoint-initdb.d). Apply it manually on Supabase / Neon.

create extension if not exists vector;

create table if not exists documents (
    id          uuid primary key default gen_random_uuid(),
    title       text not null,
    source_url  text,
    status      text not null default 'queued'
                check (status in ('queued', 'parsing', 'embedding', 'ready', 'failed')),
    error       text,
    created_at  timestamptz not null default now(),
    updated_at  timestamptz not null default now()
);

create table if not exists chunks (
    id            uuid primary key default gen_random_uuid(),
    document_id   uuid not null references documents(id) on delete cascade,
    chunk_index   int  not null,
    content       text not null,
    -- SHA-256 of the content: lets re-ingestion skip chunks that did not change.
    content_hash  text not null,
    -- libro, titulo, articulo, pagina, source_url
    metadata      jsonb not null default '{}'::jsonb,
    -- multilingual-e5-small produces 384-dimension vectors.
    embedding     vector(384),
    tsv           tsvector generated always as (to_tsvector('spanish', content)) stored,
    created_at    timestamptz not null default now(),
    unique (document_id, chunk_index)
);

create index if not exists chunks_embedding_hnsw_idx on chunks using hnsw (embedding vector_cosine_ops);
create index if not exists chunks_tsv_gin_idx        on chunks using gin (tsv);
create index if not exists chunks_document_id_idx    on chunks (document_id);
create index if not exists chunks_content_hash_idx   on chunks (content_hash);
