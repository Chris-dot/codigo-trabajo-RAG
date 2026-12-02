namespace Rag.Ingestion.Parsing;

public interface IPdfTextExtractor
{
    /// <summary>Extracts the body text of a PDF as lines, in reading order.</summary>
    IReadOnlyList<SourceLine> Extract(string pdfPath);
}
