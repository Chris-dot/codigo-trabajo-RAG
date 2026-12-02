-- 002_document_source_unique.sql
-- One row per source document, so re-ingesting the same PDF updates it instead of duplicating it.
-- Migrations must be idempotent: the Docker init script and the migration runner may both apply them.

create unique index if not exists documents_source_url_key on documents (source_url);
