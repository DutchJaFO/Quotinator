using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Quotinator.Api.Tests.Fakes;
using Quotinator.Core.Services;
using Quotinator.Data.Database;
using Quotinator.Data.Enums;
using Quotinator.Data.Import;
using Quotinator.Data.Schema;
using Quotinator.Data.Testing.NoOps;

namespace Quotinator.Api.Tests.Startup;

/// <summary>
/// Proves #280's ordering in process (#438): <c>Program</c> starts its server before initialisation runs, so a
/// request made while initialisation is still running is answered, and answered as a refusal.
/// <para>
/// The requests are sent from inside initialisation itself, by <see cref="StartupWindowProbe"/> standing in
/// for the database initialiser: that moment is the startup window by definition, so nothing depends on
/// timing, and the factory is used unchanged, waiting for startup as #313's guard requires. Every other
/// dependency is stubbed, so nothing depends on a database either.
/// </para>
/// <para>
/// <c>StartupWaitMiddlewareTests</c> proves what the refusal looks like, with the middleware alone; this
/// proves that the application, as <c>Program</c> assembles it, answers at all before initialisation ends.
/// </para>
/// </summary>
[TestClass]
public class StartupWindowTests
{
    private const string HealthPath = "/api/v1/health";
    private const string GatedReadPath = "/api/v1/quotes/random";

    /// <summary>The test context, for its cancellation token.</summary>
    public TestContext TestContext { get; set; } = null!;

    /// <summary>
    /// <c>/health</c>, asked while initialisation runs, answers <c>503</c> with <c>starting</c>: it is exempt
    /// from the gate and reports the window itself.
    /// </summary>
    [TestMethod]
    public void Health_WhileInitialisationRuns_Answers503Starting()
    {
        using WebApplicationFactory<Program> factory = CreateFactory();

        WindowRequestResult health = AnswerDuringInitialisation(factory, probe => probe.Health);

        Assert.AreEqual(HttpStatusCode.ServiceUnavailable, health.Status,
            $"/health must answer 503 while initialisation runs. Body: {health.Body}");
        Assert.AreEqual("starting", StatusField(health.Body),
            "/health must report the startup window as 'starting', not as a health result.");
    }

    /// <summary>A gated read, asked while initialisation runs, is refused with <c>503</c>.</summary>
    [TestMethod]
    public void GatedRead_WhileInitialisationRuns_Answers503()
    {
        using WebApplicationFactory<Program> factory = CreateFactory();

        WindowRequestResult gatedRead = AnswerDuringInitialisation(factory, probe => probe.GatedRead);

        Assert.AreEqual(HttpStatusCode.ServiceUnavailable, gatedRead.Status,
            $"A read must be refused with 503 while initialisation runs, never served. Body: {gatedRead.Body}");
    }

    /// <summary>
    /// The positive control: once initialisation completes, the same two requests answer <c>200</c>. Without
    /// it, the two tests above would pass against an application that never finishes starting.
    /// </summary>
    [TestMethod]
    public async Task HealthAndGatedRead_OnceInitialisationCompletes_Answer200()
    {
        using WebApplicationFactory<Program> factory = CreateFactory();
        using HttpClient client = factory.CreateClient();

        using HttpResponseMessage health = await client.GetAsync(HealthPath, TestContext.CancellationToken);
        string healthBody = await health.Content.ReadAsStringAsync(TestContext.CancellationToken);
        using HttpRequestMessage gatedReadRequest = new(HttpMethod.Get, GatedReadPath);
        gatedReadRequest.Headers.Accept.ParseAdd("application/json");
        using HttpResponseMessage gatedRead = await client.SendAsync(gatedReadRequest, TestContext.CancellationToken);

        Assert.AreEqual(HttpStatusCode.OK, health.StatusCode, $"/health must answer 200 once ready. Body: {healthBody}");
        Assert.AreEqual("healthy", StatusField(healthBody), "/health must report 'healthy' once ready.");
        Assert.AreEqual(HttpStatusCode.OK, gatedRead.StatusCode, "A read must be served once initialisation completes.");
    }

    // -------------------------------------------------------------------------
    #region Helpers

    // The prepared database gives the stubbed initialiser's host the schema the rest of startup writes to, so
    // the run logs no missing-table warnings unrelated to the window.
    private static WebApplicationFactory<Program> CreateFactory() =>
        new QuotinatorWebApplicationFactory(preparedDatabase: true).WithWebHostBuilder(builder =>
            builder.ConfigureServices(services =>
            {
                services.AddSingleton<IQuoteService>(new FakeQuoteService());
                services.AddSingleton<IDatabaseInitializer>(provider => new StartupWindowProbe(provider));
            }));

    /// <summary>
    /// Builds the host, which the factory returns only once startup is complete, and reads one answer the probe
    /// recorded during initialisation. Fails naming the reason when initialisation never ran the probe, or the
    /// probe's request could not be sent.
    /// </summary>
    private static WindowRequestResult AnswerDuringInitialisation(
        WebApplicationFactory<Program> factory, Func<StartupWindowProbe, WindowRequestResult?> select)
    {
        StartupWindowProbe probe = (StartupWindowProbe)factory.Services.GetRequiredService<IDatabaseInitializer>();
        WindowRequestResult? answer = select(probe);

        Assert.IsNotNull(answer, "Initialisation never ran the probe, so nothing was asked during the startup window.");
        Assert.IsNull(answer.Failure,
            $"The request sent while initialisation ran was not answered: {answer.Failure}. The server must be " +
            "started before initialisation runs (#280).");
        return answer;
    }

    private static string? StatusField(string body)
    {
        using JsonDocument document = JsonDocument.Parse(body);
        return document.RootElement.GetProperty("status").GetString();
    }

    #endregion

    // -------------------------------------------------------------------------
    #region Probe

    /// <summary>What one request sent during the startup window got back, or why it got nothing.</summary>
    /// <param name="Status">The status code, or <see langword="null"/> when no answer came.</param>
    /// <param name="Body">The body as text; empty when no answer came.</param>
    /// <param name="Failure">Why no answer came, or <see langword="null"/> when one did.</param>
    private sealed record WindowRequestResult(HttpStatusCode? Status, string Body, string? Failure);

    /// <summary>
    /// A database initialiser whose initialisation sends <c>/health</c> and a gated read to the application's own
    /// server and records what each answered. Every other member is <see cref="NoOpDatabaseInitializer"/>'s.
    /// </summary>
    /// <param name="services">The host's container, from which the server is taken when initialisation runs.</param>
    private sealed class StartupWindowProbe(IServiceProvider services) : IDatabaseInitializer
    {
        private static readonly NoOpDatabaseInitializer NoOp = NoOpDatabaseInitializer.Instance;

        /// <summary>What <c>/health</c> answered during initialisation; <see langword="null"/> until it runs.</summary>
        public WindowRequestResult? Health { get; private set; }

        /// <summary>What the gated read answered during initialisation; <see langword="null"/> until it runs.</summary>
        public WindowRequestResult? GatedRead { get; private set; }

        public int SchemaVersion => NoOp.SchemaVersion;

        public int DataSchemaVersion => NoOp.DataSchemaVersion;

        public int QuoteCount => NoOp.QuoteCount;

        public int SourceCount => NoOp.SourceCount;

        public int CharacterCount => NoOp.CharacterCount;

        public int PeopleCount => NoOp.PeopleCount;

        public int SeriesCount => NoOp.SeriesCount;

        public int SeasonCount => NoOp.SeasonCount;

        public int UniverseCount => NoOp.UniverseCount;

        public int StageDirectionCount => NoOp.StageDirectionCount;

        public int SoundCueCount => NoOp.SoundCueCount;

        public int ConversationCount => NoOp.ConversationCount;

        public string? MigrationApplied => NoOp.MigrationApplied;

        public bool DatabaseWasCreated => NoOp.DatabaseWasCreated;

        public IReadOnlyList<AppliedMigrationResult> MigrationsApplied => NoOp.MigrationsApplied;

        public bool SchemaVersionOvershootDetected => NoOp.SchemaVersionOvershootDetected;

        public string DatabaseName => NoOp.DatabaseName;

        public SchemaIntegrityResult? LastIntegrityResult => NoOp.LastIntegrityResult;

        public IReadOnlyList<FileImportReport> LastSeedReport => NoOp.LastSeedReport;

        public async Task<DatabaseOperationResult> InitialiseAsync(bool allowNoBackup = false)
        {
            Health = await SendAsync(HealthPath);
            GatedRead = await SendAsync(GatedReadPath);
            return await NoOp.InitialiseAsync(allowNoBackup);
        }

        public Task<SchemaIntegrityResult> CheckIntegrityAsync() => NoOp.CheckIntegrityAsync();

        public BackupOutcome CheckBackupReadiness(long bytesFreedFirst = 0) => NoOp.CheckBackupReadiness(bytesFreedFirst);

        public Task<DatabaseBackupResult> CreateBackupAsync() => NoOp.CreateBackupAsync();

        public Task ReseedAsync(bool forceSourceRefresh = false) => NoOp.ReseedAsync(forceSourceRefresh);

        public Task<DatabaseOperationResult> ResetAsync(bool preserveSchemaVersion = false, bool forceSourceRefresh = false, bool allowNoBackup = false) =>
            NoOp.ResetAsync(preserveSchemaVersion, forceSourceRefresh, allowNoBackup);

        public Task<SeedPreviewResult> PreviewSeedAsync() => NoOp.PreviewSeedAsync();

        public Task<SourceCacheResolution> RefreshSourcesAsync(bool force = false) => NoOp.RefreshSourcesAsync(force);

        // Any exception is the finding, not a fault in the probe: a server not yet started throws here, and
        // the test reports it. Letting it escape would degrade startup instead and hide the reason.
        private async Task<WindowRequestResult> SendAsync(string path)
        {
            try
            {
                TestServer server = (TestServer)services.GetRequiredService<IServer>();
                using HttpClient client = server.CreateClient();
                using HttpRequestMessage request = new(HttpMethod.Get, path);
                request.Headers.Accept.ParseAdd("application/json");
                using HttpResponseMessage response = await client.SendAsync(request);
                return new WindowRequestResult(response.StatusCode, await response.Content.ReadAsStringAsync(), null);
            }
            catch (Exception ex)
            {
                return new WindowRequestResult(null, string.Empty, $"{ex.GetType().Name}: {ex.Message}");
            }
        }
    }

    #endregion
}
