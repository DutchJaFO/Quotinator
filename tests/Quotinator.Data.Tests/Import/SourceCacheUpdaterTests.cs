using Quotinator.Data.Enums;
using System.Net;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Quotinator.Data.Import;
using Quotinator.Data.Testing.Database;

namespace Quotinator.Data.Tests.Import;

/// <summary>
/// Covers Verification rows 1-12 of the #140 plan doc
/// (docs/milestones/data-import-sources/140-auto-update-sources-plan.md).
/// </summary>
[TestClass]
public class SourceCacheUpdaterTests
{
    private TempDirectory _tempDir   = null!;
    private string _internalDir = null!;
    private string _externalDir = null!;

    [TestInitialize]
    public void TestInitialize()
    {
        _tempDir     = new TempDirectory("quotinator_sourcecache_");
        _internalDir = Path.Combine(_tempDir.Path, "sources", "download");
        _externalDir = Path.Combine(_tempDir.Path, "imports", "download");
    }

    [TestCleanup]
    public void TestCleanup() => _tempDir.Dispose();

    // Row 1: AutoUpdateSources=false skips all network checks; seeds from cached-if-present else the original file.
    [TestMethod]
    public async Task ResolveAsync_AllowNetworkFalse_NoCacheYet_UsesOriginalFile()
    {
        SeedFile file  = new("/bundled/a.json", null, "https://example.com/a.json");
        SeedBatch batch = Batch(SeedBatchOrigin.Bundled, file);
        SourceCacheUpdater updater = CreateUpdater(NeverCallNetwork());

        SourceCacheResolution result = await updater.ResolveAsync([batch], allowNetwork: false, forceRefresh: false, TestContext.CancellationToken);

        Assert.AreEqual("/bundled/a.json", result.EffectiveBatches[0].Files[0].FilePath);
        Assert.AreEqual(SourceRefreshOutcome.UpToDate, result.Results.Single().Outcome);
    }

    [TestMethod]
    public async Task ResolveAsync_AllowNetworkFalse_CacheExists_UsesCachedCopy()
    {
        string cachedPath = WriteCachedFile(_internalDir, "a.json", "cached", DateTime.UtcNow);
        SeedFile file  = new("/bundled/a.json", null, "https://example.com/a.json");
        SeedBatch batch = Batch(SeedBatchOrigin.Bundled, file);
        SourceCacheUpdater updater = CreateUpdater(NeverCallNetwork());

        SourceCacheResolution result = await updater.ResolveAsync([batch], allowNetwork: false, forceRefresh: false, TestContext.CancellationToken);

        Assert.AreEqual(cachedPath, result.EffectiveBatches[0].Files[0].FilePath);
        Assert.AreEqual(SourceRefreshOutcome.UpToDate, result.Results.Single().Outcome);
    }

    // Row 2: fresh cached copy (within TTL) is used without a network call.
    [TestMethod]
    public async Task ResolveAsync_FreshCache_DoesNotCallNetwork()
    {
        string cachedPath = WriteCachedFile(_internalDir, "a.json", "cached", DateTime.UtcNow);
        SeedFile file  = new("/bundled/a.json", null, "https://example.com/a.json");
        SeedBatch batch = Batch(SeedBatchOrigin.Bundled, file);
        SourceCacheUpdater updater = CreateUpdater(NeverCallNetwork());

        SourceCacheResolution result = await updater.ResolveAsync([batch], allowNetwork: true, forceRefresh: false, TestContext.CancellationToken);

        Assert.AreEqual(SourceRefreshOutcome.UpToDate, result.Results.Single().Outcome);
        Assert.AreEqual(cachedPath, result.EffectiveBatches[0].Files[0].FilePath);
    }

    // LastRefreshedAtUtc reports the actual cache file mtime, not "now" — an UpToDate outcome must
    // still let an operator tell how old the data really is.
    [TestMethod]
    public async Task ResolveAsync_FreshCache_LastRefreshedAtUtcReflectsActualFileAge()
    {
        DateTime writeTime = DateTime.UtcNow.AddHours(-2);
        WriteCachedFile(_internalDir, "a.json", "cached", writeTime);
        SeedFile file  = new("/bundled/a.json", null, "https://example.com/a.json");
        SeedBatch batch = Batch(SeedBatchOrigin.Bundled, file);
        SourceCacheUpdater updater = CreateUpdater(NeverCallNetwork());

        SourceCacheResolution result = await updater.ResolveAsync([batch], allowNetwork: true, forceRefresh: false, TestContext.CancellationToken);

        DateTime? lastRefreshedAtUtc = result.Results.Single().LastRefreshedAtUtc;
        Assert.IsNotNull(lastRefreshedAtUtc);
        Assert.IsLessThan(TimeSpan.FromSeconds(1), (lastRefreshedAtUtc.Value - writeTime).Duration());
    }

    [TestMethod]
    public async Task ResolveAsync_NoCacheAndNetworkDisallowed_LastRefreshedAtUtcIsNull()
    {
        SeedFile file  = new("/bundled/a.json", null, "https://example.com/a.json");
        SeedBatch batch = Batch(SeedBatchOrigin.Bundled, file);
        SourceCacheUpdater updater = CreateUpdater(NeverCallNetwork());

        SourceCacheResolution result = await updater.ResolveAsync([batch], allowNetwork: false, forceRefresh: false, TestContext.CancellationToken);

        Assert.IsNull(result.Results.Single().LastRefreshedAtUtc);
    }

    // Row 3: stale cached copy (past TTL) triggers a GET; success overwrites the cache and logs Information.
    [TestMethod]
    public async Task ResolveAsync_StaleCache_DownloadsAndOverwritesCache()
    {
        string cachedPath = WriteCachedFile(_internalDir, "a.json", "old content", DateTime.UtcNow.AddHours(-48));
        SeedFile file  = new("/bundled/a.json", null, "https://example.com/a.json");
        SeedBatch batch = Batch(SeedBatchOrigin.Bundled, file);
        RecordingLogger logger  = new();
        SourceCacheUpdater updater = CreateUpdater(RespondWith("new content"), logger);

        SourceCacheResolution result = await updater.ResolveAsync([batch], allowNetwork: true, forceRefresh: false, TestContext.CancellationToken);

        Assert.AreEqual(SourceRefreshOutcome.Updated, result.Results.Single().Outcome);
        Assert.AreEqual("new content", await File.ReadAllTextAsync(cachedPath, TestContext.CancellationToken));
        Assert.Contains(e => e.Level == LogLevel.Information, logger.Entries);
    }

    // Row 4: per-entry refreshIntervalHours overrides the global default.
    [TestMethod]
    public async Task ResolveAsync_PerEntryRefreshIntervalOverridesGlobalDefault()
    {
        // 2h old — fresh under the 24h global default, but stale under the 1h per-entry override.
        string cachedPath = WriteCachedFile(_internalDir, "a.json", "cached", DateTime.UtcNow.AddHours(-2));
        SeedFile file  = new("/bundled/a.json", null, "https://example.com/a.json", RefreshIntervalHours: 1);
        SeedBatch batch = Batch(SeedBatchOrigin.Bundled, file);
        SourceCacheUpdater updater = CreateUpdater(RespondWith("refreshed"), defaultTtlHours: 24);

        SourceCacheResolution result = await updater.ResolveAsync([batch], allowNetwork: true, forceRefresh: false, TestContext.CancellationToken);

        Assert.AreEqual(SourceRefreshOutcome.Updated, result.Results.Single().Outcome);
        Assert.AreEqual("refreshed", await File.ReadAllTextAsync(cachedPath, TestContext.CancellationToken));
    }

    // Row 5: network failure logs a Warning and falls back to the most recent available copy; the operation still succeeds.
    [TestMethod]
    public async Task ResolveAsync_NetworkFailure_FallsBackToStaleCacheAndLogsWarning()
    {
        string cachedPath = WriteCachedFile(_internalDir, "a.json", "stale but usable", DateTime.UtcNow.AddHours(-48));
        SeedFile file  = new("/bundled/a.json", null, "https://example.com/a.json");
        SeedBatch batch = Batch(SeedBatchOrigin.Bundled, file);
        RecordingLogger logger  = new();
        SourceCacheUpdater updater = CreateUpdater(ThrowOnRequest(), logger);

        SourceCacheResolution result = await updater.ResolveAsync([batch], allowNetwork: true, forceRefresh: false, TestContext.CancellationToken);

        Assert.AreEqual(SourceRefreshOutcome.Failed, result.Results.Single().Outcome);
        Assert.AreEqual(cachedPath, result.EffectiveBatches[0].Files[0].FilePath);
        Assert.AreEqual("stale but usable", await File.ReadAllTextAsync(cachedPath, TestContext.CancellationToken));
        Assert.Contains(e => e.Level == LogLevel.Warning, logger.Entries);
    }

    // Row 6: forceSourceRefresh=true bypasses the TTL check.
    [TestMethod]
    public async Task ResolveAsync_ForceRefreshTrue_BypassesFreshTtlCheck()
    {
        string cachedPath = WriteCachedFile(_internalDir, "a.json", "old", DateTime.UtcNow); // fresh
        SeedFile file  = new("/bundled/a.json", null, "https://example.com/a.json");
        SeedBatch batch = Batch(SeedBatchOrigin.Bundled, file);
        SourceCacheUpdater updater = CreateUpdater(RespondWith("forced update"));

        SourceCacheResolution result = await updater.ResolveAsync([batch], allowNetwork: true, forceRefresh: true, TestContext.CancellationToken);

        Assert.AreEqual(SourceRefreshOutcome.Updated, result.Results.Single().Outcome);
        Assert.AreEqual("forced update", await File.ReadAllTextAsync(cachedPath, TestContext.CancellationToken));
    }

    // Row 7: forceSourceRefresh=true does not bypass AutoUpdateSources=false, and logs a distinct message.
    [TestMethod]
    public async Task ResolveAsync_ForceRefreshTrueButAllowNetworkFalse_DoesNotBypassConfigAndLogsDistinctMessage()
    {
        SeedFile file  = new("/bundled/a.json", null, "https://example.com/a.json");
        SeedBatch batch = Batch(SeedBatchOrigin.Bundled, file);
        RecordingLogger logger  = new();
        SourceCacheUpdater updater = CreateUpdater(NeverCallNetwork(), logger);

        SourceCacheResolution result = await updater.ResolveAsync([batch], allowNetwork: false, forceRefresh: true, TestContext.CancellationToken);

        Assert.AreEqual(SourceRefreshOutcome.UpToDate, result.Results.Single().Outcome);
        Assert.Contains(e =>
            e.Message.Contains("forceSourceRefresh requested but") && e.Message.Contains("AutoUpdateSources"), logger.Entries);
    }

    // Row 9: a user-imports manifest entry with a downloadUrl is downloaded and cached, same as a bundled entry.
    [TestMethod]
    public async Task ResolveAsync_UserImportsEntryWithDownloadUrl_DownloadedAndCachedSameAsBundled()
    {
        SeedFile file  = new("/imports/b.json", null, "https://example.com/b.json");
        SeedBatch batch = Batch(SeedBatchOrigin.UserImports, file);
        SourceCacheUpdater updater = CreateUpdater(RespondWith("imported content"));

        SourceCacheResolution result = await updater.ResolveAsync([batch], allowNetwork: true, forceRefresh: false, TestContext.CancellationToken);

        string expectedPath = Path.Combine(_externalDir, "b.json");
        Assert.AreEqual(SourceRefreshOutcome.Updated, result.Results.Single().Outcome);
        Assert.AreEqual(expectedPath, result.EffectiveBatches[0].Files[0].FilePath);
        Assert.AreEqual("imported content", await File.ReadAllTextAsync(expectedPath, TestContext.CancellationToken));
    }

    // Row 10: bundled defaults to internal; user-imports defaults to external.
    [TestMethod]
    public async Task ResolveAsync_NoDownloadTargetOverride_DefaultsByOrigin()
    {
        SeedFile bundledFile = new("/bundled/a.json", null, "https://example.com/a.json");
        SeedFile importsFile = new("/imports/b.json", null, "https://example.com/b.json");
        SeedBatch bundledBatch = Batch(SeedBatchOrigin.Bundled, bundledFile);
        SeedBatch importsBatch = Batch(SeedBatchOrigin.UserImports, importsFile);
        SourceCacheUpdater updater = CreateUpdater(RespondWith("x"));

        SourceCacheResolution result = await updater.ResolveAsync([bundledBatch, importsBatch], allowNetwork: true, forceRefresh: false, TestContext.CancellationToken);

        Assert.AreEqual(Path.Combine(_internalDir, "a.json"), result.EffectiveBatches[0].Files[0].FilePath);
        Assert.AreEqual(Path.Combine(_externalDir, "b.json"), result.EffectiveBatches[1].Files[0].FilePath);
    }

    // Row 11: an explicit per-entry downloadTarget routes that entry regardless of which manifest it came from.
    [TestMethod]
    public async Task ResolveAsync_ExplicitDownloadTargetOverride_RoutesRegardlessOfOrigin()
    {
        SeedFile file  = new("/imports/c.json", null, "https://example.com/c.json", DownloadTarget: DownloadTarget.Internal);
        SeedBatch batch = Batch(SeedBatchOrigin.UserImports, file);
        SourceCacheUpdater updater = CreateUpdater(RespondWith("x"));

        SourceCacheResolution result = await updater.ResolveAsync([batch], allowNetwork: true, forceRefresh: false, TestContext.CancellationToken);

        Assert.AreEqual(Path.Combine(_internalDir, "c.json"), result.EffectiveBatches[0].Files[0].FilePath);
    }

    // Row 12: two entries whose resolved target paths collide are both skipped; a distinct Error names both sources
    // and the shared path; no silent overwrite occurs.
    [TestMethod]
    public async Task ResolveAsync_CollidingTargetPaths_SkipsBothAndLogsError()
    {
        string collidingPath = WriteCachedFile(_internalDir, "same.json", "pre-existing", DateTime.UtcNow);

        SeedFile fileA = new("/bundled/same.json", null, "https://example.com/a.json");
        SeedFile fileB = new("/bundled/other/same.json", null, "https://example.com/b.json");
        SeedBatch batch = Batch(SeedBatchOrigin.Bundled, fileA, fileB);
        RecordingLogger logger  = new();
        SourceCacheUpdater updater = CreateUpdater(NeverCallNetwork(), logger);

        SourceCacheResolution result = await updater.ResolveAsync([batch], allowNetwork: true, forceRefresh: false, TestContext.CancellationToken);

        Assert.IsTrue(result.Results.All(r => r.Outcome == SourceRefreshOutcome.SkippedCollision));
        Assert.AreEqual("/bundled/same.json", result.EffectiveBatches[0].Files[0].FilePath);
        Assert.AreEqual("/bundled/other/same.json", result.EffectiveBatches[0].Files[1].FilePath);
        Assert.AreEqual("pre-existing", await File.ReadAllTextAsync(collidingPath, TestContext.CancellationToken));
        Assert.Contains(e => e.Level == LogLevel.Error, logger.Entries);
    }

    // Converter feature: a registered converter transforms downloaded content before it's cached.
    [TestMethod]
    public async Task ResolveAsync_ConverterRegistered_ConvertsBeforeCaching()
    {
        SeedFile file  = new("/bundled/a.json", null, "https://example.com/a.json", Converter: "upper");
        SeedBatch batch = Batch(SeedBatchOrigin.Bundled, file);
        Dictionary<string, IQuoteSourceConverter> converters = new(StringComparer.OrdinalIgnoreCase)
        {
            ["upper"] = new FakeConverter("upper", s => s.ToUpperInvariant())
        };
        SourceCacheUpdater updater = CreateUpdaterWithOptions(RespondWith("raw content"), converters);

        SourceCacheResolution result = await updater.ResolveAsync([batch], allowNetwork: true, forceRefresh: false, TestContext.CancellationToken);

        Assert.AreEqual(SourceRefreshOutcome.Updated, result.Results.Single().Outcome);
        Assert.AreEqual("RAW CONTENT", await File.ReadAllTextAsync(Path.Combine(_internalDir, "a.json"), TestContext.CancellationToken));
    }

    // A SeedFile's ConverterOptions is passed through verbatim to ConvertAsync.
    [TestMethod]
    public async Task ResolveAsync_ConverterWithOptions_PassesOptionsToConvertAsync()
    {
        JsonElement converterOptions = JsonSerializer.Deserialize<JsonElement>("""{"propertyMapping": {"source": "movie"}}""");
        SeedFile file  = new("/bundled/a.json", null, "https://example.com/a.json", Converter: "upper", ConverterOptions: converterOptions);
        SeedBatch batch = Batch(SeedBatchOrigin.Bundled, file);
        FakeConverter fakeConverter = new("upper", s => s.ToUpperInvariant());
        Dictionary<string, IQuoteSourceConverter> converters = new(StringComparer.OrdinalIgnoreCase) { ["upper"] = fakeConverter };
        SourceCacheUpdater updater = CreateUpdaterWithOptions(RespondWith("raw content"), converters);

        await updater.ResolveAsync([batch], allowNetwork: true, forceRefresh: false, TestContext.CancellationToken);

        Assert.IsNotNull(fakeConverter.LastReceivedOptions);
        Assert.AreEqual("movie", fakeConverter.LastReceivedOptions!.Value.GetProperty("propertyMapping").GetProperty("source").GetString());
    }

    // An internal-only converter named from a UserImports-origin batch is refused exactly like an
    // unregistered name — the whole point of the internal-only mechanism.
    [TestMethod]
    public async Task ResolveAsync_InternalOnlyConverterFromUserImportsOrigin_FallsBackLikeUnregistered()
    {
        SeedFile file  = new("/imports/a.json", null, "https://example.com/a.json", Converter: "internal");
        SeedBatch batch = Batch(SeedBatchOrigin.UserImports, file);
        Dictionary<string, IQuoteSourceConverter> converters = new(StringComparer.OrdinalIgnoreCase)
        {
            ["internal"] = new FakeConverter("internal", isInternalOnly: true)
        };
        RecordingLogger logger  = new();
        SourceCacheUpdater updater = CreateUpdaterWithOptions(RespondWith("raw content"), converters, logger: logger);

        SourceCacheResolution result = await updater.ResolveAsync([batch], allowNetwork: true, forceRefresh: false, TestContext.CancellationToken);

        Assert.AreEqual(SourceRefreshOutcome.Failed, result.Results.Single().Outcome);
        Assert.Contains(e => e.Level == LogLevel.Warning && e.Message.Contains("internal-only"), logger.Entries);
    }

    // The same internal-only converter is allowed when the batch comes from the bundled sources manifest.
    [TestMethod]
    public async Task ResolveAsync_InternalOnlyConverterFromBundledOrigin_Succeeds()
    {
        SeedFile file  = new("/bundled/a.json", null, "https://example.com/a.json", Converter: "internal");
        SeedBatch batch = Batch(SeedBatchOrigin.Bundled, file);
        Dictionary<string, IQuoteSourceConverter> converters = new(StringComparer.OrdinalIgnoreCase)
        {
            ["internal"] = new FakeConverter("internal", s => s.ToUpperInvariant(), isInternalOnly: true)
        };
        SourceCacheUpdater updater = CreateUpdaterWithOptions(RespondWith("raw content"), converters);

        SourceCacheResolution result = await updater.ResolveAsync([batch], allowNetwork: true, forceRefresh: false, TestContext.CancellationToken);

        Assert.AreEqual(SourceRefreshOutcome.Updated, result.Results.Single().Outcome);
    }

    // An unregistered converter name fails closed rather than executing anything.
    [TestMethod]
    public async Task ResolveAsync_UnregisteredConverterName_FailsClosedAndLogsWarning()
    {
        SeedFile file  = new("/bundled/a.json", null, "https://example.com/a.json", Converter: "missing");
        SeedBatch batch = Batch(SeedBatchOrigin.Bundled, file);
        RecordingLogger logger  = new();
        SourceCacheUpdater updater = CreateUpdaterWithOptions(RespondWith("raw content"), converters: null, logger: logger);

        SourceCacheResolution result = await updater.ResolveAsync([batch], allowNetwork: true, forceRefresh: false, TestContext.CancellationToken);

        Assert.AreEqual(SourceRefreshOutcome.Failed, result.Results.Single().Outcome);
        Assert.AreEqual("/bundled/a.json", result.EffectiveBatches[0].Files[0].FilePath);
        Assert.Contains(e => e.Level == LogLevel.Warning && e.Message.Contains("missing"), logger.Entries);
    }

    // A converter that throws SourceConversionException falls back exactly like a network failure.
    [TestMethod]
    public async Task ResolveAsync_ConverterThrows_FallsBackLikeNetworkFailure()
    {
        string cachedPath = WriteCachedFile(_internalDir, "a.json", "stale but valid", DateTime.UtcNow.AddHours(-48));
        SeedFile file  = new("/bundled/a.json", null, "https://example.com/a.json", Converter: "broken");
        SeedBatch batch = Batch(SeedBatchOrigin.Bundled, file);
        Dictionary<string, IQuoteSourceConverter> converters = new(StringComparer.OrdinalIgnoreCase)
        {
            ["broken"] = new FakeConverter("broken", throwException: new SourceConversionException("boom"))
        };
        RecordingLogger logger  = new();
        SourceCacheUpdater updater = CreateUpdaterWithOptions(RespondWith("raw content"), converters, validate: _ => true, logger: logger);

        SourceCacheResolution result = await updater.ResolveAsync([batch], allowNetwork: true, forceRefresh: false, TestContext.CancellationToken);

        Assert.AreEqual(SourceRefreshOutcome.Failed, result.Results.Single().Outcome);
        Assert.AreEqual(cachedPath, result.EffectiveBatches[0].Files[0].FilePath);
        Assert.AreEqual("stale but valid", await File.ReadAllTextAsync(cachedPath, TestContext.CancellationToken));
        Assert.Contains(e => e.Level == LogLevel.Warning, logger.Entries);
    }

    // The actual production bug, reproduced and fixed: no converter declared, upstream content is not
    // canonical-schema — must never overwrite the working cached copy.
    [TestMethod]
    public async Task ResolveAsync_NoConverterButValidationFails_FallsBackWithoutCorruptingCache()
    {
        string cachedPath = WriteCachedFile(_internalDir, "a.json", "working canonical content", DateTime.UtcNow.AddHours(-48));
        SeedFile file  = new("/bundled/a.json", null, "https://example.com/a.json");
        SeedBatch batch = Batch(SeedBatchOrigin.Bundled, file);
        RecordingLogger logger  = new();
        SourceCacheUpdater updater = CreateUpdaterWithOptions(RespondWith("raw non-canonical content"), converters: null,
            validate: json => json == "working canonical content", logger: logger);

        SourceCacheResolution result = await updater.ResolveAsync([batch], allowNetwork: true, forceRefresh: false, TestContext.CancellationToken);

        Assert.AreEqual(SourceRefreshOutcome.Failed, result.Results.Single().Outcome);
        Assert.AreEqual(cachedPath, result.EffectiveBatches[0].Files[0].FilePath);
        Assert.AreEqual("working canonical content", await File.ReadAllTextAsync(cachedPath, TestContext.CancellationToken));
        Assert.Contains(e => e.Level == LogLevel.Warning && e.Message.Contains("validation"), logger.Entries);
    }

    // An already-corrupted cache file must not be trusted just because it's within the TTL window —
    // proves the cache is self-healing rather than requiring a manual forced refresh.
    [TestMethod]
    public async Task ResolveAsync_ExistingCacheFailsValidation_NetworkAllowed_TriggersFreshDownloadEvenIfFresh()
    {
        string cachedPath = WriteCachedFile(_internalDir, "a.json", "corrupted", DateTime.UtcNow); // fresh by mtime
        SeedFile file  = new("/bundled/a.json", null, "https://example.com/a.json");
        SeedBatch batch = Batch(SeedBatchOrigin.Bundled, file);
        SourceCacheUpdater updater = CreateUpdaterWithOptions(RespondWith("good content"), converters: null,
            validate: json => json == "good content");

        SourceCacheResolution result = await updater.ResolveAsync([batch], allowNetwork: true, forceRefresh: false, TestContext.CancellationToken);

        Assert.AreEqual(SourceRefreshOutcome.Updated, result.Results.Single().Outcome);
        Assert.AreEqual("good content", await File.ReadAllTextAsync(cachedPath, TestContext.CancellationToken));
    }

    [TestMethod]
    public async Task ResolveAsync_ExistingCacheFailsValidation_NetworkDisallowed_FallsBackToOriginalFile()
    {
        WriteCachedFile(_internalDir, "a.json", "corrupted", DateTime.UtcNow);
        SeedFile file  = new("/bundled/a.json", null, "https://example.com/a.json");
        SeedBatch batch = Batch(SeedBatchOrigin.Bundled, file);
        SourceCacheUpdater updater = CreateUpdaterWithOptions(NeverCallNetwork(), converters: null, validate: json => json == "good content");

        SourceCacheResolution result = await updater.ResolveAsync([batch], allowNetwork: false, forceRefresh: false, TestContext.CancellationToken);

        Assert.AreEqual("/bundled/a.json", result.EffectiveBatches[0].Files[0].FilePath);
    }

    // #462: a non-success status is a failure like any other: the cached copy is kept, untouched, and the
    // status is reported, since nothing else tells an operator why the refresh failed.
    [TestMethod]
    public async Task ResolveAsync_ErrorStatus_FallsBackToCachedCopyAndLogsWarning()
    {
        string cachedPath = WriteCachedFile(_internalDir, "a.json", "cached", DateTime.UtcNow.AddHours(-48));
        SeedFile file = new("/bundled/a.json", null, "https://example.com/a.json");
        SeedBatch batch = Batch(SeedBatchOrigin.Bundled, file);
        RecordingLogger logger = new();
        SourceCacheUpdater updater = CreateUpdater(RespondWithStatus(HttpStatusCode.ServiceUnavailable, "upstream unavailable"), logger);

        SourceCacheResolution result = await updater.ResolveAsync([batch], allowNetwork: true, forceRefresh: false, TestContext.CancellationToken);

        Assert.AreEqual(SourceRefreshOutcome.Failed, result.Results.Single().Outcome);
        Assert.AreEqual(cachedPath, result.EffectiveBatches[0].Files[0].FilePath);
        Assert.AreEqual("cached", await File.ReadAllTextAsync(cachedPath, TestContext.CancellationToken));
        Assert.Contains(e => e.Level == LogLevel.Warning && e.Message.Contains("503"), logger.Entries);
    }

    // #462: with no cached copy to fall back to, a failed download falls back to the entry's own local file.
    [TestMethod]
    public async Task ResolveAsync_DownloadFailsWithNoCachedCopy_FallsBackToLocalFile()
    {
        SeedFile file = new("/bundled/a.json", null, "https://example.com/a.json");
        SeedBatch batch = Batch(SeedBatchOrigin.Bundled, file);
        SourceCacheUpdater updater = CreateUpdater(ThrowOnRequest());

        SourceCacheResolution result = await updater.ResolveAsync([batch], allowNetwork: true, forceRefresh: false, TestContext.CancellationToken);

        SourceRefreshResult refresh = result.Results.Single();
        Assert.AreEqual(SourceRefreshOutcome.Failed, refresh.Outcome);
        Assert.IsNull(refresh.LastRefreshedAtUtc);
        Assert.AreEqual("/bundled/a.json", result.EffectiveBatches[0].Files[0].FilePath);
    }

    // -------------------------------------------------------------------------
    #region Helpers

    private SourceCacheUpdater CreateUpdater(IHttpClientFactory factory, RecordingLogger? logger = null, int defaultTtlHours = 24)
        => new(factory, new SourceCacheOptions(_internalDir, _externalDir, defaultTtlHours), logger ?? new RecordingLogger());

    private SourceCacheUpdater CreateUpdaterWithOptions(
        IHttpClientFactory factory,
        IReadOnlyDictionary<string, IQuoteSourceConverter>? converters,
        Func<string, bool>? validate = null,
        RecordingLogger? logger = null,
        int defaultTtlHours = 24)
        => new(factory, new SourceCacheOptions(_internalDir, _externalDir, defaultTtlHours, converters, validate), logger ?? new RecordingLogger());

    private sealed class FakeConverter(string name, Func<string, string>? transform = null, Exception? throwException = null, bool isInternalOnly = false) : IQuoteSourceConverter
    {
        public string Name => name;

        public bool IsInternalOnly => isInternalOnly;

        public JsonElement? LastReceivedOptions { get; private set; }

        public Task ConvertAsync(string inputPath, string outputPath, JsonElement? options = null, CancellationToken cancellationToken = default)
        {
            LastReceivedOptions = options;
            if (throwException is not null) throw throwException;
            string input = File.ReadAllText(inputPath);
            File.WriteAllText(outputPath, transform?.Invoke(input) ?? input);
            return Task.CompletedTask;
        }
    }

    private static SeedBatch Batch(SeedBatchOrigin origin, params SeedFile[] files)
        => new(files, ManifestPolicy.HardcodedDefault, origin.ToString(), origin);

    private static string WriteCachedFile(string dir, string fileName, string content, DateTime lastWriteTimeUtc)
    {
        Directory.CreateDirectory(dir);
        string path = Path.Combine(dir, fileName);
        File.WriteAllText(path, content);
        File.SetLastWriteTimeUtc(path, lastWriteTimeUtc);
        return path;
    }

    private static FakeHttpClientFactory NeverCallNetwork()
        => new(_ => throw new InvalidOperationException("network must not be called in this scenario"));

    private static FakeHttpClientFactory RespondWith(string body)
        => new(_ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body) });

    private static FakeHttpClientFactory RespondWithStatus(HttpStatusCode status, string body)
        => new(_ => new HttpResponseMessage(status) { Content = new StringContent(body) });

    private static FakeHttpClientFactory ThrowOnRequest()
        => new(_ => throw new HttpRequestException("simulated network failure"));

    private sealed class FakeHttpClientFactory(Func<HttpRequestMessage, HttpResponseMessage> respond) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(new FakeHttpMessageHandler(respond));
    }

    private sealed class FakeHttpMessageHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => Task.FromResult(respond(request));
    }

    private sealed class RecordingLogger : ILogger<SourceCacheUpdater>
    {
        public List<(LogLevel Level, string Message)> Entries { get; } = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
            => Entries.Add((logLevel, formatter(state, exception)));
    }

    public TestContext TestContext { get; set; }

    #endregion
}
