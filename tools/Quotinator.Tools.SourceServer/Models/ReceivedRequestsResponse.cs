namespace Quotinator.Tools.SourceServer.Models;

/// <summary>The body of <c>GET /control/requests</c>: every request to a served path since start, in order.</summary>
public sealed class ReceivedRequestsResponse
{
    /// <summary>The requests, oldest first. Control calls are never recorded.</summary>
    public required List<ReceivedRequestDto> Requests { get; init; }
}
