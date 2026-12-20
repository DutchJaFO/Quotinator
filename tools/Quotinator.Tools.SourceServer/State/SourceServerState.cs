using Microsoft.AspNetCore.Http;
using Quotinator.Tools.SourceServer.Enums;
using Quotinator.Tools.SourceServer.Models;

namespace Quotinator.Tools.SourceServer.State;

/// <summary>
/// The server's mode and its request record. Held in memory only, so every start begins at
/// <see cref="SourceServerMode.Normal"/> with an empty record: a document that stops and starts the
/// container sets its mode again after the server is ready.
/// </summary>
public sealed class SourceServerState
{
    private readonly Lock _gate = new();
    private readonly List<ReceivedRequestDto> _requests = [];
    private SourceServerMode _mode = SourceServerMode.Normal;
    private int? _status;

    /// <summary>The current mode, with its status when it is <see cref="SourceServerMode.Status"/>.</summary>
    public ModeResponse GetMode()
    {
        lock (_gate)
            return new ModeResponse { Mode = _mode, Status = _status };
    }

    /// <summary>Applies a mode to every served path until it is changed again.</summary>
    /// <param name="mode">The mode to apply.</param>
    /// <param name="status">The status to answer with in <see cref="SourceServerMode.Status"/>; ignored otherwise.</param>
    public ModeResponse SetMode(SourceServerMode mode, int? status)
    {
        lock (_gate)
        {
            _mode   = mode;
            _status = mode == SourceServerMode.Status ? status : null;
            return new ModeResponse { Mode = _mode, Status = _status };
        }
    }

    /// <summary>Records one request to a served path.</summary>
    /// <param name="request">The request as it arrived.</param>
    public void Record(HttpRequest request)
    {
        ReceivedRequestDto received = new()
        {
            Method        = request.Method,
            Path          = request.Path.Value ?? string.Empty,
            Headers       = request.Headers.ToDictionary(h => h.Key, h => (string[])[.. h.Value.OfType<string>()], StringComparer.OrdinalIgnoreCase),
            ReceivedAtUtc = DateTimeOffset.UtcNow,
        };

        lock (_gate)
            _requests.Add(received);
    }

    /// <summary>Every recorded request since start, oldest first.</summary>
    public ReceivedRequestsResponse GetRequests()
    {
        lock (_gate)
            return new ReceivedRequestsResponse { Requests = [.. _requests] };
    }
}
