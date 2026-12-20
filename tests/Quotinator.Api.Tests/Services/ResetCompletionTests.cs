using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Quotinator.Api.Services;
using Quotinator.Api.Startup;
using Quotinator.Api.Tests.Fakes;
using Quotinator.Core.Services;
using Quotinator.Data.Database;
using Quotinator.Data.Entities;
using Quotinator.Data.Enums;
using Quotinator.Data.Models;
using Quotinator.Data.Notifications;
using Quotinator.Data.Repositories;
using Quotinator.Data.Testing.Fakes;
using Quotinator.Data.Testing.NoOps;

namespace Quotinator.Api.Tests.Services;

/// <summary>
/// Exercises <see cref="ResetCompletion"/> (#472): what follows a successful Reset, held once for
/// <c>POST /api/v1/admin/database/reset</c>, a notification's action and the degraded page's repair control.
/// </summary>
[TestClass]
public class ResetCompletionTests
{
    private sealed class FakeVersionService : IVersionService
    {
        public string Version => "1.8.3";
        public string Application => "Quotinator.Api";
    }

    private sealed class SpyAppVersionTracker : IAppVersionTracker
    {
        public List<(string Application, string Version)> Recorded { get; } = [];

        public Task<AppVersionRecord?> GetLastActiveAsync() => Task.FromResult<AppVersionRecord?>(null);

        public Task<AppVersionRecord> RecordCurrentAsync(string application, string version)
        {
            Recorded.Add((application, version));
            return Task.FromResult(new AppVersionRecord(Guid.NewGuid(), application, version));
        }
    }

    /// <summary>Fails every write, as a database without <c>System_AppVersion</c> does.</summary>
    private sealed class ThrowingAppVersionTracker : IAppVersionTracker
    {
        public Task<AppVersionRecord?> GetLastActiveAsync() => Task.FromResult<AppVersionRecord?>(null);

        public Task<AppVersionRecord> RecordCurrentAsync(string application, string version) =>
            throw new InvalidOperationException("System_AppVersion does not exist");
    }

    /// <summary>
    /// Hands every notification it writes to <paramref name="reader"/>, so a second completion sees the
    /// recommendation the first one wrote, as the real reader and writer over one database do.
    /// </summary>
    private sealed class EchoingWriter(FakeNotificationWriter inner, FakeNotificationReader reader) : INotificationWriter
    {
        public async Task<NotificationEntity> WriteAsync(
            NotificationType type, string body, Guid? appVersionId, string? title = null, DateTime? expiresAt = null,
            NotificationDismissTrigger? dismissTrigger = null, string? metadata = null,
            NotificationMetadataKind? metadataKind = null, IReadOnlyList<NotificationTranslation>? translations = null)
        {
            NotificationEntity written = await inner.WriteAsync(
                type, body, appVersionId, title, expiresAt, dismissTrigger, metadata, metadataKind, translations);
            reader.Seed(written);
            return written;
        }

        public Task<NotificationEntity?> DismissAsync(Guid id, string? language = null) => inner.DismissAsync(id, language);

        public Task<int> DismissByTriggerAndBatchAsync(NotificationDismissTrigger trigger, string batchId, NotificationDismissReason reason, NotificationResolution? resolution = null) =>
            inner.DismissByTriggerAndBatchAsync(trigger, batchId, reason, resolution);

        public Task<int> DismissByTriggerAsync(NotificationDismissTrigger trigger, NotificationResolution? resolution = null) =>
            inner.DismissByTriggerAsync(trigger, resolution);
    }

    private static ResetCompletion Create(
        DatabaseHealthState? health = null, INotificationWriter? writer = null, INotificationReader? reader = null,
        IAppVersionTracker? tracker = null, ILogger<ResetCompletion>? logger = null) =>
        new(health ?? new DatabaseHealthState(), reader ?? new FakeNotificationReader(), writer ?? new FakeNotificationWriter(),
            NoOpNotificationTextSource.Instance, tracker ?? new SpyAppVersionTracker(), new FakeVersionService(),
            logger ?? NullLogger<ResetCompletion>.Instance);

    [TestMethod]
    public async Task CompleteAsync_MarksTheDatabaseHealthy()
    {
        DatabaseHealthState health = new();
        health.MarkFailed("some prior failure");

        await Create(health: health).CompleteAsync();

        Assert.IsTrue(health.IsHealthy, "A completed Reset rebuilt the database, so it is no longer degraded.");
    }

    [TestMethod]
    public async Task CompleteAsync_DismissesTheNotificationsAResetResolves()
    {
        FakeNotificationWriter writer = new();

        await Create(writer: writer).CompleteAsync();

        Assert.AreSequenceEqual([NotificationDismissTrigger.DatabaseReset], writer.DismissByTriggerCalls);
        Assert.AreSequenceEqual([NotificationResolution.Reset], writer.DismissByTriggerResolutions,
            "A Reset must record that a Reset is what resolved them (#308).");
    }

    [TestMethod]
    public async Task CompleteAsync_WritesOneReseedRecommendation()
    {
        FakeNotificationWriter writer = new();

        await Create(writer: writer).CompleteAsync();

        Assert.ContainsSingle(
            writer.WrittenMetadata.Where(m => m.Kind == NotificationMetadataKind.ReseedRecommended),
            "A completed Reset leaves the database with no quotes, so it recommends a reseed exactly once.");
    }

    [TestMethod]
    public async Task CompleteAsync_RecordsTheCurrentVersion()
    {
        SpyAppVersionTracker tracker = new();

        await Create(tracker: tracker).CompleteAsync();

        Assert.AreSequenceEqual([("Quotinator.Api", "1.8.3")], tracker.Recorded,
            "A Reset empties System_AppVersion, so the running version is recorded again at once.");
    }

    /// <summary>The Reset itself succeeded; a version that cannot be recorded must not turn it into a failure.</summary>
    [TestMethod]
    public async Task CompleteAsync_WhenTheVersionCannotBeRecorded_LogsItAndDoesNotThrow()
    {
        CapturingLogger<ResetCompletion> logger = new();

        await Create(tracker: new ThrowingAppVersionTracker(), logger: logger).CompleteAsync();

        Assert.ContainsSingle(
            logger.Messages.Where(m => m.Contains("Failed to record the current app version after Reset", StringComparison.Ordinal)));
    }

    /// <summary>The recommendation is deduplicated against the active ones, so a second Reset before a reseed adds none.</summary>
    [TestMethod]
    public async Task CompleteAsync_Twice_WritesOneReseedRecommendation()
    {
        FakeNotificationWriter inner = new();
        FakeNotificationReader reader = new();
        ResetCompletion completion = Create(writer: new EchoingWriter(inner, reader), reader: reader);

        await completion.CompleteAsync();
        await completion.CompleteAsync();

        Assert.ContainsSingle(
            inner.WrittenMetadata.Where(m => m.Kind == NotificationMetadataKind.ReseedRecommended),
            "An active recommendation already says the database holds no quotes; a second one adds nothing.");
    }
}
