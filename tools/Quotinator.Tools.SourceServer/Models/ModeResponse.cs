using System.Text.Json.Serialization;
using Quotinator.Tools.SourceServer.Enums;

namespace Quotinator.Tools.SourceServer.Models;

/// <summary>The current mode, as <c>GET /control/mode</c> and <c>POST /control/mode</c> answer it.</summary>
public sealed class ModeResponse
{
    /// <summary>The mode every served path answers with.</summary>
    public SourceServerMode Mode { get; init; }

    /// <summary>The status answered in <see cref="SourceServerMode.Status"/>; absent in every other mode.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? Status { get; init; }
}
