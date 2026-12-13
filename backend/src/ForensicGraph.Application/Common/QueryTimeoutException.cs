namespace ForensicGraph.Application.Common;

/// <summary>
/// Thrown when a read query runs past its time limit, for example a graph walk around a
/// very connected node. Mapped to HTTP 503: the request is valid, but a smaller one
/// (for example with a lower depth) is needed.
/// </summary>
public sealed class QueryTimeoutException : Exception
{
    public QueryTimeoutException(string message, Exception? innerException = null)
        : base(message, innerException)
    {
    }
}
