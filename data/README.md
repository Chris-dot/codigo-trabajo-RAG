# Data

Source files and generated output. Both folders are git-ignored; only this README is committed.

## `raw/`: the source document

Download the current Código del Trabajo PDF from the Biblioteca del Congreso Nacional:

1. Open <https://www.bcn.cl/leychile/navegar?idNorma=207436>
2. Use the **Descargar** option and choose **PDF**.
3. Save it as `data/raw/codigo-del-trabajo.pdf`.

The parser expects BCN's layout: a "DFL 1, TRABAJO (2002)" header, a "Biblioteca del Congreso
Nacional de Chile" footer, and amendment notes in a right-hand margin column.

## `out/`: generated output

```bash
dotnet run --project src/Rag.Ingestion.Cli -- chunk data/raw/codigo-del-trabajo.pdf --dump-lines data/out/lines.txt
```

- `chunks.jsonl`: one chunk per line (content, SHA-256 hash, article metadata).
- `lines.txt`: the cleaned text lines with page numbers, useful when tuning the parser.
