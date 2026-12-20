using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Quotinator.Tools.SourceServer.Enums;
using Quotinator.Tools.SourceServer.Models;

namespace Quotinator.Tools.SourceServer.Tests;

/// <summary>
/// The source server's contract (#462): what a served path answers in each mode, and what the request
/// record reports. Covers verification rows 1 and 2 of
/// docs/milestones/notification-system/462-a-source-server-under-our-control-plan.md.
/// </summary>
[TestClass]
public sealed class SourceServerTests
{
    private const string FixtureName    = "remote-quotes.json";
    private const string ServedPath     = "/sources/" + FixtureName;
    private const string FixtureContent = """[{"quote":"A fixture quote.","source":"A fixture source","type":"movie"}]""";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private DirectoryInfo _fixtureDir = null!;
    private WebApplicationFactory<Program> _factory = null!;
    private HttpClient _client = null!;

    public TestContext TestContext { get; set; } = null!;

    [TestInitialize]
    public void TestInitialize()
    {
        _fixtureDir = Directory.CreateTempSubdirectory("quotinator_sourceserver_");
        File.WriteAllText(Path.Combine(_fixtureDir.FullName, FixtureName), FixtureContent);

        _factory = new WebApplicationFactory<Program>()
            .WithWebHostBuilder(builder => builder.UseSetting("fixtures", _fixtureDir.FullName));
        _client = _factory.CreateClient();
    }

    [TestCleanup]
    public void TestCleanup()
    {
        _client.Dispose();
        _factory.Dispose();
        _fixtureDir.Delete(recursive: true);
    }

    [TestMethod]
    public async Task ServedPath_Normally_ReturnsTheFixture()
    {
        using HttpResponseMessage response = await _client.GetAsync(ServedPath, TestContext.CancellationToken);

        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
        Assert.AreEqual(FixtureContent, await response.Content.ReadAsStringAsync(TestContext.CancellationToken));
    }

    [TestMethod]
    public async Task ServedPath_ErrorStatusSet_AnswersThatStatus()
    {
        await SetModeAsync(new ModeRequest { Mode = SourceServerMode.Status, Status = 503 });

        using HttpResponseMessage response = await _client.GetAsync(ServedPath, TestContext.CancellationToken);

        Assert.AreEqual(HttpStatusCode.ServiceUnavailable, response.StatusCode);
    }

    [TestMethod]
    public async Task ServedPath_UnusableBodySet_AnswersItWith200()
    {
        await SetModeAsync(new ModeRequest { Mode = SourceServerMode.Unusable });

        using HttpResponseMessage response = await _client.GetAsync(ServedPath, TestContext.CancellationToken);
        string body = await response.Content.ReadAsStringAsync(TestContext.CancellationToken);

        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
        Assert.AreNotEqual(string.Empty, body);
        Assert.ThrowsExactly<JsonException>(() => JsonDocument.Parse(body).Dispose());
    }

    [TestMethod]
    public async Task Requests_ReportsEachRequestToTheServedPath()
    {
        using HttpRequestMessage first = new(HttpMethod.Get, ServedPath);
        first.Headers.Add("X-Probe", "first");
        (await _client.SendAsync(first, TestContext.CancellationToken)).Dispose();
        (await _client.GetAsync(ServedPath, TestContext.CancellationToken)).Dispose();

        ReceivedRequestsResponse record = await GetRequestsAsync();

        Assert.HasCount(2, record.Requests);
        Assert.IsTrue(record.Requests.All(r => r.Method == "GET" && r.Path == ServedPath));
        Assert.AreEqual("first", record.Requests[0].Headers["X-Probe"].Single());
        Assert.IsFalse(record.Requests[1].Headers.ContainsKey("X-Probe"));
        Assert.IsLessThanOrEqualTo(record.Requests[1].ReceivedAtUtc, record.Requests[0].ReceivedAtUtc);
    }

    [TestMethod]
    public async Task Requests_ControlEndpointCalls_AreNotCounted()
    {
        (await _client.GetAsync(ServedPath, TestContext.CancellationToken)).Dispose();
        await SetModeAsync(new ModeRequest { Mode = SourceServerMode.Normal });
        (await _client.GetAsync("/control/mode", TestContext.CancellationToken)).Dispose();
        (await _client.GetAsync("/control/requests", TestContext.CancellationToken)).Dispose();

        ReceivedRequestsResponse record = await GetRequestsAsync();

        Assert.HasCount(1, record.Requests);
        Assert.AreEqual(ServedPath, record.Requests[0].Path);
    }

    [TestMethod]
    public async Task Mode_ReportsTheCurrentMode()
    {
        ModeResponse before = await GetModeAsync();
        await SetModeAsync(new ModeRequest { Mode = SourceServerMode.Status, Status = 503 });
        ModeResponse after = await GetModeAsync();

        Assert.AreEqual(SourceServerMode.Normal, before.Mode);
        Assert.IsNull(before.Status);
        Assert.AreEqual(SourceServerMode.Status, after.Mode);
        Assert.AreEqual(503, after.Status);
    }

    private async Task SetModeAsync(ModeRequest request)
    {
        using HttpResponseMessage response = await _client.PostAsJsonAsync("/control/mode", request, Json, TestContext.CancellationToken);
        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode, "POST /control/mode");
    }

    private async Task<ModeResponse> GetModeAsync()
    {
        using HttpResponseMessage response = await _client.GetAsync("/control/mode", TestContext.CancellationToken);
        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode, "GET /control/mode");
        return (await response.Content.ReadFromJsonAsync<ModeResponse>(Json, TestContext.CancellationToken))!;
    }

    private async Task<ReceivedRequestsResponse> GetRequestsAsync()
    {
        using HttpResponseMessage response = await _client.GetAsync("/control/requests", TestContext.CancellationToken);
        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode, "GET /control/requests");
        return (await response.Content.ReadFromJsonAsync<ReceivedRequestsResponse>(Json, TestContext.CancellationToken))!;
    }
}
