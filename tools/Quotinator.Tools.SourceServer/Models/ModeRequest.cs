using Quotinator.Tools.SourceServer.Enums;

namespace Quotinator.Tools.SourceServer.Models;

/// <summary>The body of <c>POST /control/mode</c>: <c>{"mode":"status","status":503}</c> and so on.</summary>
public sealed class ModeRequest
{
    /// <summary>The mode every served path answers with from now on.</summary>
    public SourceServerMode Mode { get; init; }

    /// <summary>The status to answer with; required for <see cref="SourceServerMode.Status"/>, ignored otherwise.</summary>
    public int? Status { get; init; }
}
