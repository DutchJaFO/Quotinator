namespace Quotinator.Tools.SourceServer.Models;

/// <summary>
/// One request the server received on a served path. Headers are kept whole so #331 can assert a
/// conditional request without changing this shape.
/// </summary>
public sealed class ReceivedRequestDto
{
    /// <summary>The HTTP method.</summary>
    public required string Method { get; init; }

    /// <summary>The request path, without the query string.</summary>
    public required string Path { get; init; }

    /// <summary>Every request header, by name, with all of its values.</summary>
    public required Dictionary<string, string[]> Headers { get; init; }

    /// <summary>When the request arrived, in UTC.</summary>
    public required DateTimeOffset ReceivedAtUtc { get; init; }
}
