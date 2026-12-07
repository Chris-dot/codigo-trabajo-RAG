# Evaluation corpus

`codigo-del-trabajo.lines.txt` is the cleaned text of the Código del Trabajo (DFL 1, 2002) as
extracted from the BCN PDF (version of 23-JUL-2026, 309 pages), one line per row as `[p<page>] text`.
Chilean laws are public; the source is <https://www.bcn.cl/leychile/navegar?idNorma=207436>.

It lets CI rebuild exactly the same 792 chunks without downloading the PDF:

```bash
dotnet run --project src/Rag.Ingestion.Cli -c Release -- ingest tests/Rag.Evals/corpus/codigo-del-trabajo.lines.txt
```

Regenerate it when the PDF changes, or when text extraction (`PdfPigTextExtractor`, `BcnTextCleaner`) changes:

```bash
dotnet run --project src/Rag.Ingestion.Cli -- chunk data/raw/codigo-del-trabajo.pdf --dump-lines tests/Rag.Evals/corpus/codigo-del-trabajo.lines.txt
```
