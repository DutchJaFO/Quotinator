using System.Text.Json.Serialization;

namespace Quotinator.Tools.SourceServer.Enums;

/// <summary>
/// How every served path answers until the mode is changed (#462). #329 (retry) and #331 (conditional
/// requests) add members here rather than reshaping the control contract.
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter<SourceServerMode>))]
public enum SourceServerMode
{
    /// <summary>The fixture file, with <c>200</c>.</summary>
    [JsonStringEnumMemberName("normal")]
    Normal,

    /// <summary>The status the mode was set with, and no fixture.</summary>
    [JsonStringEnumMemberName("status")]
    Status,

    /// <summary><c>200</c> with a body that is not quote JSON.</summary>
    [JsonStringEnumMemberName("unusable")]
    Unusable,
}
