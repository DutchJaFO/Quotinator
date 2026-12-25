#!/usr/bin/env dotnet-script
#nullable enable
// Makes one HTTP call against a running Quotinator test container, for the three things Windows
// PowerShell 5.1 cannot do cleanly on its own. Everything else in docs/automated-testing/ uses
// Invoke-RestMethod directly — this exists for the gaps, not as a wrapper around the whole protocol.
//
// The three gaps, each measured rather than assumed (see #339's plan doc, "the suite is converted from
// bash to PowerShell"):
//
//   1. Multipart upload. Invoke-RestMethod gained -Form in PowerShell 7; 5.1 is what is installed, and
//      hand-building a multipart body in a document is not a test step anyone can read.
//   2. A status a test expects to be non-2xx. Invoke-RestMethod throws on all 88 of them across the
//      suite, and reading the problem body back out of the exception in 5.1 needs a StreamReader over
//      $_.Exception.Response — three lines of ceremony per assertion, repeated 88 times.
//   3. JSON reaching a process intact. PowerShell 5.1 strips the quotes from '{"a":"b"}' before a
//      native exe ever sees it, yielding {a:b}. Nothing here takes JSON as a command-line argument:
//      a request body arrives on stdin, and an import's settings are built from --duplicate-resolution.
//
// Output contract: the response body goes to stdout and nothing else does, so a step can pipe it
// straight into ConvertFrom-Json. The request line and the status go to stderr, so a reader following a
// document sees what was called and what answered — the same reason test-env.csx echoes its docker
// commands.
//
// Usage (run from repo root):
//   dotnet-script scripts/testing/http.csx -- --url <url> [options]
//
// Options:
//   --url    <url>        The full URL to call, including the host port (this or --url-file is required)
//   --url-file <path>     Read the URL from this file, written by TestProbe url, for a URL carrying a value
//                         an earlier response returned
//   --method <verb>       GET (default), POST, PUT, PATCH or DELETE
//   --api-key <key>       Value for the X-Api-Key header (default: smoketest, what the test
//                         environment sets). --no-key omits the header entirely, which is how a test
//                         asserts that an admin endpoint rejects an unauthenticated call
//   --no-key              Send no X-Api-Key header
//   --accept <type>       Value for the Accept header. No Accept header is sent without it, which is
//                         not the same as "anything": content negotiation that looks for text/html
//                         finds nothing, so a document asserting on the HTML a browser would get has
//                         to say so. Found by #327's full run, where startup-and-degradation/03
//                         expected the HTML wait page from a request that could never ask for it
//   --accept-language <value>
//                         Value for the Accept-Language header, which decides the language of an error
//                         message or notification text. None is sent without it
//   --file   <path>       Upload this file as the multipart "file" field
//   --duplicate-resolution <mode>
//                         Adds the import "settings" multipart field as
//                         {"duplicateResolution":{"default":"<mode>"}} — the only settings shape the
//                         suite uses. Built here so no document has to put JSON on a command line
//   --field  <name=value> Extra multipart field alongside --file; repeatable. For plain values only —
//                         a JSON value would lose its quotes on the way here, which is exactly what
//                         --duplicate-resolution exists to avoid
//   --json-stdin          Read the request body from stdin and send it as application/json. A leading
//                         BOM is stripped: PowerShell 5.1 adds one when it pipes a string to a native
//                         process, and it would otherwise reach the server as part of the body
//   --json-file <path>    Send this file as the application/json request body, which needs no pipe
//   --expect <code>       Exit 1 unless the response status is exactly this. What makes a failing step
//                         stop the run at the step that caused it
//   --wait-for <code>     Poll until the response status is exactly this, then carry on and report it
//                         like any other call. Replaces a shell `until … done` loop, and unlike one it
//                         gives up: a condition that never arrives exits 1 rather than hanging the run
//   --wait-timeout <s>    How long --wait-for keeps trying (default: 300)
//   --status              Print only the status code to stdout, not the body
//   --body-out <path>     Also write the response body to this file (UTF-8, no BOM), parent directories
//                         created, so a following command reads it from the file rather than through a
//                         shell pipe (ADR 010: a document step is a single command)
//   --save <path>         Write the response body to this file byte for byte, for a body that is not
//                         text, such as a downloaded backup: --body-out decodes it as UTF-8 and would
//                         corrupt it. Prints the status code instead of the body
//   --headers-out <path>  Also write the response headers to this file as a JSON object, name to value,
//                         so a following command can assert on them with TestProbe json
//   --cookies-out <path>  Write each cookie the response sets as name=value, one per line, attributes
//                         dropped; an empty file when it sets none. Read back by --cookie-file, and
//                         asserted on with TestProbe file
//   --cookie-file <path>  Send the cookies in this file, written by --cookies-out, as the Cookie header,
//                         so a test brings the exact cookie it means to validate
//   --timeout <seconds>   Request timeout (default: 100)

using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;

string? Value(string flag) => Args.SkipWhile(a => a != flag).Skip(1).FirstOrDefault();
bool Flag(string flag) => Args.Contains(flag);

List<string> Values(string flag)
{
    List<string> found = [];

    for (int i = 0; i < Args.Count - 1; i++)
        if (Args[i] == flag) found.Add(Args[i + 1]);

    return found;
}

string? url = Value("--url");
string? urlFile = Value("--url-file");
string? jsonFile = Value("--json-file");
string? cookieFile = Value("--cookie-file");
string? cookiesOut = Value("--cookies-out");

foreach (string? named in new[] { urlFile, jsonFile, cookieFile })
{
    if (named is not null && !File.Exists(named))
    {
        Console.Error.WriteLine($"File not found: {named}");
        Environment.Exit(1);
        return;
    }
}

if (urlFile is not null)
    url = File.ReadAllText(urlFile).Trim();

if (string.IsNullOrEmpty(url))
{
    Console.Error.WriteLine("Usage: dotnet-script scripts/testing/http.csx -- --url <url> | --url-file <path> [--method <verb>] [...]");
    Environment.Exit(1);
    return;
}

string method = (Value("--method") ?? "GET").ToUpperInvariant();
string? file = Value("--file");
string? duplicateResolution = Value("--duplicate-resolution");
string? expect = Value("--expect");
string? waitFor = Value("--wait-for");

foreach ((string flag, string? given) in new[] { ("--expect", expect), ("--wait-for", waitFor) })
{
    if (given is not null && !int.TryParse(given, out _))
    {
        Console.Error.WriteLine($"{flag} takes an HTTP status code; {given} is not one.");
        Environment.Exit(1);
        return;
    }
}

if (file is not null && !File.Exists(file))
{
    Console.Error.WriteLine($"File not found: {file}");
    Environment.Exit(1);
    return;
}

int timeoutSeconds = int.TryParse(Value("--timeout"), out int parsed) ? parsed : 100;

HttpContent? content = null;

if (file is not null)
{
    MultipartFormDataContent form = [];

    // The API reads the upload as "file" and its options as "settings"; both names are the endpoint's,
    // not this script's choice.
    StreamContent fileContent = new(File.OpenRead(file));

    fileContent.Headers.ContentType = new MediaTypeHeaderValue(
        Path.GetExtension(file).ToLowerInvariant() switch
        {
            ".json" => "application/json",
            ".csv"  => "text/csv",
            _       => "application/octet-stream",
        });

    form.Add(fileContent, "file", Path.GetFileName(file));

    if (duplicateResolution is not null)
        form.Add(new StringContent($"{{\"duplicateResolution\":{{\"default\":\"{duplicateResolution}\"}}}}"), "settings");

    foreach (string field in Values("--field"))
    {
        int separator = field.IndexOf('=');

        if (separator < 1)
        {
            Console.Error.WriteLine($"--field takes name=value; {field} has no name.");
            Environment.Exit(1);
            return;
        }

        form.Add(new StringContent(field[(separator + 1)..]), field[..separator]);
    }

    content = form;
}
else if (jsonFile is not null)
{
    content = new StringContent(File.ReadAllText(jsonFile), System.Text.Encoding.UTF8, "application/json");
}
else if (Flag("--json-stdin"))
{
    // PowerShell 5.1 prefixes a BOM and appends a newline when it pipes a string into a native process.
    // The newline is harmless in JSON; the BOM is not — it reaches the server as body content and the
    // request fails to parse, which reads as an application defect rather than as a shell artefact.
    string body = Console.In.ReadToEnd().TrimStart('﻿').Trim();

    content = new StringContent(body, System.Text.Encoding.UTF8, "application/json");
}

if (waitFor is not null && content is not null)
{
    // An HttpContent can only be sent once, so a poll would silently send an empty body from the second
    // attempt onward. Nothing in the suite needs to wait on a call that carries one.
    Console.Error.WriteLine("--wait-for cannot be combined with a request body or an upload.");
    Environment.Exit(1);
    return;
}

// Not a `using` declaration: a C# script's top level does not accept them, and wrapping the rest of the
// file in a block to get one would buy nothing here — the process ends a few lines below.
// A handler that keeps its own cookie store ignores a Cookie header set by hand, and absorbs the cookies a
// response sets into that store. A test that names its cookies needs neither, so the store is off then.
HttpClient client = cookieFile is null && cookiesOut is null
    ? new() { Timeout = TimeSpan.FromSeconds(timeoutSeconds) }
    : new(new SocketsHttpHandler { UseCookies = false }) { Timeout = TimeSpan.FromSeconds(timeoutSeconds) };

string? cookieHeader = cookieFile is null
    ? null
    : string.Join("; ", File.ReadAllLines(cookieFile).Select(line => line.Trim()).Where(line => line.Length > 0));

HttpRequestMessage Build()
{
    HttpRequestMessage built = new(new HttpMethod(method), url) { Content = content };

    if (!Flag("--no-key"))
        built.Headers.Add("X-Api-Key", Value("--api-key") ?? "smoketest");

    if (Value("--accept") is string accept)
        built.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue(accept));

    if (Value("--accept-language") is string acceptLanguage)
        built.Headers.TryAddWithoutValidation("Accept-Language", acceptLanguage);

    if (!string.IsNullOrEmpty(cookieHeader))
        built.Headers.Add("Cookie", cookieHeader);

    return built;
}

Console.Error.WriteLine($"$ {method} {url}");

HttpResponseMessage? response = null;

if (waitFor is null)
{
    try
    {
        response = await client.SendAsync(Build());
    }
    catch (Exception ex)
    {
        // A connection that never answered is not a status code, and reporting it as one would let a
        // document assert against a container that is not running.
        Console.Error.WriteLine($"{method} {url} did not complete: {ex.Message}");
        Environment.Exit(1);
        return;
    }
}
else
{
    int waitTimeout = int.TryParse(Value("--wait-timeout"), out int given) ? given : 300;
    DateTime deadline = DateTime.UtcNow.AddSeconds(waitTimeout);

    Console.Error.WriteLine($"  waiting for {waitFor}, up to {waitTimeout}s...");

    while (DateTime.UtcNow < deadline)
    {
        try
        {
            HttpResponseMessage attempt = await client.SendAsync(Build());

            if ((int)attempt.StatusCode == int.Parse(waitFor))
            {
                response = attempt;
                break;
            }
        }
        catch (HttpRequestException) { }
        catch (TaskCanceledException) { }

        await Task.Delay(1000);
    }

    if (response is null)
    {
        // A wait that never arrives has to end the run. The shell loops this replaces did not, and one
        // of them ran ten minutes before it was stopped by hand.
        Console.Error.WriteLine($"{url} did not answer {waitFor} within {waitTimeout}s.");
        Environment.Exit(1);
        return;
    }
}

int status = (int)response.StatusCode;
string responseBody = await response.Content.ReadAsStringAsync();

Console.Error.WriteLine($"< {status} {response.ReasonPhrase}");

string? save = Value("--save");
Console.WriteLine(Flag("--status") || save is not null ? status.ToString() : responseBody);

if (save is not null)
{
    Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(save))!);
    byte[] responseBytes = await response.Content.ReadAsByteArrayAsync();
    File.WriteAllBytes(save, responseBytes);
    Console.Error.WriteLine($"Saved {responseBytes.Length} bytes to {save}");
}

if (Value("--body-out") is string bodyOut)
{
    Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(bodyOut))!);
    File.WriteAllText(bodyOut, responseBody, new System.Text.UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
    Console.Error.WriteLine($"Wrote the body to {bodyOut}");
}

if (Value("--headers-out") is string headersOut)
{
    Dictionary<string, string> headers = response.Headers.Concat(response.Content.Headers)
        .ToDictionary(header => header.Key, header => string.Join(", ", header.Value));

    Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(headersOut))!);
    File.WriteAllText(headersOut, System.Text.Json.JsonSerializer.Serialize(headers), new System.Text.UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
    Console.Error.WriteLine($"Wrote the headers to {headersOut}");
}

if (cookiesOut is not null)
{
    // Each Set-Cookie value is one cookie: its name=value pair comes before the first ';', and the
    // attributes after it (path, expiry, flags) are not part of what a browser sends back.
    IEnumerable<string> setCookies = response.Headers.TryGetValues("Set-Cookie", out IEnumerable<string>? values) ? values : [];
    string[] pairs = [.. setCookies.Select(value => value.Split(';')[0].Trim()).Where(pair => pair.Length > 0)];

    Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(cookiesOut))!);
    File.WriteAllLines(cookiesOut, pairs, new System.Text.UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
    Console.Error.WriteLine($"Wrote {pairs.Length} cookie(s) to {cookiesOut}");
}

if (expect is not null && status != int.Parse(expect))
{
    Console.Error.WriteLine($"Expected {expect}, got {status}.");
    Environment.Exit(1);
}
