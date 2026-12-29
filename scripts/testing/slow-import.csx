#!/usr/bin/env dotnet-script
#nullable enable
// Writes an import file large enough that seeding it takes long enough to be watched. A document that
// asserts what the application shows while a reseed runs needs one that lasts several seconds, and the
// time goes into the rows a file adds: every quote written here names a film and a character of its own,
// so each adds three. The same --quotes always writes the same file.
//
// Usage (run from repo root):
//   dotnet-script scripts/testing/slow-import.csx -- --out <file> --quotes <count>
//
// Options:
//   --out    <file>   Where to write the import file; parent directories are created (required)
//   --quotes <count>  How many quotes it holds (required)

using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

string? Value(string flag) => Args.SkipWhile(a => a != flag).Skip(1).FirstOrDefault();

string? outPath = Value("--out");

if (string.IsNullOrEmpty(outPath) || !int.TryParse(Value("--quotes"), out int count) || count < 1)
{
    Console.Error.WriteLine("Usage: dotnet-script scripts/testing/slow-import.csx -- --out <file> --quotes <count>");
    return 1;
}

ImportFile file = new()
{
    Quotes = [.. Enumerable.Range(1, count).Select(number => new ImportQuote
    {
        Id = $"7c1e5a20-3b6d-4f81-9a57-{number:x12}",
        Quote = $"Test line {number} written to make a reseed last.",
        Source = $"Xyzzyslow Film {number}",
        Character = $"Xyzzyslow Speaker {number}",
    })],
};

string full = Path.GetFullPath(outPath);
Directory.CreateDirectory(Path.GetDirectoryName(full)!);
File.WriteAllText(full, JsonSerializer.Serialize(file, new JsonSerializerOptions { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping }));
Console.WriteLine($"wrote {count} quotes to {full}");
return 0;

sealed class ImportFile
{
    [JsonPropertyName("quotes")]
    public List<ImportQuote> Quotes { get; init; } = [];
}

sealed class ImportQuote
{
    [JsonPropertyName("id")]
    public string Id { get; init; } = string.Empty;

    [JsonPropertyName("quote")]
    public string Quote { get; init; } = string.Empty;

    [JsonPropertyName("originalLanguage")]
    public string OriginalLanguage { get; init; } = "en";

    [JsonPropertyName("source")]
    public string Source { get; init; } = string.Empty;

    [JsonPropertyName("date")]
    public string Date { get; init; } = "2026";

    [JsonPropertyName("character")]
    public string Character { get; init; } = string.Empty;

    [JsonPropertyName("type")]
    public string Type { get; init; } = "movie";

    [JsonPropertyName("genres")]
    public List<string> Genres { get; init; } = ["drama"];
}
