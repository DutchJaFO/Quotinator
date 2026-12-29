using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using Quotinator.Tools.TestProbe.Arguments;
using Quotinator.Tools.TestProbe.Files;
using Quotinator.Tools.TestProbe.Results;

namespace Quotinator.Tools.TestProbe.Commands;

/// <summary>
/// <c>json-set</c>: copies a saved JSON file with one or more text values changed, so a document sends back
/// what a response gave it with only its own edit in it. Each <c>--set path=value</c> replaces text or
/// <c>null</c>, or adds a property its object lacks, since the API leaves an empty field out of a response.
/// When any of them cannot be made, nothing is written.
/// </summary>
internal sealed class JsonSetCommand : IProbeCommand
{
    private const string FileOption = "--file";
    private const string SetOption = "--set";
    private const string OutOption = "--out";

    /// <summary>PowerShell 5.1 prefixes one when it writes a file.</summary>
    private const char ByteOrderMark = '\uFEFF';

    // The default encoder escapes every accented letter and quotation mark, so a quote's text would leave
    // here spelled differently from how the response carried it. The file is never embedded in HTML.
    private static readonly JsonSerializerOptions Unescaped = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    /// <inheritdoc/>
    public ExpectationResult Run(IReadOnlyList<string> args, TextReader stdin)
    {
        // Every option takes one value, so the options are the arguments at even positions.
        for (int index = 0; index < args.Count; index += 2)
        {
            if (args[index] is not (FileOption or SetOption or OutOption))
            {
                return ExpectationResult.Failed($"unknown option '{args[index]}'");
            }

            if (index + 1 >= args.Count)
            {
                return ExpectationResult.Failed($"{args[index]} needs a value");
            }
        }

        string? file = OptionReader.Single(args, FileOption);
        string? output = OptionReader.Single(args, OutOption);
        IReadOnlyList<string[]> sets = OptionReader.All(args, SetOption, 1, out _);

        if (file is null || output is null || sets.Count == 0)
        {
            return ExpectationResult.Failed($"json-set needs {FileOption}, {OutOption} and at least one {SetOption}");
        }

        if (!File.Exists(file))
        {
            return ExpectationResult.Failed($"{file} is not a file; nothing to read");
        }

        JsonNode? root;

        try
        {
            root = JsonNode.Parse(File.ReadAllText(file).TrimStart(ByteOrderMark));
        }
        catch (JsonException exception)
        {
            return ExpectationResult.Failed($"{file} is not JSON: {exception.Message}");
        }

        List<string> observations = [];
        List<string> failures = [];

        foreach (string[] set in sets)
        {
            string? observation = Set(root, set[0], out string failure);

            if (observation is null)
            {
                failures.Add(failure);
            }
            else
            {
                observations.Add(observation);
            }
        }

        if (failures.Count > 0)
        {
            return new ExpectationResult([], failures);
        }

        ExpectationResult written = FileOperations.WriteText(output, root?.ToJsonString(Unescaped) ?? "null");

        return written with { Observations = [.. observations, .. written.Observations] };
    }

    /// <summary>Makes one edit and says what it did; null, with the reason, when the edit cannot be made.</summary>
    private static string? Set(JsonNode? root, string assignment, out string failure)
    {
        failure = string.Empty;
        int separator = assignment.IndexOf('=');

        if (separator <= 0)
        {
            failure = $"{SetOption} needs path=value, got '{assignment}'";
            return null;
        }

        string path = assignment[..separator];
        string value = assignment[(separator + 1)..];
        string[] segments = path.Split('.');
        JsonNode? parent = root;

        foreach (string segment in segments[..^1])
        {
            if (!TryStep(parent, segment, out parent))
            {
                failure = $"{path}: '{segment}' is absent, so there is nowhere to put the value";
                return null;
            }
        }

        string last = segments[^1];

        if (!TryStep(parent, last, out JsonNode? current))
        {
            if (parent is not JsonObject lacking)
            {
                failure = $"{path}: '{last}' is absent, and only an object can be given a new property";
                return null;
            }

            lacking[last] = value;
            return $"{path} added as \"{value}\"";
        }

        if (current is not null && current.GetValueKind() != JsonValueKind.String)
        {
            failure = $"{path}: only text or null can be changed, got: {current.ToJsonString(Unescaped)}";
            return null;
        }

        string before = current?.ToJsonString(Unescaped) ?? "null";

        if (parent is JsonArray array)
        {
            array[int.Parse(last, CultureInfo.InvariantCulture)] = value;
        }
        else
        {
            parent![last] = value;
        }

        return $"{path} changed from {before} to \"{value}\"";
    }

    /// <summary>Follows one segment; false when the node has no such property or element.</summary>
    private static bool TryStep(JsonNode? node, string segment, out JsonNode? next)
    {
        next = null;

        if (node is JsonObject properties)
        {
            return properties.TryGetPropertyValue(segment, out next);
        }

        if (node is JsonArray array
            && int.TryParse(segment, NumberStyles.None, CultureInfo.InvariantCulture, out int index)
            && index < array.Count)
        {
            next = array[index];
            return true;
        }

        return false;
    }
}
