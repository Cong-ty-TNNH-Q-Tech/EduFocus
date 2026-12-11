namespace EduFocus.Parent.Core.Services;

public sealed class CloudApiException : Exception
{
    public CloudApiException(
        int statusCode,
        string code,
        string message,
        string? traceId = null,
        TimeSpan? retryAfter = null,
        Exception? innerException = null,
        long? linkGeneration = null)
        : base(message, innerException)
    {
        StatusCode = statusCode;
        Code = code;
        TraceId = traceId;
        RetryAfter = retryAfter;
        LinkGeneration = linkGeneration;
    }

    public int StatusCode { get; }

    public string Code { get; }

    public string? TraceId { get; }

    /// <summary>Server requested delay for 429 responses, when provided.</summary>
    public TimeSpan? RetryAfter { get; }

    /// <summary>
    /// <see cref="AppState.LinkGeneration"/> observed when the request started,
    /// used to discard stale 401 responses after re-pairing (#169).
    /// </summary>
    public long? LinkGeneration { get; init; }
}
