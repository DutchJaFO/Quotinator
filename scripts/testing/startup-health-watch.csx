#nullable enable

// Watches /api/v1/health from container start until the application is ready, for startup-and-degradation/03.
//
// No answer is waited through only until the first answer: before it, the application has not bound yet.
// After it, every answer must be 503 with status "starting" or 200 with status "healthy"; anything else,
// including no answer at all, fails at once. The watch stops at the first 200, and fails if the limit passes
// first. What the application answers during the window itself is proven in process (StartupWaitMiddlewareTests,
// StartupWindowTests), not here: how many requests land in it depends on how fast the machine seeds (#438).
//
// The record written to --out holds the attempts that drew no answer before the first, the first answer's
// status, the number of 503s, the final status, and the failure, if any (ADR 010: the logic behind a document
// step is C#).
//
// Usage:
//   dotnet-script scripts/testing/startup-health-watch.csx -- --port <port> --out <file> [options]
//
//   --port <port>         The host port the container publishes (required)
//   --out <file>          Where the JSON record is written (required)
//   --limit <s>           How long to wait for 200 (default: 120)
//
// Exits 0 when /health reaches 200 within the limit by the rules above, 1 otherwise. With no arguments it
// prints this usage and exits 1.

using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Text.Json.Serialization;

string? Value(string flag) => Args.SkipWhile(a => a != flag).Skip(1).FirstOrDefault();

string? port = Value("--port");
string? outFile = Value("--out");

if (port is null || outFile is null)
{
    Console.Error.WriteLine("Usage: dotnet-script scripts/testing/startup-health-watch.csx -- --port <port> --out <file> [--limit <seconds>]");
    Environment.Exit(1);
    return;
}

int limit = int.TryParse(Value("--limit"), out int given) ? given : 120;
string url = $"http://localhost:{port}/api/v1/health";

HttpClient client = new() { Timeout = TimeSpan.FromSeconds(5) };
DateTime deadline = DateTime.UtcNow.AddSeconds(limit);

int noAnswerBeforeFirst = 0;
int? firstStatus = null;
int startingCount = 0;
int? finalStatus = null;
string? failure = null;

while (failure is null && finalStatus is null)
{
    if (DateTime.UtcNow >= deadline)
    {
        failure = firstStatus is null
            ? $"{url} did not answer within the {limit}s limit."
            : $"{url} did not answer 200 within the {limit}s limit.";
        break;
    }

    int status;
    string body;

    try
    {
        using HttpResponseMessage response = await client.GetAsync(url);
        status = (int)response.StatusCode;
        body = await response.Content.ReadAsStringAsync();
    }
    catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException)
    {
        if (firstStatus is not null)
        {
            failure = $"No answer after the first: {exception.GetType().Name}: {exception.Message}";
            break;
        }

        // Nothing listens yet, or the port is published before the application binds.
        noAnswerBeforeFirst++;
        await Task.Delay(100);
        continue;
    }

    firstStatus ??= status;
    string? healthStatus = StatusField(body);

    if (status == (int)HttpStatusCode.ServiceUnavailable && healthStatus == "starting")
    {
        startingCount++;
        await Task.Delay(100);
    }
    else if (status == (int)HttpStatusCode.OK && healthStatus == "healthy")
    {
        finalStatus = status;
    }
    else
    {
        failure = $"Answered {status} with status \"{healthStatus}\", which is neither 503 \"starting\" nor 200 \"healthy\": {body}";
    }
}

WatchRecord record = new(noAnswerBeforeFirst, firstStatus, startingCount, finalStatus, failure);

string? directory = Path.GetDirectoryName(Path.GetFullPath(outFile));
if (directory is not null)
    Directory.CreateDirectory(directory);

JsonSerializerOptions options = new() { WriteIndented = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
File.WriteAllText(outFile, JsonSerializer.Serialize(record, options), new System.Text.UTF8Encoding(encoderShouldEmitUTF8Identifier: false));

Console.WriteLine($"no answer before the first: {noAnswerBeforeFirst}");
Console.WriteLine($"first status: {firstStatus?.ToString() ?? "none"}");
Console.WriteLine($"503 starting: {startingCount}");
Console.WriteLine($"final status: {finalStatus?.ToString() ?? "none"}");

if (failure is not null)
{
    Console.Error.WriteLine(failure);
    Environment.Exit(1);
}

static string? StatusField(string body)
{
    try
    {
        return JsonSerializer.Deserialize<HealthBody>(body)?.Status;
    }
    catch (JsonException)
    {
        return null;
    }
}

record HealthBody([property: JsonPropertyName("status")] string? Status);

record WatchRecord(int NoAnswerBeforeFirst, int? FirstStatus, int StartingCount, int? FinalStatus, string? Failure);
