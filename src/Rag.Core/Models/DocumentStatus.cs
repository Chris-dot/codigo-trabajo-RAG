namespace Rag.Core.Models;

/// <summary>Lifecycle of an uploaded document: queued → parsing → embedding → ready / failed.</summary>
public enum DocumentStatus
{
    Queued,
    Parsing,
    Embedding,
    Ready,
    Failed,
}
