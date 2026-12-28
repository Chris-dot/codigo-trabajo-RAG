using System.Net;

namespace Rag.Infrastructure.Llm;

/// <summary>A provider answered with an error status.</summary>
public sealed class ChatProviderException(string provider, HttpStatusCode statusCode, string detail)
    : Exception($"{provider} returned {(int)statusCode} {statusCode}: {detail}")
{
    public string Provider { get; } = provider;

    public HttpStatusCode StatusCode { get; } = statusCode;

    /// <summary>Rate limits, timeouts and server errors may pass; 4xx errors like a bad key or model will not.</summary>
    public bool IsTransient => StatusCode is HttpStatusCode.TooManyRequests or HttpStatusCode.RequestTimeout
        || (int)StatusCode >= 500;
}
