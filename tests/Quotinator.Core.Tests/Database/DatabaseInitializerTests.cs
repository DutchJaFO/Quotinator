using System.Reflection;
using System.Data;
using System.Text.Json;
using Quotinator.Core.Import;
using Dapper;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Quotinator.Core.Enums;
using Quotinator.Core.Models;
using Quotinator.Core.Helpers;
using Quotinator.Data.Connections;
using Quotinator.Data.Database;
using Quotinator.Data.Entities;
using Quotinator.Data.Enums;
using Quotinator.Data.Import;
using Quotinator.Data.Models;
using Quotinator.Data.Notifications;
using Quotinator.Data.Paths;
using Quotinator.Data.Database.Checks;
using Quotinator.Data.Queries;
using Quotinator.Data.Repositories;
using Quotinator.Data.Testing.Database;
using Quotinator.Data.Testing.Fakes;
using Quotinator.Data.Testing.NoOps;
using Quotinator.Core.Database;
using Quotinator.Core.Entities;
using Quotinator.Core.Services;

namespace Quotinator.Core.Tests.Database;

[TestClass]
public partial class DatabaseInitializerTests
{
    private static readonly string RepoRoot =
        Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", ".."));

    private static readonly string SourcesDir = Path.Combine(RepoRoot, "data", "sources");

    private static string CuratedFile       => Path.Combine(SourcesDir, "quotinator-curated.json");
    private static string VilaboimFile      => Path.Combine(SourcesDir, "vilaboim_movie-quotes.json");
    private static string NikhilNamal17File => Path.Combine(SourcesDir, "NikhilNamal17_popular-movie-quotes.json");

    private TempDirectory _tempDir = null!;
    private string _dbPath  = null!;
    private string _backups = null!;

    [TestInitialize]
    public void TestInitialize()
    {
        _tempDir = new TempDirectory("quotinator_test_");
        _dbPath  = Path.Combine(_tempDir.Path, "test.db");
        _backups = Path.Combine(_tempDir.Path, "backups");
    }

    [TestCleanup]
    public void TestCleanup()
    {
        _tempDir.Dispose();
    }

    private QuotinatorDatabaseInitializer CreateInitializer(
        IReadOnlyList<SeedBatch> batches, bool useBaseline = true,
        IRuleFileOverridePathResolver? ruleFileOverridePathResolver = null, ISourceFileOverrideRegistry? sourceFileOverrideRegistry = null,
        bool autoPurgeBundledImportActions = false, bool autoPurgeUserImportActions = false,
        IAuditEntryWriter? auditWriter = null,
        IDiskSpaceProvider? diskSpaceProvider = null, int? maxBackupStorageGb = null,
        ISourceCacheUpdater? sourceCacheUpdater = null, bool autoUpdateSources = false,
        IAppVersionTracker? appVersionTracker = null, ILogger<DatabaseInitializer>? logger = null,
        IChangeWriter? changeWriter = null, DatabaseCheckDepth startupCheckDepth = DatabaseCheckDepth.Full,
        IDatabaseCheck? databaseCheck = null)
        => CreateInitializer(batches, QuotinatorMigrations.All, useBaseline, ruleFileOverridePathResolver, sourceFileOverrideRegistry,
            autoPurgeBundledImportActions, autoPurgeUserImportActions, auditWriter, diskSpaceProvider, maxBackupStorageGb,
            sourceCacheUpdater, autoUpdateSources, appVersionTracker, logger, changeWriter, startupCheckDepth, databaseCheck);

    private QuotinatorDatabaseInitializer CreateInitializer(
        IReadOnlyList<SeedBatch> batches, IReadOnlyList<SchemaMigration> migrations, bool useBaseline,
        IRuleFileOverridePathResolver? ruleFileOverridePathResolver = null, ISourceFileOverrideRegistry? sourceFileOverrideRegistry = null,
        bool autoPurgeBundledImportActions = false, bool autoPurgeUserImportActions = false,
        IAuditEntryWriter? auditWriter = null,
        IDiskSpaceProvider? diskSpaceProvider = null, int? maxBackupStorageGb = null,
        ISourceCacheUpdater? sourceCacheUpdater = null, bool autoUpdateSources = false,
        IAppVersionTracker? appVersionTracker = null, ILogger<DatabaseInitializer>? logger = null,
        IChangeWriter? changeWriter = null, DatabaseCheckDepth startupCheckDepth = DatabaseCheckDepth.Full,
        IDatabaseCheck? databaseCheck = null)
    {
        SqliteConnectionFactory factory       = new(_dbPath);
        DatabaseOptions options       = new()
        {
            DbPath = _dbPath, BackupsPath = _backups, MaxBackupStorageGb = maxBackupStorageGb ?? 1, StartupCheckDepth = startupCheckDepth,
        };
        SqliteImportBatchRepository importBatches = new(factory, NoOpAuditEntryWriter.Instance, NoOpCallerContext.Instance);
        ILogger<DatabaseInitializer> resolvedLogger = logger ?? NullLogger<DatabaseInitializer>.Instance;
        ImportActionReader actionReader   = new(factory);
        ImportActionWriter actionWriter   = new(factory);
        ImportActionResolutionCoordinator coordinator    = new(actionReader, actionWriter, factory, importBatches);
        // #377: defaults to NoOpChangeWriter as every existing test expects, but a test asserting what
        // an apply does or does not write to Audit_Change must pass the real ChangeWriter, or it passes
        // whether or not the behaviour is correct, because nothing writes a change entry at all.
        SqliteImportActionService actionService  = new(actionReader, coordinator, actionWriter, NoOpAuditEntryWriter.Instance, changeWriter ?? NoOpChangeWriter.Instance,
            new SqliteRestorableRepository<QuoteEntity>(factory, NoOpAuditEntryWriter.Instance, NoOpCallerContext.Instance),
            new SqliteRestorableRepository<SourceEntity>(factory, NoOpAuditEntryWriter.Instance, NoOpCallerContext.Instance),
            new SqliteRestorableRepository<CharacterEntity>(factory, NoOpAuditEntryWriter.Instance, NoOpCallerContext.Instance),
            new SqliteRestorableRepository<PersonEntity>(factory, NoOpAuditEntryWriter.Instance, NoOpCallerContext.Instance),
            new SqliteRestorableRepository<ConversationEntity>(factory, NoOpAuditEntryWriter.Instance, NoOpCallerContext.Instance),
            new SqliteRestorableRepository<StageDirectionEntity>(factory, NoOpAuditEntryWriter.Instance, NoOpCallerContext.Instance),
            new SqliteRestorableRepository<SoundCueEntity>(factory, NoOpAuditEntryWriter.Instance, NoOpCallerContext.Instance),
            // #348: the real writer, as production has. With a no-op here, anything the import path does to
            // notifications while seeding is invisible, and a test about when a notification clears passes
            // whatever the answer.
            importBatches, factory, new NotificationWriter(factory));
        return new QuotinatorDatabaseInitializer(factory, options, migrations, batches, importBatches,
            coordinator, actionService, actionWriter,
            auditWriter ?? NoOpAuditEntryWriter.Instance, NoOpCallerContext.Instance, resolvedLogger,
            sourceCacheUpdater ?? NoOpSourceCacheUpdater.Instance, autoUpdateSources,
            autoPurgeBundledImportActions, autoPurgeUserImportActions,
            ruleFileOverridePathResolver ?? NoOpRuleFileOverridePathResolver.Instance,
            sourceFileOverrideRegistry ?? NoOpSourceFileOverrideRegistry.Instance,
            NoOpFileResourceRepository.Instance,
            TestNotificationReader.Create(factory),
            new NotificationWriter(factory),
            NoOpNotificationTextSource.Instance,
            appVersionTracker ?? new AppVersionTracker(factory),
            new VersionService(),
            diskSpaceProvider ?? NoOpDiskSpaceProvider.Instance,
            databaseCheck ?? TestDatabaseChecks.ForMain(_dbPath, migrations, useBaseline ? QuotinatorMigrations.Baseline : null),
            useBaseline ? QuotinatorMigrations.Baseline : null);
    }

    /// <summary>
    /// #304 trigger 1: source content changed upstream on a database that already held quotes, so the
    /// seeded data no longer reflects the sources and a reseed is worth recommending.
    /// </summary>
    [TestMethod]
    public async Task Initialise_ContentChangedOnNonEmptyDatabase_WritesReseedRecommendation()
    {
        await SeedThenReinitialiseAsync(SourceRefreshOutcome.Updated, autoUpdateSources: true);

        NotificationEntity notification = (await NotificationsAsync())
            .Single(n => n.MetadataKind.Parsed == NotificationMetadataKind.ReseedRecommended);

        Assert.AreEqual(NotificationType.ActionRequired, notification.Type.Parsed);
        Assert.AreEqual(NotificationDismissTrigger.Reseed, notification.DismissTriggerKey.Parsed);
        Assert.AreEqual(NotificationMetadataKind.ReseedRecommended, notification.MetadataKind.Parsed);
    }

    /// <summary>
    /// Nothing changed upstream, so there is nothing to recommend.
    /// <para>
    /// Scoped to <see cref="NotificationMetadataKind.ReseedRecommended"/> on 2026-09-02. It previously
    /// asserted the whole notification set was empty, which was far broader than its own name and
    /// summary claim, and held only because cold start wrote nothing at the time. #302's reopening
    /// makes cold start confirm each file it applies, so the broad form now fails on notifications this
    /// test was never about.
    /// </para>
    /// </summary>
    [TestMethod]
    public async Task Initialise_NoSourceContentChanged_WritesNoNotification()
    {
        await SeedThenReinitialiseAsync(SourceRefreshOutcome.UpToDate, autoUpdateSources: true);

        Assert.IsEmpty((await NotificationsAsync())
            .Where(n => n.MetadataKind.Parsed == NotificationMetadataKind.ReseedRecommended));
    }

    /// <summary>
    /// The database was empty, so the seed itself applied the new content: recommending a reseed of
    /// content that just landed would be noise.
    /// </summary>
    [TestMethod]
    public async Task Initialise_EmptyDatabaseSeeded_WritesNoNotification()
    {
        QuotinatorDatabaseInitializer db = CreateInitializer(
            [AllFilesBatch()], sourceCacheUpdater: new StubSourceCacheUpdater(SourceRefreshOutcome.Updated),
            autoUpdateSources: true);
        await db.InitialiseAsync();

        Assert.IsEmpty((await NotificationsAsync())
            .Where(n => n.MetadataKind.Parsed == NotificationMetadataKind.ReseedRecommended),
            "The seed applied the changed content on this very run: there is nothing left to recommend. "
            + "Scoped to the recommendation on 2026-09-02: the same run now also confirms each file it applied.");
    }

    /// <summary>
    /// With auto-update off no network check runs at all, so there is no basis on which to claim
    /// anything changed.
    /// </summary>
    [TestMethod]
    public async Task Initialise_AutoUpdateSourcesDisabled_WritesNoNotification()
    {
        await SeedThenReinitialiseAsync(SourceRefreshOutcome.Updated, autoUpdateSources: false);

        Assert.IsEmpty((await NotificationsAsync())
            .Where(n => n.MetadataKind.Parsed == NotificationMetadataKind.ReseedRecommended));
    }

    /// <summary>
    /// Seeds a database, then initialises a second time against the same file with the given refresh
    /// outcome: the "already had content, then sources changed" shape trigger 1 fires on.
    /// </summary>
    private async Task SeedThenReinitialiseAsync(SourceRefreshOutcome outcome, bool autoUpdateSources)
    {
        QuotinatorDatabaseInitializer seeded = CreateInitializer([AllFilesBatch()]);
        await seeded.InitialiseAsync();

        QuotinatorDatabaseInitializer again = CreateInitializer(
            [AllFilesBatch()], sourceCacheUpdater: new StubSourceCacheUpdater(outcome),
            autoUpdateSources: autoUpdateSources);
        await again.InitialiseAsync();
    }

    private async Task<IReadOnlyList<NotificationEntity>> NotificationsAsync()
        => (await TestNotificationReader.Create(_dbPath).GetPagedAsync(1, 0)).Items;

    // ── #372: a reseed imports the designated files and deletes nothing ───────────────────────────

    /// <summary>
    /// The issue's whole point. Reseed's one job is importing the designated files; deleting first is
    /// a second, independent decision about what data survives: the shape CLAUDE.md's endpoint
    /// side-effect policy forbids and #156 already removed from Reset.
    /// <para>
    /// The table set is read from the schema, never listed here. A list is what let three tables fall
    /// out of the reseed's own delete set unnoticed.
    /// </para>
    /// <para>
    /// **Row counts alone cannot prove this, and asserting only them was the first attempt.** Ids are
    /// content-derived hashes, so truncate-then-reimport restores every row the files describe,
    /// byte-identical: counts, ids and links all match, and the assertion passes against the very
    /// deletion it exists to catch. The locally authored quote is what makes the two distinguishable.
    /// </para>
    /// </summary>
    [TestMethod]
    public async Task Reseed_OnPopulatedDatabase_DeletesNothing()
    {
        QuotinatorDatabaseInitializer db = CreateInitializer([AllFilesBatch()]);
        await db.InitialiseAsync();

        string localQuoteId = await AddQuoteAbsentFromEverySourceFileAsync();
        Dictionary<string, int> before = await DomainRowCountsAsync();

        await db.ReseedAsync();

        Dictionary<string, int> after = await DomainRowCountsAsync();
        Assert.IsNotEmpty(before, "The schema must expose Quotinator_ tables, or this asserts nothing.");
        foreach ((string table, int expected) in before)
        {
            Assert.IsGreaterThanOrEqualTo(expected, after[table],
                $"{table} lost rows to a reseed. Reseed imports; it does not decide what survives.");
        }

        Assert.IsTrue(await QuoteExistsAsync(localQuoteId),
            "A quote no source file describes cannot be re-created by an import: if it is gone, the "
            + "reseed deleted it. This is the assertion the row counts above cannot make.");
    }

    /// <summary>
    /// The positive control <see cref="Reseed_OnPopulatedDatabase_DeletesNothing"/> requires: a build
    /// that imports nothing at all preserves every row perfectly and would satisfy it. This asserts the
    /// reseed did real work against the same fixture.
    /// </summary>
    [TestMethod]
    public async Task Reseed_OnPopulatedDatabase_IsNotANoOp()
    {
        QuotinatorDatabaseInitializer seeded = CreateInitializer([AllFilesBatch()]);
        await seeded.InitialiseAsync();

        // A second instance, so LastSeedReport starts empty and can only be filled by the reseed.
        // Reusing the seeded instance is what made this control useless on its first draft: its report
        // still held the cold start's, so a reseed that did nothing at all passed it (measured at
        // step 2, 2026-09-02: it stayed green exactly when it should have gone red).
        QuotinatorDatabaseInitializer db = CreateInitializer([AllFilesBatch()]);
        await db.ReseedAsync();

        Assert.IsNotEmpty(db.LastSeedReport,
            "A reseed that reports no files processed did no work, and every preservation assertion "
            + "beside this one would pass against it for the wrong reason.");
    }

    /// <summary>
    /// A row removed since the last import comes back, and nothing else changes. This is what makes a
    /// reseed useful against a populated database: it repairs, rather than replacing wholesale.
    /// </summary>
    [TestMethod]
    public async Task Reseed_WithARowRemoved_ReAddsOnlyThatRow()
    {
        QuotinatorDatabaseInitializer db = CreateInitializer([AllFilesBatch()]);
        await db.InitialiseAsync();

        string localQuoteId = await AddQuoteAbsentFromEverySourceFileAsync();
        Dictionary<string, int> before = await DomainRowCountsAsync();

        using (SqliteConnection connection = new($"Data Source={_dbPath}"))
        {
            await connection.OpenAsync(TestContext.CancellationToken);
            await connection.ExecuteAsync(
                "DELETE FROM Quotinator_Quote WHERE Id = (SELECT Id FROM Quotinator_Quote WHERE Id <> @keep LIMIT 1);",
                new { keep = localQuoteId });
        }

        Assert.AreEqual(before["Quotinator_Quote"] - 1, (await DomainRowCountsAsync())["Quotinator_Quote"],
            "The fixture must actually be one quote short, or the reseed has nothing to repair.");

        await db.ReseedAsync();

        Assert.AreEqual(before["Quotinator_Quote"], (await DomainRowCountsAsync())["Quotinator_Quote"],
            "The missing quote is re-added by an ordinary import: no deletion required.");

        // The "only that row" half. Without it, a reseed that wiped everything and reimported would
        // also land on the same total and pass.
        Assert.IsTrue(await QuoteExistsAsync(localQuoteId),
            "Repairing one missing row must not cost the rows that were never missing.");
    }

    /// <summary>
    /// Content changed locally is not overwritten; the disagreement is staged for a decision. Asserts
    /// both halves deliberately: that the stored value survived *and* that an action was raised:
    /// because either alone is satisfied by a reseed that does nothing at all.
    /// </summary>
    [TestMethod]
    public async Task Reseed_WithLocallyChangedContent_StagesAConflictRatherThanOverwriting()
    {
        QuotinatorDatabaseInitializer db = CreateInitializer([NikhilNamal17WithRuleFileBatch()]);
        await db.InitialiseAsync();

        const string localEdit = "A locally edited quote body.";
        string? editedId;
        using (SqliteConnection connection = new($"Data Source={_dbPath}"))
        {
            await connection.OpenAsync(TestContext.CancellationToken);
            editedId = await connection.ExecuteScalarAsync<string?>("SELECT Id FROM Quotinator_Quote LIMIT 1;");
            Assert.IsNotNull(editedId, "The fixture must have seeded at least one quote to edit.");
            await connection.ExecuteAsync("UPDATE Quotinator_Quote SET QuoteText = @text WHERE Id = @id;",
                new { text = localEdit, id = editedId });
        }

        await db.ReseedAsync();

        using SqliteConnection after = new($"Data Source={_dbPath}");
        await after.OpenAsync(TestContext.CancellationToken);
        string? stored = await after.ExecuteScalarAsync<string?>(
            "SELECT QuoteText FROM Quotinator_Quote WHERE Id = @id;", new { id = editedId });

        Assert.AreEqual(localEdit, stored,
            "The local edit must survive: a reseed resolves a disagreement by asking, not by overwriting.");
        Assert.IsGreaterThan(0, await StagedActionCountAsync(),
            "And the disagreement must be staged. Without this half, a reseed that imported nothing "
            + "would satisfy the assertion above perfectly.");
    }

    /// <summary>
    /// `Quotinator_CharacterSource` joins two tables the reseed empties while leaving the join itself
    /// populated. Nothing else in the suite reads these rows.
    /// <para>
    /// **A regression guard, not a reproduction of a live bug: the original claim was wrong.** With
    /// unchanged source content the deletion is invisible here: ids are content-derived, so the
    /// reimport re-creates the same Characters and Sources and every link resolves again. Orphans
    /// require content whose id actually changes across a reimport, which this fixture does not
    /// produce. Kept because the guard is cheap and the failure mode is silent, but it carries its own
    /// precondition so it cannot pass by having nothing to check.
    /// </para>
    /// </summary>
    [TestMethod]
    public async Task Reseed_OnPopulatedDatabase_LeavesNoOrphanedCharacterSourceRows()
    {
        QuotinatorDatabaseInitializer db = CreateInitializer([AllFilesBatch()]);
        await db.InitialiseAsync();
        await db.ReseedAsync();

        Assert.IsGreaterThan(0, (await DomainRowCountsAsync())["Quotinator_CharacterSource"],
            "With no link rows at all there is nothing to orphan, and the assertion below is vacuous.");
        Assert.AreEqual(0, await OrphanedCharacterSourceCountAsync(),
            "A link row whose Character or Source is gone describes a relationship between two things "
            + "that do not exist.");
    }

    /// <summary>
    /// #303's alerts name a batch. A reseed that removes batches invalidates its own alerts; one that
    /// only imports leaves them describing something real.
    /// </summary>
    [TestMethod]
    public async Task Reseed_PreservesImportBatches()
    {
        QuotinatorDatabaseInitializer db = CreateInitializer([AllFilesBatch()]);
        await db.InitialiseAsync();

        IReadOnlyList<string> before = await LiveBatchIdsAsync();
        Assert.IsNotEmpty(before, "The first seed must have staged batches, or this asserts nothing.");

        await db.ReseedAsync();

        IReadOnlyList<string> after = await LiveBatchIdsAsync();
        foreach (string batchId in before)
        {
            Assert.Contains(batchId, after, StringComparer.OrdinalIgnoreCase,
                "A batch the reseed did not create is not the reseed's to remove.");
        }
    }

    /// <summary>
    /// An explicit reseed never consults whether content already exists. The check is not a safeguard
    /// there: it suppresses the report the operator ran the reseed to get.
    /// </summary>
    [TestMethod]
    public async Task Reseed_OnPopulatedDatabase_ImportsRegardlessOfExistingContent()
    {
        QuotinatorDatabaseInitializer seeded = CreateInitializer([AllFilesBatch()]);
        await seeded.InitialiseAsync();

        Assert.IsGreaterThan(0, (await DomainRowCountsAsync())["Quotinator_Quote"],
            "The database must be populated, or this tests the empty case by accident.");

        // A second instance over the same database, so its own LastSeedReport starts empty and can
        // only be filled by the reseed below: the setter is protected, and clearing it is not the
        // test's to do anyway.
        QuotinatorDatabaseInitializer db = CreateInitializer([AllFilesBatch()]);
        await db.ReseedAsync();

        Assert.IsNotEmpty(db.LastSeedReport,
            "A populated database must not short-circuit the import. Restoring the count gate on this "
            + "path is what this fails against.");
    }

    /// <summary>
    /// The other side of the same split: cold start keeps its gate, because "seed if empty" is exactly
    /// what it means.
    /// </summary>
    [TestMethod]
    public async Task Initialise_OnPopulatedDatabase_SeedsNothing()
    {
        QuotinatorDatabaseInitializer first = CreateInitializer([AllFilesBatch()]);
        await first.InitialiseAsync();
        Dictionary<string, int> before = await DomainRowCountsAsync();

        QuotinatorDatabaseInitializer second = CreateInitializer([AllFilesBatch()]);
        await second.InitialiseAsync();

        Assert.IsEmpty(second.LastSeedReport,
            "A startup against a database that already holds content seeds nothing.");
        Assert.AreEqual(before["Quotinator_Quote"], (await DomainRowCountsAsync())["Quotinator_Quote"]);
    }

    /// <summary>
    /// "Empty" means no seedable content, not that no table has rows (developer, 2026-09-02). The
    /// concern is that a gate broadened to "any row anywhere" would read a brand-new database as already
    /// seeded and skip the seed in silence, once a baseline-seeded reference table exists (#310/#268;
    /// genres are still a closed enum today).
    /// <para>
    /// #423 re-based this. The gate counts no rows at all now, it asks whether this run created the
    /// database, so the failure mode above is unreachable through it. What is asserted is the property
    /// that still matters: the baseline path seeds whatever else the baseline itself put there. The
    /// previous construction applied the Data schema out of band and expected a later start to seed,
    /// which is the database-exists-but-holds-no-content case #423 assigns to an explicit reseed.
    /// </para>
    /// </summary>
    [TestMethod]
    public async Task Initialise_WithNonContentRowsOnly_StillSeeds()
    {
        QuotinatorDatabaseInitializer db = CreateInitializer([AllFilesBatch()]);

        await db.InitialiseAsync();

        int nonContentRows;
        using (SqliteConnection connection = new($"Data Source={_dbPath}"))
        {
            await connection.OpenAsync(TestContext.CancellationToken);
            nonContentRows = await connection.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM System_ConsumerSchemaVersion;");
        }

        Assert.IsGreaterThan(0, nonContentRows,
            "Precondition: the baseline populated non-content rows of its own, which is what the gate must not read as 'already seeded'.");
        Assert.IsGreaterThan(0, (await DomainRowCountsAsync())["Quotinator_Quote"],
            "A database this run created seeds, whatever else the baseline put in it.");
    }

    /// <summary>
    /// Reset then Reseed is the from-scratch path, and after this issue the only one. The composition
    /// has to be asserted precisely because no single call does it any more.
    /// </summary>
    [TestMethod]
    public async Task ResetThenReseed_ProducesAFromScratchDatabase()
    {
        QuotinatorDatabaseInitializer db = CreateInitializer([AllFilesBatch()]);
        await db.InitialiseAsync();

        await db.ResetAsync();
        Assert.AreEqual(0, (await DomainRowCountsAsync())["Quotinator_Quote"],
            "Reset's own job is rebuilding the schema: it leaves no content behind.");

        await db.ReseedAsync();
        Assert.IsGreaterThan(0, (await DomainRowCountsAsync())["Quotinator_Quote"],
            "And the reseed fills it. Two explicit actions, which is why Reset exists separately.");
    }

    // ── #423: only a database this run created seeds ──────────────────────────────────────────────

    /// <summary>
    /// The defect itself. #156 decided standard seeding is fresh-install-only or explicit-call-only, but
    /// the gate counts quotes, so a reset moved the forbidden reimport one restart later rather than
    /// removing it. In the Home Assistant add-on a restart is routine.
    /// </summary>
    [TestMethod]
    public async Task InitialiseAsync_AfterReset_SeedsNothing()
    {
        QuotinatorDatabaseInitializer db = CreateInitializer([SimpleQuoteBatch()]);
        await db.InitialiseAsync();
        Assert.IsGreaterThan(0, (await DomainRowCountsAsync())["Quotinator_Quote"],
            "Precondition: the first start seeds, or the reset below proves nothing.");

        await db.ResetAsync();
        Assert.AreEqual(0, (await DomainRowCountsAsync())["Quotinator_Quote"],
            "Precondition: the reset empties the quote table.");

        await db.InitialiseAsync();

        Assert.AreEqual(0, (await DomainRowCountsAsync())["Quotinator_Quote"],
            "A restart must leave the database as the reset left it: the operator reset in order to decide what goes back in.");
    }

    /// <summary>
    /// The property that must not regress, and what makes the test above a fix rather than the removal
    /// of seeding. A database this run created is the one case that still seeds by itself.
    /// </summary>
    [TestMethod]
    public async Task InitialiseAsync_FreshDatabase_StillSeeds()
    {
        QuotinatorDatabaseInitializer db = CreateInitializer([SimpleQuoteBatch()]);

        await db.InitialiseAsync();

        Assert.IsGreaterThan(0, (await DomainRowCountsAsync())["Quotinator_Quote"],
            "A genuinely fresh database still seeds on its first start.");
    }

    /// <summary>
    /// The operator's route back, asserted from the state a restart now leaves rather than from the
    /// reset itself: <see cref="ResetThenReseed_ProducesAFromScratchDatabase"/> covers the reset-then-reseed
    /// composition, this covers reset, restart, then reseed, which is the sequence a real operator performs.
    /// </summary>
    [TestMethod]
    public async Task ReseedAsync_AfterReset_SeedsOnDemand()
    {
        QuotinatorDatabaseInitializer db = CreateInitializer([SimpleQuoteBatch()]);
        await db.InitialiseAsync();
        await db.ResetAsync();
        await db.InitialiseAsync();
        Assert.AreEqual(0, (await DomainRowCountsAsync())["Quotinator_Quote"],
            "Precondition: the restart left it empty.");

        await db.ReseedAsync();

        Assert.IsGreaterThan(0, (await DomainRowCountsAsync())["Quotinator_Quote"],
            "An explicit reseed still fills it: what the fix removes is the automatic one, not the operator's own.");
    }

    /// <summary>
    /// The consequence for #304. The recommendation exists so the operator chooses whether to reload
    /// content; a restart that seeds chooses for them and records it as <c>resolved</c> / <c>reseeded</c>,
    /// indistinguishable from the operator having pressed the button. The notification is written here as
    /// the reset endpoint writes it, after <c>ResetAsync</c>, which rebuilds the notification table with
    /// every other one.
    /// </summary>
    [TestMethod]
    public async Task InitialiseAsync_AfterReset_LeavesTheReseedRecommendationActive()
    {
        QuotinatorDatabaseInitializer db = CreateInitializer([SimpleQuoteBatch()]);
        await db.InitialiseAsync();
        await db.ResetAsync();

        await NotificationSeeding.SeedWhileUnresolvedAsync(
            TestNotificationReader.Create(_dbPath), new NotificationWriter(new SqliteConnectionFactory(_dbPath)),
            NotificationType.ActionRequired,
            new ReseedRecommendedMetadataDto
            {
                Reason       = ReseedReason.AfterReset,
                ReleaseState = NotificationReleaseState.NotApplicable,
            },
            body: "The database was reset and holds no content.", appVersionId: null,
            dismissTrigger: NotificationDismissTrigger.Reseed);

        Assert.IsFalse((await NotificationsAsync())
                .Single(n => n.MetadataKind.Parsed == NotificationMetadataKind.ReseedRecommended).IsDismissed,
            "Precondition: the recommendation is active before the restart.");

        await db.InitialiseAsync();

        NotificationEntity recommendation = (await NotificationsAsync())
            .Single(n => n.MetadataKind.Parsed == NotificationMetadataKind.ReseedRecommended);

        Assert.IsFalse(recommendation.IsDismissed,
            "The condition the recommendation describes is still true, so nothing has resolved it.");
        Assert.IsNull(recommendation.DismissReason.Parsed,
            "And nothing has recorded a reason for resolving it.");
    }

    // ── #373: a reseed accounts for every incoming item, of every type ────────────────────────────

    /// <summary>
    /// The developer's own reading of the defect: "if cold start says '7 characters, 13 quotes, etc
    /// added' then the reseed should say '7 characters unchanged, 13 quotes unchanged etc.' … hiding
    /// such details would have us chase non-existent bugs."
    /// <para>
    /// Today the reseed's report collapses to `Quote` alone, because every other entity type already
    /// exists and therefore produces no action at all.
    /// </para>
    /// </summary>
    [TestMethod]
    public async Task Reseed_ReportsEveryEntityTypeTheColdStartDid()
    {
        QuotinatorDatabaseInitializer db = CreateInitializer([AllFilesBatch()]);
        await db.InitialiseAsync();

        Dictionary<string, HashSet<string>> coldStart = db.LastSeedReport.ToDictionary(
            r => r.FileName, r => new HashSet<string>(r.EntityTypes.Keys, StringComparer.OrdinalIgnoreCase));
        Assert.IsNotEmpty(coldStart, "The cold start must have reported something, or this compares nothing.");

        await db.ReseedAsync();

        foreach (FileImportReport report in db.LastSeedReport)
        {
            HashSet<string> before = coldStart[report.FileName];
            foreach (string entityType in before)
            {
                Assert.Contains(entityType, [.. report.EntityTypes.Keys],
                    $"{report.FileName} reported {entityType} on the cold start and says nothing about it on the "
                    + "reseed. A reader cannot tell that from a file that never mentioned it.");
            }
        }
    }

    /// <summary>
    /// #373: the seed log line names every count by hand, which is the shape that silently omits one
    /// added later. Asserted rather than read.
    /// </summary>
    [TestMethod]
    public void FormatReport_NamesEveryCountIncludingIncomingAndUnchanged()
    {
        FileImportReport report = new()
        {
            FileName    = "file.json",
            EntityTypes = new Dictionary<string, EntityTypeActionCounts>
            {
                ["Quote"] = new EntityTypeActionCounts
                {
                    Incoming = 12, New = 2, Unchanged = 3, ResolvedToExisting = 4, AlreadyReported = 11, Skipped = 5, Modified = 6,
                    Blocked = 7, Discarded = 8, Pending = 9, Stale = 10,
                },
            },
        };

        string line = QuotinatorDatabaseInitializer.FormatReport(report);
        EntityTypeActionCounts counts = report.EntityTypes["Quote"];

        // #376: derived from the type's own properties, not from a list of assertions written by hand.
        // The previous shape was that list, and it failed exactly as its own summary predicted: #376
        // added AlreadyReported, the `required` modifier forced it into the fixture above, and nothing
        // forced a matching assertion, so the count was omitted from the log line and this test passed
        // anyway. Found in T1, by reading a real seed log and noticing the field was not there. A
        // maintained list cannot catch the omission it exists to catch.
        PropertyInfo[] properties = typeof(EntityTypeActionCounts).GetProperties();
        int[] values = [.. properties.Select(p => (int)p.GetValue(counts)!)];
        Assert.HasCount(values.Length, values.Distinct(),
            "Every count in the fixture must hold a distinct value, or a token could match a different field's number and the assertions below would prove nothing.");

        foreach (PropertyInfo property in properties)
        {
            string token = $"{char.ToLowerInvariant(property.Name[0])}{property.Name[1..]}={property.GetValue(counts)}";
            Assert.Contains(token, line,
                $"The log line omits {property.Name}: a count that exists but is never printed reports nothing.");
        }
    }

    /// <summary>
    /// #373: the confirmation list stops growing. A cold start reports what it added; the reseed that
    /// follows reports the same rows as unchanged: genuinely different outcomes, so genuinely two
    /// confirmations. Every reseed after that reports the same thing again and is deduped away.
    /// <para>
    /// The unbounded growth this issue removes was the *false* second set: every quote counted as
    /// modified, which made each run's breakdown differ from the last and produced a fresh notification
    /// forever.
    /// </para>
    /// </summary>
    [TestMethod]
    public async Task Reseed_AgainstCurrentContent_StopsAddingConfirmations()
    {
        QuotinatorDatabaseInitializer db = CreateInitializer([AllFilesBatch()]);
        await db.InitialiseAsync();

        // #374: 2, not 3: NikhilNamal17 always carries at least one genuine, permanent tv-date conflict
        // under AllFilesBatch's un-curated wiring (see InitialiseAsync_AllSourceFiles_SeedsExpectedCounts'
        // own comment), so that file takes the review-alert branch instead of the clean-confirmation one,
        // on every run, cold start included: it never has "nothing left to review" to confirm.
        Assert.AreEqual(2, await ReseedConfirmationCountAsync(),
            "Two of the three files apply cleanly from the cold start; NikhilNamal17 always has a genuine conflict to report instead.");

        await db.ReseedAsync();
        int afterFirstReseed = await ReseedConfirmationCountAsync();
        // #374: +3, not +2: on a reseed specifically (unlike the cold start above), NikhilNamal17 also
        // confirms: its tv-date conflict quotes were already reported once and this pass's own dedup
        // check does not re-stage them, so the rest of its content applies cleanly as Unchanged: see
        // Reseed_FileAppliedCleanly_WritesOneSuccessNotificationPerFile's own comment for the full
        // reasoning behind cold start (2) and reseed (3) differing.
        Assert.AreEqual(5, afterFirstReseed,
            "The reseed reports the same rows as unchanged (a different outcome from 'added', so its own confirmation) for all three files.");

        await db.ReseedAsync();
        Assert.AreEqual(afterFirstReseed, await ReseedConfirmationCountAsync(),
            "And it stops there: a second reseed reports exactly what the first did, so it is deduped away.");
    }

    /// <summary>
    /// #373: dismisses every confirmation written so far, so an assertion that follows measures the
    /// next run alone.
    /// <para>
    /// A cold start now confirms what it added and the reseed after it confirms the same rows as
    /// unchanged: two genuinely different outcomes, so two confirmations per file. A test counting
    /// "confirmations after a reseed" would otherwise be counting both runs. Same reason step 2 of
    /// `11-clean-reseed-confirmation.md` dismisses before reseeding.
    /// </para>
    /// </summary>
    private async Task DismissExistingConfirmationsAsync()
    {
        NotificationWriter writer = new(new SqliteConnectionFactory(_dbPath));
        foreach (NotificationEntity confirmation in (await NotificationsAsync())
                     .Where(n => n.MetadataKind.Parsed == NotificationMetadataKind.ReseedFileApplied && !n.IsDismissed))
        {
            await writer.DismissAsync(confirmation.Id);
        }
    }

    private async Task<int> ReseedConfirmationCountAsync()
        => (await NotificationsAsync()).Count(n => n.MetadataKind.Parsed == NotificationMetadataKind.ReseedFileApplied);

    // ── #302: per-file confirmation that a reseed left nothing to review ──────────────────────────

    /// <summary>
    /// The whole point of the issue: a reseed that applies a file cleanly says so, once per file.
    /// </summary>
    [TestMethod]
    public async Task Reseed_FileAppliedCleanly_WritesOneSuccessNotificationPerFile()
    {
        QuotinatorDatabaseInitializer db = CreateInitializer([AllFilesBatch()]);
        await db.InitialiseAsync();
        // #373: the cold start confirms too, so its confirmations are cleared first: this test is
        // about the reseed's own, and counting both would measure two runs.
        await DismissExistingConfirmationsAsync();
        await db.ReseedAsync();

        List<NotificationEntity> confirmations = [.. (await NotificationsAsync())
            .Where(n => n.MetadataKind.Parsed == NotificationMetadataKind.ReseedFileApplied && !n.IsDismissed)];

        // #374: on a *reseed* specifically, NikhilNamal17 still gets its own confirmation, unlike the
        // cold-start case (Initialise_FirstEmptyDatabaseSeed_WritesOnePerFile, 2 not 3): its tv-date
        // conflict quotes were already reported once (that alert is still live, undismissed, from the
        // cold start) and this pass's own dedup check (Sql.Quotes.SelectHasUnresolvedActionById) correctly
        // does not re-stage them, so nothing new happens for those specific quotes this run. The rest of
        // the file's content genuinely does apply cleanly again (as Unchanged), which is exactly what
        // this notification reports: it is not a claim that the file has zero open conflicts anywhere.
        Assert.HasCount(3, confirmations,
            "All three files have something to confirm on this reseed: an unresolved older conflict "
            + "does not suppress a fresh confirmation for the rest of that file's own unchanged content.");
        Assert.IsTrue(confirmations.All(n => n.Type.Parsed == NotificationType.Success),
            "A file that reseeded with nothing NEW left to review is a Success, not an ActionRequired.");
    }

    /// <summary>
    /// #302, reopened 2026-09-02: reverses `Initialise_FirstEmptyDatabaseSeed_WritesNoPerFileNotification`.
    /// The suppression rested on the startup modal's aggregate summary already covering cold start; it
    /// does not: no file names, no origin, no added-versus-updated split. Replaced rather than edited
    /// in place: a test that asserted an absence and now asserts a presence fails for different reasons.
    /// </summary>
    [TestMethod]
    public async Task Initialise_FirstEmptyDatabaseSeed_WritesAPerFileNotification()
    {
        QuotinatorDatabaseInitializer db = CreateInitializer([AllFilesBatch()]);
        await db.InitialiseAsync();

        Assert.IsNotEmpty((await NotificationsAsync())
            .Where(n => n.MetadataKind.Parsed == NotificationMetadataKind.ReseedFileApplied),
            "A first seed applies files exactly as a reseed does, and has the same result to report.");
    }

    /// <summary>
    /// The count, not merely the presence. A loop that confirmed the run rather than each file would
    /// satisfy the test above with a single notification, which is the defect that test cannot see.
    /// </summary>
    [TestMethod]
    public async Task Initialise_FirstEmptyDatabaseSeed_WritesOnePerFile()
    {
        QuotinatorDatabaseInitializer db = CreateInitializer([AllFilesBatch()]);
        await db.InitialiseAsync();

        List<NotificationEntity> confirmations = [.. (await NotificationsAsync())
            .Where(n => n.MetadataKind.Parsed == NotificationMetadataKind.ReseedFileApplied)];

        // #374: 2, not 3: see Reseed_AgainstCurrentContent_StopsAddingConfirmations' own comment.
        Assert.HasCount(2, confirmations,
            "Two of AllFilesBatch's three files apply cleanly: one confirmation each, "
            + "exactly as Reseed_FileAppliedCleanly_WritesOneSuccessNotificationPerFile asserts for the other path.");
    }

    /// <summary>
    /// The finding itself, asserted directly rather than inferred from two tests that happen to agree.
    /// Found in T1 2026-09-02: the same action against the same empty database produced four
    /// confirmations from the UI and none at startup, differing only in which caller began it.
    /// </summary>
    [TestMethod]
    public async Task ReseedAndColdStart_ProduceTheSameNotifications()
    {
        QuotinatorDatabaseInitializer coldStart = CreateInitializer([AllFilesBatch()]);
        await coldStart.InitialiseAsync();
        List<string> fromColdStart = [.. (await NotificationsAsync())
            .Where(n => n.MetadataKind.Parsed == NotificationMetadataKind.ReseedFileApplied)
            .Select(n => n.Metadata ?? string.Empty)
            .Order(StringComparer.Ordinal)];

        // The same database, reseeded: dedupe means an identical result writes nothing further, so the
        // set after the reseed is what both paths agree on rather than the sum of two runs.
        await coldStart.ReseedAsync();
        List<string> afterReseed = [.. (await NotificationsAsync())
            .Where(n => n.MetadataKind.Parsed == NotificationMetadataKind.ReseedFileApplied)
            .Select(n => n.Metadata ?? string.Empty)
            .Order(StringComparer.Ordinal)];

        Assert.IsNotEmpty(fromColdStart,
            "The positive control: without it, two empty sets would satisfy the comparison below.");

        // #373 changed what "the same" means here, and the original assertion is worth stating because
        // it was right for its own issue. #372 asserted the two payload sets were identical: true when
        // a reseed truncated and re-added everything, so both runs reported the same Adds. Now the cold
        // start reports what it added and the reseed reports those same rows as unchanged: different
        // payloads, describing genuinely different outcomes.
        //
        // What #372 was actually proving (that neither path is gated out of confirming) survives, and
        // is what this asserts.
        Assert.IsNotEmpty(afterReseed, "The reseed confirms too; neither path is gated out of reporting.");
        Assert.IsGreaterThanOrEqualTo(fromColdStart.Count, afterReseed.Count,
            "Every file the cold start confirmed is confirmed again by the reseed, as unchanged.");
    }

    /// <summary>
    /// The negative control for the test above it: a batch whose *own* actions did not fully apply has
    /// actions waiting for review, so confirming that specific batch reseeded cleanly would be a lie.
    /// </summary>
    /// <remarks>
    /// #374: corrected 2026-09-04, found live (T2 Docker, a real reseed). Before the accumulation-
    /// prevention dedup covered every quote id, a reseed of this fixture's unresolved content re-staged
    /// a brand-new duplicate Pending action per conflicting quote every time, which kept this reseed's
    /// own batch permanently non-empty of Pending items: suppressing the confirmation was correct
    /// *for that reason*. Once the dedup means an already-known-unresolved quote produces no action in
    /// this batch at all, the reseed's own batch consists only of the file's genuinely-unchanged
    /// content (hundreds of quotes, none of them the handful of permanent conflicts), which really did
    /// apply/confirm cleanly, exactly the "an unresolved older conflict does not suppress a fresh
    /// confirmation for the rest of that file's own unchanged content" principle
    /// <see cref="Reseed_FileAppliedCleanly_WritesOneSuccessNotificationPerFile"/> already established.
    /// The cold start is unaffected either way: its own first-ever batch genuinely does contain the
    /// new Pending rows, so it correctly writes no confirmation.
    /// </remarks>
    [TestMethod]
    public async Task Reseed_FileLeftAwaitingReview_ColdStartWritesNoSuccessNotification_ButReseedOfTheRestDoes()
    {
        QuotinatorDatabaseInitializer db = CreateInitializer([NikhilNamal17AwaitingReviewBatch()]);
        await db.InitialiseAsync();

        // Stated as a precondition rather than branched on: a conditional assertion would pass whichever
        // way this fixture behaved, and would silently stop testing the awaiting-review path the day the
        // bundled content stopped producing conflicts.
        Assert.IsGreaterThan(0, await StagedActionCountAsync(),
            "This fixture exists to leave actions awaiting review: if it no longer does, it is testing nothing.");
        Assert.IsEmpty((await NotificationsAsync()).Where(n => n.MetadataKind.Parsed == NotificationMetadataKind.ReseedFileApplied),
            "Cold start's own first-ever batch genuinely contains the new Pending rows: there is nothing clean to confirm yet.");

        await db.ReseedAsync();

        Assert.IsGreaterThan(0, await StagedActionCountAsync(), "The same permanent conflicts are still genuinely unresolved after the reseed.");
        Assert.IsNotEmpty((await NotificationsAsync()).Where(n => n.MetadataKind.Parsed == NotificationMetadataKind.ReseedFileApplied),
            "The reseed's own batch contains only the file's genuinely-unchanged content (the still-open conflicts are deduped, not re-staged): that content really did apply cleanly");
    }

    /// <summary>
    /// A reseed with no configured sources touches no file, so there is nothing to report.
    /// <para>
    /// Carries its own positive control against the same database rather than asserting emptiness
    /// alone: "no confirmations" is trivially true of a build where the producer was never wired at
    /// all, so the first half establishes that this harness does write them before the second half
    /// shows a fileless reseed adding none.
    /// </para>
    /// </summary>
    [TestMethod]
    public async Task Reseed_NoConfiguredFiles_WritesNoNotification()
    {
        QuotinatorDatabaseInitializer seeded = CreateInitializer([AllFilesBatch()]);
        await seeded.InitialiseAsync();
        await seeded.ReseedAsync();

        int afterRealReseed = ConfirmationCount(await NotificationsAsync());
        Assert.IsGreaterThan(0, afterRealReseed,
            "Positive control: the producer must be live here, or the emptiness asserted below proves nothing.");

        QuotinatorDatabaseInitializer noFiles = CreateInitializer([]);
        await noFiles.ReseedAsync();

        Assert.AreEqual(afterRealReseed, ConfirmationCount(await NotificationsAsync()),
            "No files were seeded, so no per-file confirmation exists to write, not even an empty one.");
    }

    /// <summary>
    /// #373: counts active confirmations only. A cold start now confirms what it added and the reseed
    /// after it confirms the same rows as unchanged, so a test isolating the reseed dismisses the cold
    /// start's first, and a counter that included dismissed rows would still see both.
    /// </summary>
    private static int ConfirmationCount(IReadOnlyList<NotificationEntity> notifications)
        => notifications.Count(n => n.MetadataKind.Parsed == NotificationMetadataKind.ReseedFileApplied && !n.IsDismissed);

    /// <summary>
    /// Third of the four seeding variants: files present, but from the user imports directory rather
    /// than the bundled one. The confirmation must not be a bundled-content feature: the clean-apply
    /// branch it is written from sits directly after an auto-purge step that *does* branch on origin
    /// (<c>_autoPurgeUserImportActions</c> versus <c>_autoPurgeBundledImportActions</c>), so origin is
    /// live in this code path and needs proving rather than assuming.
    /// </summary>
    [TestMethod]
    public async Task Reseed_UserImportsOnly_ConfirmsEachFile()
    {
        SeedBatch userBatch = new([new SeedFile(CuratedFile, null)],
            ManifestPolicy.HardcodedDefault, "user imports", SeedBatchOrigin.UserImports);

        QuotinatorDatabaseInitializer db = CreateInitializer([userBatch]);
        await db.InitialiseAsync();
        await DismissExistingConfirmationsAsync();   // #373: measure the reseed's own confirmations
        await db.ReseedAsync();

        Assert.AreEqual(1, ConfirmationCount(await NotificationsAsync()),
            "One user-import file applied cleanly, so it gets one confirmation: origin does not gate this.");
    }

    /// <summary>
    /// Fourth variant: both origins in one reseed. The count is per file across both batches, not per
    /// batch and not bundled-only: the loop runs over every batch's files, and nothing about the
    /// confirmation is scoped to a single batch.
    /// </summary>
    [TestMethod]
    public async Task Reseed_BundledAndUserImports_ConfirmsEveryFileFromBothOrigins()
    {
        SeedBatch bundled = new([new SeedFile(VilaboimFile, null)],
            ManifestPolicy.HardcodedDefault, "bundled sources", SeedBatchOrigin.Bundled);
        SeedBatch userBatch = new([new SeedFile(CuratedFile, null)],
            ManifestPolicy.HardcodedDefault, "user imports", SeedBatchOrigin.UserImports);

        QuotinatorDatabaseInitializer db = CreateInitializer([bundled, userBatch]);
        await db.InitialiseAsync();
        await DismissExistingConfirmationsAsync();   // #373: measure the reseed's own confirmations
        await db.ReseedAsync();

        List<NotificationEntity> confirmations = [.. (await NotificationsAsync())
            .Where(n => n.MetadataKind.Parsed == NotificationMetadataKind.ReseedFileApplied && !n.IsDismissed)];

        Assert.HasCount(2, confirmations, "Two files across two origins is two confirmations.");

        List<string> files = [.. confirmations
            .Select(n => ((ReseedFileAppliedMetadataDto)NotificationMetadataKinds
                .TryDeserialize(n.MetadataKind.Parsed, n.Metadata)!).FileName)];

        Assert.Contains(Path.GetFileName(VilaboimFile), files, "The bundled file must be named in its own confirmation.");
        Assert.Contains(Path.GetFileName(CuratedFile), files, "The user-import file must be named in its own confirmation.");
    }

    /// <summary>
    /// Reseeding an unchanged file produces the same result, which is the same confirmation the
    /// operator is already looking at. Writing it again would make the notification list grow without
    /// bound, since these deliberately never expire.
    /// </summary>
    [TestMethod]
    public async Task Reseed_TwiceWithNoChange_DoesNotRewriteTheActiveNotification()
    {
        QuotinatorDatabaseInitializer db = CreateInitializer([AllFilesBatch()]);
        await db.InitialiseAsync();
        await DismissExistingConfirmationsAsync();   // #373: measure the reseeds' own confirmations
        await db.ReseedAsync();
        await db.ReseedAsync();

        Assert.HasCount(3, (await NotificationsAsync())
            .Where(n => n.MetadataKind.Parsed == NotificationMetadataKind.ReseedFileApplied && !n.IsDismissed).ToList(),
            "Two reseeds of unchanged content are one confirmation per file, not two.");
    }

    /// <summary>
    /// The positive control for the dedupe above: once dismissed, the operator has acted on it, and the
    /// next reseed is news again. Without this, dedupe-while-active would be indistinguishable from
    /// write-once-forever.
    /// </summary>
    [TestMethod]
    public async Task Reseed_AfterDismissal_WritesTheConfirmationAgain()
    {
        QuotinatorDatabaseInitializer db = CreateInitializer([AllFilesBatch()]);
        await db.InitialiseAsync();
        await DismissExistingConfirmationsAsync();   // #373: measure the reseeds' own confirmations
        await db.ReseedAsync();

        NotificationWriter writer = new(new SqliteConnectionFactory(_dbPath));
        foreach (NotificationEntity confirmation in (await NotificationsAsync())
                     .Where(n => n.MetadataKind.Parsed == NotificationMetadataKind.ReseedFileApplied))
        {
            await writer.DismissAsync(confirmation.Id);
        }

        await db.ReseedAsync();

        // #373: counted active-only. The cold start's three were dismissed above too, so a total would
        // now be nine and would say nothing about the behaviour under test.
        Assert.HasCount(3, (await NotificationsAsync())
            .Where(n => n.MetadataKind.Parsed == NotificationMetadataKind.ReseedFileApplied && !n.IsDismissed).ToList(),
            "Three fresh confirmations after dismissal: a dismissed notification must not suppress the next occurrence.");
    }

    /// <summary>
    /// These never expire and carry no dismiss trigger, so the reseed endpoint's own
    /// DismissByTriggerAsync(Reseed) call must not sweep away the confirmations that same reseed wrote.
    /// </summary>
    [TestMethod]
    public async Task Reseed_FileAppliedCleanly_NotificationHasNoExpiryAndSurvivesReseedDismissal()
    {
        QuotinatorDatabaseInitializer db = CreateInitializer([AllFilesBatch()]);
        await db.InitialiseAsync();
        await db.ReseedAsync();

        NotificationWriter writer = new(new SqliteConnectionFactory(_dbPath));
        await writer.DismissByTriggerAsync(NotificationDismissTrigger.Reseed);

        List<NotificationEntity> confirmations = [.. (await NotificationsAsync())
            .Where(n => n.MetadataKind.Parsed == NotificationMetadataKind.ReseedFileApplied)];

        // Guard before the All() assertions below: both are vacuously true over an empty set, so
        // without this the test would pass just as happily against a producer that writes nothing.
        Assert.IsNotEmpty(confirmations, "The reseed must have written confirmations for this test to mean anything.");

        Assert.IsTrue(confirmations.All(n => n.ExpiresAt.Parsed is null),
            "No expiry: the configured default was removed in #312, and the operator dismisses these instead.");
        Assert.IsTrue(confirmations.All(n => !n.IsDismissed),
            "The reseed endpoint dismisses Reseed-triggered rows after ReseedAsync returns: a confirmation " +
            "carrying that trigger would be wiped out by the very reseed that wrote it.");
    }

    /// <summary>An already-recorded version is the one stamped on the row, not a second row alongside it.</summary>
    [TestMethod]
    public async Task Reseed_WithRecordedVersion_StampsThatVersionOnTheNotification()
    {
        SqliteConnectionFactory factory = new(_dbPath);
        AppVersionTracker tracker = new(factory);

        QuotinatorDatabaseInitializer db = CreateInitializer([AllFilesBatch()], appVersionTracker: tracker);
        await db.InitialiseAsync();

        // #302's reopening makes the cold start above write confirmations of its own, stamped with
        // whatever version existed then. Dedupe would suppress the reseed's rewrite (the result is
        // identical, so there is genuinely nothing new to report), and the test would assert against
        // rows the reseed never touched. Dismissing them first is what leaves the reseed something to
        // write, and mirrors what step 2 of 11-clean-reseed-confirmation.md now does for the same reason.
        NotificationWriter dismisser = new(new SqliteConnectionFactory(_dbPath));
        foreach (NotificationEntity existing in (await NotificationsAsync())
                     .Where(n => n.MetadataKind.Parsed == NotificationMetadataKind.ReseedFileApplied))
        {
            await dismisser.DismissAsync(existing.Id);
        }

        AppVersionRecord recorded = await tracker.RecordCurrentAsync("Quotinator.Test", "9.9.9");
        await db.ReseedAsync();

        List<NotificationEntity> confirmations = [.. (await NotificationsAsync())
            .Where(n => n.MetadataKind.Parsed == NotificationMetadataKind.ReseedFileApplied && !n.IsDismissed)];

        Assert.IsNotEmpty(confirmations);
        Assert.IsTrue(confirmations.All(n => n.AppVersionId == recorded.Id),
            "Provenance must reference the version that was already recorded, not a newly invented row.");
    }

    /// <summary>
    /// With nothing recorded, the initializer records the current version before writing rather than
    /// stamping null: a notification whose origin cannot be named is what #312 had to repair later.
    /// </summary>
    [TestMethod]
    public async Task Reseed_WithNoRecordedVersion_RecordsOneBeforeWriting()
    {
        QuotinatorDatabaseInitializer db = CreateInitializer([AllFilesBatch()]);
        await db.InitialiseAsync();
        // #373: the cold start confirms too, so its confirmations are cleared first: this test is
        // about the reseed's own, and counting both would measure two runs.
        await DismissExistingConfirmationsAsync();
        await db.ReseedAsync();

        List<NotificationEntity> confirmations = [.. (await NotificationsAsync())
            .Where(n => n.MetadataKind.Parsed == NotificationMetadataKind.ReseedFileApplied && !n.IsDismissed)];

        Assert.IsNotEmpty(confirmations);
        Assert.IsTrue(confirmations.All(n => n.AppVersionId is not null),
            "No notification may be written with unknown provenance: record the version first instead.");
    }

    /// <summary>
    /// The breakdown covers every entity type the file touched. The two counts the clean-apply branch
    /// already had are quote-only, so a file that added Sources and Characters would otherwise report
    /// nothing about them.
    /// </summary>
    [TestMethod]
    public async Task Reseed_FileAddingNonQuoteEntities_CountsThemInTheBreakdown()
    {
        QuotinatorDatabaseInitializer db = CreateInitializer([AllFilesBatch()]);
        await db.InitialiseAsync();
        await db.ReseedAsync();

        List<ReseedEntityCountDto> counts = AllConfirmationCounts(await NotificationsAsync());

        List<string> countedTypes = [.. counts.Select(c => c.EntityType)];

        Assert.Contains(ImportActionEntityTypes.Quote, countedTypes,
            "Quotes are the one type the old counts already covered.");
        Assert.Contains(ImportActionEntityTypes.Source, countedTypes,
            "The bundled files add Sources too, and the breakdown exists precisely so those are not invisible.");
    }

    /// <summary>
    /// An entity type the file never mentioned states nothing. One it did mention states what became of
    /// it, even when the answer is "nothing changed".
    /// <para>
    /// #373 reversed the original claim, which was that a type with nothing added and nothing modified
    /// is omitted entirely. That is exactly the silence this issue removes: it left a reader unable to
    /// tell a type that arrived and already matched from one the file never carried. The rule that
    /// survives is the one underneath it: a row is present because something arrived, never as a
    /// meaningless pair of zeros.
    /// </para>
    /// </summary>
    [TestMethod]
    public async Task Reseed_EntityTypeThatArrived_IsPresentEvenWhenNothingChanged()
    {
        QuotinatorDatabaseInitializer db = CreateInitializer([AllFilesBatch()]);
        await db.InitialiseAsync();
        await db.ReseedAsync();

        List<ReseedEntityCountDto> counts = AllConfirmationCounts(await NotificationsAsync());

        Assert.IsNotEmpty(counts, "The reseed carried entity types, so the breakdown names them.");
        Assert.IsEmpty(counts.Where(c => c.Incoming == 0),
            "Every row is there because something arrived. A row with nothing incoming states nothing at all.");
        Assert.IsNotEmpty(counts.Where(c => c.Unchanged > 0),
            "And the reseed's own rows are unchanged ones: the case that used to be omitted entirely.");
    }

    /// <summary>
    /// The regression this exists for: found live (2026-09-03) while investigating an intermittent
    /// failure of <see cref="Reseed_EntityTypeThatArrived_IsPresentEvenWhenNothingChanged"/> during a
    /// full-solution <c>-m:1</c> run, non-reproducing in isolation. Root cause traced to the predecessor
    /// helper this replaced: it picked <c>.First()</c> of several <c>ReseedFileApplied</c> notifications
    /// with no guarantee about which file that was, and <c>Sql.Notifications.SelectPage</c>'s
    /// <c>ORDER BY DateCreated DESC</c> has no secondary tiebreaker against
    /// <c>SafeDateValue.TimestampFormat</c>'s whole-second precision: exactly the condition three files
    /// processed in one reseed's tight loop can hit.
    /// <para>
    /// Constructs two notifications directly (no database, no timing dependency): one deliberately
    /// shaped like the file whose breakdown would have failed the original assertion (an entity type
    /// with zero unchanged rows), the other like the file whose breakdown would have passed it: and
    /// proves <see cref="AllConfirmationCounts"/> finds the passing evidence regardless of which one a
    /// tied sort would have surfaced first.
    /// </para>
    /// </summary>
    [TestMethod]
    public void AllConfirmationCounts_TwoConfirmationsInEitherOrder_FindsUnchangedRegardlessOfWhichSortsFirst()
    {
        NotificationEntity allNewNoUnchanged = ConfirmationNotification("small-file.json",
            [new ReseedEntityCountDto { EntityType = "Quote", Incoming = 1, Added = 1, Unchanged = 0 }]);
        NotificationEntity someUnchanged = ConfirmationNotification("large-file.json",
            [new ReseedEntityCountDto { EntityType = "Quote", Incoming = 5, Unchanged = 5 }]);

        List<ReseedEntityCountDto> countsOneOrder = AllConfirmationCounts([allNewNoUnchanged, someUnchanged]);
        List<ReseedEntityCountDto> countsOtherOrder = AllConfirmationCounts([someUnchanged, allNewNoUnchanged]);

        Assert.IsNotEmpty(countsOneOrder.Where(c => c.Unchanged > 0),
            "Aggregating both confirmations must find the unchanged evidence regardless of input order.");
        Assert.IsNotEmpty(countsOtherOrder.Where(c => c.Unchanged > 0),
            "The reverse order must find the same evidence: proving this is order-independent, not luck.");
        Assert.HasCount(2, countsOneOrder, "Both files' rows must be present, not just whichever came first.");
    }

    /// <summary>
    /// #374: found live (T1, a real reseed): a Review-policy file's confirmation reported "107 items
    /// came in, 106 added, 0 updated and 0 already stored": the numbers do not add up, because the
    /// one genuinely-modified row (a Source's SeriesName correction, auto-resolved cleanly: no
    /// ambiguity, nothing to review) was silently excluded from every bucket. `ConfirmFileAppliedCleanlyAsync`
    /// excluded any Modify tagged `AppliedPolicy = Review`, but that field always echoes the *file's*
    /// own configured policy, not what happened to this specific row: a Review-tagged Modify reaching
    /// this code path (already proven clean of Pending/Blocked/Stale) genuinely wrote a change.
    /// </summary>
    [TestMethod]
    public async Task Reseed_ReviewPolicyFileWithOneGenuineModify_ConfirmationCountsAddUpToIncoming()
    {
        string quoteFile = Path.Combine(_tempDir.Path, "review-policy-quote.json");
        File.WriteAllText(quoteFile,
            """
            {"quotes":[{"id":"e6111111-1111-4111-8111-111111111111","quote":"A test line.","originalLanguage":"en","source":"Some Film","date":null,"character":null,"author":null,"type":"movie","genres":[],"translations":{}}]}
            """);
        SeedBatch batch = new(
            [new SeedFile(quoteFile, null, Policy: new ManifestPolicy(DuplicateResolutionPolicy.Review))],
            ManifestPolicy.HardcodedDefault, "review-policy-modify-test");

        QuotinatorDatabaseInitializer db = CreateInitializer([batch]);
        await db.InitialiseAsync();

        File.WriteAllText(quoteFile,
            """
            {"quotes":[{"id":"e6111111-1111-4111-8111-111111111111","quote":"A test line.","originalLanguage":"en","source":"Some Film","date":null,"character":"A Character","author":null,"type":"movie","genres":[],"translations":{}}]}
            """);
        // The character field was empty on cold start, filled in on reseed: a genuine, non-ambiguous
        // change (nothing to disagree about, per FieldMergeResolver's own "empty side auto-fills"
        // rule), so it auto-resolves under Review without ever becoming Pending.
        await db.ReseedAsync();

        // Two confirmations exist by now (cold start's own, then the reseed's): the reseed's is the
        // one with a genuine Modified row; cold start's own Quote was a brand-new Add.
        List<ReseedEntityCountDto> quoteCounts = [.. AllConfirmationCounts(await NotificationsAsync())
            .Where(c => c.EntityType == "Quote" && c.Modified > 0)];

        Assert.ContainsSingle(quoteCounts);
        ReseedEntityCountDto counts = quoteCounts[0];
        Assert.AreEqual(1, counts.Modified, "The character fill-in is a genuine, non-ambiguous change under Review: it must count as modified, not vanish");
        Assert.AreEqual(counts.Incoming, counts.Added + counts.Modified + counts.Unchanged + counts.ResolvedToExisting + counts.AlreadyReported + counts.Skipped,
                $"Incoming={counts.Incoming} must equal Added({counts.Added}) + Modified({counts.Modified}) + Unchanged({counts.Unchanged}) + Skipped({counts.Skipped}): the confirmation's own numbers must add up");
    }

    // ── #377: a no-op Modify is not a write, and must leave no trace of one ─────────────────────

    /// <summary>
    /// #377: seeds a quote carrying a character, then re-states it without one: the exact asymmetry
    /// mechanism 1 produces in the bundled corpus, where vilaboim's raw format has no year and
    /// NikhilNamal17's does. <c>FieldMergeResolver</c> keeps the stored value, so the resolution writes
    /// nothing; the planner stages a Modify anyway.
    /// <para>
    /// The real <see cref="ChangeWriter"/> is passed deliberately: with the class default
    /// (<c>NoOpChangeWriter</c>) nothing writes an <c>Audit_Change</c> row at all, so both halves of
    /// these assertions would pass whether or not the fix works.
    /// </para>
    /// </summary>
    private async Task<QuotinatorDatabaseInitializer> SeedThenRestateWithoutGenresAsync(string quoteId, string fileName)
    {
        string quoteFile = Path.Combine(_tempDir.Path, fileName);
        File.WriteAllText(quoteFile,
            $$$"""
            {"quotes":[{"id":"{{{quoteId}}}","quote":"A test line.","originalLanguage":"en","source":"Some Film","date":null,"character":null,"author":null,"type":"movie","genres":["drama"],"translations":{}}]}
            """);
        SeedBatch batch = new(
            [new SeedFile(quoteFile, null, Policy: new ManifestPolicy(DuplicateResolutionPolicy.Review))],
            ManifestPolicy.HardcodedDefault, "noop-modify-test");

        QuotinatorDatabaseInitializer db = CreateInitializer([batch], changeWriter: new ChangeWriter(new SqliteConnectionFactory(_dbPath)));
        await db.InitialiseAsync();

        File.WriteAllText(quoteFile,
            $$$"""
            {"quotes":[{"id":"{{{quoteId}}}","quote":"A test line.","originalLanguage":"en","source":"Some Film","date":null,"character":null,"author":null,"type":"movie","genres":[],"translations":{}}]}
            """);
        return db;
    }

    private async Task<int> ModifiedChangeEntryCountAsync(string entityId)
    {
        using SqliteConnection conn = new($"Data Source={_dbPath}");
        await conn.OpenAsync(TestContext.CancellationToken);
        return await conn.ExecuteScalarAsync<int>(
            "SELECT COUNT(*) FROM Audit_Change WHERE LOWER(EntityId) = LOWER(@entityId) AND LOWER(Action) = 'modified';",
            new { entityId });
    }

    /// <summary>The ids a Source-link fixture needs once the cold start has created them.</summary>
    private readonly record struct SourceFixtureIds(string SourceId, string StoredSeriesId, string IncomingSeriesId);

    /// <summary>
    /// #377: a Source linked to one Series, with a second Series present for the incoming side to point
    /// at. `seriesId` is the field to differ on: `date` joined the Source's natural key in #374, so
    /// changing that creates a second variant rather than a Modify.
    /// </summary>
    private static void WriteSourceFixtureFile(string path, string quoteId, string seriesName) =>
        File.WriteAllText(path,
            $$$"""
            {"series":[{"name":"Stored Series"},{"name":"Incoming Series"}],
             "sources":[{"title":"Fixture Film","type":"movie","date":"1942","seriesName":"{{{seriesName}}}"}],
             "quotes":[{"id":"{{{quoteId}}}","quote":"A test line.","originalLanguage":"en","source":"Fixture Film","date":"1942","character":null,"author":null,"type":"movie","genres":[],"translations":{}}]}
            """);

    private static void WriteSeriesLinkRule(string ruleFile, SourceFixtureIds ids, FieldResolutionChoice resolution) =>
        File.WriteAllText(ruleFile,
            $$$"""
            {"rules":[{"entityId":"{{{ids.SourceId}}}",
                       "existingRecord":{"seriesId":"{{{ids.StoredSeriesId}}}"},
                       "incomingRecord":{"seriesId":"{{{ids.IncomingSeriesId}}}"},
                       "fields":[{"field":"seriesId","resolution":"{{{resolution}}}","recordedIncomingValue":"{{{ids.IncomingSeriesId}}}"}]}]}
            """);

    private async Task<(QuotinatorDatabaseInitializer Db, string QuoteFile, string RuleFile, SourceFixtureIds Ids)>
        SeedSourceWithSeriesLinkAsync(string name, string quoteId)
    {
        string quoteFile = Path.Combine(_tempDir.Path, $"{name}.json");
        string ruleFile  = Path.Combine(_tempDir.Path, $"{name}-rules.json");

        // The rule file must exist before the cold start but resolve nothing yet: the ids it needs are
        // only knowable once the rows have been created.
        File.WriteAllText(ruleFile, """{"rules":[]}""");
        WriteSourceFixtureFile(quoteFile, quoteId, "Stored Series");

        SeedBatch batch = new(
            [new SeedFile(quoteFile, null, Policy: new ManifestPolicy(DuplicateResolutionPolicy.Review), RuleFilePath: ruleFile)],
            ManifestPolicy.HardcodedDefault, $"{name}-test");

        QuotinatorDatabaseInitializer db = CreateInitializer([batch]);
        await db.InitialiseAsync();

        using SqliteConnection conn = new($"Data Source={_dbPath}");
        await conn.OpenAsync(TestContext.CancellationToken);
        // Null here would mean the cold start never created the row, which makes the rest of the test
        // meaningless rather than merely awkward: asserted rather than null-forgiven.
        async Task<string> RequiredIdAsync(string sql, string what)
        {
            string? id = await conn.ExecuteScalarAsync<string?>(sql);
            Assert.IsNotNull(id, $"The cold start must have created {what}, or this fixture proves nothing.");
            return id;
        }

        SourceFixtureIds ids = new(
            await RequiredIdAsync("SELECT Id FROM Quotinator_Source WHERE Title = 'Fixture Film';", "the fixture Source"),
            await RequiredIdAsync("SELECT Id FROM Quotinator_Series WHERE Name = 'Stored Series';", "the stored Series"),
            await RequiredIdAsync("SELECT Id FROM Quotinator_Series WHERE Name = 'Incoming Series';", "the incoming Series"));

        return (db, quoteFile, ruleFile, ids);
    }

    /// <summary>
    /// #377, the scenario the issue itself names: a Source whose Modify resolves to exactly the values
    /// already stored must not be counted in a reseed confirmation's <c>Modified</c>.
    /// <para>
    /// End-to-end at the reporting surface, which the planner-level pairs do not reach: it is the
    /// confirmation an operator actually reads. The fixture reproduces the shape the bundled corpus
    /// produces (a rule whose outcome is already stored: `AlreadyApplied`) without reading
    /// `data/sources/`, per `docs/testing-policy.md`.
    /// </para>
    /// </summary>
    [TestMethod]
    public async Task Reseed_SourceModifyResolvesToExactlyExistingValues_NotCountedAsModified()
    {
        (QuotinatorDatabaseInitializer db, string quoteFile, string ruleFile, SourceFixtureIds ids) =
            await SeedSourceWithSeriesLinkAsync("source-noop", "77f22222-2222-4222-8222-222222222222");

        // The file now links the Source to a different Series, and a Keep rule sends the resolution
        // straight back to the stored link, so the Source differs, resolves, and writes nothing.
        // Date is deliberately left alone: it joined the Source's natural key in #374, so changing it
        // creates a second variant rather than a Modify, and no Modify means nothing to classify.
        WriteSeriesLinkRule(ruleFile, ids, FieldResolutionChoice.Keep);
        WriteSourceFixtureFile(quoteFile, "77f22222-2222-4222-8222-222222222222", "Incoming Series");

        await db.ReseedAsync();

        ReseedEntityCountDto sourceCounts = AllConfirmationCounts(await NotificationsAsync())
            .Single(c => c.EntityType == ImportActionEntityTypes.Source && c.ResolvedToExisting > 0);

        Assert.AreEqual(0, sourceCounts.Modified,
            "The rule keeps the stored date, so nothing is written: counting it as modified is the defect this issue exists for.");
        Assert.AreEqual(1, sourceCounts.ResolvedToExisting,
            "…and it is still accounted for, in the bucket that says what actually happened.");
        Assert.AreEqual(sourceCounts.Incoming,
            sourceCounts.Added + sourceCounts.Modified + sourceCounts.Unchanged + sourceCounts.ResolvedToExisting + sourceCounts.AlreadyReported + sourceCounts.Skipped,
            "The breakdown must add up, which is what stops a reclassified row vanishing from the report.");
    }

    /// <summary>
    /// #377: the control the test above needs. The same fixture with a `Replace` rule writes the
    /// incoming date, and must still be counted as modified: without this, a build counting every
    /// rule-resolved Source as a no-op passes the positive perfectly.
    /// </summary>
    [TestMethod]
    public async Task Reseed_SourceModifyResolvesToADifferentValue_StillCountedAsModified()
    {
        (QuotinatorDatabaseInitializer db, string quoteFile, string ruleFile, SourceFixtureIds ids) =
            await SeedSourceWithSeriesLinkAsync("source-genuine", "77f33333-3333-4333-8333-333333333333");

        WriteSeriesLinkRule(ruleFile, ids, FieldResolutionChoice.Replace);
        WriteSourceFixtureFile(quoteFile, "77f33333-3333-4333-8333-333333333333", "Incoming Series");

        await db.ReseedAsync();

        ReseedEntityCountDto sourceCounts = AllConfirmationCounts(await NotificationsAsync())
            .Single(c => c.EntityType == ImportActionEntityTypes.Source && c.Modified > 0);

        Assert.AreEqual(1, sourceCounts.Modified, "Replace takes the incoming date: a real write, and still reported as one.");
        Assert.AreEqual(0, sourceCounts.ResolvedToExisting, "A real write is not a no-op.");
    }

    /// <summary>#377 row 14, positive half.</summary>
    [TestMethod]
    public async Task Reseed_NoOpModify_WritesNoChangeEntry()
    {
        string id = "77e11111-1111-4111-8111-111111111111";
        QuotinatorDatabaseInitializer db = await SeedThenRestateWithoutGenresAsync(id,"noop-no-change-entry.json");

        await db.ReseedAsync();

        Assert.AreEqual(0, await ModifiedChangeEntryCountAsync(id),
            "Nothing was written differently, so the change log must not claim a modification. ADR 014 forbids ever purging one, so a false entry here is permanent");
    }

    /// <summary>
    /// #377 row 14, negative half: the control without which an apply path that logged nothing at all
    /// would pass the positive.
    /// </summary>
    [TestMethod]
    public async Task Reseed_GenuineModify_StillWritesItsChangeEntry()
    {
        string id = "77e22222-2222-4222-8222-222222222222";
        string quoteFile = Path.Combine(_tempDir.Path, "genuine-change-entry.json");
        File.WriteAllText(quoteFile,
            $$$"""
            {"quotes":[{"id":"{{{id}}}","quote":"A test line.","originalLanguage":"en","source":"Some Film","date":null,"character":null,"author":null,"type":"movie","genres":[],"translations":{}}]}
            """);
        SeedBatch batch = new(
            [new SeedFile(quoteFile, null, Policy: new ManifestPolicy(DuplicateResolutionPolicy.Review))],
            ManifestPolicy.HardcodedDefault, "genuine-modify-test");

        QuotinatorDatabaseInitializer db = CreateInitializer([batch], changeWriter: new ChangeWriter(new SqliteConnectionFactory(_dbPath)));
        await db.InitialiseAsync();

        File.WriteAllText(quoteFile,
            $$$"""
            {"quotes":[{"id":"{{{id}}}","quote":"A test line.","originalLanguage":"en","source":"Some Film","date":null,"character":"A Character","author":null,"type":"movie","genres":[],"translations":{}}]}
            """);
        await db.ReseedAsync();

        Assert.IsGreaterThan(0, await ModifiedChangeEntryCountAsync(id),
            "Filling an empty field is a real write and must still be recorded: a fix that silenced the change log entirely would pass row 14's positive half");
    }

    /// <summary>
    /// #377 row 15: the accumulating half. Measured against the real corpus at planning time as +25
    /// `Audit_Change` rows per reseed, 24 of them false, and ADR 014 means none can ever be purged.
    /// </summary>
    [TestMethod]
    public async Task Reseed_Repeatedly_ChangeEntryCountNeverGrows()
    {
        string id = "77e33333-3333-4333-8333-333333333333";
        QuotinatorDatabaseInitializer db = await SeedThenRestateWithoutGenresAsync(id,"noop-never-grows.json");

        await db.ReseedAsync();
        int afterFirst = await ModifiedChangeEntryCountAsync(id);
        await db.ReseedAsync();
        int afterSecond = await ModifiedChangeEntryCountAsync(id);

        Assert.AreEqual(afterFirst, afterSecond,
            $"Reseeding unchanged content must not add change entries: grew {afterFirst} → {afterSecond}");
        Assert.AreEqual(0, afterSecond, "and the stable value is zero, not a stable non-zero one");
    }

    /// <summary>
    /// #377 row 16: <c>UpdateOnNewestWins</c> rewrites <c>DateModified</c> <em>and</em>
    /// <c>ImportBatchId</c> unconditionally, so a no-op does not merely restamp a timestamp: it
    /// re-attributes which import batch owns the row, which is a real data change.
    /// </summary>
    [TestMethod]
    public async Task Reseed_NoOpModify_DoesNotRestampTheRow()
    {
        string id = "77e44444-4444-4444-8444-444444444444";
        QuotinatorDatabaseInitializer db = await SeedThenRestateWithoutGenresAsync(id,"noop-no-restamp.json");

        (string? beforeModified, string? beforeBatch) = await QuoteStampAsync(id);
        await db.ReseedAsync();
        (string? afterModified, string? afterBatch) = await QuoteStampAsync(id);

        Assert.AreEqual(beforeModified, afterModified, "Nothing was written, so nothing was modified at");
        Assert.AreEqual(beforeBatch, afterBatch, "and the row still belongs to the batch that actually wrote it");
    }

    /// <summary>The RecordCount of the most recently applied batch: what a reseed claims it wrote.</summary>
    private async Task<int> LatestBatchRecordCountAsync()
    {
        using SqliteConnection conn = new($"Data Source={_dbPath}");
        await conn.OpenAsync(TestContext.CancellationToken);
        // Ordered by rowid, not AppliedAt: both timestamps are second-resolution, so a cold start and
        // the reseed that follows it within the same second tie, and the cold start's own RecordCount
        // comes back instead. Insertion order is unambiguous.
        return await conn.ExecuteScalarAsync<int>(
            "SELECT RecordCount FROM Import_Batch WHERE AppliedAt IS NOT NULL ORDER BY rowid DESC LIMIT 1;");
    }

    /// <summary>
    /// #377 row 13, positive half: <c>RecordCount</c> counts writes, and a resolution that settled on
    /// the stored values is not one (<c>QuotinatorDatabaseInitializer</c>'s own <c>updated</c> tally).
    /// </summary>
    [TestMethod]
    public async Task Reseed_NoOpModify_IsNotCountedInRecordCount()
    {
        string id = "77e55555-5555-4555-8555-555555555555";
        QuotinatorDatabaseInitializer db = await SeedThenRestateWithoutGenresAsync(id, "noop-record-count.json");

        await db.ReseedAsync();

        Assert.AreEqual(0, await LatestBatchRecordCountAsync(),
            "Nothing was added and nothing was written differently, so the batch wrote no records");
    }

    /// <summary>
    /// #377 row 13, negative half: a RecordCount stuck at zero would pass the positive half while
    /// under-reporting every genuine reseed.
    /// </summary>
    [TestMethod]
    public async Task Reseed_GenuineModify_IsStillCountedInRecordCount()
    {
        string id = "77e66666-6666-4666-8666-666666666666";
        string quoteFile = Path.Combine(_tempDir.Path, "genuine-record-count.json");
        File.WriteAllText(quoteFile,
            $$$"""
            {"quotes":[{"id":"{{{id}}}","quote":"A test line.","originalLanguage":"en","source":"Some Film","date":null,"character":null,"author":null,"type":"movie","genres":[],"translations":{}}]}
            """);
        SeedBatch batch = new(
            [new SeedFile(quoteFile, null, Policy: new ManifestPolicy(DuplicateResolutionPolicy.Review))],
            ManifestPolicy.HardcodedDefault, "genuine-record-count-test");

        QuotinatorDatabaseInitializer db = CreateInitializer([batch]);
        await db.InitialiseAsync();

        File.WriteAllText(quoteFile,
            $$$"""
            {"quotes":[{"id":"{{{id}}}","quote":"A test line.","originalLanguage":"en","source":"Some Film","date":null,"character":null,"author":null,"type":"movie","genres":["drama"],"translations":{}}]}
            """);
        await db.ReseedAsync();

        Assert.AreEqual(1, await LatestBatchRecordCountAsync(),
            "Filling an empty genres list is a real write and must still be counted");
    }

    private async Task<(string? DateModified, string? ImportBatchId)> QuoteStampAsync(string id)
    {
        using SqliteConnection conn = new($"Data Source={_dbPath}");
        await conn.OpenAsync(TestContext.CancellationToken);
        return await conn.QuerySingleAsync<(string? DateModified, string? ImportBatchId)>(
            "SELECT DateModified, ImportBatchId FROM Quotinator_Quote WHERE LOWER(Id) = LOWER(@id);", new { id });
    }

    /// <summary>
    /// #374: a Skip-policy file's row that genuinely differed from what is stored must not vanish from
    /// the confirmation. Before this fix it counted toward neither <see cref="ReseedEntityCountDto.Unchanged"/>
    /// (a real difference did arrive) nor <see cref="ReseedEntityCountDto.Modified"/> (deliberately
    /// excluded for Skip): leaving no visible record that the file wanted to change this row at all,
    /// even though it still counted toward <see cref="ReseedEntityCountDto.Incoming"/>.
    /// </summary>
    [TestMethod]
    public async Task Reseed_SkipPolicyFileWithADifferingRow_ReportsItAsSkippedRatherThanVanishing()
    {
        string quoteFile = Path.Combine(_tempDir.Path, "skip-policy-quote.json");
        File.WriteAllText(quoteFile,
            """
            {"quotes":[{"id":"e6222222-2222-4222-8222-222222222222","quote":"Another test line.","originalLanguage":"en","source":"Some Other Film","date":null,"character":null,"author":null,"type":"movie","genres":[],"translations":{}}]}
            """);
        SeedBatch batch = new(
            [new SeedFile(quoteFile, null, Policy: new ManifestPolicy(DuplicateResolutionPolicy.Skip))],
            ManifestPolicy.HardcodedDefault, "skip-policy-modify-test");

        QuotinatorDatabaseInitializer db = CreateInitializer([batch]);
        await db.InitialiseAsync();

        File.WriteAllText(quoteFile,
            """
            {"quotes":[{"id":"e6222222-2222-4222-8222-222222222222","quote":"Another test line.","originalLanguage":"en","source":"Some Other Film","date":null,"character":"A Character","author":null,"type":"movie","genres":[],"translations":{}}]}
            """);
        // The character field differs from what is stored, but Skip means "always keep the existing
        // side": the difference is discarded on purpose rather than applied.
        await db.ReseedAsync();

        List<ReseedEntityCountDto> quoteCounts = [.. AllConfirmationCounts(await NotificationsAsync())
            .Where(c => c.EntityType == "Quote" && c.Incoming > 0 && c.Added == 0)];

        Assert.ContainsSingle(quoteCounts);
        ReseedEntityCountDto counts = quoteCounts[0];
        Assert.AreEqual(1, counts.Skipped, "A row that genuinely differed and was kept as-is under Skip must be reported as skipped");
        Assert.AreEqual(0, counts.Modified, "Skip never applies a change, so it must not also count as modified");
        Assert.AreEqual(0, counts.Unchanged, "The row did differ: it is not the same as one that arrived identical");
        Assert.AreEqual(counts.Incoming, counts.Added + counts.Modified + counts.Unchanged + counts.ResolvedToExisting + counts.AlreadyReported + counts.Skipped,
                $"Incoming={counts.Incoming} must equal Added({counts.Added}) + Modified({counts.Modified}) + Unchanged({counts.Unchanged}) + Skipped({counts.Skipped}): the confirmation's own numbers must add up");
    }

    private static NotificationEntity ConfirmationNotification(string fileName, IReadOnlyList<ReseedEntityCountDto> counts)
    {
        ReseedFileAppliedMetadataDto payload = new()
        {
            FileName = fileName,
            Origin = FileResourceOrigin.System,
            Counts = counts,
            ReleaseState = NotificationReleaseState.NotApplicable,
        };

        return new NotificationEntity
        {
            MetadataKind = new SafeValue<NotificationMetadataKind?>(
                NotificationMetadataKind.ReseedFileApplied.ToString(), NotificationMetadataKind.ReseedFileApplied),
            Metadata = NotificationMetadataKinds.Serialize(payload),
        };
    }

    /// <summary>
    /// Every <c>ReseedFileApplied</c> confirmation's own <see cref="ReseedEntityCountDto"/> rows,
    /// concatenated across every file the reseed confirmed.
    /// <para>
    /// Replaces an earlier <c>.First()</c>-based lookup that assumed "the" confirmation could be
    /// picked out of several without naming which file it wanted. Nothing makes that assumption true:
    /// <c>Sql.Notifications.SelectPage</c> orders by <c>DateCreated DESC</c> with no tiebreaker, and
    /// <c>SafeDateValue.TimestampFormat</c> ("yyyy-MM-dd HH:mm:ss") truncates to whole seconds: three
    /// files processed in the same reseed's tight loop routinely land in the same second, and SQLite's
    /// own tie-break order for equal sort keys is unspecified. A test asserting something true of "the
    /// reseed as a whole" (every entity type it touched is named, none show zero incoming, at least one
    /// shows an unchanged row) should check across every file it actually reseeded, not gamble on which
    /// one a tied sort happens to surface first.
    /// </para>
    /// </summary>
    private static List<ReseedEntityCountDto> AllConfirmationCounts(IReadOnlyList<NotificationEntity> notifications)
        => [.. notifications
            .Where(n => n.MetadataKind.Parsed == NotificationMetadataKind.ReseedFileApplied)
            .Select(n => (ReseedFileAppliedMetadataDto)NotificationMetadataKinds.TryDeserialize(n.MetadataKind.Parsed, n.Metadata)!)
            .SelectMany(payload => payload.Counts)];

    // ── #303: alert when a reseed leaves import actions awaiting review ──────────────────────────

    private static int ReviewAlertCount(IReadOnlyList<NotificationEntity> notifications)
        => notifications.Count(n => n.MetadataKind.Parsed == NotificationMetadataKind.ImportReviewPending);

    private static ImportReviewPendingMetadataDto FirstReviewAlertPayload(IReadOnlyList<NotificationEntity> notifications)
        => FirstReviewAlertPayloadOf(notifications
            .First(n => n.MetadataKind.Parsed == NotificationMetadataKind.ImportReviewPending));

    private static ImportReviewPendingMetadataDto FirstReviewAlertPayloadOf(NotificationEntity alert)
        => (ImportReviewPendingMetadataDto)NotificationMetadataKinds
            .TryDeserialize(alert.MetadataKind.Parsed, alert.Metadata)!;

    /// <summary>The <c>Import_Batch</c> rows that still exist: a reseed truncates the table, so a
    /// batch from an earlier run is gone even though its alert remains until step 7 dismisses it.</summary>
    private async Task<IReadOnlyList<string>> LiveBatchIdsAsync()
    {
        using SqliteConnection connection = new($"Data Source={_dbPath}");
        await connection.OpenAsync(TestContext.CancellationToken);
        return [.. await connection.QueryAsync<string>("SELECT Id FROM Import_Batch;")];
    }

    /// <summary>The issue's whole point: a file that left actions awaiting review says so.</summary>
    [TestMethod]
    public async Task Reseed_FileLeftAwaitingReview_WritesPendingReviewAlert()
    {
        QuotinatorDatabaseInitializer db = CreateInitializer([NikhilNamal17AwaitingReviewBatch()]);
        await db.InitialiseAsync();
        await db.ReseedAsync();

        Assert.IsGreaterThan(0, await StagedActionCountAsync(),
            "This fixture exists to leave actions awaiting review: if it no longer does, it is testing nothing.");

        // Counted against the batches that still exist, not against every alert ever written. The first
        // seed staged one batch and the reseed truncated it in favour of another, so two alerts exist
        // at this point: dismissing the one whose batch is gone is step 7's job, and rows 20/21 assert
        // it. Anchoring here on live batches states what step 5 delivers and stays true afterwards.
        IReadOnlyList<string> liveBatchIds = await LiveBatchIdsAsync();
        List<NotificationEntity> alerts = [.. (await NotificationsAsync())
            .Where(n => n.MetadataKind.Parsed == NotificationMetadataKind.ImportReviewPending)];
        List<NotificationEntity> forLiveBatches = [.. alerts.Where(n =>
            liveBatchIds.Contains(FirstReviewAlertPayloadOf(n).BatchId, StringComparer.OrdinalIgnoreCase))];

        // #372: both the cold start's batch and the reseed's survive now, because the reseed removes nothing,
        // so each staged run has its own live alert. The claim that matters is unchanged: an alert
        // exists, and it names a batch that is still there to be reviewed.
        Assert.IsNotEmpty(forLiveBatches, "A staged file that still has a batch has an alert.");
        Assert.AreEqual(NotificationType.ActionRequired, forLiveBatches[0].Type.Parsed,
            "Something is waiting on the operator, which is what ActionRequired means.");
    }

    /// <summary>
    /// The negative control: a file that applied cleanly has nothing to review, and already gets #302's
    /// Success confirmation instead. Both producers share one branch, so this proves the split holds.
    /// </summary>
    [TestMethod]
    public async Task Reseed_FileAppliedCleanly_WritesNoPendingReviewAlert()
    {
        QuotinatorDatabaseInitializer db = CreateInitializer([AllFilesBatch()]);
        await db.InitialiseAsync();
        await db.ReseedAsync();

        IReadOnlyList<NotificationEntity> all = await NotificationsAsync();

        Assert.IsGreaterThan(0, ConfirmationCount(all),
            "Positive control: the clean-apply branch must have produced its confirmations here.");
        // #374: 1, not 0: NikhilNamal17 always has a genuine, permanent tv-date conflict under
        // AllFilesBatch's un-curated wiring (see Reseed_AgainstCurrentContent_StopsAddingConfirmations'
        // own comment) and takes the alert branch; the other two files still take the confirmation
        // branch above, which is what "mutually exclusive per file" actually means, not that the whole
        // batch is all-confirmation or all-alert.
        Assert.AreEqual(1, ReviewAlertCount(all),
            "The one file with something left to review gets an alert; the two that applied cleanly do not: mutually exclusive per file.");
    }

    /// <summary>
    /// #303 deliberately differs from #302: a fresh install whose bundled content staged conflicts has
    /// something to review, and nothing else in the UI says so.
    /// </summary>
    [TestMethod]
    public async Task Initialise_FirstSeedWithConflicts_WritesPendingReviewAlert()
    {
        QuotinatorDatabaseInitializer db = CreateInitializer([NikhilNamal17AwaitingReviewBatch()]);
        await db.InitialiseAsync();

        Assert.IsGreaterThan(0, await StagedActionCountAsync(),
            "The first seed has to have staged something for this test to mean anything.");
        Assert.AreEqual(1, ReviewAlertCount(await NotificationsAsync()),
            "Unlike #302's confirmation, the alert is not gated on isReseed: a first install can need review too.");
    }

    /// <summary>The counts describe each reviewable state, not one undifferentiated total.</summary>
    [TestMethod]
    public async Task Reseed_StagedFile_CountsEachReviewableStatus()
    {
        QuotinatorDatabaseInitializer db = CreateInitializer([NikhilNamal17AwaitingReviewBatch()]);
        await db.InitialiseAsync();
        await db.ReseedAsync();

        ImportReviewPendingMetadataDto payload = FirstReviewAlertPayload(await NotificationsAsync());

        Assert.IsNotEmpty(payload.Counts, "A staged file has at least one reviewable state with rows.");
        Assert.IsTrue(payload.Counts.All(c => c.Count > 0),
            "Every entry describes real work; a state with nothing in it is omitted rather than reported as zero.");

        List<string> reviewable = [.. payload.Counts.Select(c => c.Status)];
        Assert.IsTrue(reviewable.All(s =>
                s is nameof(ImportActionStatus.Pending) or nameof(ImportActionStatus.Blocked) or nameof(ImportActionStatus.Stale)),
            $"Only reviewable states belong in the breakdown, but it carried: {string.Join(", ", reviewable)}");
    }

    /// <summary>The alert names the batch it reports, which is what its dismissal later matches on.</summary>
    [TestMethod]
    public async Task Reseed_StagedFile_AlertNamesItsBatchAndFile()
    {
        QuotinatorDatabaseInitializer db = CreateInitializer([NikhilNamal17AwaitingReviewBatch()]);
        await db.InitialiseAsync();
        await db.ReseedAsync();

        ImportReviewPendingMetadataDto payload = FirstReviewAlertPayload(await NotificationsAsync());

        Assert.AreEqual(Path.GetFileName(NikhilNamal17File), payload.FileName);
        Assert.AreEqual(FileResourceOrigin.System, payload.Origin);
        Assert.IsTrue(Guid.TryParse(payload.BatchId, out _),
            $"BatchId must be a real batch id: dismissal matches on it. Got: '{payload.BatchId}'");
    }

    /// <summary>Provenance, on the same terms #302 established: never written without a known version.</summary>
    [TestMethod]
    public async Task Reseed_StagedFile_AlertRecordsAppVersionProvenance()
    {
        QuotinatorDatabaseInitializer db = CreateInitializer([NikhilNamal17AwaitingReviewBatch()]);
        await db.InitialiseAsync();
        await db.ReseedAsync();

        List<NotificationEntity> alerts = [.. (await NotificationsAsync())
            .Where(n => n.MetadataKind.Parsed == NotificationMetadataKind.ImportReviewPending)];

        Assert.IsNotEmpty(alerts);
        Assert.IsTrue(alerts.All(n => n.AppVersionId is not null),
            "No notification may be written with unknown provenance: record the version first instead.");
    }

    /// <summary>
    /// Reversed by #372. This asserted that a reseed truncates `Import_Batch`, leaving every alert
    /// describing one of those batches pointing at a review that can no longer be performed, so each
    /// was dismissed as `Obsolete`.
    /// <para>
    /// A reseed removes nothing now, so the batch survives and the review it reports is still
    /// performable. The alert stays active, and `Obsolete` lost its only producer: see #372's step 4,
    /// which records that the enum member is kept for rows already written but no longer has a path
    /// that creates one.
    /// </para>
    /// </summary>
    [TestMethod]
    public async Task Reseed_LeavesAlertsAlone_BecauseTheirBatchesSurvive()
    {
        QuotinatorDatabaseInitializer db = CreateInitializer([NikhilNamal17AwaitingReviewBatch()]);
        await db.InitialiseAsync();

        List<NotificationEntity> afterFirstSeed = [.. (await NotificationsAsync())
            .Where(n => n.MetadataKind.Parsed == NotificationMetadataKind.ImportReviewPending)];
        Assert.HasCount(1, afterFirstSeed, "The first seed must have raised an alert for this to test anything.");
        Guid originalAlertId = afterFirstSeed[0].Id;

        await db.ReseedAsync();

        NotificationEntity original = (await NotificationsAsync()).Single(n => n.Id == originalAlertId);

        Assert.IsFalse(original.IsDismissed,
            "Its batch was not removed, so the review it reports can still be carried out.");
        Assert.Contains(FirstReviewAlertPayloadOf(original).BatchId, await LiveBatchIdsAsync(), StringComparer.OrdinalIgnoreCase,
            "And the batch it names still exists: the positive control for the assertion above.");
    }

    /// <summary>
    /// #374: corrected 2026-09-04, found live (T2 Docker, a real reseed). Before the accumulation-
    /// prevention dedup (<c>Sql.Quotes.SelectHasUnresolvedActionById</c>) covered every quote id rather
    /// than only the tv-date-conflict mechanism it was first written for, a reseed of this fixture's
    /// still-unresolved content re-staged a brand-new duplicate action per quote in a second batch,
    /// and that batch got its own alert: the shape this test originally asserted (2 alerts, one per
    /// batch). Once the dedup covers every quote id, the second reseed's own batch has nothing new to
    /// stage for content that is already known and unresolved, so there is nothing new to alert about
    /// either: the original alert is still live, still names a batch that still exists, and still
    /// accurately describes the outstanding review. Raising a second alert for the identical
    /// still-unresolved conflict would not tell a curator anything the first alert doesn't already say.
    /// </summary>
    [TestMethod]
    public async Task Reseed_Twice_WithUnchangedUnresolvedContent_RaisesNoSecondAlert()
    {
        QuotinatorDatabaseInitializer db = CreateInitializer([NikhilNamal17AwaitingReviewBatch()]);
        await db.InitialiseAsync();

        NotificationEntity originalAlert = (await NotificationsAsync())
            .Single(n => n.MetadataKind.Parsed == NotificationMetadataKind.ImportReviewPending);
        string originalBatchId = FirstReviewAlertPayloadOf(originalAlert).BatchId;

        await db.ReseedAsync();

        List<NotificationEntity> alerts = [.. (await NotificationsAsync())
            .Where(n => n.MetadataKind.Parsed == NotificationMetadataKind.ImportReviewPending)];

        Assert.ContainsSingle(alerts, "Nothing new was staged for already-known-unresolved content: the original alert already covers it, and raising a second would be a duplicate, not new information");
        Assert.AreEqual(originalBatchId, FirstReviewAlertPayloadOf(alerts[0]).BatchId,
            "The surviving alert must be the original one from cold start, not a coincidentally-identical replacement");
    }

    /// <summary>
    /// #374: found live (T2 Docker, a real full-corpus reseed): the accumulation-prevention check
    /// (<c>Sql.Quotes.SelectHasUnresolvedActionById</c>) was originally gated on <c>dateNeedsReview</c>
    /// alone, the one mechanism it was first written for: leaving step 7's own <c>Blocked</c>
    /// quote-uniqueness collision completely unguarded. A real reseed doubled every <c>Blocked</c>
    /// collision (2 → 4) because #372's reseed never truncates <c>Import_Action</c> and the collision
    /// never resolves on its own, so the same never-before-seen id was re-detected and re-staged as a
    /// brand-new duplicate every time: exactly the accumulation pattern this whole issue exists to fix,
    /// recurring in a sibling mechanism the original fix was never extended to.
    /// </summary>
    [TestMethod]
    public async Task Reseed_Repeatedly_WithABlockedCollision_BlockedCountNeverGrows()
    {
        string collisionFile = Path.Combine(_tempDir.Path, "blocked-collision.json");
        File.WriteAllText(collisionFile,
            """
            {"quotes":[
                {"id":"e5111111-1111-4111-8111-111111111111","quote":"Keep your friends close, but your enemies closer.","originalLanguage":"en","source":"The Godfather Part II","date":null,"character":null,"author":null,"type":"movie","genres":[],"translations":{}},
                {"id":"e5211111-1111-4111-8111-111111111111","quote":"Keep your friends close, but your enemies closer.","originalLanguage":"en","source":"The Godfather Part II","date":null,"character":null,"author":null,"type":"movie","genres":[],"translations":{}}
            ],"sources":[]}
            """);
        SeedBatch batch = new([new SeedFile(collisionFile, null)], ManifestPolicy.HardcodedDefault, "blocked-collision-test");

        QuotinatorDatabaseInitializer db = CreateInitializer([batch]);
        await db.InitialiseAsync();
        int cold = await BlockedActionCountAsync();

        await db.ReseedAsync();
        int reseed1 = await BlockedActionCountAsync();

        await db.ReseedAsync();
        int reseed2 = await BlockedActionCountAsync();

        Assert.AreEqual(1, cold, "The second, colliding quote is correctly Blocked for review on cold start");
        Assert.AreEqual(cold, reseed1, "Reseeding unchanged content must not double the still-unresolved Blocked action");
        Assert.AreEqual(cold, reseed2, "A second reseed must not accumulate anything further");
    }

    private async Task<int> BlockedActionCountAsync()
    {
        using SqliteConnection connection = new($"Data Source={_dbPath}");
        await connection.OpenAsync(TestContext.CancellationToken);
        return await connection.ExecuteScalarAsync<int>(
            "SELECT COUNT(*) FROM Import_Action WHERE Status = 'Blocked';");
    }

    /// <summary>
    /// #374: found live (T2 Docker, a real reseed): a case-only quote/title/character difference is now
    /// its own genuine, permanent ambiguity (developer decision), but nothing recognised an already-
    /// reported one on a later reseed: the accumulation-prevention check the Add branch already had was
    /// never extended to Modify, since before this fix a Modify's own ambiguous fields either
    /// auto-resolved or blocked a Complete row, never stayed genuinely Pending release over release.
    /// Measured live: a single known case-only conflict, left unresolved, made the real corpus's staged
    /// count grow 4 → 19 in one reseed once every other case-only disagreement in it was counted too.
    /// </summary>
    [TestMethod]
    public async Task Reseed_Repeatedly_WithACaseOnlyPendingModify_PendingCountNeverGrows()
    {
        string caseOnlyFile = Path.Combine(_tempDir.Path, "case-only-modify.json");
        File.WriteAllText(caseOnlyFile,
            """
            {"quotes":[
                {"id":"e6311111-1111-4111-8111-111111111111","quote":"Frankly, my dear, I don't give a damn.","originalLanguage":"en","source":"Gone With the Wind","date":"1939","character":"Rhett Butler","author":null,"type":"movie","genres":[],"translations":{}},
                {"id":"e6311111-1111-4111-8111-111111111111","quote":"Frankly, my dear, I don't give a damn.","originalLanguage":"en","source":"Gone With the Wind","date":"1939","character":"rhett butler","author":null,"type":"movie","genres":[],"translations":{}}
            ],"sources":[]}
            """);
        SeedBatch batch = new(
            [new SeedFile(caseOnlyFile, null, Policy: new ManifestPolicy(DuplicateResolutionPolicy.Review))],
            ManifestPolicy.HardcodedDefault, "case-only-modify-test");

        QuotinatorDatabaseInitializer db = CreateInitializer([batch]);
        await db.InitialiseAsync();
        int cold = await StagedActionCountAsync();

        await db.ReseedAsync();
        int reseed1 = await StagedActionCountAsync();

        await db.ReseedAsync();
        int reseed2 = await StagedActionCountAsync();

        Assert.AreEqual(1, cold, "The second, differently-cased occurrence is correctly staged Pending for review on cold start");
        Assert.AreEqual(cold, reseed1, "Reseeding unchanged content must not stage a duplicate Pending action on top of the still-unresolved one");
        Assert.AreEqual(cold, reseed2, "A second reseed must not accumulate anything further");
    }

    /// <summary>
    /// #374: found live (T1, the developer's own run against the real bundled corpus, 2026-09-04):
    /// `Sql.Quotes.SelectHasUnresolvedActionById`'s accumulation-prevention check only recognises
    /// `Pending`/`Blocked`, never `Stale`, so a quote whose conflict rule genuinely cannot resolve it
    /// stages a fresh `Stale` action on every single reseed, unbounded. Measured live against the real
    /// corpus: `0 → 4 → 8 → 12`, exactly +4 per reseed, while `Pending` itself stayed flat: the exact
    /// accumulation class this whole issue exists to fix, in the one status this session's own extension
    /// of the check never covered.
    /// </summary>
    /// <remarks>
    /// **Corrected 2026-09-04, same day: the original fixture stopped reproducing Stale at all.** It
    /// used two in-file duplicate quotes (an id shared by two raw occurrences differing only in
    /// `date`) with a `Keep` rule whose own recorded snapshot matched the raw pairing: exactly the
    /// shape #378 fixed (a Keep/Replace resolution now correctly re-links the quote to the *decided*
    /// date's own Source variant, not whichever raw occurrence happened to resolve last), so this
    /// fixture now resolves cleanly on every reseed instead of going Stale. The fixture was changed to a
    /// rule whose recorded snapshot can never match any real incoming value at all (`"9999"`): a
    /// genuinely, permanently unresolvable conflict independent of #378. This also changed cold start's
    /// own count from 0 to 1: the old fixture's recorded incoming value happened to match one of the two
    /// real raw occurrences, so only a reseed comparing against a stored row ever saw a mismatch;
    /// `"9999"` matches neither, so even the same-batch comparison at cold start detects it immediately.
    /// What this test keeps proving either way: a real Stale conflict doesn't accumulate on repeat
    /// reseeds, not that this specific fixture goes Stale for a reason #378 has since fixed.
    /// </remarks>
    [TestMethod]
    public async Task Reseed_Repeatedly_WithAStaleRuleConflict_StaleCountNeverGrows()
    {
        string staleFile = Path.Combine(_tempDir.Path, "stale-rule-conflict.json");
        File.WriteAllText(staleFile,
            """
            {"quotes":[
                {"id":"e6411111-1111-4111-8111-111111111111","quote":"Even the smallest person can change the course of the future.","originalLanguage":"en","source":"The Lord of the Rings: The Fellowship of the Ring","date":"1990","character":null,"author":null,"type":"movie","genres":[],"translations":{}},
                {"id":"e6411111-1111-4111-8111-111111111111","quote":"Even the smallest person can change the course of the future.","originalLanguage":"en","source":"The Lord of the Rings: The Fellowship of the Ring","date":"1991","character":null,"author":null,"type":"movie","genres":[],"translations":{}}
            ],"sources":[]}
            """);
        string ruleFile = Path.Combine(_tempDir.Path, "stale-rule-conflict-rules.json");
        File.WriteAllText(ruleFile,
            """
            {"rules":[{
                "entityId":"e6411111-1111-4111-8111-111111111111",
                "existingRecord":{"date":"1990"},
                "incomingRecord":{"date":"9999"},
                "fields":[{"field":"date","resolution":"keep","recordedIncomingValue":"9999"}]
            }]}
            """);
        SeedBatch batch = new(
            [new SeedFile(staleFile, null, Policy: new ManifestPolicy(DuplicateResolutionPolicy.Review), RuleFilePath: ruleFile)],
            ManifestPolicy.HardcodedDefault, "stale-rule-conflict-test");

        QuotinatorDatabaseInitializer db = CreateInitializer([batch]);
        await db.InitialiseAsync();
        int cold = await StaleActionCountAsync();

        await db.ReseedAsync();
        int reseed1 = await StaleActionCountAsync();

        await db.ReseedAsync();
        int reseed2 = await StaleActionCountAsync();

        // Unlike the original fixture (whose recorded incoming value matched one of the two real raw
        // occurrences, so only a reseed comparing against a stored row ever saw a mismatch), "9999" can
        // never match either raw occurrence, so even the same-batch comparison at cold start already
        // detects it, and this conflict stays genuinely, permanently Stale on every reseed by
        // construction. What matters, and what this test exists to prove, is that reseed1 does not
        // double the count already correctly staged at cold start.
        Assert.IsGreaterThan(0, cold, "A rule whose recorded incoming snapshot can never match any real incoming value is genuinely Stale from the first pass");
        Assert.AreEqual(cold, reseed1, "Reseeding unchanged content must not stage a duplicate Stale action on top of the still-unresolved one");
        Assert.AreEqual(reseed1, reseed2, "A second reseed must not accumulate anything further beyond whatever the first reseed already found");
    }

    private async Task<int> StaleActionCountAsync()
    {
        using SqliteConnection connection = new($"Data Source={_dbPath}");
        await connection.OpenAsync(TestContext.CancellationToken);
        return await connection.ExecuteScalarAsync<int>(
            "SELECT COUNT(*) FROM Import_Action WHERE Status = 'Stale';");
    }

    // ── #376: unresolved actions accumulate for every entity type except Quote ───────────────
    // #374 gave Quote an accumulation check and nothing else got one. Pending/Blocked/Stale are the
    // three statuses a reseed never applies, so a row carrying one keeps its stored values, the next
    // reseed compares against the same values, reaches the same conclusion, and stages a duplicate.
    // The tests below cover all nine remaining entity types; the two controls after them are what
    // stop a fix that simply stages nothing at all from passing every one of them.

    /// <summary>
    /// #376: unresolved actions for one entity type. Counted per type, so each fixture's assertion is
    /// about its own entity rather than about whatever else that file happened to stage alongside it.
    /// </summary>
    private async Task<int> UnresolvedActionCountAsync(string entityType)
    {
        using SqliteConnection connection = new($"Data Source={_dbPath}");
        await connection.OpenAsync(TestContext.CancellationToken);
        return await connection.ExecuteScalarAsync<int>(
            "SELECT COUNT(*) FROM Import_Action WHERE EntityType = @entityType AND Status IN ('Pending', 'Blocked', 'Stale');",
            new { entityType });
    }

    /// <summary>
    /// #376: the fixture shape every accumulation test below shares: two files in one batch, both
    /// <c>review</c>. The first creates the entity; the second restates it with exactly one field
    /// different and no covering rule, so the disagreement stages an unresolved action that is never
    /// applied.
    /// <para>
    /// The disagreement has to live <em>between two files</em>. A single file restating its own
    /// content produces <c>Unchanged</c> on every reseed, so a one-file fixture proves nothing here.
    /// Actions are staged per file (<c>PlanAsync</c> then <c>StageAsync</c> inside the initializer's
    /// own <c>foreach (SeedFile …)</c>), which is why the second file's planning already sees the
    /// first file's applied row.
    /// </para>
    /// </summary>
    private QuotinatorDatabaseInitializer TwoFileConflictInitializer(
        string name, string firstFileJson, string secondFileJson, string? secondRuleFileJson = null)
    {
        string first  = Path.Combine(_tempDir.Path, $"{name}-1.json");
        string second = Path.Combine(_tempDir.Path, $"{name}-2.json");
        File.WriteAllText(first, firstFileJson);
        File.WriteAllText(second, secondFileJson);

        string? ruleFile = null;
        if (secondRuleFileJson is not null)
        {
            ruleFile = Path.Combine(_tempDir.Path, $"{name}-2-rules.json");
            File.WriteAllText(ruleFile, secondRuleFileJson);
        }

        SeedBatch batch = new(
            [new SeedFile(first,  null, Policy: new ManifestPolicy(DuplicateResolutionPolicy.Review)),
             new SeedFile(second, null, Policy: new ManifestPolicy(DuplicateResolutionPolicy.Review), RuleFilePath: ruleFile)],
            ManifestPolicy.HardcodedDefault, $"{name}-test");

        return CreateInitializer([batch]);
    }

    /// <summary>
    /// #376: cold start, then two reseeds of unchanged content, asserting the unresolved count for
    /// each named entity type never grows. The "must actually stage something" assertion comes first
    /// deliberately: a fixture that stages nothing would otherwise satisfy every equality below.
    /// </summary>
    private async Task AssertUnresolvedNeverGrowsAsync(QuotinatorDatabaseInitializer db, params string[] entityTypes)
    {
        await db.InitialiseAsync();
        Dictionary<string, int> cold = [];
        foreach (string entityType in entityTypes)
            cold[entityType] = await UnresolvedActionCountAsync(entityType);

        await db.ReseedAsync();
        Dictionary<string, int> first = [];
        foreach (string entityType in entityTypes)
            first[entityType] = await UnresolvedActionCountAsync(entityType);

        await db.ReseedAsync();
        Dictionary<string, int> second = [];
        foreach (string entityType in entityTypes)
            second[entityType] = await UnresolvedActionCountAsync(entityType);

        foreach (string entityType in entityTypes)
        {
            Assert.IsGreaterThan(0, cold[entityType],
                $"The fixture must actually stage an unresolved {entityType} action on cold start, or this test proves nothing");
            Assert.AreEqual(cold[entityType], first[entityType],
                $"Reseeding unchanged content must not stage a duplicate unresolved {entityType} action on top of the still-unresolved one: grew {cold[entityType]} → {first[entityType]}");
            Assert.AreEqual(cold[entityType], second[entityType],
                $"A second reseed must not accumulate anything further for {entityType}: {cold[entityType]} → {first[entityType]} → {second[entityType]}");
        }
    }

    /// <summary>
    /// #376, the scenario the issue itself names: a Source matched by natural key whose declared date
    /// disagrees with the stored one. Measured before the fix against this exact shape: 1 → 2 → 3.
    /// </summary>
    [TestMethod]
    public async Task Reseed_Repeatedly_WithASourceModifyConflict_PendingCountNeverGrows()
    {
        QuotinatorDatabaseInitializer db = TwoFileConflictInitializer("source-natural-key",
            """
            {"quotes":[{"id":"37611111-1111-4111-8111-111111111111","quote":"A line.","originalLanguage":"en","source":"Natural Key Film","date":null,"character":null,"author":null,"type":"movie","genres":[],"translations":{}}],"sources":[]}
            """,
            """
            {"quotes":[],"sources":[{"title":"Natural Key Film","type":"movie","date":"1999"}]}
            """);

        await AssertUnresolvedNeverGrowsAsync(db, ImportActionEntityTypes.Source);
    }

    /// <summary>
    /// #376: the same defect through <c>PlanSourcesAsync</c>'s other branch: an entry carrying an
    /// explicit id is matched by it rather than by title/type, and takes its own separate exit.
    /// </summary>
    [TestMethod]
    public async Task Reseed_Repeatedly_WithAnExplicitIdSourceModifyConflict_PendingCountNeverGrows()
    {
        QuotinatorDatabaseInitializer db = TwoFileConflictInitializer("source-explicit-id",
            """
            {"quotes":[],"sources":[{"id":"37622222-2222-4222-8222-222222222222","title":"Explicit Id Film","type":"movie","date":"1990"}]}
            """,
            """
            {"quotes":[],"sources":[{"id":"37622222-2222-4222-8222-222222222222","title":"Explicit Id Film","type":"movie","date":"1991"}]}
            """);

        await AssertUnresolvedNeverGrowsAsync(db, ImportActionEntityTypes.Source);
    }

    /// <summary>
    /// #376: a rule whose recorded incoming snapshot can never match any real incoming value is
    /// permanently <c>Stale</c>, and <c>Stale</c> is the status #374's own check was extended to last
    /// and only for Quote. The <c>"9999"</c> trick is #374's corrected fixture's, for the same reason:
    /// it makes the conflict genuinely unresolvable rather than resolvable-by-accident.
    /// </summary>
    [TestMethod]
    public async Task Reseed_Repeatedly_WithAStaleSourceRule_StaleCountNeverGrows()
    {
        QuotinatorDatabaseInitializer db = TwoFileConflictInitializer("source-stale-rule",
            """
            {"quotes":[],"sources":[{"id":"37633333-3333-4333-8333-333333333333","title":"Stale Rule Film","type":"movie","date":"1990"}]}
            """,
            """
            {"quotes":[],"sources":[{"id":"37633333-3333-4333-8333-333333333333","title":"Stale Rule Film","type":"movie","date":"1991"}]}
            """,
            """
            {"rules":[{
                "entityId":"37633333-3333-4333-8333-333333333333",
                "existingRecord":{"date":"1990"},
                "incomingRecord":{"date":"9999"},
                "fields":[{"field":"date","resolution":"keep","recordedIncomingValue":"9999"}]
            }]}
            """);

        await AssertUnresolvedNeverGrowsAsync(db, ImportActionEntityTypes.Source);
    }

    /// <summary>
    /// #376: the Source site the issue does not mention: <c>ResolveSourceAsync</c>'s date backfill,
    /// which stages <c>Blocked</c> when the stored row is <c>Complete</c>, in a different method from
    /// the two <c>PlanSourcesAsync</c> branches.
    /// </summary>
    /// <remarks>
    /// Cannot use the two-file fixture: <c>CompletenessStatus</c> is human-set only (#382: every
    /// table defaults to <c>Incomplete</c>, <c>ComputeNextStatus</c> can only reach <c>NeedsReview</c>,
    /// and no entry DTO carries a completeness field at all), so no import file can produce the
    /// <c>Complete</c> row this branch requires. Set directly by SQL as test setup, which is honest
    /// about what it is rather than pretending a file could reach it.
    /// </remarks>
    [TestMethod]
    public async Task Reseed_Repeatedly_WithABlockedSourceDateBackfill_BlockedCountNeverGrows()
    {
        string quoteFile = Path.Combine(_tempDir.Path, "blocked-backfill.json");
        File.WriteAllText(quoteFile,
            """
            {"quotes":[{"id":"37644444-4444-4444-8444-444444444444","quote":"An undated line.","originalLanguage":"en","source":"Backfill Film","date":null,"character":null,"author":null,"type":"movie","genres":[],"translations":{}}],"sources":[]}
            """);
        SeedBatch batch = new(
            [new SeedFile(quoteFile, null, Policy: new ManifestPolicy(DuplicateResolutionPolicy.Review))],
            ManifestPolicy.HardcodedDefault, "blocked-backfill-test");

        QuotinatorDatabaseInitializer db = CreateInitializer([batch]);
        await db.InitialiseAsync();
        await MarkSourceCompleteAsync("Backfill Film");

        // A second quote for the same title, now carrying a date, is what puts ResolveSourceAsync on
        // the backfill path: against a row a curator has confirmed complete, so it must be Blocked.
        //
        // The dated quote must come FIRST. #374 settles each Source variant once per pass
        // (`stagedVariantIds`), so whichever quote reaches the title first is the one whose date
        // claim is evaluated; with the undated quote leading, the variant is already settled and the
        // dated one is skipped entirely, which is what the first draft of this fixture did, staging
        // an Unchanged Source and nothing else.
        File.WriteAllText(quoteFile,
            """
            {"quotes":[
                {"id":"37655555-5555-4555-8555-555555555555","quote":"A dated line.","originalLanguage":"en","source":"Backfill Film","date":"1995","character":null,"author":null,"type":"movie","genres":[],"translations":{}},
                {"id":"37644444-4444-4444-8444-444444444444","quote":"An undated line.","originalLanguage":"en","source":"Backfill Film","date":null,"character":null,"author":null,"type":"movie","genres":[],"translations":{}}
            ],"sources":[]}
            """);

        await db.ReseedAsync();
        int first = await UnresolvedActionCountAsync(ImportActionEntityTypes.Source);

        await db.ReseedAsync();
        int second = await UnresolvedActionCountAsync(ImportActionEntityTypes.Source);

        await db.ReseedAsync();
        int third = await UnresolvedActionCountAsync(ImportActionEntityTypes.Source);

        Assert.IsGreaterThan(0, first, "A dated quote against a Complete date-less Source must be Blocked for review");
        Assert.AreEqual(first, second, $"Reseeding unchanged content must not duplicate the still-unresolved Blocked action: grew {first} → {second}");
        Assert.AreEqual(first, third, $"A further reseed must not accumulate anything more: {first} → {second} → {third}");
    }

    /// <summary>#376: sets the state no import file can produce: see the Blocked backfill test's own remark.</summary>
    private async Task MarkSourceCompleteAsync(string title)
    {
        using SqliteConnection connection = new($"Data Source={_dbPath}");
        await connection.OpenAsync(TestContext.CancellationToken);
        int updated = await connection.ExecuteAsync(
            "UPDATE Quotinator_Source SET CompletenessStatus = 'Complete' WHERE Title = @title;", new { title });
        Assert.AreEqual(1, updated, $"The cold start must have created exactly one '{title}' Source, or this fixture proves nothing");
    }

    /// <summary>#376: Series diffs <c>name</c> and <c>universeId</c>; the natural key is the name, so the Universe link is what a natural-key fixture can make differ.</summary>
    [TestMethod]
    public async Task Reseed_Repeatedly_WithASeriesModifyConflict_PendingCountNeverGrows()
    {
        QuotinatorDatabaseInitializer db = TwoFileConflictInitializer("series-conflict",
            """
            {"quotes":[],"universe":[{"name":"Universe A"},{"name":"Universe B"}],"series":[{"name":"Fixture Series","universeName":"Universe A"}]}
            """,
            """
            {"quotes":[],"series":[{"name":"Fixture Series","universeName":"Universe B"}]}
            """);

        await AssertUnresolvedNeverGrowsAsync(db, ImportActionEntityTypes.Series);
    }

    /// <summary>
    /// #376: Universe diffs only <c>name</c>, which is also its natural key, so its conflict is
    /// reachable through the explicit-id branch alone, where the id matches and the name differs.
    /// </summary>
    [TestMethod]
    public async Task Reseed_Repeatedly_WithAUniverseModifyConflict_PendingCountNeverGrows()
    {
        QuotinatorDatabaseInitializer db = TwoFileConflictInitializer("universe-conflict",
            """
            {"quotes":[],"universe":[{"id":"37666666-6666-4666-8666-666666666666","name":"Universe One"}]}
            """,
            """
            {"quotes":[],"universe":[{"id":"37666666-6666-4666-8666-666666666666","name":"Universe Two"}]}
            """);

        await AssertUnresolvedNeverGrowsAsync(db, ImportActionEntityTypes.Universe);
    }

    /// <summary>#376: Season's natural key is (SeriesId, Number), leaving <c>title</c> free to differ.</summary>
    [TestMethod]
    public async Task Reseed_Repeatedly_WithASeasonModifyConflict_PendingCountNeverGrows()
    {
        QuotinatorDatabaseInitializer db = TwoFileConflictInitializer("season-conflict",
            """
            {"quotes":[],"series":[{"name":"Season Series"}],"seasons":[{"number":1,"seriesName":"Season Series","title":"First Title"}]}
            """,
            """
            {"quotes":[],"seasons":[{"number":1,"seriesName":"Season Series","title":"Second Title"}]}
            """);

        await AssertUnresolvedNeverGrowsAsync(db, ImportActionEntityTypes.Season);
    }

    /// <summary>
    /// #376: Person diffs <c>name</c>, <c>dateOfBirth</c> and <c>dateOfDeath</c>.
    /// <c>PersonEntryDto.Id</c> is <c>required</c>, so a <c>people[]</c> entry must state one, and an
    /// entry omitting it does not merely skip that entry, it throws inside
    /// <c>SourceQuoteFileReader</c> and discards the entire file silently, which is how the first
    /// draft of this fixture produced zero actions and zero rows.
    /// </summary>
    [TestMethod]
    public async Task Reseed_Repeatedly_WithAPersonModifyConflict_PendingCountNeverGrows()
    {
        QuotinatorDatabaseInitializer db = TwoFileConflictInitializer("person-conflict",
            """
            {"quotes":[],"people":[{"id":"376eeeee-eeee-4eee-8eee-eeeeeeeeeeee","name":"Fixture Person","dateOfBirth":"1815"}]}
            """,
            """
            {"quotes":[],"people":[{"id":"376eeeee-eeee-4eee-8eee-eeeeeeeeeeee","name":"Fixture Person","dateOfBirth":"1816"}]}
            """);

        await AssertUnresolvedNeverGrowsAsync(db, ImportActionEntityTypes.Person);
    }

    /// <summary>
    /// #376: Character is matched by explicit id only (no natural-key fallback) and diffs only
    /// <c>name</c> (ADR 013 Decision 9 makes SourceType immutable). Both files restate the Source so
    /// the Character's own link resolves on each pass.
    /// </summary>
    [TestMethod]
    public async Task Reseed_Repeatedly_WithACharacterModifyConflict_PendingCountNeverGrows()
    {
        QuotinatorDatabaseInitializer db = TwoFileConflictInitializer("character-conflict",
            """
            {"quotes":[],"sources":[{"title":"Character Film","type":"movie"}],"characters":[{"id":"37677777-7777-4777-8777-777777777777","name":"Alpha","sourceTitle":"Character Film","sourceType":"movie"}]}
            """,
            """
            {"quotes":[],"sources":[{"title":"Character Film","type":"movie"}],"characters":[{"id":"37677777-7777-4777-8777-777777777777","name":"Beta","sourceTitle":"Character Film","sourceType":"movie"}]}
            """);

        await AssertUnresolvedNeverGrowsAsync(db, ImportActionEntityTypes.Character);
    }

    /// <summary>
    /// #376: the three id-keyed tail entities in one fixture, since one file reaches all three and
    /// each is asserted on its own count. Note that <c>ImportActionPlanner</c>'s own #68 comment still
    /// claims these are "Add-only … no Modify/merge semantics": that is stale, and this test is what
    /// pins the Modify branches they actually have.
    /// </summary>
    [TestMethod]
    public async Task Reseed_Repeatedly_WithAConversationModifyConflict_PendingCountNeverGrows()
    {
        QuotinatorDatabaseInitializer db = TwoFileConflictInitializer("conversation-conflict",
            """
            {"quotes":[],
             "stageDirections":[{"id":"37688888-8888-4888-8888-888888888888","text":"First direction"}],
             "soundCues":[{"id":"37699999-9999-4999-8999-999999999999","text":"First cue"}],
             "conversations":[{"id":"376aaaaa-aaaa-4aaa-8aaa-aaaaaaaaaaaa","description":"First description","lines":[]}]}
            """,
            """
            {"quotes":[],
             "stageDirections":[{"id":"37688888-8888-4888-8888-888888888888","text":"Second direction"}],
             "soundCues":[{"id":"37699999-9999-4999-8999-999999999999","text":"Second cue"}],
             "conversations":[{"id":"376aaaaa-aaaa-4aaa-8aaa-aaaaaaaaaaaa","description":"Second description","lines":[]}]}
            """);

        await AssertUnresolvedNeverGrowsAsync(db,
            ImportActionEntityTypes.StageDirection, ImportActionEntityTypes.SoundCue, ImportActionEntityTypes.Conversation);
    }

    /// <summary>
    /// #376, control: the guard must suppress only conflicts already reported, never a new one. Without
    /// this, a "fix" that stopped staging unresolved actions altogether would pass every accumulation
    /// test above. Green before the fix and after.
    /// </summary>
    [TestMethod]
    public async Task Reseed_WithANewSourceConflict_StillStagesIt()
    {
        string quoteFile  = Path.Combine(_tempDir.Path, "new-conflict-1.json");
        string sourceFile = Path.Combine(_tempDir.Path, "new-conflict-2.json");
        File.WriteAllText(quoteFile,
            """
            {"quotes":[
                {"id":"376bbbbb-bbbb-4bbb-8bbb-bbbbbbbbbbbb","quote":"First line.","originalLanguage":"en","source":"First Film","date":null,"character":null,"author":null,"type":"movie","genres":[],"translations":{}},
                {"id":"376ccccc-cccc-4ccc-8ccc-cccccccccccc","quote":"Second line.","originalLanguage":"en","source":"Second Film","date":null,"character":null,"author":null,"type":"movie","genres":[],"translations":{}}
            ],"sources":[]}
            """);
        File.WriteAllText(sourceFile,
            """
            {"quotes":[],"sources":[{"title":"First Film","type":"movie","date":"1991"}]}
            """);

        SeedBatch batch = new(
            [new SeedFile(quoteFile,  null, Policy: new ManifestPolicy(DuplicateResolutionPolicy.Review)),
             new SeedFile(sourceFile, null, Policy: new ManifestPolicy(DuplicateResolutionPolicy.Review))],
            ManifestPolicy.HardcodedDefault, "new-conflict-test");

        QuotinatorDatabaseInitializer db = CreateInitializer([batch]);
        await db.InitialiseAsync();
        int cold = await DistinctUnresolvedEntityCountAsync(ImportActionEntityTypes.Source);

        // A second, previously undeclared title now disagrees too. The first conflict is already
        // known; this one is not, and must still be reported.
        File.WriteAllText(sourceFile,
            """
            {"quotes":[],"sources":[{"title":"First Film","type":"movie","date":"1991"},{"title":"Second Film","type":"movie","date":"1992"}]}
            """);
        await db.ReseedAsync();

        Assert.AreEqual(1, cold, "Only the first title disagrees on cold start");
        Assert.AreEqual(2, await DistinctUnresolvedEntityCountAsync(ImportActionEntityTypes.Source),
            "The newly-disagreeing title must be reported: a guard that suppressed it would be hiding a conflict, not preventing a duplicate");
    }

    /// <summary>
    /// #376: how many <em>distinct entities</em> of one type carry an unresolved action, as opposed to
    /// how many rows do. This is what the "a new conflict is still staged" control has to ask: the row
    /// count is 3 before the fix (the known conflict duplicated, plus the new one) and 2 after, so an
    /// assertion on rows cannot be green on both sides and would be measuring the accumulation rather
    /// than the control's own question.
    /// </summary>
    private async Task<int> DistinctUnresolvedEntityCountAsync(string entityType)
    {
        using SqliteConnection connection = new($"Data Source={_dbPath}");
        await connection.OpenAsync(TestContext.CancellationToken);
        return await connection.ExecuteScalarAsync<int>(
            "SELECT COUNT(DISTINCT EntityId) FROM Import_Action WHERE EntityType = @entityType AND Status IN ('Pending', 'Blocked', 'Stale');",
            new { entityType });
    }

    /// <summary>
    /// #376, control for the placement decision: a conflict that becomes resolvable between reseeds
    /// must be staged and applied, not passed over as already-reported.
    /// <para>
    /// This is what makes the check's placement observable. Run at the top of a branch (where #374's
    /// Quote check sat), it fires before any rule is consulted, so the row is skipped and its stored
    /// values are never corrected however good the rule is. Run at the point of staging, it fires only
    /// when the action about to be staged is itself unresolved, so a resolvable one goes through.
    /// </para>
    /// </summary>
    /// <remarks>
    /// <b>This asserts the stored row, not the unresolved count, and the first draft got that wrong.</b>
    /// It asserted the count drops to zero once a rule covers the conflict, which no mechanism provides:
    /// <c>ImportActionResolutionCoordinator</c> never re-decides an already-staged <c>Pending</c> row:
    /// only a decision through the decide endpoint changes one. The original action stays exactly where
    /// it is; what changes is that the reseed now stages a <em>new</em>, Decided action and applies it.
    /// A <c>Replace</c> rule makes that observable, because the stored value moves to the rule's answer.
    /// </remarks>
    [TestMethod]
    public async Task Reseed_AfterARuleResolvesAKnownConflict_AppliesItInsteadOfSkipping()
    {
        string quoteFile  = Path.Combine(_tempDir.Path, "becomes-resolvable-1.json");
        string sourceFile = Path.Combine(_tempDir.Path, "becomes-resolvable-2.json");
        string ruleFile   = Path.Combine(_tempDir.Path, "becomes-resolvable-2-rules.json");
        File.WriteAllText(quoteFile,
            """
            {"quotes":[{"id":"376fffff-ffff-4fff-8fff-ffffffffffff","quote":"A line.","originalLanguage":"en","source":"Resolvable Film","date":null,"character":null,"author":null,"type":"movie","genres":[],"translations":{}}],"sources":[]}
            """);
        File.WriteAllText(sourceFile,
            """
            {"quotes":[],"sources":[{"title":"Resolvable Film","type":"movie","date":"1999"}]}
            """);
        // Empty at cold start: the conflict must be genuinely unresolvable first, or there is nothing
        // for the later rule to release.
        File.WriteAllText(ruleFile, """{"rules":[]}""");

        SeedBatch batch = new(
            [new SeedFile(quoteFile,  null, Policy: new ManifestPolicy(DuplicateResolutionPolicy.Review)),
             new SeedFile(sourceFile, null, Policy: new ManifestPolicy(DuplicateResolutionPolicy.Review), RuleFilePath: ruleFile)],
            ManifestPolicy.HardcodedDefault, "becomes-resolvable-test");

        QuotinatorDatabaseInitializer db = CreateInitializer([batch]);
        await db.InitialiseAsync();

        Assert.AreEqual(1, await UnresolvedActionCountAsync(ImportActionEntityTypes.Source),
            "The declared date disagrees with the stored one and no rule covers it, so it is staged for review");
        Assert.IsNull(await SourceDateAsync("Resolvable Film"),
            "…and nothing is written, which is what leaves the same disagreement for the next reseed to find");

        string sourceId = await SourceIdAsync("Resolvable Film");
        File.WriteAllText(ruleFile,
            $$"""
            {"rules":[{
                "entityId":"{{sourceId}}",
                "existingRecord":{"date":null},
                "incomingRecord":{"date":"1999"},
                "fields":[{"field":"date","resolution":"replace","recordedIncomingValue":"1999"}]
            }]}
            """);
        await db.ReseedAsync();

        Assert.AreEqual("1999", await SourceDateAsync("Resolvable Film"),
            "A rule now covers the conflict, so the reseed must resolve and apply it: a check placed before rule resolution would leave the stored value uncorrected forever");
    }

    /// <summary>
    /// #376: suppressing the duplicate must not make the record disappear. `Incoming` is derived from
    /// the staged actions themselves, so a pass that stages nothing for an already-known conflict drops
    /// it from the file's own report, and a shrinking total is indistinguishable from content the file
    /// stopped mentioning. This is why the suppression stages an `AlreadyReported` row instead.
    /// </summary>
    [TestMethod]
    public async Task Reseed_AnAlreadyReportedConflict_IsCountedInTheConfirmationRatherThanVanishing()
    {
        QuotinatorDatabaseInitializer db = TwoFileConflictInitializer("already-reported-counted",
            """
            {"quotes":[{"id":"37700000-0000-4000-8000-000000000000","quote":"A line.","originalLanguage":"en","source":"Counted Film","date":null,"character":null,"author":null,"type":"movie","genres":[],"translations":{}}],"sources":[]}
            """,
            """
            {"quotes":[],"sources":[{"title":"Counted Film","type":"movie","date":"1999"}]}
            """);

        await db.InitialiseAsync();
        int coldIncoming = SourceCountsFrom(await NotificationsAsync()).Sum(c => c.Incoming);

        await db.ReseedAsync();
        // Every confirmation ever written, minus what cold start contributed: i.e. what the reseed
        // itself reported.
        List<ReseedEntityCountDto> all = [.. SourceCountsFrom(await NotificationsAsync())];
        int reseedIncoming = all.Sum(c => c.Incoming) - coldIncoming;

        Assert.AreEqual(1, all.Sum(c => c.AlreadyReported),
            "The already-known conflict must be reported in its own bucket, not silently omitted");
        // Never fewer, rather than exactly equal: the two counts are legitimately different here.
        // At cold start the declaring file staged a Pending and so raised a review alert instead of a
        // clean confirmation, contributing nothing to this total; on the reseed it stages an
        // AlreadyReported row, which is clean, so it now reports a confirmation of its own. Measured
        // 1 → 2. What must never happen is the opposite: a suppressed row staging nothing at all and
        // dropping out of Incoming, since a shrinking total reads as content the file stopped
        // mentioning.
        Assert.IsGreaterThanOrEqualTo(coldIncoming, reseedIncoming,
            $"The reseed must not report fewer incoming Source rows than the cold start ({coldIncoming})");
        foreach (ReseedEntityCountDto counts in all)
            Assert.AreEqual(counts.Incoming,
                counts.Added + counts.Modified + counts.Unchanged + counts.ResolvedToExisting + counts.AlreadyReported + counts.Skipped
                + counts.Blocked + counts.Pending + counts.Stale + counts.Discarded,
                "The breakdown must add up with the new bucket in it: a term missing here is exactly how a row goes uncounted");
    }

    /// <summary>
    /// #376: the `AlreadyReported` row is terminal and writes nothing. It is staged `Applied`, and
    /// `ImportActionResolutionCoordinator.TryApplyBatchAsync` applies only `Decided` rows, so nothing
    /// re-stamps `DateModified`, re-attributes `ImportBatchId`, or writes an `Audit_Change` row claiming
    /// a modification that did not happen. ADR 014 forbids ever purging a change entry, so a false one
    /// here would be permanent.
    /// </summary>
    [TestMethod]
    public async Task Reseed_AnAlreadyReportedConflict_IsAppliedTerminalAndWritesNoChangeEntry()
    {
        string quoteFile  = Path.Combine(_tempDir.Path, "already-reported-inert-1.json");
        string sourceFile = Path.Combine(_tempDir.Path, "already-reported-inert-2.json");
        File.WriteAllText(quoteFile,
            """
            {"quotes":[{"id":"37711111-1111-4111-8111-111111111111","quote":"A line.","originalLanguage":"en","source":"Inert Film","date":null,"character":null,"author":null,"type":"movie","genres":[],"translations":{}}],"sources":[]}
            """);
        File.WriteAllText(sourceFile,
            """
            {"quotes":[],"sources":[{"title":"Inert Film","type":"movie","date":"1999"}]}
            """);

        SeedBatch batch = new(
            [new SeedFile(quoteFile,  null, Policy: new ManifestPolicy(DuplicateResolutionPolicy.Review)),
             new SeedFile(sourceFile, null, Policy: new ManifestPolicy(DuplicateResolutionPolicy.Review))],
            ManifestPolicy.HardcodedDefault, "already-reported-inert-test");

        QuotinatorDatabaseInitializer db = CreateInitializer([batch], changeWriter: new ChangeWriter(new SqliteConnectionFactory(_dbPath)));
        await db.InitialiseAsync();
        string sourceId = await SourceIdAsync("Inert Film");
        int changesAfterCold = await ModifiedChangeEntryCountAsync(sourceId);

        await db.ReseedAsync();

        using SqliteConnection connection = new($"Data Source={_dbPath}");
        await connection.OpenAsync(TestContext.CancellationToken);
        IEnumerable<(string ActionType, string Status)> staged =
            await connection.QueryAsync<(string ActionType, string Status)>(
                "SELECT ActionType, Status FROM Import_Action WHERE EntityType = 'Source' AND ActionType = 'AlreadyReported';");

        Assert.ContainsSingle(staged, "The reseed must stage exactly one already-reported row for the known conflict");
        Assert.AreEqual(ImportActionStatus.Applied.ToString(), staged.Single().Status,
            "Staged Applied, so the coordinator (which applies only Decided rows) never touches it again");
        Assert.AreEqual(changesAfterCold, await ModifiedChangeEntryCountAsync(sourceId),
            "Nothing was written, so the change log must not claim a modification: ADR 014 means a false entry here can never be purged");
        Assert.IsNull(await SourceDateAsync("Inert Film"),
            "…and the stored row is genuinely untouched, which is what makes the action inert rather than merely quiet");
    }

    /// <summary>
    /// #376: the accumulation had a second face nobody was watching: the notification layer. Before
    /// this fix, a reseed re-staged the already-known conflict, which raised a *fresh*
    /// <c>ImportReviewPending</c> alert with its own batch id every single time. Measured against the
    /// pre-fix build: one alert at cold start, two after the first reseed, three after the second, for
    /// one unresolved conflict nobody had touched.
    /// <para>
    /// Suppressing the duplicate action removes the alert's own cause, so the count stays at one. The
    /// original alert deliberately stays standing: the decision it points at is still outstanding:
    /// and this test asserts that too: an alert that vanished would be worse than one that duplicated.
    /// </para>
    /// </summary>
    [TestMethod]
    public async Task Reseed_Repeatedly_WithAnAlreadyReportedConflict_RaisesNoFurtherReviewAlert()
    {
        QuotinatorDatabaseInitializer db = TwoFileConflictInitializer("alert-never-grows",
            """
            {"quotes":[{"id":"37799999-9999-4999-8999-999999999999","quote":"A line.","originalLanguage":"en","source":"Alert Film","date":null,"character":null,"author":null,"type":"movie","genres":[],"translations":{}}],"sources":[]}
            """,
            """
            {"quotes":[],"sources":[{"title":"Alert Film","type":"movie","date":"1999"}]}
            """);

        await db.InitialiseAsync();
        int cold = ReviewAlertCount(await NotificationsAsync());

        await db.ReseedAsync();
        int first = ReviewAlertCount(await NotificationsAsync());

        await db.ReseedAsync();
        int second = ReviewAlertCount(await NotificationsAsync());

        Assert.AreEqual(1, cold, "The declared date disagrees with the stored one, so exactly one alert is raised");
        Assert.AreEqual(cold, first, $"Reseeding unchanged content must not raise a second alert for a conflict already on the review queue: grew {cold} → {first}");
        Assert.AreEqual(cold, second, $"A further reseed must not raise another: {cold} → {first} → {second}");
    }

    /// <summary>
    /// #376, the negative half of the test above. Without it, a change that stopped raising review
    /// alerts altogether would pass that one perfectly while hiding every conflict from the operator:
    /// a far worse outcome than the duplication it was meant to stop. A conflict this reseed is seeing
    /// for the first time must still reach the review queue.
    /// </summary>
    [TestMethod]
    public async Task Reseed_WithANewConflict_StillRaisesAReviewAlert()
    {
        string quoteFile  = Path.Combine(_tempDir.Path, "alert-new-1.json");
        string sourceFile = Path.Combine(_tempDir.Path, "alert-new-2.json");
        File.WriteAllText(quoteFile,
            """
            {"quotes":[
                {"id":"377aaaaa-aaaa-4aaa-8aaa-aaaaaaaaaaaa","quote":"First line.","originalLanguage":"en","source":"Alert First Film","date":null,"character":null,"author":null,"type":"movie","genres":[],"translations":{}},
                {"id":"377bbbbb-bbbb-4bbb-8bbb-bbbbbbbbbbbb","quote":"Second line.","originalLanguage":"en","source":"Alert Second Film","date":null,"character":null,"author":null,"type":"movie","genres":[],"translations":{}}
            ],"sources":[]}
            """);
        File.WriteAllText(sourceFile,
            """
            {"quotes":[],"sources":[{"title":"Alert First Film","type":"movie","date":"1991"}]}
            """);

        SeedBatch batch = new(
            [new SeedFile(quoteFile,  null, Policy: new ManifestPolicy(DuplicateResolutionPolicy.Review)),
             new SeedFile(sourceFile, null, Policy: new ManifestPolicy(DuplicateResolutionPolicy.Review))],
            ManifestPolicy.HardcodedDefault, "alert-new-test");

        QuotinatorDatabaseInitializer db = CreateInitializer([batch]);
        await db.InitialiseAsync();
        int cold = ReviewAlertCount(await NotificationsAsync());

        // A second, previously undeclared title now disagrees too: new information, not a repeat.
        File.WriteAllText(sourceFile,
            """
            {"quotes":[],"sources":[{"title":"Alert First Film","type":"movie","date":"1991"},{"title":"Alert Second Film","type":"movie","date":"1992"}]}
            """);
        await db.ReseedAsync();

        Assert.AreEqual(1, cold, "Only the first title disagrees on cold start");
        Assert.AreEqual(2, ReviewAlertCount(await NotificationsAsync()),
            "The newly-disagreeing title must raise its own alert: a suppression that swallowed it would be hiding a conflict, not preventing a duplicate");
    }

    /// <summary>
    /// #376, the negative half of <see cref="Reseed_AnAlreadyReportedConflict_IsCountedInTheConfirmationRatherThanVanishing"/>.
    /// That test asserts a file whose conflict is already known reports a clean confirmation carrying
    /// the already-reported count. This one asserts the word "clean" still means something: a file
    /// whose conflict is genuinely outstanding (the cold start, where it is first detected) reports
    /// no confirmation at all, only the review alert.
    /// </summary>
    [TestMethod]
    public async Task ColdStart_AFileWhoseConflictIsGenuinelyPending_ReportsNoCleanConfirmation()
    {
        QuotinatorDatabaseInitializer db = TwoFileConflictInitializer("no-clean-confirmation",
            """
            {"quotes":[{"id":"377ccccc-cccc-4ccc-8ccc-cccccccccccc","quote":"A line.","originalLanguage":"en","source":"Pending Film","date":null,"character":null,"author":null,"type":"movie","genres":[],"translations":{}}],"sources":[]}
            """,
            """
            {"quotes":[],"sources":[{"title":"Pending Film","type":"movie","date":"1999"}]}
            """);

        await db.InitialiseAsync();
        IReadOnlyList<NotificationEntity> notifications = await NotificationsAsync();

        const string declaringFile = "no-clean-confirmation-2.json";
        List<string> alertedFiles =
            [.. notifications.Where(n => n.MetadataKind.Parsed == NotificationMetadataKind.ImportReviewPending)
                .Select(n => ((ImportReviewPendingMetadataDto)NotificationMetadataKinds.TryDeserialize(n.MetadataKind.Parsed, n.Metadata)!).FileName)];
        List<string> confirmedFiles =
            [.. notifications.Where(n => n.MetadataKind.Parsed == NotificationMetadataKind.ReseedFileApplied)
                .Select(n => ((ReseedFileAppliedMetadataDto)NotificationMetadataKinds.TryDeserialize(n.MetadataKind.Parsed, n.Metadata)!).FileName)];

        Assert.Contains(declaringFile, alertedFiles,
            "The file carrying the disagreement must raise a review alert on the pass that first detects it");
        Assert.DoesNotContain(declaringFile, confirmedFiles,
            "…and must not also report itself reseeded cleanly on that same pass: a confirmation alongside an outstanding first detection is what would make 'clean' meaningless");
    }

    /// <summary>#376: only the Source rows of every reseed confirmation written so far.</summary>
    private static IEnumerable<ReseedEntityCountDto> SourceCountsFrom(IReadOnlyList<NotificationEntity> notifications)
        => AllConfirmationCounts(notifications).Where(c => c.EntityType == ImportActionEntityTypes.Source);

    /// <summary>#376: the stored Source date: what "the resolution was actually applied" looks like from outside.</summary>
    private async Task<string?> SourceDateAsync(string title)
    {
        using SqliteConnection connection = new($"Data Source={_dbPath}");
        await connection.OpenAsync(TestContext.CancellationToken);
        return await connection.ExecuteScalarAsync<string?>(
            "SELECT Date FROM Quotinator_Source WHERE Title = @title;", new { title });
    }

    /// <summary>#376: a conflict rule is keyed by the entity's own id, which is only knowable once the row exists.</summary>
    private async Task<string> SourceIdAsync(string title)
    {
        using SqliteConnection connection = new($"Data Source={_dbPath}");
        await connection.OpenAsync(TestContext.CancellationToken);
        string? id = await connection.ExecuteScalarAsync<string?>(
            "SELECT Id FROM Quotinator_Source WHERE Title = @title;", new { title });
        Assert.IsNotNull(id, $"The cold start must have created the '{title}' Source, or this fixture proves nothing");
        return id;
    }

    /// <summary>
    /// #378: a "Keep" resolution on a Quote's own <c>date</c> field must control which Source variant
    /// the quote actually links to, not just its reported/serialized field. Found live while verifying
    /// #374's own conflict-rule mechanism against the real bundled corpus (Auntie Mame's pre-existing
    /// <c>Keep</c> rule): <c>date</c> is not a genuine <c>Quotinator_Quote</c> column (it is read back
    /// via a join to whichever <c>Quotinator_Source</c> row the quote's <c>SourceId</c> points at), and
    /// <c>ImportActionPlanner.ResolveSourceAsync</c> resolves/creates a distinct Source variant per *raw*
    /// incoming date, independently of what the field-merge later decides. Fixed by
    /// <c>ReresolveSourceIdForDecidedDate</c>: re-picking the Source variant against the field-merge's
    /// own decided date before staging <c>MergedFields</c>, rather than leaving whichever variant the
    /// last-processed in-file occurrence's own raw date happened to resolve.
    /// </summary>
    [TestMethod]
    public async Task Seed_WithADuplicateQuoteKeepRule_QuoteLinksToTheKeptDateNotTheLastOccurrences()
    {
        string keepFile = Path.Combine(_tempDir.Path, "keep-rule-source-link.json");
        File.WriteAllText(keepFile,
            """
            {"quotes":[
                {"id":"e6511111-1111-4111-8111-111111111111","quote":"Life is a banquet, and most poor suckers are starving to death!","originalLanguage":"en","source":"Auntie Mame Test Fixture","date":"1958","character":null,"author":null,"type":"movie","genres":[],"translations":{}},
                {"id":"e6511111-1111-4111-8111-111111111111","quote":"Life is a banquet, and most poor suckers are starving to death!","originalLanguage":"en","source":"Auntie Mame Test Fixture","date":"2005","character":null,"author":null,"type":"movie","genres":[],"translations":{}}
            ],"sources":[]}
            """);
        string ruleFile = Path.Combine(_tempDir.Path, "keep-rule-source-link-rules.json");
        File.WriteAllText(ruleFile,
            """
            {"rules":[{
                "entityId":"e6511111-1111-4111-8111-111111111111",
                "existingRecord":{"date":"1958"},
                "incomingRecord":{"date":"2005"},
                "fields":[{"field":"date","resolution":"keep","recordedIncomingValue":"2005"}]
            }]}
            """);
        SeedBatch batch = new(
            [new SeedFile(keepFile, null, Policy: new ManifestPolicy(DuplicateResolutionPolicy.Review), RuleFilePath: ruleFile)],
            ManifestPolicy.HardcodedDefault, "keep-rule-source-link-test");

        QuotinatorDatabaseInitializer db = CreateInitializer([batch]);
        await db.InitialiseAsync();

        string? linkedSourceDate = await QuoteLinkedSourceDateAsync("e6511111-1111-4111-8111-111111111111");

        Assert.AreEqual("1958", linkedSourceDate,
            "A 'Keep' resolution on a Quote's date field must control which Source variant the quote " +
            "links to, not just the reported/serialized field: otherwise the resolution has no real " +
            "effect and a later reseed compares against the wrong stored value forever.");
    }

    private async Task<string?> QuoteLinkedSourceDateAsync(string quoteId)
    {
        using SqliteConnection connection = new($"Data Source={_dbPath}");
        await connection.OpenAsync(TestContext.CancellationToken);
        return await connection.ExecuteScalarAsync<string?>(
            "SELECT s.Date FROM Quotinator_Quote q JOIN Quotinator_Source s ON s.Id = q.SourceId WHERE q.Id = @id;",
            new { id = quoteId });
    }

    /// <summary>
    /// #378 (found live against the real bundled corpus, 2026-09-08, while verifying the fix above): a
    /// `Keep`/`Replace` rule that matches a field while nothing exists yet must not be silently applied:
    /// `Keep` would resolve the field to null, which is well-defined per `FieldMergeResolver` but can just
    /// as easily be a role-reversed or vestigial rule authored against a snapshot that no longer applies
    /// (developer: "we should flag that as a possible issue as it may be an accident"). Four real
    /// `nikhilnamal17-conflict-rules.json` `quoteText` "Keep" rules turned out to be exactly this: their
    /// own recorded `existingRecord`/`incomingRecord` were already byte-identical, so the rule never did
    /// anything at all and was deleted as vestigial cruft, not fixed. This test proves the general case:
    /// such a rule now holds the Add for review (`Pending`) instead of either corrupting the field or
    /// silently ignoring the rule.
    /// </summary>
    [TestMethod]
    public async Task Seed_WithAKeepRuleMatchingABrandNewQuote_StagesPendingForReviewRatherThanApplyingOrIgnoring()
    {
        string keepFile = Path.Combine(_tempDir.Path, "keep-rule-against-nothing.json");
        File.WriteAllText(keepFile,
            """
            {"quotes":[
                {"id":"e6611111-1111-4111-8111-111111111111","quote":"A line worth keeping exactly as it already is.","originalLanguage":"en","source":"Keep Rule Test Fixture","date":"2020","character":null,"author":null,"type":"movie","genres":[],"translations":{}},
                {"id":"e6611111-1111-4111-8111-111111111111","quote":"A line worth keeping exactly as it already is.","originalLanguage":"en","source":"Keep Rule Test Fixture","date":"2020","character":null,"author":null,"type":"movie","genres":[],"translations":{}}
            ],"sources":[]}
            """);
        string ruleFile = Path.Combine(_tempDir.Path, "keep-rule-against-nothing-rules.json");
        File.WriteAllText(ruleFile,
            """
            {"rules":[{
                "entityId":"e6611111-1111-4111-8111-111111111111",
                "existingRecord":{"quoteText":"A line worth keeping exactly as it already is."},
                "incomingRecord":{"quoteText":"A line worth keeping exactly as it already is."},
                "fields":[{"field":"quoteText","resolution":"keep","recordedIncomingValue":"A line worth keeping exactly as it already is."}]
            }]}
            """);
        SeedBatch batch = new(
            [new SeedFile(keepFile, null, Policy: new ManifestPolicy(DuplicateResolutionPolicy.Review), RuleFilePath: ruleFile)],
            ManifestPolicy.HardcodedDefault, "keep-rule-against-nothing-test");

        QuotinatorDatabaseInitializer db = CreateInitializer([batch]);
        await db.InitialiseAsync();

        List<ImportActionEntity> actions = [.. (await new ImportActionReader(new SqliteConnectionFactory(_dbPath)).GetPagedAsync(null, null, null, 1, 0)).Items
            .Where(a => a.EntityId.Equals("e6611111-1111-4111-8111-111111111111", StringComparison.OrdinalIgnoreCase) && a.EntityType == "Quote")];

        Assert.HasCount(1, actions,
            "Exactly one action for this id, not two, even though both in-file occurrences independently see nothing existing yet");
        Assert.AreEqual(ImportActionStatus.Pending, actions[0].Status.Parsed,
            "A Keep rule matching against nothing must hold the Add for review, not silently apply it or silently ignore it");

        using SqliteConnection conn = new($"Data Source={_dbPath}");
        await conn.OpenAsync(TestContext.CancellationToken);
        int quoteRowCount = await conn.QuerySingleAsync<int>(
            "SELECT COUNT(*) FROM Quotinator_Quote WHERE Id = @id;", new { id = "e6611111-1111-4111-8111-111111111111" });
        Assert.AreEqual(0, quoteRowCount, "Nothing is written until a curator resolves the Pending review");
    }

    /// <summary>
    /// Every active alert describes a review that can actually be performed.
    /// <para>
    /// **Reversed by #372, and the original mechanism is worth stating.** This asserted exactly one
    /// active alert after four runs, because each reseed truncated `Import_Batch` and dismissed the
    /// alerts naming the batches it had just removed. A reseed removes nothing now, so every batch
    /// survives and each run's alert stays live: four runs, four alerts, each naming a real batch with
    /// real pending actions. Nothing is stale and nothing is false; there are simply four attempts on
    /// record.
    /// </para>
    /// <para>
    /// **This fixture is an exceptional state, not a steady one** (developer, 2026-09-02): "the only
    /// reason that initial reseed will have pending conflicts is if the source content itself has
    /// changed and caused additional conflicts we have not resolved." The bundled manifest wires a rule
    /// file per source precisely so a reseed applies cleanly; this batch deliberately has none. An
    /// operator seeing these alerts is meant to resolve them or extend the rules, not to keep
    /// reseeding.
    /// </para>
    /// </summary>
    [TestMethod]
    public async Task Reseed_Repeatedly_LeavesEveryActiveAlertPointingAtALiveBatch()
    {
        QuotinatorDatabaseInitializer db = CreateInitializer([NikhilNamal17AwaitingReviewBatch()]);
        await db.InitialiseAsync();
        await db.ReseedAsync();
        await db.ReseedAsync();
        await db.ReseedAsync();

        List<NotificationEntity> active = [.. (await NotificationsAsync())
            .Where(n => n.MetadataKind.Parsed == NotificationMetadataKind.ImportReviewPending && !n.IsDismissed)];

        Assert.IsNotEmpty(active, "An unresolvable file must still say it needs review.");

        IReadOnlyList<string> liveBatchIds = await LiveBatchIdsAsync();
        foreach (NotificationEntity alert in active)
        {
            Assert.Contains(FirstReviewAlertPayloadOf(alert).BatchId, liveBatchIds, StringComparer.OrdinalIgnoreCase,
                "Every active alert must name a batch that still exists: an alert for a vanished batch "
                + "asks for a review nobody can perform.");
        }
    }

    /// <summary>
    /// #372: every `Quotinator_`-prefixed table with its live row count, read from the schema rather
    /// than a list. A hand-maintained list is exactly what let `Series`, `Universe` and
    /// `CharacterSource` fall out of the reseed's own delete set unnoticed: a test asserting
    /// preservation must not repeat the mistake it exists to catch.
    /// </summary>
    private async Task<Dictionary<string, int>> DomainRowCountsAsync()
    {
        using SqliteConnection connection = new($"Data Source={_dbPath}");
        await connection.OpenAsync(TestContext.CancellationToken);

        List<string> tables = [.. await connection.QueryAsync<string>(
            "SELECT name FROM sqlite_master WHERE type = 'table' AND name LIKE 'Quotinator!_%' ESCAPE '!' ORDER BY name;")];

        Dictionary<string, int> counts = [];
        foreach (string table in tables)
            counts[table] = await connection.ExecuteScalarAsync<int>($"SELECT COUNT(*) FROM {table};");

        return counts;
    }

    /// <summary>
    /// #372: adds one quote that appears in no source file, so a reseed has no way to re-create it.
    /// <para>
    /// This is the only shape that can tell the two behaviours apart. Every id in this project is a
    /// hash of normalised content, so truncate-then-reimport reproduces byte-identical rows for
    /// everything the files contain: row counts, ids and links all come back the same, and an
    /// assertion over them cannot fail against the deletion it exists to catch. Content the files do
    /// **not** contain is the difference: a delete loses it, an import leaves it alone.
    /// </para>
    /// </summary>
    private async Task<string> AddQuoteAbsentFromEverySourceFileAsync()
    {
        string id = Guid.NewGuid().ToString("D");
        using SqliteConnection connection = new($"Data Source={_dbPath}");
        await connection.OpenAsync(TestContext.CancellationToken);

        string? sourceId = await connection.ExecuteScalarAsync<string?>("SELECT Id FROM Quotinator_Source LIMIT 1;");
        Assert.IsNotNull(sourceId, "A quote needs a Source, so the fixture must have seeded at least one.");

        await connection.ExecuteAsync(
            """
            INSERT INTO Quotinator_Quote (Id, QuoteText, OriginalLanguage, SourceId, DateCreated)
            VALUES (@id, @text, 'en', @sourceId, @now);
            """,
            new
            {
                id,
                text     = $"Locally authored, present in no bundled file. {id}",
                sourceId,
                now      = DateTime.UtcNow.ToString("yyyy-MM-dd HH:mm:ss"),
            });

        return id;
    }

    private async Task<bool> QuoteExistsAsync(string id)
    {
        using SqliteConnection connection = new($"Data Source={_dbPath}");
        await connection.OpenAsync(TestContext.CancellationToken);
        return await connection.ExecuteScalarAsync<int>(
            "SELECT COUNT(*) FROM Quotinator_Quote WHERE Id = @id;", new { id }) == 1;
    }

    /// <summary>
    /// #372: link rows whose Character or Source no longer exists. A reseed that deletes both sides of
    /// the join but not the join itself leaves these behind, and nothing else in the suite reads them.
    /// </summary>
    private async Task<int> OrphanedCharacterSourceCountAsync()
    {
        using SqliteConnection connection = new($"Data Source={_dbPath}");
        await connection.OpenAsync(TestContext.CancellationToken);
        return await connection.ExecuteScalarAsync<int>(
            """
            SELECT COUNT(*) FROM Quotinator_CharacterSource cs
            WHERE NOT EXISTS (SELECT 1 FROM Quotinator_Character c WHERE c.Id = cs.CharacterId)
               OR NOT EXISTS (SELECT 1 FROM Quotinator_Source   s WHERE s.Id = cs.SourceId);
            """);
    }

    private async Task<int> StagedActionCountAsync()
    {
        using SqliteConnection connection = new($"Data Source={_dbPath}");
        await connection.OpenAsync(TestContext.CancellationToken);
        return await connection.ExecuteScalarAsync<int>(
            "SELECT COUNT(*) FROM Import_Action WHERE Status = 'Pending';");
    }

    /// <summary>
    /// Reports a fixed outcome for every candidate file, without touching the network: the refresh
    /// result is trigger 1's input, and the point here is what the initializer does with it.
    /// </summary>
    private sealed class StubSourceCacheUpdater(SourceRefreshOutcome outcome) : ISourceCacheUpdater
    {
        public Task<SourceCacheResolution> ResolveAsync(
            IReadOnlyList<SeedBatch> candidateBatches, bool allowNetwork, bool forceRefresh,
            CancellationToken cancellationToken = default)
        {
            List<SourceRefreshResult> results = [.. candidateBatches
                .SelectMany(b => b.Files)
                .Select(f => new SourceRefreshResult(Path.GetFileName(f.FilePath), "https://example.invalid", outcome))];

            return Task.FromResult(new SourceCacheResolution(candidateBatches, results));
        }
    }

    private static SeedBatch AllFilesBatch() => new(
        [
            new SeedFile(CuratedFile,        null),
            new SeedFile(VilaboimFile,        "https://github.com/vilaboim/movie-quotes"),
            new SeedFile(NikhilNamal17File,   "https://github.com/NikhilNamal17/popular-movie-quotes")
        ],
        ManifestPolicy.HardcodedDefault,
        "bundled sources");

    /// <summary>
    /// #302: the same file under the same Review policy but with no rule file, so its conflicts have
    /// nothing to resolve them and stay pending. <see cref="NikhilNamal17WithRuleFileBatch"/> cannot
    /// serve here: its rule file resolves every conflict, which is exactly what makes it a clean apply.
    /// </summary>
    private static SeedBatch NikhilNamal17AwaitingReviewBatch() => new(
        [
            new SeedFile(
                NikhilNamal17File,
                "https://github.com/NikhilNamal17/popular-movie-quotes",
                Policy: new ManifestPolicy(DuplicateResolutionPolicy.Review))
        ],
        ManifestPolicy.HardcodedDefault,
        "bundled sources");

    /// <summary>#153: mirrors production's manifest-driven wiring: NikhilNamal17 seeded under its own
    /// Review policy with its real ruleFile, matching what ManifestSeedPlanner actually builds (unlike
    /// <see cref="AllFilesBatch"/>, which never wires a rule file at all).</summary>
    /// <summary>
    /// The NikhilNamal17 corpus preceded by <c>quotinator-series-universe.json</c>, mirroring the order
    /// the real manifest loads them in.
    /// </summary>
    /// <remarks>
    /// The declarations file is not decoration here. A title carrying two different dates is ambiguous
    /// (either one date is wrong, or it names two works) and since 2026-09-08 that is staged
    /// <c>Pending</c> rather than resolved by silently creating a second Source. The answer "these are
    /// two distinct works" is a <c>sources[]</c> declaration, and those live in this shared file rather
    /// than in the raw corpus that happens to contain the quotes. Seeding the corpus without it
    /// therefore leaves genuinely unresolvable Pendings, which is a property of the fixture rather than
    /// of the data: production always loads both.
    /// </remarks>
    private static SeedBatch NikhilNamal17WithRuleFileBatch() => new(
        [
            new SeedFile(
                Path.Combine(SourcesDir, "quotinator-series-universe.json"),
                null,
                Policy: new ManifestPolicy(DuplicateResolutionPolicy.Review)),
            new SeedFile(
                NikhilNamal17File,
                "https://github.com/NikhilNamal17/popular-movie-quotes",
                Policy: new ManifestPolicy(DuplicateResolutionPolicy.Review),
                RuleFilePath: Path.Combine(SourcesDir, "nikhilnamal17-conflict-rules.json"),
                SourceAliasFilePath: Path.Combine(SourcesDir, "nikhilnamal17-source-aliases.json"),
                QuoteExclusionFilePath: Path.Combine(SourcesDir, "nikhilnamal17-quote-exclusions.json"))
        ],
        ManifestPolicy.HardcodedDefault,
        "bundled sources");

    /// <summary>#153: seeding NikhilNamal17 alone, under its real Review policy and real rule file, must
    /// produce zero Pending/Stale/Blocked actions: the same "no file left staged awaiting review"
    /// invariant CLAUDE.md's own live T2 checklist already asserts against the full bundled dataset.</summary>
    /// <remarks>
    /// #374/#219: three specific, understood exceptions: genuine, permanent conflicts, not residual
    /// defects. A fourth, previously-documented exception (a `Blocked` Shawshank Redemption duplicate:
    /// NikhilNamal17's own raw data carries the identical "Hope is a good thing..." quote twice, once
    /// under "Shawshank Redemption" and once under "The Shawshank Redemption", which
    /// nikhilnamal17-source-aliases.json already merges onto one canonical Source) is resolved as of
    /// #219's quote-exclusion mechanism: nikhilnamal17-quote-exclusions.json excludes the duplicate id
    /// outright, so it produces no action at all and is no longer in this list.
    /// <para/>
    /// Three `Pending` (developer decision, 2026-09-04): two "Mr. Robot" quotes and one "Arrow" quote
    /// each carry a per-quote year (2017) that disagrees with the show's other quotes (2015): a
    /// series-capable type with no Series data yet cannot tell "a genuinely new season" from "this one
    /// quote's year is simply wrong" (#375 already established these specific years are the latter, not
    /// season markers), so per the developer's stated principle ("every time we don't know what to do
    /// with the data that means we have a conflict to report") these are correctly reported for a
    /// curator to resolve, not silently split into a second Source (which would fragment the show: found
    /// live: "Arrow" and "Mr. Robot" each split into two Source rows before this exception existed) nor
    /// silently merged into the first (which would erase a difference that might, once Series data
    /// exists, turn out to matter).
    /// </remarks>
    /// <summary>
    /// Every quote id in the real bundled NikhilNamal17 corpus that is expected to stay genuinely
    /// unresolved under Review with the real rule file applied: the single source of truth for this
    /// number, consulted by
    /// <see cref="NikhilNamal17RealCorpusWithCurrentRuleFile_ResolvesCompletelyAndStaysStable"/>, the one
    /// test in this class allowed to depend on the real bundled corpus. This is unavoidably tied to the
    /// real corpus's current content and will need a new entry (or a removed one) whenever that content
    /// changes.
    /// </summary>
    /// <remarks>
    /// **Emptied 2026-09-07/08.** The three tv-season entries (two Mr. Robot, one Arrow) that lived here
    /// were never actually unresolvable: each show's own existing Source variant in the bundled corpus
    /// is a single blanket date (2015) rather than one variant per season, so a `Custom` rule matching
    /// each quote's own date to that existing bucket resolves them the same way the movie-date rules do
    /// (developer directive: get reseed to zero pending now via the existing mechanism; per-season/
    /// per-episode date precision for these shows is separate future work, once an automated
    /// quote-enrichment method exists, not a reason to leave a resolvable conflict sitting Pending).
    /// Left as an empty set, not deleted, so the very next genuine exception this corpus produces has
    /// an obvious, already-wired place to go.
    /// </remarks>
    private static readonly HashSet<string> KnownUnresolvedNikhilNamal17QuoteIds = [with(StringComparer.OrdinalIgnoreCase)];

    /// <summary>
    /// The one deliberate exception to this file's own rule that a feature test must use a synthetic
    /// fixture, never the real bundled corpus (developer directive, 2026-09-07/08): every other test in
    /// this class proves a specific mechanism works via a made-up scenario built to trigger it, isolated
    /// from whatever the real corpus happens to contain at any given time. This one test instead answers
    /// a different, narrower, corpus-specific question: "does the real bundled data, combined with the
    /// rule file actually shipped today, resolve completely?", so that a future change to either one
    /// that reopens a conflict is caught here, not discovered live. It covers cold start, two repeated
    /// reseeds (the accumulation-prevention mechanism itself is proven synthetically elsewhere: see
    /// <see cref="Reseed_Repeatedly_WithABlockedCollision_BlockedCountNeverGrows"/>,
    /// <see cref="Reseed_Repeatedly_WithACaseOnlyPendingModify_PendingCountNeverGrows"/>,
    /// <see cref="Reseed_Repeatedly_WithAStaleRuleConflict_StaleCountNeverGrows"/>: this test only needs
    /// to confirm the real corpus doesn't regress against it), and that no review alert fires when
    /// nothing is left to review. Also the positive counterpart to
    /// <see cref="Reseed_Repeatedly_LeavesEveryActiveAlertPointingAtALiveBatch"/> (developer, 2026-09-02):
    /// "we always test positive and negative aspects ... we therefore also need a seeding test that does
    /// have 0 pending reviews so we have proof of the positive aspect." That negative test's fixture
    /// deliberately has no rule file, so its batch can never apply: a real state, but on its own it
    /// proves only that the stuck case stays stuck; this test is the ordinary path, with production's own
    /// data and rule file.
    /// </summary>
    [TestMethod]
    public async Task NikhilNamal17RealCorpusWithCurrentRuleFile_ResolvesCompletelyAndStaysStable()
    {
        QuotinatorDatabaseInitializer db = CreateInitializer([NikhilNamal17WithRuleFileBatch()]);
        await db.InitialiseAsync();

        Assert.IsGreaterThan(0, (await DomainRowCountsAsync())["Quotinator_Quote"],
            "The positive control: the file actually applies, so its quotes are in the database. "
            + "Without this, 'nothing pending' would also be true of a run that imported nothing at all.");

        async Task AssertFullyResolvedAsync(string when)
        {
            IReadOnlyList<ImportActionEntity> allActions = (await new ImportActionReader(new SqliteConnectionFactory(_dbPath)).GetPagedAsync(null, null, null, 1, 0)).Items;
            List<ImportActionEntity> unresolved = [.. allActions
                .Where(a => a.Status.Parsed is not (ImportActionStatus.Decided or ImportActionStatus.Applied))
                .Where(a => !KnownUnresolvedNikhilNamal17QuoteIds.Contains(a.EntityId))];

            Assert.IsEmpty(unresolved,
                $"{when}: every action must auto-resolve under Review with the real rule file (the known exceptions excepted): found: {string.Join(" | ", unresolved.Select(u => $"{u.EntityId}:{u.Status.Raw} existing={u.ExistingValue} incoming={u.IncomingValue}"))}");

            Assert.DoesNotContain(a => a.EntityId == "7e53658c-0c3a-6546-8c12-c5e4af23c9f8", allActions,
                "The Shawshank duplicate is now excluded outright (#219): it must produce no action at all, not merely an ignored Blocked one");
        }

        await AssertFullyResolvedAsync("cold start");
        await db.ReseedAsync();
        await AssertFullyResolvedAsync("first reseed");
        await db.ReseedAsync();
        await AssertFullyResolvedAsync("second reseed");

        Assert.IsEmpty((await NotificationsAsync())
            .Where(n => n.MetadataKind.Parsed == NotificationMetadataKind.ImportReviewPending && !n.IsDismissed),
            "With nothing genuinely unresolved, no review alert should be raised at all.");
    }

    /// <summary>#153: the Galadriel Custom rule (nikhilnamal17-conflict-rules.json) must correct the
    /// character field on this quote's very first (Add) encounter, not only on a later Modify.</summary>
    [TestMethod]
    public async Task InitialiseAsync_NikhilNamal17WithRealRuleFile_GaladrielQuoteGetsCharacterOnAdd()
    {
        QuotinatorDatabaseInitializer db = CreateInitializer([NikhilNamal17WithRuleFileBatch()]);
        await db.InitialiseAsync();

        using SqliteConnection conn = new($"Data Source={_dbPath}");
        await conn.OpenAsync(TestContext.CancellationToken);

        string? character = await conn.ExecuteScalarAsync<string?>(
            "SELECT c.Name FROM Quotinator_Quote q JOIN Quotinator_Character c ON c.Id = q.CharacterId " +
            "WHERE q.Id = 'c124e692-04fc-7b49-af53-b6bcc0692dbe' AND q.IsDeleted = 0;");

        Assert.AreEqual("Galadriel", character);
    }

    /// <summary>
    /// #375: the four quotes step 7 resolved to a named episode land on that episode's own Source
    /// (not the show-level one every other same-titled quote still points at), with the corrected date.
    /// Verified against the real bundled rule file, since the point is that these rules actually apply.
    /// </summary>
    [TestMethod]
    public async Task InitialiseAsync_NikhilNamal17WithRealRuleFile_ResolvedQuotesLandOnTheirEpisodeSource()
    {
        QuotinatorDatabaseInitializer db = CreateInitializer([NikhilNamal17WithRuleFileBatch()]);
        await db.InitialiseAsync();

        using SqliteConnection conn = new($"Data Source={_dbPath}");
        await conn.OpenAsync(TestContext.CancellationToken);

        (string QuoteId, string ExpectedTitle, string ExpectedDate)[] cases =
        [
            ("7ca55240-5279-6c42-84bf-b960b1f4a22e", "Home", "2016-05-01"),
            ("58f3ac90-c36b-1942-8d99-19feb852d966", "eps2.1_k3rnel-pan1c.ksd", "2016"),
            ("7a319d4a-682d-0f46-bb3b-8293672c1ca1", "eps1.4_3xpl0its.wmv", "2015"),
            ("e2e8272d-538b-7e4f-b305-582c67f437e1", "Pandemonium", "2019"),
        ];

        foreach ((string quoteId, string expectedTitle, string expectedDate) in cases)
        {
            (string Title, string Date)? source = await conn.QuerySingleOrDefaultAsync<(string, string)?>(
                "SELECT s.Title, s.Date FROM Quotinator_Quote q JOIN Quotinator_Source s ON s.Id = q.SourceId " +
                "WHERE q.Id = @quoteId AND q.IsDeleted = 0 AND s.IsDeleted = 0;", new { quoteId });

            Assert.IsNotNull(source, $"Quote '{quoteId}' did not resolve to a Source at all.");
            Assert.AreEqual(expectedTitle, source.Value.Title, $"Quote '{quoteId}' should resolve to its episode's Source.");
            Assert.AreEqual(expectedDate, source.Value.Date, $"Quote '{quoteId}' should carry its episode's corrected date.");
        }
    }

    /// <summary>
    /// #375: a series-capable quote whose own claimed year disagrees with its show's other quotes, with
    /// no Series data to tell a genuinely new season apart from a simply-wrong year (#374 developer
    /// decision), is reported as a conflict (`Pending`) rather than silently applied, and its staged
    /// payload's nearest-Source fallback still attaches to the show-level Source, carrying whatever
    /// character it already claims, exactly as it would for a quote with no year disagreement at all.
    /// </summary>
    /// <remarks>
    /// **Rewritten 2026-09-07/08 to a synthetic fixture.** Originally exercised via three specific real
    /// NikhilNamal17 quotes (two Mr. Robot, one Arrow), but a feature test must prove a mechanism via a
    /// scenario built to trigger it, not via whichever real quotes happen to disagree with their show's
    /// other quotes on a given day; those three were themselves resolved to zero Pending by #374's rule
    /// additions in the same session that added this rewrite (see
    /// <see cref="KnownUnresolvedNikhilNamal17QuoteIds"/>). The one test allowed to depend on the real
    /// bundled corpus is <see cref="NikhilNamal17RealCorpusWithCurrentRuleFile_ResolvesCompletelyAndStaysStable"/>.
    /// </remarks>
    [TestMethod]
    public async Task InitialiseAsync_TvQuoteWithDisagreeingYear_StagesPendingButKeepsShowLevelSourceAndCharacter()
    {
        string tvFile = Path.Combine(_tempDir.Path, "tv-disagreeing-year.json");
        File.WriteAllText(tvFile,
            """
            {"quotes":[
                {"id":"e7011111-1111-4111-8111-111111111111","quote":"The first episode's own line.","originalLanguage":"en","source":"Test Show","date":"2015","character":null,"author":null,"type":"tv","genres":[],"translations":{}},
                {"id":"e7021111-1111-4111-8111-111111111111","quote":"A line from an unattributable, disagreeing year.","originalLanguage":"en","source":"Test Show","date":"2020","character":"Test Character","author":null,"type":"tv","genres":[],"translations":{}}
            ],"sources":[]}
            """);
        SeedBatch batch = new([new SeedFile(tvFile, null)], ManifestPolicy.HardcodedDefault, "tv-disagreeing-year-test");

        QuotinatorDatabaseInitializer db = CreateInitializer([batch]);
        await db.InitialiseAsync();

        ImportActionEntity action = (await new ImportActionReader(new SqliteConnectionFactory(_dbPath)).GetPagedAsync(null, null, null, 1, 0)).Items
            .Single(a => a.EntityId.Equals("e7021111-1111-4111-8111-111111111111", StringComparison.OrdinalIgnoreCase) && a.EntityType == "Quote");

        Assert.AreEqual(ImportActionStatus.Pending, action.Status.Parsed, "A disagreeing year with no Series data must be reported as a conflict, not silently applied");
        QuoteActionPayloadDto payload = System.Text.Json.JsonSerializer.Deserialize<QuoteActionPayloadDto>(action.IncomingValue!)!;
        Assert.AreEqual("Test Character", payload.Fields.Character, "The character it already claims must still be visible in the staged payload");

        using SqliteConnection conn = new($"Data Source={_dbPath}");
        await conn.OpenAsync(TestContext.CancellationToken);
        string? title = await conn.ExecuteScalarAsync<string?>(
            "SELECT Title FROM Quotinator_Source WHERE Id = @sourceId AND IsDeleted = 0;", new { sourceId = payload.SourceId });
        Assert.AreEqual("Test Show", title, "Nearest-Source rule: no episode was identifiable, so the staged payload points at the show-level Source.");
    }

    // ── Seeding ───────────────────────────────────────────────────────────────

    /// <summary>Seeding all three bundled source files produces the expected quote/source/character counts.</summary>
    [TestMethod]
    public async Task InitialiseAsync_AllSourceFiles_SeedsExpectedCounts()
    {
        QuotinatorDatabaseInitializer db = CreateInitializer([AllFilesBatch()]);
        await db.InitialiseAsync();

        // #374: 798, not 799: quotinator-curated.json's "Inigo Montoya" entry previously carried its
        // own hand-invented id instead of the id NikhilNamal17's own entry for the identical quote
        // already computes, in violation of CLAUDE.md's import-file-minimalism policy (a correction
        // entry must reuse the id it's correcting, never mint a new one). Fixed by pointing the curated
        // entry at the real id, which is what a `UNIQUE (QuoteText, SourceId)` index (added by this
        // issue) surfaced: the two ids were always the same quote, just never recognised as one.
        // #374: 792, not 798: six tv quotes (Arrow/Game of Thrones/Mr. Robot/The Good Place, under
        // AllFilesBatch's un-curated wiring) each carry a per-quote year that disagrees with their
        // show's other quotes; a series-capable type with no Series data cannot tell that apart from a
        // genuinely new season, so per the developer's decision these are reported as Pending conflicts
        // rather than applied: see InitialiseAsync_AllSourceFiles_TracksCrossFileDuplicates' own count.
        Assert.AreEqual(792, db.QuoteCount,     "Unique quotes");
        // #374: 497, not 501: the four tv titles above no longer fragment into a second Source row for
        // their disagreeing year (the fragmentation this whole feature exists to prevent); the movie
        // titles' own distinct-date variants are unaffected and still counted, matching
        // SourceId_SameTitleAndTypeDifferentDate_DiffersById and SameTitleDifferentDate_ResolvesToTwoSources.
        Assert.AreEqual(497, db.SourceCount,    "Sources");
        Assert.AreEqual(7,   db.CharacterCount, "Characters");
        Assert.AreEqual(3,   db.PeopleCount,    "People (Winston Churchill, Neil Armstrong, Martin Luther King Jr.: curated)");
    }

    /// <summary>#221: the five entity-type counts added alongside Quote/Source/Character/People
    /// (Series/Universe/StageDirection/SoundCue/Conversation) are each populated from a live query
    /// against their own table, not left at zero: cross-checked directly against SQL rather than a
    /// hardcoded literal, since the exact bundled totals are incidental to this test's purpose.</summary>
    [TestMethod]
    public async Task InitialiseAsync_AllSourceFiles_PopulatesNewEntityTypeCounts()
    {
        QuotinatorDatabaseInitializer db = CreateInitializer([AllFilesBatch()]);
        await db.InitialiseAsync();

        using SqliteConnection conn = new($"Data Source={_dbPath}");
        await conn.OpenAsync(TestContext.CancellationToken);

        Assert.AreEqual(await conn.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM Quotinator_Series WHERE IsDeleted = 0;"), db.SeriesCount);
        Assert.AreEqual(await conn.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM Quotinator_Universe WHERE IsDeleted = 0;"), db.UniverseCount);
        Assert.AreEqual(await conn.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM Quotinator_StageDirection WHERE IsDeleted = 0;"), db.StageDirectionCount);
        Assert.AreEqual(await conn.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM Quotinator_SoundCue WHERE IsDeleted = 0;"), db.SoundCueCount);
        Assert.AreEqual(await conn.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM Quotinator_Conversation WHERE IsDeleted = 0;"), db.ConversationCount);
        Assert.AreEqual(0, db.SeriesCount, "AllFilesBatch() (curated/vilaboim/NikhilNamal17) does not include the separate series-universe bundled file");
        Assert.AreEqual(0, db.UniverseCount, "AllFilesBatch() (curated/vilaboim/NikhilNamal17) does not include the separate series-universe bundled file");
        Assert.IsGreaterThan(0, db.StageDirectionCount, "Bundled data includes at least one StageDirection");
        Assert.IsGreaterThan(0, db.SoundCueCount, "Bundled data includes at least one SoundCue");
        Assert.IsGreaterThan(0, db.ConversationCount, "Bundled data includes at least one Conversation");
    }

    /// <summary>#221: cross-file duplicates between vilaboim and NikhilNamal17 show up as "modified" Quote
    /// actions in the per-file report (AllFilesBatch() uses ManifestPolicy.HardcodedDefault, i.e.
    /// NewestWins, bypassing the bundled manifest.json's own "skip" override): none pending or blocked,
    /// since NewestWins always resolves deterministically.</summary>
    [TestMethod]
    public async Task InitialiseAsync_AllSourceFiles_TracksCrossFileDuplicates()
    {
        QuotinatorDatabaseInitializer db = CreateInitializer([AllFilesBatch()]);
        await db.InitialiseAsync();

        int modified = db.LastSeedReport.Sum(r => r.EntityTypes.GetValueOrDefault("Quote")?.Modified ?? 0);
        int pending  = db.LastSeedReport.Sum(r => r.EntityTypes.GetValueOrDefault("Quote")?.Pending ?? 0);
        int blocked  = db.LastSeedReport.Sum(r => r.EntityTypes.GetValueOrDefault("Quote")?.Blocked ?? 0);

        // #373: 42, not 45. Three of the 45 cross-file duplicate occurrences are byte-identical to the
        // row already stored, so they are reported as unchanged rather than as writes that never
        // happen. The figure was 45 only because every duplicate was called a modification.
        // #374: 43, not 42: quotinator-curated.json's "Inigo Montoya" entry now correctly reuses the
        // id NikhilNamal17's own identical-text entry already computes (see SeedsExpectedCounts' own
        // comment), so what was two separately-added quote rows is now one Add plus one genuine
        // cross-file Modify (the curated file's own Character attribution).
        Assert.AreEqual(43, modified, "Cross-file duplicates that genuinely differ, resolved as modified Quote actions");
        // #374: 6, not 0: a genuinely new season and a wrong per-quote year look identical without
        // Series data, so this is reported as a conflict regardless of DuplicateResolutionPolicy (a
        // fundamentally different ambiguity than the one that policy resolves). AllFilesBatch wires no
        // rule file at all, so this count is independent of nikhilnamal17-conflict-rules.json's own
        // content and unaffected by what that file resolves to zero under Review (see
        // NikhilNamal17RealCorpusWithCurrentRuleFile_ResolvesCompletelyAndStaysStable).
        Assert.AreEqual(6, pending, "Series-capable Sources with no Series data and a disagreeing year are reported as conflicts, independent of policy");
        Assert.AreEqual(0, blocked, "NewestWins never blocks: no Complete rows exist yet to block against");
    }

    /// <summary>#221: PreviewSeedAsync must produce the same rich per-file, per-entity-type report as a
    /// real seed run, computed via a read-only <see cref="ImportActionPlanner.PlanAsync"/> call: but
    /// write nothing to the database. Run against an already-fully-seeded database (so the planner has
    /// real rows to resolve against, not just "everything new"), asserting both that the report has the
    /// expected shape and, critically, that System_ImportActions/ImportBatches row counts are completely
    /// unchanged before and after the call.</summary>
    [TestMethod]
    public async Task PreviewSeedAsync_AfterFullSeed_ProducesReportWithoutWritingAnyRow()
    {
        QuotinatorDatabaseInitializer db = CreateInitializer([AllFilesBatch()]);
        await db.InitialiseAsync();

        using SqliteConnection conn = new($"Data Source={_dbPath}");
        await conn.OpenAsync(TestContext.CancellationToken);

        ImportActionReader actionReader = new(new SqliteConnectionFactory(_dbPath));
        int actionsBefore = (await actionReader.GetPagedAsync(null, null, null, 1, 0)).TotalCount;
        int batchesBefore = await conn.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM Import_Batch;");

        SeedPreviewResult preview = await db.PreviewSeedAsync();

        int actionsAfter = (await actionReader.GetPagedAsync(null, null, null, 1, 0)).TotalCount;
        int batchesAfter = await conn.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM Import_Batch;");

        Assert.AreEqual(actionsBefore, actionsAfter, "PreviewSeedAsync must never write to Import_Action");
        Assert.AreEqual(batchesBefore, batchesAfter, "PreviewSeedAsync must never create an ImportBatches row");

        Assert.HasCount(preview.Files.Count, preview.Reports, "One report per previewed file");
        Assert.IsTrue(preview.Reports.All(r => r.EntityTypes.ContainsKey("Quote")), "Every bundled file has at least one Quote action");

        int modified  = preview.Reports.Sum(r => r.EntityTypes.GetValueOrDefault("Quote")?.Modified ?? 0);
        int newCount  = preview.Reports.Sum(r => r.EntityTypes.GetValueOrDefault("Quote")?.New ?? 0);
        int unchanged = preview.Reports.Sum(r => r.EntityTypes.GetValueOrDefault("Quote")?.Unchanged ?? 0);
        int pending   = preview.Reports.Sum(r => r.EntityTypes.GetValueOrDefault("Quote")?.Pending ?? 0);

        // #373 reversed this assertion, and the old figure is the clearest single statement of the
        // defect: all 844 were counted as *modified* against a database already seeded from these very
        // files. 799 unique quotes plus 45 cross-file duplicate occurrences (AllFilesBatch's own
        // vilaboim/NikhilNamal17 overlap): every line matches a row that already exists.
        // #374: 767/71/6, not 759/85/0: the 844 total is unaffected (still every raw line accounted
        // for). 14 quotes that used to need a Modify (their own date disagreed with the one shared,
        // wrongly-dated Source every same-titled quote pointed at) now resolve straight to Unchanged,
        // because each one's date now selects its own correctly-dated Source variant (steps 6-7). Six
        // tv quotes (Arrow/Mr. Robot/etc.: see InitialiseAsync_AllSourceFiles_SeedsExpectedCounts' own
        // comment) were never applied in the first place (a genuine, permanent conflict, not a database
        // row to compare against), so they preview as Pending rather than Unchanged/Modified/New.
        Assert.AreEqual(767, unchanged, "Most quote lines match an already-existing row exactly");
        Assert.AreEqual(71, modified,
            "And 71 genuinely differ: the cross-file overlap where two source files disagree about the same quote");
        // #374: 0, not 6: a quote already reported as a Pending conflict by the earlier real seed is
        // recognised as already-known (Sql.Quotes.SelectHasUnresolvedActionById) and never re-staged, even
        // during a preview: the same dedup that keeps a real reseed from accumulating duplicates (see
        // Reseed_Repeatedly_WithABlockedCollision_BlockedCountNeverGrows and its siblings) applies here
        // too. The six known tv quotes are therefore omitted from this preview's report entirely, not
        // counted as Pending in it: there is nothing new to preview about a conflict already on record.
        Assert.AreEqual(0, pending, "An already-known Pending conflict has nothing new to preview and is omitted, not re-reported");
        Assert.AreEqual(838, unchanged + modified + pending,
            "798 unique quotes plus 46 cross-file duplicate occurrences, minus the six already-known tv conflicts this preview omits");
        Assert.AreEqual(0, newCount, "Nothing is genuinely new: the database was already fully seeded from the same files");
    }

    // ── #249: conflict-resolution data auto-purge ───────────────────────────

    [TestMethod]
    public async Task InitialiseAsync_AutoPurgeBundledTrue_FullyAppliedBundledBatch_PurgesImportActionRows()
    {
        SeedBatch batch = new([new SeedFile(CuratedFile, null)], ManifestPolicy.HardcodedDefault, "curated", SeedBatchOrigin.Bundled);
        QuotinatorDatabaseInitializer db = CreateInitializer([batch], autoPurgeBundledImportActions: true, autoPurgeUserImportActions: false);
        await db.InitialiseAsync();

        ImportActionReader actionReader = new(new SqliteConnectionFactory(_dbPath));
        int remaining    = (await actionReader.GetPagedAsync(null, null, null, 1, 0)).TotalCount;

        Assert.AreEqual(0, remaining, "a fully-applied bundled batch's Import_Action rows must be purged when AutoPurgeBundledImportActions is true");
    }

    [TestMethod]
    public async Task InitialiseAsync_AutoPurgeBundledFalse_FullyAppliedBundledBatch_RetainsImportActionRows()
    {
        SeedBatch batch = new([new SeedFile(CuratedFile, null)], ManifestPolicy.HardcodedDefault, "curated", SeedBatchOrigin.Bundled);
        QuotinatorDatabaseInitializer db = CreateInitializer([batch], autoPurgeBundledImportActions: false, autoPurgeUserImportActions: true);
        await db.InitialiseAsync();

        ImportActionReader actionReader = new(new SqliteConnectionFactory(_dbPath));
        int remaining    = (await actionReader.GetPagedAsync(null, null, null, 1, 0)).TotalCount;

        Assert.IsGreaterThan(0, remaining, "a bundled batch's Import_Action rows must be retained when AutoPurgeBundledImportActions is false, regardless of the user-imports setting");
    }

    [TestMethod]
    public async Task InitialiseAsync_AutoPurgeUserImportsTrue_FullyAppliedUserOriginBatch_PurgesImportActionRows()
    {
        SeedBatch batch = new([new SeedFile(CuratedFile, null)], ManifestPolicy.HardcodedDefault, "user", SeedBatchOrigin.UserImports);
        QuotinatorDatabaseInitializer db = CreateInitializer([batch], autoPurgeBundledImportActions: false, autoPurgeUserImportActions: true);
        await db.InitialiseAsync();

        ImportActionReader actionReader = new(new SqliteConnectionFactory(_dbPath));
        int remaining    = (await actionReader.GetPagedAsync(null, null, null, 1, 0)).TotalCount;

        Assert.AreEqual(0, remaining, "a fully-applied user-imports batch's Import_Action rows must be purged when AutoPurgeUserImportActions is true, independent of the bundled setting");
    }

    [TestMethod]
    public async Task InitialiseAsync_AutoPurgeUserImportsFalse_UserOriginBatch_RetainsImportActionRowsEvenWhenBundledTrue()
    {
        SeedBatch batch = new([new SeedFile(CuratedFile, null)], ManifestPolicy.HardcodedDefault, "user", SeedBatchOrigin.UserImports);
        QuotinatorDatabaseInitializer db = CreateInitializer([batch], autoPurgeBundledImportActions: true, autoPurgeUserImportActions: false);
        await db.InitialiseAsync();

        ImportActionReader actionReader = new(new SqliteConnectionFactory(_dbPath));
        int remaining    = (await actionReader.GetPagedAsync(null, null, null, 1, 0)).TotalCount;

        Assert.IsGreaterThan(0, remaining, "a user-imports batch must not be purged by the bundled setting: the two per-origin settings are independent");
    }

    [TestMethod]
    public async Task InitialiseAsync_AutoPurgeEnabled_WritesAuditEntryRecordingThePurge()
    {
        SeedBatch batch            = new([new SeedFile(CuratedFile, null)], ManifestPolicy.HardcodedDefault, "curated", SeedBatchOrigin.Bundled);
        List<AuditEntryEntity> capturedEntries  = [];
        CapturingAuditEntryWriter capturingWriter  = new(capturedEntries);
        QuotinatorDatabaseInitializer db = CreateInitializer([batch], autoPurgeBundledImportActions: true, autoPurgeUserImportActions: false, auditWriter: capturingWriter);
        await db.InitialiseAsync();

        Assert.Contains(e => e.TableName == "Import_Action" && e.Operation == AuditOperation.Purge, capturedEntries,
            "a purge must leave a permanent trace in the audit trail, even though the underlying resolution data itself is gone");
    }

    private sealed class CapturingAuditEntryWriter(List<AuditEntryEntity> entries) : IAuditEntryWriter
    {
        public Task WriteAsync(AuditEntryEntity entry, System.Data.IDbConnection connection, System.Data.IDbTransaction? transaction = null)
        {
            entries.Add(entry);
            return Task.CompletedTask;
        }
        public Task WriteAsync(IReadOnlyList<AuditEntryEntity> entries2, System.Data.IDbConnection connection, System.Data.IDbTransaction? transaction = null)
        {
            entries.AddRange(entries2);
            return Task.CompletedTask;
        }
        public Task WriteAsync(AuditEntryEntity entry)
        {
            entries.Add(entry);
            return Task.CompletedTask;
        }
        public Task ClearAsync(string? table = null) => Task.CompletedTask;
    }

    /// <summary>Seeding only the curated file correctly wires up the FK chain: Source → Character → Quote.</summary>
    [TestMethod]
    public async Task InitialiseAsync_CuratedFileOnly_SeedsFkChainCorrectly()
    {
        SeedBatch batch = new([new SeedFile(CuratedFile, null)], ManifestPolicy.HardcodedDefault, "curated");
        QuotinatorDatabaseInitializer db = CreateInitializer([batch]);
        await db.InitialiseAsync();

        Assert.AreEqual(13, db.QuoteCount,     "10 movie/tv quotes (Airplane!, Holy Grail, Princess Bride, Star Wars) + 3 person quotes (Churchill, Armstrong, MLK)");
        Assert.AreEqual(7,  db.SourceCount,    "4 movie sources + 3 person speech occasions");
        Assert.AreEqual(7,  db.CharacterCount, "7 characters across the four movie sources");
        Assert.AreEqual(3,  db.PeopleCount,    "Winston Churchill, Neil Armstrong, Martin Luther King Jr.");
        Assert.AreEqual(0,  db.LastSeedReport.Sum(r => r.EntityTypes.GetValueOrDefault("Quote")?.Modified ?? 0), "A single file has no cross-file duplicates");
    }

    /// <summary>
    /// The curated file's explicit <c>people[]</c> entries (Winston Churchill, Neil Armstrong, Martin
    /// Luther King Jr.) carry real dateOfBirth/dateOfDeath: added specifically to exercise the Person
    /// Add write path with real data, after a live T2 pass found it silently dropped both fields on a
    /// brand-new PersonEntity (see <c>SqliteImportActionServiceTests.ApplyBatchAsync_PersonAdd_WritesDateOfBirthAndDateOfDeath</c>
    /// for the isolated regression test; this is the end-to-end seeding equivalent).
    /// </summary>
    [TestMethod]
    public async Task InitialiseAsync_CuratedFileOnly_SeedsPersonDatesFromExplicitEntries()
    {
        SeedBatch batch = new([new SeedFile(CuratedFile, null)], ManifestPolicy.HardcodedDefault, "curated");
        QuotinatorDatabaseInitializer db = CreateInitializer([batch]);
        await db.InitialiseAsync();

        using SqliteConnection conn = new($"Data Source={_dbPath}");
        await conn.OpenAsync(TestContext.CancellationToken);

        List<(string Name, string? DateOfBirth, string? DateOfDeath)> people = [.. (await conn.QueryAsync<(string Name, string? DateOfBirth, string? DateOfDeath)>(
            "SELECT Name, DateOfBirth, DateOfDeath FROM Quotinator_Person WHERE IsDeleted = 0;"))];

        Assert.HasCount(3, people);
        Assert.Contains(p => p is { Name: "Winston Churchill", DateOfBirth: "1874-11-30", DateOfDeath: "1965-01-24" }, people);
        Assert.Contains(p => p is { Name: "Neil Armstrong", DateOfBirth: "1930-08-05", DateOfDeath: "2012-08-25" }, people);
        Assert.Contains(p => p is { Name: "Martin Luther King Jr.", DateOfBirth: "1929-01-15", DateOfDeath: "1968-04-04" }, people);
    }

    /// <summary>#191: a Source discovered implicitly from a quote (never named in a sources[] section) still carries that quote's own Date once seeded: the curated file's own Airplane!/1980 entries are the fixture.</summary>
    [TestMethod]
    public async Task InitialiseAsync_AllSourceFiles_SeedsSourceDatesFromQuotes()
    {
        QuotinatorDatabaseInitializer db = CreateInitializer([AllFilesBatch()]);
        await db.InitialiseAsync();

        using SqliteConnection conn = new($"Data Source={_dbPath}");
        await conn.OpenAsync(TestContext.CancellationToken);

        string? airplaneDate = await conn.ExecuteScalarAsync<string?>(
            "SELECT Date FROM Quotinator_Source WHERE Title = 'Airplane!' AND Type = 'Movie' AND IsDeleted = 0;");
        Assert.AreEqual("1980", airplaneDate, "Sources.Date must be populated from the resolving quote's own Date");

        int datedSourceCount = await conn.ExecuteScalarAsync<int>(
            "SELECT COUNT(*) FROM Quotinator_Source WHERE Date IS NOT NULL AND IsDeleted = 0;");
        Assert.IsGreaterThan(0, datedSourceCount, "At least some seeded Sources must now carry a Date: today every one of them is null");
    }

    /// <summary>#245: a Source first created date-less via a sources[] entry (e.g. #180's Series-linking-only shape) must have its Date backfilled once a later-seeded file's quote supplies one: #191 only ever fixed the never-named-in-a-file case, not this one.</summary>
    [TestMethod]
    public async Task InitialiseAsync_DatelessSourcesEntryThenDatedQuoteInLaterFile_BackfillsSourceDate()
    {
        string datelessEntryFile = Path.Combine(_tempDir.Path, "dateless-entry.json");
        string datedQuoteFile    = Path.Combine(_tempDir.Path, "dated-quote.json");

        File.WriteAllText(datelessEntryFile,
            """{"quotes":[],"sources":[{"title":"Test Film","type":"movie"}]}""");
        File.WriteAllText(datedQuoteFile,
            """{"quotes":[{"id":"e1111111-1111-4111-8111-111111111111","quote":"A test line.","originalLanguage":"en","source":"Test Film","date":"1999","character":null,"author":null,"type":"movie","genres":[],"translations":{}}],"sources":[]}""");

        SeedBatch batch = new(
            [
                new SeedFile(datelessEntryFile, null),
                new SeedFile(datedQuoteFile, null),
            ],
            ManifestPolicy.HardcodedDefault, "dateless-entry-test");

        QuotinatorDatabaseInitializer db = CreateInitializer([batch]);
        await db.InitialiseAsync();

        using SqliteConnection conn = new($"Data Source={_dbPath}");
        await conn.OpenAsync(TestContext.CancellationToken);

        string? date = await conn.ExecuteScalarAsync<string?>(
            "SELECT Date FROM Quotinator_Source WHERE Title = 'Test Film' AND Type = 'Movie' AND IsDeleted = 0;");
        Assert.AreEqual("1999", date, "The dateless sources[] entry's Source must be backfilled from the later file's own dated quote");
    }

    /// <summary>
    /// #374, verification row 31: a single file's own quotes claim two different dates for the same
    /// (Title, Type) Source, with no rule or alias resolving which is right. Step 6's own mechanism
    /// already resolves this correctly (two distinct Source rows, nothing left pending: see
    /// <see cref="ImportActionPlannerTests.SameTitleDifferentDate_ResolvesToTwoSources"/>); this test is
    /// only about whether a curator is told, at cold start, rather than the disagreement staying silent
    /// until a later reseed happens to surface it (step 1's original finding).
    /// </summary>
    [TestMethod]
    public async Task ColdStart_WithAFileThatContradictsItself_ReportsIt()
    {
        string contradictingFile = Path.Combine(_tempDir.Path, "self-contradicting.json");
        File.WriteAllText(contradictingFile,
            """
            {"quotes":[
                {"id":"e2111111-1111-4111-8111-111111111111","quote":"Great Scott!","originalLanguage":"en","source":"Back to the future","date":"1958","character":null,"author":null,"type":"movie","genres":[],"translations":{}},
                {"id":"e2211111-1111-4111-8111-111111111111","quote":"Roads? Where we're going, we don't need roads.","originalLanguage":"en","source":"Back to the future","date":"1985","character":null,"author":null,"type":"movie","genres":[],"translations":{}}
            ],"sources":[]}
            """);
        SeedBatch batch = new([new SeedFile(contradictingFile, null)], ManifestPolicy.HardcodedDefault, "self-contradiction-test");
        CapturingLogger<DatabaseInitializer> logger = new();

        QuotinatorDatabaseInitializer db = CreateInitializer([batch], logger: logger);
        await db.InitialiseAsync();

        Assert.Contains(m => m.Contains("Back to the future", StringComparison.OrdinalIgnoreCase) && m.Contains('2'), logger.Messages,
            "A file claiming two dates for the same title must be reported at cold start, not left silent until a later reseed");
    }

    /// <summary>
    /// A file that <em>declares</em> both dated versions is not contradicting itself, and must not be
    /// asked to verify what it has just stated.
    /// </summary>
    /// <remarks>
    /// Found by T1 on 2026-09-08: after declaring the six genuinely-two-version titles in
    /// <c>quotinator-series-universe.json</c>, the reseed warned six times that each "claims 2 different
    /// dates … verify this is genuinely 2 distinct works". The declaration is that verification. A
    /// warning that fires on the answer as well as the question is one a reader learns to skip, which
    /// costs the warning its value on the case that is still genuinely ambiguous: the one below it.
    /// </remarks>
    [TestMethod]
    public async Task ColdStart_WithBothDatedVersionsDeclared_ReportsNoContradiction()
    {
        string declaredFile = Path.Combine(_tempDir.Path, "declared-two-versions.json");
        File.WriteAllText(declaredFile,
            """
            {"quotes":[
                {"id":"e2411111-1111-4111-8111-111111111111","quote":"It is time.","originalLanguage":"en","source":"The Lion King","date":"1994","character":null,"author":null,"type":"movie","genres":[],"translations":{}},
                {"id":"e2511111-1111-4111-8111-111111111111","quote":"Remember who you are.","originalLanguage":"en","source":"The Lion King","date":"2019","character":null,"author":null,"type":"movie","genres":[],"translations":{}}
            ],"sources":[
                {"title":"The Lion King","type":"movie","date":"1994"},
                {"title":"The Lion King","type":"movie","date":"2019"}
            ]}
            """);
        SeedBatch batch = new([new SeedFile(declaredFile, null)], ManifestPolicy.HardcodedDefault, "declared-two-versions-test");
        CapturingLogger<DatabaseInitializer> logger = new();

        QuotinatorDatabaseInitializer db = CreateInitializer([batch], logger: logger);
        await db.InitialiseAsync();

        Assert.DoesNotContain(m => m.Contains("different dates", StringComparison.OrdinalIgnoreCase), logger.Messages,
            "Both versions are declared: the warning asks a question this file has already answered");
    }

    /// <summary>
    /// The negative half of the pair above: declaring <em>one</em> of the two dates does not license the
    /// other, so the warning still fires. Without this, "declared titles do not warn" would be
    /// satisfiable by never warning once a file has any declaration at all.
    /// </summary>
    [TestMethod]
    public async Task ColdStart_WithOnlyOneOfTwoDatesDeclared_StillReportsTheContradiction()
    {
        string partialFile = Path.Combine(_tempDir.Path, "partly-declared.json");
        File.WriteAllText(partialFile,
            """
            {"quotes":[
                {"id":"e2611111-1111-4111-8111-111111111111","quote":"It is time.","originalLanguage":"en","source":"The Lion King","date":"1994","character":null,"author":null,"type":"movie","genres":[],"translations":{}},
                {"id":"e2711111-1111-4111-8111-111111111111","quote":"Remember who you are.","originalLanguage":"en","source":"The Lion King","date":"2019","character":null,"author":null,"type":"movie","genres":[],"translations":{}}
            ],"sources":[
                {"title":"The Lion King","type":"movie","date":"1994"}
            ]}
            """);
        SeedBatch batch = new([new SeedFile(partialFile, null)], ManifestPolicy.HardcodedDefault, "partly-declared-test");
        CapturingLogger<DatabaseInitializer> logger = new();

        QuotinatorDatabaseInitializer db = CreateInitializer([batch], logger: logger);
        await db.InitialiseAsync();

        Assert.Contains(m => m.Contains("different dates", StringComparison.OrdinalIgnoreCase), logger.Messages,
            "An undeclared second date is still exactly the ambiguity this warning exists for");
    }

    /// <summary>The control for <see cref="ColdStart_WithAFileThatContradictsItself_ReportsIt"/>: a file with no such disagreement must not report one.</summary>
    [TestMethod]
    public async Task ColdStart_WithNoSelfContradiction_ReportsNothing()
    {
        string consistentFile = Path.Combine(_tempDir.Path, "self-consistent.json");
        File.WriteAllText(consistentFile,
            """
            {"quotes":[
                {"id":"e2311111-1111-4111-8111-111111111111","quote":"Great Scott!","originalLanguage":"en","source":"Back to the Future","date":"1985","character":null,"author":null,"type":"movie","genres":[],"translations":{}}
            ],"sources":[]}
            """);
        SeedBatch batch = new([new SeedFile(consistentFile, null)], ManifestPolicy.HardcodedDefault, "self-consistency-control-test");
        CapturingLogger<DatabaseInitializer> logger = new();

        QuotinatorDatabaseInitializer db = CreateInitializer([batch], logger: logger);
        await db.InitialiseAsync();

        Assert.IsEmpty(logger.Messages.Where(m => m.Contains("Back to the Future", StringComparison.OrdinalIgnoreCase)),
            "A file with no date disagreement must not be reported as self-contradicting");
    }

    /// <summary>
    /// #68: seeding the curated file writes its four conversations (Airplane!, Holy Grail, Princess
    /// Bride, Empire Strikes Back) into Conversations/ConversationLines/StageDirections/SoundCues,
    /// all sharing the file's own ImportBatchId, staged through System_ImportActions like every
    /// other entity type.
    /// </summary>
    [TestMethod]
    public async Task InitialiseAsync_CuratedFileOnly_SeedsConversationsStageDirectionsAndSoundCues()
    {
        SeedBatch batch = new([new SeedFile(CuratedFile, null)], ManifestPolicy.HardcodedDefault, "curated");
        QuotinatorDatabaseInitializer db = CreateInitializer([batch]);
        await db.InitialiseAsync();

        using SqliteConnection conn = new($"Data Source={_dbPath}");
        await conn.OpenAsync(TestContext.CancellationToken);

        int conversationCount    = await conn.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM Quotinator_Conversation WHERE IsDeleted = 0;");
        int stageDirectionCount  = await conn.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM Quotinator_StageDirection WHERE IsDeleted = 0;");
        int soundCueCount        = await conn.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM Quotinator_SoundCue WHERE IsDeleted = 0;");
        int conversationLineCount = await conn.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM Quotinator_ConversationLine WHERE IsDeleted = 0;");

        Assert.AreEqual(4, conversationCount,     "4 conversations (Airplane!, Holy Grail, Princess Bride, Empire Strikes Back)");
        Assert.AreEqual(2, stageDirectionCount,   "2 stage directions (Princess Bride, Empire Strikes Back)");
        Assert.AreEqual(1, soundCueCount,         "1 sound cue (Holy Grail)");
        Assert.AreEqual(13, conversationLineCount, "2 + 4 + 2 + 5 lines across the four conversations");

        IEnumerable<string> distinctBatchIds = await conn.QueryAsync<string>(
            "SELECT DISTINCT ImportBatchId FROM Quotinator_Conversation UNION SELECT DISTINCT ImportBatchId FROM Quotinator_StageDirection UNION SELECT DISTINCT ImportBatchId FROM Quotinator_SoundCue;");
        Assert.HasCount(1, distinctBatchIds.ToList(), "All conversation-related rows from one file should share one ImportBatchId");

        ImportActionReader actionReader = new(new SqliteConnectionFactory(_dbPath));
        List<string> actionEntityTypes = [];
        foreach (string? entityType in new[] { "Conversation", "StageDirection", "SoundCue" })
        {
            if ((await actionReader.GetPagedAsync(null, null, entityType, 1, 0)).TotalCount > 0)
                actionEntityTypes.Add(entityType);
        }
        Assert.AreSequenceEqual(["Conversation", "StageDirection", "SoundCue"], actionEntityTypes, Microsoft.VisualStudio.TestTools.UnitTesting.SequenceOrder.InAnyOrder, "Conversation/StageDirection/SoundCue Add actions must be staged through Import_Action like every other entity type");
    }

    /// <summary>
    /// #68: reseeding (re-import from source, without deleting first, per #372) reproduces the same
    /// conversation/stage-direction/sound-cue counts, not doubled: exercises the parse-plan-apply path
    /// a second time against already-populated data. Live re-import dedup (Add-detection by explicit
    /// id) is covered
    /// directly against <c>SqliteQuoteImportService</c> in
    /// <c>QuoteImportServiceTests.ImportAsync_SameExtendedFormatFileImportedTwice_DoesNotDuplicateConversationOrStageDirection</c>,
    /// since <see cref="QuotinatorDatabaseInitializer"/>'s own seeding is a no-op once any quote
    /// already exists (see <see cref="InitialiseAsync_CalledTwice_IsIdempotent"/>) and so cannot
    /// exercise that scenario itself.
    /// </summary>
    [TestMethod]
    public async Task ReseedAsync_CuratedFileOnly_ReproducesSameConversationCountsNotDoubled()
    {
        SeedBatch batch = new([new SeedFile(CuratedFile, null)], ManifestPolicy.HardcodedDefault, "curated");
        QuotinatorDatabaseInitializer db = CreateInitializer([batch]);
        await db.InitialiseAsync();
        await db.ReseedAsync();

        using SqliteConnection conn = new($"Data Source={_dbPath}");
        await conn.OpenAsync(TestContext.CancellationToken);

        Assert.AreEqual(4, await conn.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM Quotinator_Conversation WHERE IsDeleted = 0;"));
        Assert.AreEqual(2, await conn.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM Quotinator_StageDirection WHERE IsDeleted = 0;"));
        Assert.AreEqual(1, await conn.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM Quotinator_SoundCue WHERE IsDeleted = 0;"));
        Assert.AreEqual(13, await conn.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM Quotinator_ConversationLine WHERE IsDeleted = 0;"));
    }

    // ── #181: per-source conflict-resolution rule file ──────────────────────────

    /// <summary>
    /// End-to-end seeding proof: a second file re-introducing an already-seeded quote under Review
    /// policy, with a matching per-source rule (Keep) for the only field that differs, auto-resolves
    /// and applies immediately at startup instead of leaving a Pending action stuck in
    /// System_ImportActions: no manual decide/apply step needed.
    /// </summary>
    [TestMethod]
    public async Task InitialiseAsync_SecondFileReviewPolicyMatchingRule_AutoResolvesNoPendingActionLeft()
    {
        const string quoteId = "d1111111-1111-4111-8111-111111111111";
        string baselinePath = Path.Combine(_tempDir.Path, "baseline.json");
        string conflictPath = Path.Combine(_tempDir.Path, "conflict.json");
        string rulesPath    = Path.Combine(_tempDir.Path, "conflict-rules.json");

        File.WriteAllText(baselinePath,
            """[{"id":"QUOTE_ID","quote":"Original text.","originalLanguage":"en","source":"Test Film","date":"2000","character":null,"author":null,"type":"movie","genres":[],"translations":{}}]"""
                .Replace("QUOTE_ID", quoteId));
        File.WriteAllText(conflictPath,
            """[{"id":"QUOTE_ID","quote":"Changed text.","originalLanguage":"en","source":"Test Film","date":"2000","character":null,"author":null,"type":"movie","genres":[],"translations":{}}]"""
                .Replace("QUOTE_ID", quoteId));
        File.WriteAllText(rulesPath,
            """{"rules":[{"entityId":"QUOTE_ID","existingRecord":{"quoteText":"Original text."},"incomingRecord":{"quoteText":"Changed text."},"fields":[{"field":"quoteText","resolution":"Keep","recordedIncomingValue":"Changed text."}]}]}"""
                .Replace("QUOTE_ID", quoteId));

        SeedBatch batch = new(
            [
                new SeedFile(baselinePath, null, Policy: new ManifestPolicy(DuplicateResolutionPolicy.NewestWins)),
                new SeedFile(conflictPath, null, Policy: new ManifestPolicy(DuplicateResolutionPolicy.Review), RuleFilePath: rulesPath),
            ],
            ManifestPolicy.HardcodedDefault, "rule-file-test");

        QuotinatorDatabaseInitializer db = CreateInitializer([batch]);
        await db.InitialiseAsync();

        using SqliteConnection conn = new($"Data Source={_dbPath}");
        await conn.OpenAsync(TestContext.CancellationToken);

        Assert.AreEqual(0, (await new ImportActionReader(new SqliteConnectionFactory(_dbPath)).GetPagedAsync(null, "Pending", null, 1, 0)).TotalCount,
            "The rule fully covers the only ambiguous field: nothing should be left Pending");
        Assert.AreEqual("Original text.", await conn.ExecuteScalarAsync<string>("SELECT QuoteText FROM Quotinator_Quote WHERE Id = @id;", new { id = quoteId }),
            "Keep must resolve to the existing (baseline) value");
    }

    /// <summary>
    /// #153: end-to-end proof that a registered, hash-verified override on the persistent volume is
    /// preferred over the bundled rule file the manifest actually references: the override says
    /// Replace where the bundled copy says Keep, and the applied result reflects Replace.
    /// </summary>
    [TestMethod]
    public async Task InitialiseAsync_RegisteredOverrideWithMatchingHash_IsPreferredOverBundledRuleFile()
    {
        const string quoteId = "d3111111-1111-4111-8111-111111111111";
        string baselinePath = Path.Combine(_tempDir.Path, "override-baseline.json");
        string conflictPath = Path.Combine(_tempDir.Path, "override-conflict.json");
        string bundledRulesPath = Path.Combine(_tempDir.Path, "override-conflict-rules.json");

        File.WriteAllText(baselinePath,
            """[{"id":"QUOTE_ID","quote":"Original text.","originalLanguage":"en","source":"Test Film","date":"2000","character":null,"author":null,"type":"movie","genres":[],"translations":{}}]"""
                .Replace("QUOTE_ID", quoteId));
        File.WriteAllText(conflictPath,
            """[{"id":"QUOTE_ID","quote":"Changed text.","originalLanguage":"en","source":"Test Film","date":"2000","character":null,"author":null,"type":"movie","genres":[],"translations":{}}]"""
                .Replace("QUOTE_ID", quoteId));
        // Bundled copy says Keep: if this were used, the applied text would stay "Original text.".
        File.WriteAllText(bundledRulesPath,
            """{"rules":[{"entityId":"QUOTE_ID","existingRecord":{"quoteText":"Original text."},"incomingRecord":{"quoteText":"Changed text."},"fields":[{"field":"quoteText","resolution":"Keep","recordedIncomingValue":"Changed text."}]}]}"""
                .Replace("QUOTE_ID", quoteId));

        string internalDownloadDir = Path.Combine(_tempDir.Path, "sources", "download");
        RuleFileOverridePathResolver pathResolver = new(internalDownloadDir, Path.Combine(_tempDir.Path, "imports", "download"));
        string overridePath = pathResolver.Resolve(Path.GetFileName(bundledRulesPath), SeedBatchOrigin.Bundled);
        Directory.CreateDirectory(Path.GetDirectoryName(overridePath)!);
        // Override says Replace: the applied text must come from here instead.
        string overrideContent =
            """{"rules":[{"entityId":"QUOTE_ID","existingRecord":{"quoteText":"Original text."},"incomingRecord":{"quoteText":"Changed text."},"fields":[{"field":"quoteText","resolution":"Replace","recordedIncomingValue":"Changed text."}]}]}"""
                .Replace("QUOTE_ID", quoteId);
        File.WriteAllText(overridePath, overrideContent);

        SourceFileOverrideRegistry registry = new(new SqliteConnectionFactory(_dbPath));
        SeedBatch batch = new(
            [
                new SeedFile(baselinePath, null, Policy: new ManifestPolicy(DuplicateResolutionPolicy.NewestWins)),
                new SeedFile(conflictPath, null, Policy: new ManifestPolicy(DuplicateResolutionPolicy.Review), RuleFilePath: bundledRulesPath),
            ],
            ManifestPolicy.HardcodedDefault, "override-test");

        // The registry table must exist before InitialiseAsync runs migrations (the very first
        // write in this test), so seed a bare, migration-free database via a throwaway initializer
        // first, matching how every other test in this file lets InitialiseAsync create the schema.
        await CreateInitializer([batch]).InitialiseAsync();
        await registry.RegisterAsync(Path.GetFileName(bundledRulesPath), SeedBatchOrigin.Bundled,
            EffectiveRuleFileResolver.ComputeContentHash(overrideContent), sourceBatchId: null, TestContext.CancellationToken);

        QuotinatorDatabaseInitializer db = CreateInitializer([batch], ruleFileOverridePathResolver: pathResolver, sourceFileOverrideRegistry: registry);
        await db.ReseedAsync();

        using SqliteConnection conn = new($"Data Source={_dbPath}");
        await conn.OpenAsync(TestContext.CancellationToken);

        Assert.AreEqual("Changed text.", await conn.ExecuteScalarAsync<string>("SELECT QuoteText FROM Quotinator_Quote WHERE Id = @id;", new { id = quoteId }),
            "The registered override (Replace) must win over the bundled rule file (Keep)");
    }

    /// <summary>
    /// #153: an override file physically present on disk but never registered (or registered under a
    /// stale hash) must never be silently trusted: falls back to the bundled rule file exactly as if
    /// no override existed at all.
    /// </summary>
    [TestMethod]
    public async Task InitialiseAsync_OverrideFileWithoutMatchingRegistration_FallsBackToBundledRuleFile()
    {
        const string quoteId = "d4111111-1111-4111-8111-111111111111";
        string baselinePath = Path.Combine(_tempDir.Path, "unregistered-baseline.json");
        string conflictPath = Path.Combine(_tempDir.Path, "unregistered-conflict.json");
        string bundledRulesPath = Path.Combine(_tempDir.Path, "unregistered-conflict-rules.json");

        File.WriteAllText(baselinePath,
            """[{"id":"QUOTE_ID","quote":"Original text.","originalLanguage":"en","source":"Test Film","date":"2000","character":null,"author":null,"type":"movie","genres":[],"translations":{}}]"""
                .Replace("QUOTE_ID", quoteId));
        File.WriteAllText(conflictPath,
            """[{"id":"QUOTE_ID","quote":"Changed text.","originalLanguage":"en","source":"Test Film","date":"2000","character":null,"author":null,"type":"movie","genres":[],"translations":{}}]"""
                .Replace("QUOTE_ID", quoteId));
        File.WriteAllText(bundledRulesPath,
            """{"rules":[{"entityId":"QUOTE_ID","existingRecord":{"quoteText":"Original text."},"incomingRecord":{"quoteText":"Changed text."},"fields":[{"field":"quoteText","resolution":"Keep","recordedIncomingValue":"Changed text."}]}]}"""
                .Replace("QUOTE_ID", quoteId));

        string internalDownloadDir = Path.Combine(_tempDir.Path, "sources2", "download");
        RuleFileOverridePathResolver pathResolver = new(internalDownloadDir, Path.Combine(_tempDir.Path, "imports2", "download"));
        string overridePath = pathResolver.Resolve(Path.GetFileName(bundledRulesPath), SeedBatchOrigin.Bundled);
        Directory.CreateDirectory(Path.GetDirectoryName(overridePath)!);
        // An override file exists on disk, but is never registered below.
        File.WriteAllText(overridePath,
            """{"rules":[{"entityId":"QUOTE_ID","existingRecord":{"quoteText":"Original text."},"incomingRecord":{"quoteText":"Changed text."},"fields":[{"field":"quoteText","resolution":"Replace","recordedIncomingValue":"Changed text."}]}]}"""
                .Replace("QUOTE_ID", quoteId));

        SourceFileOverrideRegistry registry = new(new SqliteConnectionFactory(_dbPath));
        SeedBatch batch = new(
            [
                new SeedFile(baselinePath, null, Policy: new ManifestPolicy(DuplicateResolutionPolicy.NewestWins)),
                new SeedFile(conflictPath, null, Policy: new ManifestPolicy(DuplicateResolutionPolicy.Review), RuleFilePath: bundledRulesPath),
            ],
            ManifestPolicy.HardcodedDefault, "unregistered-override-test");

        QuotinatorDatabaseInitializer db = CreateInitializer([batch], ruleFileOverridePathResolver: pathResolver, sourceFileOverrideRegistry: registry);
        await db.InitialiseAsync();

        using SqliteConnection conn = new($"Data Source={_dbPath}");
        await conn.OpenAsync(TestContext.CancellationToken);

        Assert.AreEqual("Original text.", await conn.ExecuteScalarAsync<string>("SELECT QuoteText FROM Quotinator_Quote WHERE Id = @id;", new { id = quoteId }),
            "An unregistered override file must never be trusted: the bundled rule file (Keep) must be used instead");
    }

    /// <summary>Regression guard: the same scenario with no rule file at all must behave exactly as before #181: Pending, nothing overwritten.</summary>
    [TestMethod]
    public async Task InitialiseAsync_SecondFileReviewPolicyNoRuleFile_StagesPendingAsBefore()
    {
        const string quoteId = "d2111111-1111-4111-8111-111111111111";
        string baselinePath = Path.Combine(_tempDir.Path, "baseline2.json");
        string conflictPath = Path.Combine(_tempDir.Path, "conflict2.json");

        File.WriteAllText(baselinePath,
            """[{"id":"QUOTE_ID","quote":"Original text.","originalLanguage":"en","source":"Test Film","date":"2000","character":null,"author":null,"type":"movie","genres":[],"translations":{}}]"""
                .Replace("QUOTE_ID", quoteId));
        File.WriteAllText(conflictPath,
            """[{"id":"QUOTE_ID","quote":"Changed text.","originalLanguage":"en","source":"Test Film","date":"2000","character":null,"author":null,"type":"movie","genres":[],"translations":{}}]"""
                .Replace("QUOTE_ID", quoteId));

        SeedBatch batch = new(
            [
                new SeedFile(baselinePath, null, Policy: new ManifestPolicy(DuplicateResolutionPolicy.NewestWins)),
                new SeedFile(conflictPath, null, Policy: new ManifestPolicy(DuplicateResolutionPolicy.Review)),
            ],
            ManifestPolicy.HardcodedDefault, "no-rule-file-test");

        QuotinatorDatabaseInitializer db = CreateInitializer([batch]);
        await db.InitialiseAsync();

        Assert.AreEqual(1, (await new ImportActionReader(new SqliteConnectionFactory(_dbPath)).GetPagedAsync(null, "Pending", null, 1, 0)).TotalCount,
            "No rule file was referenced: behaviour must be unchanged from before #181");
    }

    /// <summary>
    /// End-to-end proof of #181's source-title alias mechanism: a second file's quote references a
    /// misspelled Source title that an alias file maps to the first file's already-established
    /// canonical Source: must resolve to that one Source, never create a duplicate.
    /// </summary>
    [TestMethod]
    public async Task InitialiseAsync_SecondFileMisspelledSourceWithMatchingAlias_ResolvesToExistingSourceNoDuplicate()
    {
        string canonicalPath = Path.Combine(_tempDir.Path, "canonical.json");
        string misspeltPath  = Path.Combine(_tempDir.Path, "misspelt.json");
        string aliasPath     = Path.Combine(_tempDir.Path, "source-aliases.json");

        File.WriteAllText(canonicalPath,
            """[{"id":"e1111111-1111-4111-8111-111111111111","quote":"First quote.","originalLanguage":"en","source":"The Avengers","date":"2012","character":null,"author":null,"type":"movie","genres":[],"translations":{}}]""");
        File.WriteAllText(misspeltPath,
            """[{"id":"e2222222-2222-4222-8222-222222222222","quote":"Second quote.","originalLanguage":"en","source":"Marvel's The Avengers","date":"2012","character":null,"author":null,"type":"movie","genres":[],"translations":{}}]""");
        File.WriteAllText(aliasPath,
            """{"aliases":[{"title":"Marvel's The Avengers","type":"movie","canonicalTitle":"The Avengers","canonicalType":"movie"}]}""");

        SeedBatch batch = new(
            [
                new SeedFile(canonicalPath, null, Policy: new ManifestPolicy(DuplicateResolutionPolicy.NewestWins)),
                new SeedFile(misspeltPath, null, Policy: new ManifestPolicy(DuplicateResolutionPolicy.NewestWins), SourceAliasFilePath: aliasPath),
            ],
            ManifestPolicy.HardcodedDefault, "source-alias-test");

        QuotinatorDatabaseInitializer db = CreateInitializer([batch]);
        await db.InitialiseAsync();

        using SqliteConnection conn = new($"Data Source={_dbPath}");
        await conn.OpenAsync(TestContext.CancellationToken);

        Assert.AreEqual(1, await conn.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM Quotinator_Source WHERE Title = 'The Avengers';"),
            "The alias must resolve the misspelled title to the already-existing canonical Source: no duplicate");
        Assert.AreEqual(2, await conn.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM Quotinator_Quote;"), "Both quotes must still be seeded");
    }

    /// <summary>No source files configured: database is created but stays empty.</summary>
    [TestMethod]
    public async Task InitialiseAsync_EmptyBatches_DatabaseIsEmpty()
    {
        QuotinatorDatabaseInitializer db = CreateInitializer([]);
        await db.InitialiseAsync();

        Assert.AreEqual(0, db.QuoteCount);
    }

    /// <summary>Calling InitialiseAsync a second time on an already-seeded database is a no-op.</summary>
    [TestMethod]
    public async Task InitialiseAsync_CalledTwice_IsIdempotent()
    {
        QuotinatorDatabaseInitializer db = CreateInitializer([AllFilesBatch()]);
        await db.InitialiseAsync();

        int countAfterFirst = db.QuoteCount;
        await db.InitialiseAsync();

        Assert.AreEqual(countAfterFirst, db.QuoteCount);
    }

    // ── Reset (#156: full wipe + baseline rebuild, no reseed, supersedes #141) ─────────────────

    /// <summary>ResetAsync on an already-seeded database replaces it with a new one at the empty baseline: it does not reimport bundled/user content.</summary>
    [TestMethod]
    public async Task ResetAsync_AfterInitialise_RebuildsSchemaAndDoesNotReseed()
    {
        QuotinatorDatabaseInitializer db = CreateInitializer([AllFilesBatch()]);
        await db.InitialiseAsync();

        Assert.IsGreaterThan(0, db.QuoteCount, "Sanity check: initial seed must have produced quotes");

        await db.ResetAsync();

        Assert.AreEqual(0, db.QuoteCount, "Reset's one job is rebuilding the schema to empty: it must not reimport bundled/user content (#156)");
    }

    private const string MarkerValue = "manual-test-marker";

    // #155: distinct markers for each of the 4 rows a genuine v1.7.2 legacy SchemaVersion table
    // holds (InitialSchema, ReseedGenres, ImportBatches, CreateAuditEntriesTable), so a test can
    // confirm exactly which row ends up in which of the two new counters after the split.
    private const string LegacyV1Marker = "legacy-v1-initial-schema";
    private const string LegacyV2Marker = "legacy-v2-reseed-genres";
    private const string LegacyV3Marker = "legacy-v3-import-batches";
    private const string LegacyV4Marker = "legacy-v4-create-audit-entries-table";

    /// <summary>A full Reset is a full wipe: Audit_Entry no longer survives, reversing #141's preserve-on-reset behaviour per #156/ADR 014 (an operator who wants to keep it exports it first via the admin audit export endpoint, #249).</summary>
    [TestMethod]
    public async Task ResetAsync_AfterInitialise_WipesExistingAuditEntries()
    {
        QuotinatorDatabaseInitializer db = CreateInitializer([AllFilesBatch()]);
        await db.InitialiseAsync();

        await InsertAuditMarkerAsync();

        await db.ResetAsync();

        Assert.AreEqual(0, await CountAuditMarkerRowsAsync(), "Full Reset must wipe existing Audit_Entry rows: no protected-table concept remains (#156)");
    }

    /// <summary>With the default parameter, Reset now also clears and replays System_SchemaVersion: Quotinator.Data's own tables are no longer excluded from the wipe (#156).</summary>
    [TestMethod]
    public async Task ResetAsync_DefaultParameter_AlsoReplaysDataSchemaVersion()
    {
        QuotinatorDatabaseInitializer db = CreateInitializer([AllFilesBatch()]);
        await db.InitialiseAsync();

        await InsertSchemaVersionMarkerAsync();

        await db.ResetAsync(preserveSchemaVersion: false);

        Assert.AreEqual(0, await CountSchemaVersionMarkerRowsAsync(),
            "Default Reset should clear and replay System_SchemaVersion too now, removing the pre-existing marker row");
    }

    /// <summary>With preserveSchemaVersion:true, Reset now also leaves existing System_SchemaVersion rows untouched: symmetric with the consumer's own counter, since both are wiped by the full-database drop.</summary>
    [TestMethod]
    public async Task ResetAsync_PreserveSchemaVersionTrue_AlsoKeepsExistingDataVersionRows()
    {
        QuotinatorDatabaseInitializer db = CreateInitializer([AllFilesBatch()]);
        await db.InitialiseAsync();

        await InsertSchemaVersionMarkerAsync();

        await db.ResetAsync(preserveSchemaVersion: true);

        Assert.AreEqual(1, await CountSchemaVersionMarkerRowsAsync(),
            "preserveSchemaVersion:true should leave existing System_SchemaVersion rows untouched too");
    }

    /// <summary>With the default parameter, Reset still clears and replays System_ConsumerSchemaVersion: unchanged historical behaviour for the consumer's own migrations.</summary>
    [TestMethod]
    public async Task ResetAsync_DefaultParameter_StillReplaysConsumerSchemaVersion()
    {
        QuotinatorDatabaseInitializer db = CreateInitializer([AllFilesBatch()]);
        await db.InitialiseAsync();

        await InsertConsumerSchemaVersionMarkerAsync();

        await db.ResetAsync();

        Assert.AreEqual(0, await CountConsumerSchemaVersionMarkerRowsAsync(),
            "Default Reset should clear and replay System_ConsumerSchemaVersion, removing the pre-existing marker row");
    }

    /// <summary>With preserveSchemaVersion:true, Reset leaves existing System_ConsumerSchemaVersion rows untouched.</summary>
    [TestMethod]
    public async Task ResetAsync_PreserveSchemaVersionTrue_KeepsExistingConsumerVersionRows()
    {
        QuotinatorDatabaseInitializer db = CreateInitializer([AllFilesBatch()]);
        await db.InitialiseAsync();

        await InsertConsumerSchemaVersionMarkerAsync();

        await db.ResetAsync(preserveSchemaVersion: true);

        Assert.AreEqual(1, await CountConsumerSchemaVersionMarkerRowsAsync(),
            "preserveSchemaVersion:true should leave existing System_ConsumerSchemaVersion rows untouched");
    }

    /// <summary>Reseed (not Reset) has always left Audit_Entry and System_SchemaVersion alone: this makes that behaviour explicit.</summary>
    [TestMethod]
    public async Task ReseedAsync_AfterInitialise_LeavesAuditEntriesAndSchemaVersionUntouched()
    {
        QuotinatorDatabaseInitializer db = CreateInitializer([AllFilesBatch()]);
        await db.InitialiseAsync();

        await InsertAuditMarkerAsync();
        await InsertSchemaVersionMarkerAsync();

        await db.ReseedAsync();

        Assert.AreEqual(1, await CountAuditMarkerRowsAsync(),        "Reseed must not touch Audit_Entry");
        Assert.AreEqual(1, await CountSchemaVersionMarkerRowsAsync(), "Reseed must not touch System_SchemaVersion");
    }

    private async Task InsertAuditMarkerAsync()
    {
        using SqliteConnection conn = new($"Data Source={_dbPath}");
        await conn.OpenAsync(TestContext.CancellationToken);
        await conn.ExecuteAsync(
            "INSERT INTO Audit_Entry (Id, TableName, RecordId, Operation, Agent, PerformedAt, DateCreated) " +
            "VALUES (lower(hex(randomblob(16))), 'Quotes', 'test-id', 'Insert', @marker, '2026-01-01 00:00:00', '2026-01-01 00:00:00');",
            new { marker = MarkerValue });
    }

    private async Task<int> CountAuditMarkerRowsAsync()
    {
        IReadOnlyList<AuditEntryEntity> entries = (await new AuditEntryReader(new SqliteConnectionFactory(_dbPath)).GetPagedAsync("Quotes", null, 1, 0)).Items;
        return entries.Count(e => e.Agent == MarkerValue);
    }

    private async Task InsertSchemaVersionMarkerAsync()
    {
        using SqliteConnection conn = new($"Data Source={_dbPath}");
        await conn.OpenAsync(TestContext.CancellationToken);
        await conn.ExecuteAsync(
            "INSERT INTO System_SchemaVersion (Version, AppliedAt) VALUES (1, @marker);", new { marker = MarkerValue });
    }

    private async Task<int> CountSchemaVersionMarkerRowsAsync()
    {
        using SqliteConnection conn = new($"Data Source={_dbPath}");
        await conn.OpenAsync(TestContext.CancellationToken);
        return await conn.ExecuteScalarAsync<int>(
            "SELECT COUNT(*) FROM System_SchemaVersion WHERE AppliedAt = @marker;", new { marker = MarkerValue });
    }

    private async Task InsertConsumerSchemaVersionMarkerAsync()
    {
        using SqliteConnection conn = new($"Data Source={_dbPath}");
        await conn.OpenAsync(TestContext.CancellationToken);
        await conn.ExecuteAsync(
            "INSERT INTO System_ConsumerSchemaVersion (Version, AppliedAt) VALUES (1, @marker);", new { marker = MarkerValue });
    }

    private async Task<int> CountConsumerSchemaVersionMarkerRowsAsync()
    {
        using SqliteConnection conn = new($"Data Source={_dbPath}");
        await conn.OpenAsync(TestContext.CancellationToken);
        return await conn.ExecuteScalarAsync<int>(
            "SELECT COUNT(*) FROM System_ConsumerSchemaVersion WHERE AppliedAt = @marker;", new { marker = MarkerValue });
    }

    /// <summary>A fresh database creates System_SchemaVersion directly: it is never created under the legacy name and then renamed.</summary>
    [TestMethod]
    public async Task InitialiseAsync_FreshDatabase_CreatesSystemSchemaVersionDirectly()
    {
        QuotinatorDatabaseInitializer db = CreateInitializer([]);
        await db.InitialiseAsync();

        using SqliteConnection conn = new($"Data Source={_dbPath}");
        await conn.OpenAsync(TestContext.CancellationToken);
        int legacyCount = await conn.ExecuteScalarAsync<int>(
            "SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = 'SchemaVersion';");
        int systemCount = await conn.ExecuteScalarAsync<int>(
            "SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = 'System_SchemaVersion';");

        Assert.AreEqual(0, legacyCount, "A fresh database must never contain a table literally named SchemaVersion");
        Assert.AreEqual(1, systemCount, "A fresh database must create System_SchemaVersion directly");
    }

    /// <summary>
    /// Builds a fully up-to-date database, then downgrades it back to a genuine v1.7.2 legacy shape:
    /// a single unified <c>SchemaVersion</c> table holding exactly the 4 rows that release actually
    /// shipped (InitialSchema, ReseedGenres, ImportBatches, CreateAuditEntriesTable: confirmed
    /// directly against the `main` branch's own code, not assumed), plus the legacy <c>AuditEntries</c>
    /// table shape. Both new counter tables are cleared first so the split has a genuinely empty
    /// target to populate, matching what a real v1.7.2 database's tables looked like before the
    /// #143 split existed at all. See #155: this replaces an earlier version of this helper that
    /// used a single, arbitrary <c>Version = 1</c> row, which incidentally never exercised the real
    /// bug (the legacy rename silently skipping Data migrations 2-4 by numeric coincidence with the
    /// real, 4-row legacy value).
    /// </summary>
    private async Task DowngradeToLegacyNamesAsync()
    {
        using SqliteConnection conn = new($"Data Source={_dbPath}");
        await conn.OpenAsync(TestContext.CancellationToken);
        await conn.ExecuteAsync("DELETE FROM System_SchemaVersion;");
        await conn.ExecuteAsync("DELETE FROM System_ConsumerSchemaVersion;");
        await conn.ExecuteAsync("ALTER TABLE System_SchemaVersion RENAME TO SchemaVersion;");
        await conn.ExecuteAsync(
            "INSERT INTO SchemaVersion (Version, AppliedAt) VALUES " +
            "(1, @m1), (2, @m2), (3, @m3), (4, @m4);",
            new { m1 = LegacyV1Marker, m2 = LegacyV2Marker, m3 = LegacyV3Marker, m4 = LegacyV4Marker });

        // Rebuild AuditEntries under its true migration-1 legacy shape (auto-increment long Id, no
        // RecordBase columns) rather than a bare rename: a bare rename would carry over migration
        // 5's RecordBase columns (added after this test's InitialiseAsync() call already ran the
        // full migration chain), which didn't exist in a genuinely pre-migration-2 database.
        await conn.ExecuteAsync("""
            CREATE TABLE AuditEntries (
                Id          INTEGER PRIMARY KEY AUTOINCREMENT,
                TableName   TEXT    NOT NULL,
                RecordId    TEXT,
                Operation   TEXT    NOT NULL,
                Agent       TEXT,
                PerformedAt TEXT    NOT NULL
            );
            """);
        await conn.ExecuteAsync(
            "INSERT INTO AuditEntries (TableName, RecordId, Operation, Agent, PerformedAt) " +
            "SELECT TableName, RecordId, Operation, Agent, PerformedAt FROM Audit_Entry;");
        await conn.ExecuteAsync("DROP TABLE Audit_Entry;");
        await conn.ExecuteAsync("CREATE INDEX IX_AuditEntries_TableName_RecordId ON AuditEntries (TableName, RecordId);");
        await conn.ExecuteAsync("CREATE INDEX IX_AuditEntries_PerformedAt ON AuditEntries (PerformedAt);");

        // #253: Audit_Change/Import_Conflict/Import_Action/Import_SourceFileOverride are all created
        // by migration 2 (SinceV172), not migration 1: a genuinely pre-migration-2 database has none
        // of them yet. Migration 2's own CREATE TABLE IF NOT EXISTS statements are idempotent against
        // a table that never existed under their old (pre-rename) names, but migration 3's ALTER
        // TABLE ... RENAME TO is not: it fails outright if the final name is already taken. Dropping
        // these four here (instead of just leaving them under their post-#253 final names) is what
        // makes replaying migrations 2+3 from this fixture safe, the same way the AuditEntries rebuild
        // above is.
        await conn.ExecuteAsync("DROP TABLE Audit_Change;");
        await conn.ExecuteAsync("DROP TABLE Import_Conflict;");
        await conn.ExecuteAsync("DROP TABLE Import_Action;");
        await conn.ExecuteAsync("DROP TABLE Import_SourceFileOverride;");

        // #312/#81: same reasoning as the four drops above, for the two tables migrations 3-5 own.
        // This fixture reaches its "legacy" state by running the *full* migration chain and then
        // undoing it, so without these drops System_Notification still carries migration 5's already-
        // renamed Body column, and migration 5's ALTER TABLE ... RENAME COLUMN Message TO Body is no
        // more idempotent than migration 3's RENAME TO, failing outright on replay with
        // 'no such column: "Message"'. Dropping both restores a genuinely pre-migration-3 state.
        // System_AppVersion goes too: migration 4 creates it, and migration 5's AppVersionId FK
        // references it.
        await conn.ExecuteAsync("DROP TABLE IF EXISTS System_Notification;");
        await conn.ExecuteAsync("DROP TABLE IF EXISTS System_AppVersion;");
    }

    /// <summary>
    /// #155 regression guard: a genuine v1.7.2 legacy <c>SchemaVersion</c> table (4 rows: Init/
    /// ReseedGenres/ImportBatches/CreateAuditEntriesTable) must split correctly: versions 1-3 into
    /// <c>System_ConsumerSchemaVersion</c> (each timestamp preserved), version 4 renumbered to 1 in
    /// <c>System_SchemaVersion</c> (also preserved): <em>not</em> a bare rename that copies the raw
    /// value 4 straight into Data's counter. The original bug this guards against: with a bare
    /// rename, <c>dataCurrent</c> reads 4 immediately, and since Data's own migrations 2-4 today
    /// (<c>RenameAuditEntriesToSystemAuditEntries</c>, <c>CreateImportConflictsTable</c>,
    /// <c>CreateChangeLogTable</c>) numerically coincide with that value, all three were silently
    /// skipped as "already applied" even though none had ever actually run: leaving
    /// <c>AuditEntries</c> never renamed and <c>System_ImportConflicts</c>/<c>System_ChangeLog</c>
    /// never created, while <c>DataSchemaVersion</c> still reported "fully up to date" once the
    /// later migrations ran. This test's own table-existence assertions are the direct proof the fix
    /// closes that gap, not just that the version counters end up numerically correct.
    /// </summary>
    [TestMethod]
    public async Task InitialiseAsync_LegacyV172SchemaVersionTable_SplitsCorrectlyAndReplaysRemainingMigrations()
    {
        QuotinatorDatabaseInitializer db = CreateInitializer([]);
        await db.InitialiseAsync();
        await DowngradeToLegacyNamesAsync();

        // This database's domain tables are already fully migrated (from the InitialiseAsync() call
        // above), so exercising a genuine replay of Consumer's own migrations 4-11 against them
        // would hit real column/table conflicts: that end-to-end scenario against a truly
        // legacy-shaped v1.7.2 database is step 5's job (a real git-worktree snapshot), not this
        // unit test's. Passing an empty Consumer migration list here means Consumer has nothing to
        // replay against, so nothing can conflict; Data's own fixed migration list still applies
        // unconditionally regardless of what's passed here, so this still fully exercises the bug
        // this test guards against.
        QuotinatorDatabaseInitializer db2 = CreateInitializer([], migrations: [], useBaseline: false);
        await db2.InitialiseAsync();

        using SqliteConnection conn = new($"Data Source={_dbPath}");
        await conn.OpenAsync(TestContext.CancellationToken);

        int legacyCount = await conn.ExecuteScalarAsync<int>(
            "SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = 'SchemaVersion';");
        List<(int Version, string AppliedAt)> consumerRows = [.. (await conn.QueryAsync<(int Version, string AppliedAt)>(
            "SELECT Version, AppliedAt FROM System_ConsumerSchemaVersion ORDER BY Version;"))];
        List<(int Version, string AppliedAt)> dataRows = [.. (await conn.QueryAsync<(int Version, string AppliedAt)>(
            "SELECT Version, AppliedAt FROM System_SchemaVersion ORDER BY Version;"))];

        Assert.AreEqual(0, legacyCount, "The legacy SchemaVersion table must no longer exist after the split");

        Assert.HasCount(3, consumerRows, "Legacy versions 1-3 must land in System_ConsumerSchemaVersion, unrenumbered");
        Assert.AreEqual((1, LegacyV1Marker), consumerRows[0]);
        Assert.AreEqual((2, LegacyV2Marker), consumerRows[1]);
        Assert.AreEqual((3, LegacyV3Marker), consumerRows[2]);

        // dataRows also includes migration 2's own row by this point (db2.InitialiseAsync()
        // already replayed it, in the same call that ran the split): only row 1 is under test
        // here: it must carry legacy version 4's original marker, proving the split renumbered it
        // to 1 rather than leaving it at its raw legacy value of 4 (which, pre-#155, the
        // then-separate migrations 2-4 would have read as "already applied" and skipped: the
        // original bug).
        Assert.AreEqual(LegacyV4Marker, dataRows.Single(r => r.Version == 1).AppliedAt);

        // The actual bug symptom: these three tables must exist and be queryable: a bare rename
        // left them permanently missing on a real v1.7.2 upgrade despite DataSchemaVersion claiming
        // "up to date".
        foreach (string? table in new[] { "Audit_Entry", "Import_Conflict", "Audit_Change" })
        {
            int tableExists = await conn.ExecuteScalarAsync<int>(
                "SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = @table;", new { table });
            Assert.AreEqual(1, tableExists, $"{table} must exist after replaying the remaining Data migrations from a correctly-seeded starting point");
        }

        // Derived, not a literal: the claim is that the replay carried on past the seeded starting point
        // of 1 and that the reported version matches what was actually recorded. A hardcoded number
        // states neither, goes stale on the next migration, and invites a digit edit instead of a check.
        Assert.IsGreaterThan(1, db2.DataSchemaVersion,
            "Every Data-owned migration after the first should have replayed from the correctly-seeded starting point of 1");
        Assert.AreEqual(dataRows.Max(row => row.Version), db2.DataSchemaVersion,
            "The reported version must match the highest version actually recorded in System_SchemaVersion");
    }

    /// <summary>Replaying from a legacy v1.7.2 AuditEntries table renames it all the way to Audit_Entry (via migration 2's Audit_Entry then migration 3's domain-prefix rename) and preserves existing rows and both indexes.</summary>
    [TestMethod]
    public async Task InitialiseAsync_LegacyAuditEntriesTable_MigratesToAuditEntryWithRowsPreserved()
    {
        QuotinatorDatabaseInitializer db = CreateInitializer([]);
        await db.InitialiseAsync();
        await DowngradeToLegacyNamesAsync();

        using (SqliteConnection conn = new($"Data Source={_dbPath}"))
        {
            await conn.OpenAsync(TestContext.CancellationToken);
            await conn.ExecuteAsync(
                "INSERT INTO AuditEntries (TableName, RecordId, Operation, Agent, PerformedAt) " +
                "VALUES ('Quotes', 'test-id', 'Insert', @marker, '2026-01-01 00:00:00');",
                new { marker = MarkerValue });
        }

        // Empty Consumer migration list: see InitialiseAsync_LegacyV172SchemaVersionTable_... above
        // for why: this database's domain tables are already fully migrated, so a genuine replay of
        // Consumer's own migrations would hit real column/table conflicts unrelated to what this
        // test is actually about (Data migration 2's AuditEntries rename).
        QuotinatorDatabaseInitializer db2 = CreateInitializer([], migrations: [], useBaseline: false);
        await db2.InitialiseAsync();

        using SqliteConnection verifyConn = new($"Data Source={_dbPath}");
        await verifyConn.OpenAsync(TestContext.CancellationToken);
        int legacyCount = await verifyConn.ExecuteScalarAsync<int>(
            "SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = 'AuditEntries';");
        int preservedRow = await verifyConn.ExecuteScalarAsync<int>(
            "SELECT COUNT(*) FROM Audit_Entry WHERE Agent = @marker;", new { marker = MarkerValue });
        List<string> indexNames = [.. (await verifyConn.QueryAsync<string>(
            "SELECT name FROM sqlite_master WHERE type = 'index' AND tbl_name = 'Audit_Entry';"))];

        Assert.AreEqual(0, legacyCount, "The legacy AuditEntries table must no longer exist after replay");
        Assert.AreEqual(1, preservedRow, "The pre-existing audit row must survive the rename");
        Assert.Contains("IX_Audit_Entry_TableName_RecordId", indexNames, "TableName/RecordId index must exist under the final name");
        Assert.Contains("IX_Audit_Entry_PerformedAt", indexNames, "PerformedAt index must exist under the final name");
    }

    // ── Regression ────────────────────────────────────────────────────────────

    /// <summary>
    /// Regression test for issue #106: if the App schema version is rolled back to v2 while the
    /// underlying tables already have v3 columns (ImportBatchId), the recorded version no longer
    /// matches the actual schema: a genuine anomaly, not something InitialiseAsync should ever
    /// silently guess its way through. It must fail loudly (no structural check, no message-matching
    /// recovery), leave the database exactly as it was before the attempt (backup restored), and
    /// require an explicit Reset to resolve. Uses the forced-incremental path so App migrations are
    /// recorded one row per version (the baseline path records a single row, leaving nothing to roll
    /// back to "v2" from).
    /// </summary>
    /// <remarks>
    /// Deletes every version row from 3 upward, not just "the last few": <c>GetConsumerCurrentVersion</c>
    /// computes <c>MAX(Version)</c>, not row count, so leaving any higher-numbered row in place (e.g.
    /// deleting only 3 and 4) would leave the computed version at whatever the highest remaining row is
    /// and InitialiseAsync would see nothing pending to replay, defeating the whole scenario. Deleting 3
    /// upward drops MAX back to 2, reproducing the original #106 scenario regardless of how many
    /// migrations now exist above it.
    /// </remarks>
    [TestMethod]
    public async Task InitialiseAsync_PartialMigrationState_FailsSafelyAndRequiresExplicitReset()
    {
        QuotinatorDatabaseInitializer db = CreateInitializer([AllFilesBatch()]);
        await db.InitialiseForTestingAsync(forceIncremental: true);

        int countAfterInit = db.QuoteCount;

        using (SqliteConnection conn = new($"Data Source={_dbPath}"))
        {
            await conn.OpenAsync(TestContext.CancellationToken);
            await conn.ExecuteAsync("DELETE FROM System_ConsumerSchemaVersion WHERE Version >= 3;");
        }

        QuotinatorDatabaseInitializer db2 = CreateInitializer([AllFilesBatch()]);
        await Assert.ThrowsExactlyAsync<SqliteException>(() => db2.InitialiseAsync());

        using (SqliteConnection verifyConn = new($"Data Source={_dbPath}"))
        {
            await verifyConn.OpenAsync(TestContext.CancellationToken);
            int quoteCountAfterFailedAttempt = await verifyConn.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM Quotinator_Quote;");
            Assert.AreEqual(countAfterInit, quoteCountAfterFailedAttempt,
                "Database must be restored to its pre-attempt state after a failed migration, not left partially migrated");
        }

        QuotinatorDatabaseInitializer db3 = CreateInitializer([AllFilesBatch()]);
        await db3.ResetAsync();
        Assert.AreEqual(9, db3.SchemaVersion, "An explicit Reset must fully resolve the version/schema mismatch");
    }

    /// <summary>
    /// #374, verification row 27: a deliberately minimal fixture, not the bundled corpus (per the
    /// row's own text: "the test keeps failing if the corpus changes"). Builds a database at exactly
    /// v8 (Migration008 applied, Migration009 not yet), inserts a genuine
    /// <c>(QuoteText, SourceId)</c> duplicate directly while no unique index exists to reject it, then
    /// replays Migration009 alone against that pre-existing duplicate. Migration009's own dedup step
    /// (an <c>ORDER BY rowid ASC LIMIT 1</c> correlated subquery, chosen specifically to avoid
    /// <c>SqlAggregateGuard</c>'s CVE-2025-6965 heuristic: see the migration's own comment) must
    /// collapse the duplicate to one row before <c>CREATE UNIQUE INDEX</c> runs, or the migration
    /// itself would throw on the corpus's own real duplicate: exactly what step 7's implementation
    /// found live against <c>InitialiseAsync_AllSourceFiles_SeedsExpectedCounts</c>.
    /// </summary>
    [TestMethod]
    public async Task Migration009_DeduplicatesBeforeCreatingTheUniqueIndex()
    {
        IReadOnlyList<SchemaMigration> migrationsThroughV8 = [.. QuotinatorMigrations.All.Where(m => m.Version <= 8)];
        QuotinatorDatabaseInitializer dbAtV8 = CreateInitializer([], migrationsThroughV8, useBaseline: true);
        await dbAtV8.InitialiseForTestingAsync(forceIncremental: true);
        Assert.AreEqual(8, dbAtV8.SchemaVersion, "The fixture must stop exactly at v8, before Migration009 ever runs");

        string sourceId = Guid.NewGuid().ToString("D");
        string quoteIdA = Guid.NewGuid().ToString("D");
        string quoteIdB = Guid.NewGuid().ToString("D");
        string now = DateTime.UtcNow.ToString("yyyy-MM-dd HH:mm:ss");
        using (SqliteConnection conn = new($"Data Source={_dbPath}"))
        {
            await conn.OpenAsync(TestContext.CancellationToken);
            await conn.ExecuteAsync(
                "INSERT INTO Quotinator_Source (Id, Title, Type, DateCreated, IsDeleted) VALUES (@sourceId, 'Fixture Film', 'Movie', @now, 0);",
                new { sourceId, now });
            await conn.ExecuteAsync(
                "INSERT INTO Quotinator_Quote (Id, QuoteText, OriginalLanguage, SourceId, DateCreated, IsDeleted) VALUES (@id, @text, 'en', @sourceId, @now, 0);",
                new { id = quoteIdA, text = "A duplicated line.", sourceId, now });
            await conn.ExecuteAsync(
                "INSERT INTO Quotinator_Quote (Id, QuoteText, OriginalLanguage, SourceId, DateCreated, IsDeleted) VALUES (@id, @text, 'en', @sourceId, @now, 0);",
                new { id = quoteIdB, text = "A duplicated line.", sourceId, now });
        }

        QuotinatorDatabaseInitializer dbToV9 = CreateInitializer([], QuotinatorMigrations.All, useBaseline: true);
        await dbToV9.InitialiseForTestingAsync(forceIncremental: true);

        Assert.AreEqual(9, dbToV9.SchemaVersion, "Migration009 must complete, not throw on the pre-existing duplicate");
        using SqliteConnection verifyConn = new($"Data Source={_dbPath}");
        await verifyConn.OpenAsync(TestContext.CancellationToken);
        int remaining = await verifyConn.ExecuteScalarAsync<int>(
            "SELECT COUNT(*) FROM Quotinator_Quote WHERE QuoteText = @text AND SourceId = @sourceId;",
            new { text = "A duplicated line.", sourceId });
        Assert.AreEqual(1, remaining, "The duplicate must be collapsed to one row before the unique index is created");
        List<string> indexNames = [.. (await verifyConn.QueryAsync<string>(
            "SELECT name FROM sqlite_master WHERE type = 'index' AND tbl_name = 'Quotinator_Quote';"))];
        Assert.Contains("UX_Quotinator_Quote_QuoteText_SourceId", indexNames, "The unique index must exist after Migration009");
    }

    /// <summary>
    /// Found live during #254's own T1 pass: migration version tracking only sees a pending
    /// migration when the recorded count is behind the current count: rewriting an unreleased
    /// migration's content in place (same slot, same final count) leaves an already-migrated-once
    /// database reading as "up to date" even though its actual on-disk schema no longer matches what
    /// the new content produces. Migrations skip cleanly in that case (nothing pending, no backup
    /// needed), but seeding runs unconditionally on every startup (a cheap existence/count check even
    /// when there is nothing to seed) and has no equivalent "is this even safe to attempt" signal to
    /// key off: the mismatch can only surface once the check actually queries the live tables. Before
    /// this fix, that left <c>OnInitialisedAsync</c> with zero exception safety net, unlike the
    /// migration phase's own backup/restore/rethrow. This test doesn't reproduce the exact version-
    /// count blind spot (that requires two different migration *contents* under the same *count*,
    /// awkward to construct here): it reproduces the general class the fix actually covers: seeding
    /// throwing on an already-migrated (non-baseline) database, for any reason.
    /// <para>
    /// #305: this dropped the quote table, which the integrity check now finds before seeding starts.
    /// Seeding is made pending by emptying the genre table instead, and fails on a trigger the check
    /// reports as extra, so the backstop is still reached by a failure the check cannot foresee.
    /// </para>
    /// </summary>
    [TestMethod]
    public async Task InitialiseAsync_SeedingFailsOnAlreadyMigratedDatabase_BacksUpFirstAndRethrows()
    {
        QuotinatorDatabaseInitializer db = CreateInitializer([AllFilesBatch()]);
        await db.InitialiseAsync();
        Assert.IsGreaterThan(0, db.QuoteCount, "Precondition: the first InitialiseAsync call must have actually seeded data");

        using (SqliteConnection conn = new($"Data Source={_dbPath}"))
        {
            await conn.OpenAsync(TestContext.CancellationToken);
            await conn.ExecuteAsync("DELETE FROM Quotinator_QuoteGenre;");
            await conn.ExecuteAsync(RefuseGenreInsertsTrigger);
        }

        Directory.CreateDirectory(_backups);
        int backupCountBefore = Directory.GetFiles(_backups, "*.db").Length;

        QuotinatorDatabaseInitializer db2 = CreateInitializer([AllFilesBatch()]);
        await Assert.ThrowsExactlyAsync<SqliteException>(() => db2.InitialiseAsync());

        int backupCountAfter = Directory.GetFiles(_backups, "*.db").Length;
        Assert.AreEqual(backupCountBefore + 1, backupCountAfter,
            "A seeding failure on an already-migrated (non-baseline) database must take exactly one backup before attempting to seed");
    }

    // ── #143: migration ownership split + baseline schema ─────────────────────

    private (QuotinatorDatabaseInitializer Db, string DbPath) CreateForcedIncrementalInitializer()
    {
        string dbPath = Path.Combine(_tempDir.Path, $"test_incremental_{Guid.NewGuid():N}.db");
        return (QuotinatorTestInitializer.Create(dbPath, _backups), dbPath);
    }

    private static async Task<List<string>> DumpTableSchemaAsync(SqliteConnection conn, string table)
    {
        List<string> lines = [];

        IEnumerable<(int cid, string name, string type, int notnull, string? dflt_value, int pk)> columns = await conn.QueryAsync<(int cid, string name, string type, int notnull, string? dflt_value, int pk)>(
            $"SELECT cid, name, type, [notnull], dflt_value, pk FROM pragma_table_info('{table}');");
        foreach ((int cid, string? name, string? type, int notnull, string? dflt_value, int pk) in columns.OrderBy(c => c.cid))
            lines.Add($"COL {cid} {name} {type} notnull={notnull} default={dflt_value} pk={pk}");

        IEnumerable<(string name, int unique)> indexes = await conn.QueryAsync<(string name, int unique)>(
            $"SELECT name, [unique] FROM pragma_index_list('{table}');");
        foreach ((string? name, int unique) in indexes.OrderBy(i => i.name))
        {
            IEnumerable<(int seqno, string? name)> idxCols = await conn.QueryAsync<(int seqno, string? name)>(
                $"SELECT seqno, name FROM pragma_index_info('{name}');");
            string colList = string.Join(",", idxCols.OrderBy(c => c.seqno).Select(c => c.name));
            lines.Add($"IDX {name} unique={unique} cols=({colList})");
        }

        return lines;
    }

    private static readonly string[] ConsumerDomainTables =
        ["Import_Batch", "Quotinator_Source", "Quotinator_SourceTranslation", "Quotinator_Character", "Quotinator_CharacterTranslation",
         "Quotinator_Person", "Quotinator_Quote", "Quotinator_QuoteTranslation", "Quotinator_QuoteGenre",
         "Quotinator_Conversation", "Quotinator_ConversationLine", "Quotinator_StageDirection", "Quotinator_StageDirectionTranslation",
         "Quotinator_SoundCue", "Quotinator_SoundCueTranslation",
         "Quotinator_Universe", "Quotinator_Series", "Quotinator_Season", "Quotinator_CharacterSource"];

    /// <summary>#375: a seasons[] declaration plus a sources[] entry naming its ordinal links the Source to that Season.</summary>
    [TestMethod]
    public async Task ImportingASourceWithASeasonNumber_LinksItToThatSeason()
    {
        string file = Path.Combine(_tempDir.Path, "seasons.json");
        File.WriteAllText(file,
            """
            {"quotes":[],
             "series":[{"name":"Avatar: The Last Airbender"}],
             "seasons":[{"number":1,"seriesName":"Avatar: The Last Airbender","title":"Book One","subtitle":"Water"}],
             "sources":[{"title":"The Boy in the Iceberg","type":"tv","date":"2005-02-21","seriesName":"Avatar: The Last Airbender","seasonNumber":1}]}
            """);

        QuotinatorDatabaseInitializer db = CreateInitializer(
            [new SeedBatch([new SeedFile(file, null)], ManifestPolicy.HardcodedDefault, "season-test")]);
        await db.InitialiseAsync();

        using SqliteConnection conn = new($"Data Source={_dbPath}");
        await conn.OpenAsync(TestContext.CancellationToken);

        (int Number, string? Title, string? Subtitle)? season =
            await conn.QuerySingleOrDefaultAsync<(int, string?, string?)?>(
                "SELECT se.Number, se.Title, se.Subtitle FROM Quotinator_Source s "
                + "JOIN Quotinator_Season se ON se.Id = s.SeasonId AND se.IsDeleted = 0 "
                + "WHERE s.Title = 'The Boy in the Iceberg' AND s.IsDeleted = 0;");

        Assert.IsNotNull(season, "The Source was not linked to a Season.");
        Assert.AreEqual(1, season.Value.Number);
        Assert.AreEqual("Book One", season.Value.Title);
        Assert.AreEqual("Water", season.Value.Subtitle);
    }

    /// <summary>#375: the control: the Season link is optional, and a Source that names no ordinal gets none.</summary>
    [TestMethod]
    public async Task ImportingASourceWithNoSeasonNumber_LinksItToNoSeason()
    {
        string file = Path.Combine(_tempDir.Path, "no-season.json");
        File.WriteAllText(file,
            """
            {"quotes":[],
             "series":[{"name":"Avatar: The Last Airbender"}],
             "seasons":[{"number":1,"seriesName":"Avatar: The Last Airbender","title":"Book One","subtitle":"Water"}],
             "sources":[{"title":"Avatar: The Last Airbender","type":"tv","seriesName":"Avatar: The Last Airbender"}]}
            """);

        QuotinatorDatabaseInitializer db = CreateInitializer(
            [new SeedBatch([new SeedFile(file, null)], ManifestPolicy.HardcodedDefault, "season-test")]);
        await db.InitialiseAsync();

        using SqliteConnection conn = new($"Data Source={_dbPath}");
        await conn.OpenAsync(TestContext.CancellationToken);

        string? seasonId = await conn.ExecuteScalarAsync<string?>(
            "SELECT SeasonId FROM Quotinator_Source WHERE Title = 'Avatar: The Last Airbender' AND IsDeleted = 0;");
        Assert.IsNull(seasonId, "A Source naming no season must not be linked to one.");

        int seasons = await conn.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM Quotinator_Season WHERE IsDeleted = 0;");
        Assert.AreEqual(1, seasons, "The declared season must still be created: declaring it and linking to it are separate.");
    }

    /// <summary>#375: two series each with a season 1 are two distinct seasons. A globally unique key would collapse them.</summary>
    [TestMethod]
    public async Task TwoSeriesEachWithSeasonOne_AreDistinctSeasons()
    {
        string file = Path.Combine(_tempDir.Path, "two-series.json");
        File.WriteAllText(file,
            """
            {"quotes":[],
             "series":[{"name":"Avatar: The Last Airbender"},{"name":"Mr. Robot"}],
             "seasons":[{"number":1,"seriesName":"Avatar: The Last Airbender","title":"Book One","subtitle":"Water"},
                        {"number":1,"seriesName":"Mr. Robot"}],
             "sources":[]}
            """);

        QuotinatorDatabaseInitializer db = CreateInitializer(
            [new SeedBatch([new SeedFile(file, null)], ManifestPolicy.HardcodedDefault, "season-test")]);
        await db.InitialiseAsync();

        using SqliteConnection conn = new($"Data Source={_dbPath}");
        await conn.OpenAsync(TestContext.CancellationToken);

        int count = await conn.ExecuteScalarAsync<int>(
            "SELECT COUNT(*) FROM Quotinator_Season WHERE Number = 1 AND IsDeleted = 0;");
        Assert.AreEqual(2, count, "Season 1 of two different series must be two rows: the natural key is (SeriesId, Number).");
    }

    /// <summary>
    /// #375: a later file's quote backfilling a Source's Date must not clear its Season link. Found
    /// while wiring the apply path: <c>Sql.Sources.UpdateFieldsById</c> writes every field it names, and
    /// the quote-driven backfill builds its payload from <c>SelectExistingByTitleAndType</c>, which did
    /// not return SeasonId, so the write would have set it to NULL. No compiler error, no failing test,
    /// just a silently dropped link on the next import that touched the row.
    /// </summary>
    [TestMethod]
    public async Task AQuoteBackfillingASourcesDate_KeepsItsSeasonLink()
    {
        string referenceFile = Path.Combine(_tempDir.Path, "reference.json");
        string quoteFile     = Path.Combine(_tempDir.Path, "later-quote.json");

        File.WriteAllText(referenceFile,
            """
            {"quotes":[],
             "series":[{"name":"Avatar: The Last Airbender"}],
             "seasons":[{"number":1,"seriesName":"Avatar: The Last Airbender","title":"Book One","subtitle":"Water"}],
             "sources":[{"title":"The Boy in the Iceberg","type":"tv","seriesName":"Avatar: The Last Airbender","seasonNumber":1}]}
            """);
        File.WriteAllText(quoteFile,
            """
            {"quotes":[{"id":"e2222222-2222-4222-8222-222222222222","quote":"Giant light beams.","originalLanguage":"en","source":"The Boy in the Iceberg","date":"2005-02-21","character":null,"author":null,"type":"tv","genres":[],"translations":{}}],"sources":[]}
            """);

        QuotinatorDatabaseInitializer db = CreateInitializer(
            [new SeedBatch([new SeedFile(referenceFile, null), new SeedFile(quoteFile, null)], ManifestPolicy.HardcodedDefault, "season-backfill")]);
        await db.InitialiseAsync();

        using SqliteConnection conn = new($"Data Source={_dbPath}");
        await conn.OpenAsync(TestContext.CancellationToken);

        (string? date, string? seasonId) = await conn.QuerySingleAsync<(string?, string?)>(
            "SELECT Date, SeasonId FROM Quotinator_Source WHERE Title = 'The Boy in the Iceberg' AND IsDeleted = 0;");

        Assert.AreEqual("2005-02-21", date, "The quote must still backfill the Source's date: the control for the assertion below.");
        Assert.IsNotNull(seasonId, "Backfilling the date must not clear the Season link.");
    }

    /// <summary>
    /// #375: the bundled seasons file seeds the whole chain: Universe, Series, its three Seasons, the
    /// episode Source linked to Book One, and the quote attached to that episode. Verified against the
    /// real `data/sources/quotinator-seasons.json` rather than a fixture, because the point of the file
    /// is that curated reference data arrives ahead of the bulk import and actually resolves.
    /// </summary>
    [TestMethod]
    public async Task InitialiseAsync_BundledSeasonsFile_SeedsTheWholeChain()
    {
        QuotinatorDatabaseInitializer db = CreateInitializer(
            [new SeedBatch([new SeedFile(Path.Combine(SourcesDir, "quotinator-seasons.json"), null)],
                ManifestPolicy.HardcodedDefault, "bundled sources")]);
        await db.InitialiseAsync();

        using SqliteConnection conn = new($"Data Source={_dbPath}");
        await conn.OpenAsync(TestContext.CancellationToken);

        List<(int Number, string? Title, string? Subtitle)> seasons =
        [
            .. await conn.QueryAsync<(int, string?, string?)>(
                "SELECT se.Number, se.Title, se.Subtitle FROM Quotinator_Season se "
                + "JOIN Quotinator_Series s ON s.Id = se.SeriesId AND s.IsDeleted = 0 "
                + "WHERE s.Name = 'Avatar: The Last Airbender' AND se.IsDeleted = 0 ORDER BY se.Number;")
        ];

        Assert.HasCount(3, seasons, "Avatar's three books must all be declared.");
        Assert.AreEqual((1, "Book One", "Water"), seasons[0]);
        Assert.AreEqual((3, "Book Three", "Fire"), seasons[2]);

        (string Title, int Number)? episode = await conn.QuerySingleOrDefaultAsync<(string, int)?>(
            "SELECT src.Title, se.Number FROM Quotinator_Source src "
            + "JOIN Quotinator_Season se ON se.Id = src.SeasonId AND se.IsDeleted = 0 "
            + "WHERE src.Title = 'The Boy in the Iceberg' AND src.IsDeleted = 0;");
        Assert.IsNotNull(episode, "The episode Source must be linked to its Season.");
        Assert.AreEqual(1, episode.Value.Number, "The Boy in the Iceberg belongs to Book One.");

        string? character = await conn.ExecuteScalarAsync<string?>(
            "SELECT c.Name FROM Quotinator_Quote q "
            + "JOIN Quotinator_Source src ON src.Id = q.SourceId AND src.IsDeleted = 0 "
            + "JOIN Quotinator_Character c ON c.Id = q.CharacterId AND c.IsDeleted = 0 "
            + "WHERE src.Title = 'The Boy in the Iceberg' AND q.IsDeleted = 0;");
        Assert.AreEqual("Sokka", character, "The quote must attach to the episode, with its speaker.");
    }

    /// <summary>
    /// #375: every quote id in the bundled seasons file is the one <see cref="QuoteIdentity.StableId"/>
    /// derives from its own text and source: never hand-authored. An invented UUID would import once
    /// and then diverge from whatever a converter or a re-import computes for the same quote,
    /// duplicating the row instead of matching it.
    /// </summary>
    [TestMethod]
    public void BundledSeasonsFile_QuoteIdsAreDerived_NotHandAuthored()
    {
        using JsonDocument doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(SourcesDir, "quotinator-seasons.json")));

        foreach (JsonElement quote in doc.RootElement.GetProperty("quotes").EnumerateArray())
        {
            string id       = quote.GetProperty("id").GetString()!;
            string text     = quote.GetProperty("quote").GetString()!;
            string source   = quote.GetProperty("source").GetString()!;
            string expected = QuoteIdentity.StableId(text, source);

            Assert.AreEqual(expected, id, StringComparer.OrdinalIgnoreCase,
                $"Quote id must be QuoteIdentity.StableId(quote, source), not hand-authored. Expected '{expected}'.");
        }
    }

    /// <summary>
    /// #375: a Season is found by its natural key regardless of the stored SeriesId's casing: the
    /// case-insensitive-by-default rule, which matters for rows written before ADR 012's canonicalization.
    /// The fixture id contains hex letters on purpose; a digits-only GUID would match either way and
    /// prove nothing.
    /// </summary>
    [TestMethod]
    public async Task SeasonNaturalKeyLookup_IsCaseInsensitiveOnSeriesId()
    {
        QuotinatorDatabaseInitializer db = CreateInitializer([]);
        await db.InitialiseAsync();

        const string lowerSeriesId = "9a02c1dc-8a7f-1f4e-9b90-3229f4c2a361";
        string upperSeriesId = lowerSeriesId.ToUpperInvariant();
        Assert.AreNotEqual(lowerSeriesId, upperSeriesId, StringComparer.Ordinal,
            "Fixture guard: the id must contain hex letters, or this test proves nothing.");

        using SqliteConnection conn = new($"Data Source={_dbPath}");
        await conn.OpenAsync(TestContext.CancellationToken);

        string now = DateTime.UtcNow.ToString("yyyy-MM-dd HH:mm:ss");
        await conn.ExecuteAsync("PRAGMA foreign_keys = OFF;");
        await conn.ExecuteAsync(
            "INSERT INTO Quotinator_Season (Id, Number, SeriesId, DateCreated, IsDeleted, CompletenessStatus, NoValueKnown) "
            + "VALUES (@id, 1, @seriesId, @now, 0, 'Incomplete', '[]');",
            new { id = Guid.NewGuid().ToString("D"), seriesId = upperSeriesId, now });

        Guid? found = await conn.ExecuteScalarAsync<Guid?>(
            Quotinator.Core.Queries.Sql.Season.SelectIdBySeriesAndNumber,
            new { seriesId = lowerSeriesId, number = 1 });

        Assert.IsNotNull(found, "A Season stored under an upper-cased SeriesId must still be found by its lower-cased form.");
    }

    /// <summary>#375: seasons change nothing for material that has none. A movie quote seeds exactly as before.</summary>
    [TestMethod]
    public async Task ImportingAMovieQuote_IsUnaffectedBySeasonSupport()
    {
        string file = Path.Combine(_tempDir.Path, "movie.json");
        File.WriteAllText(file,
            """
            {"quotes":[{"id":"e1111111-1111-4111-8111-111111111111","quote":"A test line.","originalLanguage":"en","source":"Casablanca","date":"1942","character":null,"author":null,"type":"movie","genres":[],"translations":{}}],"sources":[]}
            """);

        QuotinatorDatabaseInitializer db = CreateInitializer(
            [new SeedBatch([new SeedFile(file, null)], ManifestPolicy.HardcodedDefault, "movie-test")]);
        await db.InitialiseAsync();

        using SqliteConnection conn = new($"Data Source={_dbPath}");
        await conn.OpenAsync(TestContext.CancellationToken);

        string? seasonId = await conn.ExecuteScalarAsync<string?>(
            "SELECT SeasonId FROM Quotinator_Source WHERE Title = 'Casablanca' AND IsDeleted = 0;");
        Assert.IsNull(seasonId, "A movie has no season.");

        int quotes = await conn.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM Quotinator_Quote WHERE IsDeleted = 0;");
        Assert.AreEqual(1, quotes, "The quote must still seed: season support must not disturb material that has no seasons.");
    }

    /// <summary>
    /// #375: the Season table exists with its own columns and, crucially, the per-parent natural key.
    /// Asserted explicitly rather than left to the drift test below: with no table in either path the
    /// two agree trivially and the comparison passes while proving nothing.
    /// </summary>
    [TestMethod]
    public async Task Season_TableExists_WithItsColumnsAndPerParentNaturalKey()
    {
        QuotinatorDatabaseInitializer db = CreateInitializer([]);
        await db.InitialiseAsync();

        using SqliteConnection conn = new($"Data Source={_dbPath}");
        await conn.OpenAsync(TestContext.CancellationToken);

        List<string> schema = await DumpTableSchemaAsync(conn, "Quotinator_Season");
        Assert.IsNotEmpty(schema, "Quotinator_Season does not exist.");

        IEnumerable<string> columns = await conn.QueryAsync<string>("SELECT name FROM pragma_table_info('Quotinator_Season');");
        List<string> actual = [.. columns];
        foreach (string expected in new[] { "Id", "Number", "Title", "Subtitle", "SeriesId", "ImportBatchId", "CompletenessStatus", "NoValueKnown" })
            Assert.Contains(expected, actual, $"Quotinator_Season is missing the '{expected}' column.");

        Assert.Contains(
            line => line.StartsWith("IDX", StringComparison.Ordinal)
                    && line.Contains("unique=1", StringComparison.Ordinal)
                    && line.Contains("SeriesId", StringComparison.Ordinal)
                    && line.Contains("Number", StringComparison.Ordinal),
            schema,
            "Quotinator_Season needs UNIQUE (SeriesId, Number): a globally unique Name cannot work for an "
            + $"ordinal that only means something within its parent. Indexes found: {string.Join(" | ", schema.Where(l => l.StartsWith("IDX", StringComparison.Ordinal)))}");
    }

    /// <summary>#375: a Source may belong to a Season, alongside its existing Series link.</summary>
    [TestMethod]
    public async Task Source_HasANullableSeasonLink()
    {
        QuotinatorDatabaseInitializer db = CreateInitializer([]);
        await db.InitialiseAsync();

        using SqliteConnection conn = new($"Data Source={_dbPath}");
        await conn.OpenAsync(TestContext.CancellationToken);

        IEnumerable<(string name, int notnull)> columns =
            await conn.QueryAsync<(string, int)>("SELECT name, \"notnull\" FROM pragma_table_info('Quotinator_Source');");
        List<(string name, int notnull)> actual = [.. columns];

        List<(string name, int notnull)> seasonIdColumn = [.. actual.Where(c => c.name == "SeasonId")];
        Assert.IsNotEmpty(seasonIdColumn, $"Quotinator_Source is missing SeasonId. Columns: {string.Join(", ", actual.Select(c => c.name))}");
        Assert.AreEqual(0, seasonIdColumn[0].notnull, "SeasonId must be nullable: a Source with no Season is the ordinary case.");
    }

    /// <summary>
    /// #375: the control for the two rows above: a quote still resolves a Source unconditionally.
    /// A nullable quote parent was considered and rejected; this fails the moment SourceId becomes
    /// nullable or the quote read path stops requiring a Source.
    /// </summary>
    [TestMethod]
    public async Task Quote_StillRequiresASource()
    {
        QuotinatorDatabaseInitializer db = CreateInitializer([]);
        await db.InitialiseAsync();

        using SqliteConnection conn = new($"Data Source={_dbPath}");
        await conn.OpenAsync(TestContext.CancellationToken);

        int notnull = await conn.ExecuteScalarAsync<int>(
            "SELECT \"notnull\" FROM pragma_table_info('Quotinator_Quote') WHERE name = 'SourceId';");

        Assert.AreEqual(1, notnull, "Quote.SourceId must stay NOT NULL: every quote attaches to the nearest Source we can identify.");
        Assert.Contains("JOIN Quotinator_Source", Quotinator.Core.Queries.Sql.Quotes.SelectRawById(),
            "The quote read path must keep requiring a Source rather than left-joining one.");
    }

    /// <summary>
    /// QuotinatorMigrations.Baseline must produce the exact same schema, table by table, as
    /// replaying QuotinatorMigrations.All incrementally. Comparison uses PRAGMA table_info/
    /// index_list/index_info rather than raw sqlite_master text, since hand-formatted baseline SQL
    /// and migration-assembled SQL (e.g. Sources' ImportBatchId appended via ALTER TABLE) would
    /// differ textually even when semantically identical.
    /// </summary>
    [TestMethod]
    public async Task Baseline_And_IncrementalReplay_ProduceIdenticalConsumerSchema()
    {
        QuotinatorDatabaseInitializer dbA = CreateInitializer([]);
        await dbA.InitialiseAsync();

        (QuotinatorDatabaseInitializer dbB, string dbPathB) = CreateForcedIncrementalInitializer();
        await dbB.InitialiseForTestingAsync(forceIncremental: true);

        using SqliteConnection connA = new($"Data Source={_dbPath}");
        await connA.OpenAsync(TestContext.CancellationToken);
        using SqliteConnection connB = new($"Data Source={dbPathB}");
        await connB.OpenAsync(TestContext.CancellationToken);

        foreach (string table in ConsumerDomainTables)
        {
            List<string> schemaA = await DumpTableSchemaAsync(connA, table);
            List<string> schemaB = await DumpTableSchemaAsync(connB, table);
            Assert.AreSequenceEqual(schemaB, schemaA, $"Table '{table}' schema differs between the baseline and incremental paths: " +
                "update QuotinatorMigrations.Baseline to match QuotinatorMigrations.All's final result.");
        }
    }

    /// <summary>
    /// PRAGMA table_info/index_list do not capture CHECK constraint text, so a baseline that
    /// silently dropped 'UserSeed' from ImportBatches.Type's constraint (or introduced a typo)
    /// would pass the structural schema comparison above undetected. This behavioural round-trip
    /// closes that gap for all three CHECK-constrained columns.
    /// </summary>
    [TestMethod]
    public async Task Baseline_And_IncrementalReplay_AcceptSameCheckConstraintValues()
    {
        QuotinatorDatabaseInitializer dbA = CreateInitializer([]);
        await dbA.InitialiseAsync();

        (QuotinatorDatabaseInitializer dbB, string dbPathB) = CreateForcedIncrementalInitializer();
        await dbB.InitialiseForTestingAsync(forceIncremental: true);

        using SqliteConnection connA = new($"Data Source={_dbPath}");
        await connA.OpenAsync(TestContext.CancellationToken);
        using SqliteConnection connB = new($"Data Source={dbPathB}");
        await connB.OpenAsync(TestContext.CancellationToken);

        foreach (SqliteConnection? conn in new[] { connA, connB })
        {
            // QuoteGenres.QuoteId is a FK to Quotes(Id): irrelevant to the CHECK constraint being
            // tested here, so disable enforcement rather than seed a matching Quotes row.
            await conn.ExecuteAsync("PRAGMA foreign_keys = OFF;");

            string now = DateTime.UtcNow.ToString("yyyy-MM-dd HH:mm:ss");

            await conn.ExecuteAsync(
                "INSERT INTO Import_Batch (Id, Name, Type, ImportedAt, RecordCount, DateCreated, IsDeleted) " +
                "VALUES (@id, 'check-test.json', 'UserSeed', @now, 0, @now, 0);",
                new { id = Guid.NewGuid().ToString(), now });

            await Assert.ThrowsExactlyAsync<SqliteException>(() => conn.ExecuteAsync(
                "INSERT INTO Import_Batch (Id, Name, Type, ImportedAt, RecordCount, DateCreated, IsDeleted) " +
                "VALUES (@id, 'bad.json', 'NotARealType', @now, 0, @now, 0);",
                new { id = Guid.NewGuid().ToString(), now }));

            // #150, ADR 008: ImportBatches.ConflictPolicy's CHECK constraint.
            await conn.ExecuteAsync(
                "INSERT INTO Import_Batch (Id, Name, Type, ImportedAt, RecordCount, DateCreated, IsDeleted, ConflictPolicy) " +
                "VALUES (@id, 'check-test-policy.json', 'Import', @now, 0, @now, 0, 'NewestWins');",
                new { id = Guid.NewGuid().ToString(), now });

            await Assert.ThrowsExactlyAsync<SqliteException>(() => conn.ExecuteAsync(
                "INSERT INTO Import_Batch (Id, Name, Type, ImportedAt, RecordCount, DateCreated, IsDeleted, ConflictPolicy) " +
                "VALUES (@id, 'bad-policy.json', 'Import', @now, 0, @now, 0, 'NotARealPolicy');",
                new { id = Guid.NewGuid().ToString(), now }));

            await conn.ExecuteAsync(
                "INSERT INTO Import_Batch (Id, Name, Type, ImportedAt, RecordCount, DateCreated, IsDeleted, Status) " +
                "VALUES (@id, 'check-test-staged.json', 'Import', @now, 0, @now, 0, 'Staged');",
                new { id = Guid.NewGuid().ToString(), now });

            await Assert.ThrowsExactlyAsync<SqliteException>(() => conn.ExecuteAsync(
                "INSERT INTO Import_Batch (Id, Name, Type, ImportedAt, RecordCount, DateCreated, IsDeleted, Status) " +
                "VALUES (@id, 'bad-status.json', 'Import', @now, 0, @now, 0, 'NotARealStatus');",
                new { id = Guid.NewGuid().ToString(), now }));

            await conn.ExecuteAsync(
                "INSERT INTO Quotinator_Source (Id, Title, Type, DateCreated, IsDeleted) VALUES (@id, 'CheckTest', 'Person', @now, 0);",
                new { id = Guid.NewGuid().ToString(), now });

            await conn.ExecuteAsync(
                "INSERT INTO Quotinator_QuoteGenre (Id, QuoteId, Genre, DateCreated, IsDeleted) " +
                "VALUES (@id, @quoteId, 'SciFi', @now, 0);",
                new { id = Guid.NewGuid().ToString(), quoteId = Guid.NewGuid().ToString(), now });

            // ConversationLines carries two independent CHECK constraints (#67): a simple
            // LineType-membership CHECK (ADR 008) and a separate cross-field CHECK enforcing that
            // exactly the FK matching LineType is populated. Both are exercised here.
            string quoteLineId = Guid.NewGuid().ToString();
            await conn.ExecuteAsync(
                "INSERT INTO Quotinator_ConversationLine (Id, ConversationId, [Order], LineType, QuoteId, DateCreated, IsDeleted) " +
                "VALUES (@id, @conversationId, 1, 'Quote', @quoteId, @now, 0);",
                new { id = quoteLineId, conversationId = Guid.NewGuid().ToString(), quoteId = Guid.NewGuid().ToString(), now });

            await Assert.ThrowsExactlyAsync<SqliteException>(() => conn.ExecuteAsync(
                "INSERT INTO Quotinator_ConversationLine (Id, ConversationId, [Order], LineType, QuoteId, DateCreated, IsDeleted) " +
                "VALUES (@id, @conversationId, 2, 'NotARealLineType', @quoteId, @now, 0);",
                new { id = Guid.NewGuid().ToString(), conversationId = Guid.NewGuid().ToString(), quoteId = Guid.NewGuid().ToString(), now }));

            await Assert.ThrowsExactlyAsync<SqliteException>(() => conn.ExecuteAsync(
                "INSERT INTO Quotinator_ConversationLine (Id, ConversationId, [Order], LineType, StageDirectionId, DateCreated, IsDeleted) " +
                "VALUES (@id, @conversationId, 3, 'Quote', @stageDirectionId, @now, 0);",
                new { id = Guid.NewGuid().ToString(), conversationId = Guid.NewGuid().ToString(), stageDirectionId = Guid.NewGuid().ToString(), now }));
        }
    }

    // ── #67: Conversations schema ──────────────────────────────────────────────

    private static readonly string[] ConversationTablesWithRecordBase =
        ["Quotinator_Conversation", "Quotinator_ConversationLine", "Quotinator_StageDirection", "Quotinator_StageDirectionTranslation",
         "Quotinator_SoundCue", "Quotinator_SoundCueTranslation"];

    /// <summary>Every table added by #67 carries RecordBase's four audit columns: ADR 002 applies without exception, including the line/junction table and both translation tables.</summary>
    [TestMethod]
    public async Task ConversationTables_AllHaveRecordBaseColumns()
    {
        QuotinatorDatabaseInitializer db = CreateInitializer([]);
        await db.InitialiseAsync();

        using SqliteConnection conn = new($"Data Source={_dbPath}");
        await conn.OpenAsync(TestContext.CancellationToken);

        foreach (string table in ConversationTablesWithRecordBase)
        {
            HashSet<string> columns = (await conn.QueryAsync<string>(
                $"SELECT name FROM pragma_table_info('{table}');")).ToHashSet(StringComparer.OrdinalIgnoreCase);

            foreach (string? recordBaseColumn in new[] { "Id", "DateCreated", "DateModified", "DateDeleted", "IsDeleted" })
                Assert.Contains(recordBaseColumn, columns, $"{table} is missing RecordBase column {recordBaseColumn}");
        }
    }

    /// <summary><c>UNIQUE (ConversationId, Order)</c> rejects a second line at an already-used position.</summary>
    [TestMethod]
    public async Task ConversationLines_UniqueConstraint_RejectsDuplicateOrder()
    {
        QuotinatorDatabaseInitializer db = CreateInitializer([]);
        await db.InitialiseAsync();

        using SqliteConnection conn = new($"Data Source={_dbPath}");
        await conn.OpenAsync(TestContext.CancellationToken);
        await conn.ExecuteAsync("PRAGMA foreign_keys = OFF;");

        string now            = DateTime.UtcNow.ToString("yyyy-MM-dd HH:mm:ss");
        string conversationId = Guid.NewGuid().ToString();

        await conn.ExecuteAsync(
            "INSERT INTO Quotinator_ConversationLine (Id, ConversationId, [Order], LineType, QuoteId, DateCreated, IsDeleted) " +
            "VALUES (@id, @conversationId, 1, 'Quote', @quoteId, @now, 0);",
            new { id = Guid.NewGuid().ToString(), conversationId, quoteId = Guid.NewGuid().ToString(), now });

        await Assert.ThrowsExactlyAsync<SqliteException>(() => conn.ExecuteAsync(
            "INSERT INTO Quotinator_ConversationLine (Id, ConversationId, [Order], LineType, QuoteId, DateCreated, IsDeleted) " +
            "VALUES (@id, @conversationId, 1, 'Quote', @quoteId, @now, 0);",
            new { id = Guid.NewGuid().ToString(), conversationId, quoteId = Guid.NewGuid().ToString(), now }));
    }

    /// <summary><c>UNIQUE (StageDirectionId, Language)</c> and <c>UNIQUE (SoundCueId, Language)</c> reject a second translation in the same language.</summary>
    [TestMethod]
    public async Task TranslationTables_UniqueConstraint_RejectsDuplicateLanguage()
    {
        QuotinatorDatabaseInitializer db = CreateInitializer([]);
        await db.InitialiseAsync();

        using SqliteConnection conn = new($"Data Source={_dbPath}");
        await conn.OpenAsync(TestContext.CancellationToken);
        await conn.ExecuteAsync("PRAGMA foreign_keys = OFF;");

        string now              = DateTime.UtcNow.ToString("yyyy-MM-dd HH:mm:ss");
        string stageDirectionId = Guid.NewGuid().ToString();
        string soundCueId       = Guid.NewGuid().ToString();

        await conn.ExecuteAsync(
            "INSERT INTO Quotinator_StageDirectionTranslation (Id, StageDirectionId, Language, Text, DateCreated, IsDeleted) " +
            "VALUES (@id, @stageDirectionId, 'nl', 'Tekst', @now, 0);",
            new { id = Guid.NewGuid().ToString(), stageDirectionId, now });

        await Assert.ThrowsExactlyAsync<SqliteException>(() => conn.ExecuteAsync(
            "INSERT INTO Quotinator_StageDirectionTranslation (Id, StageDirectionId, Language, Text, DateCreated, IsDeleted) " +
            "VALUES (@id, @stageDirectionId, 'nl', 'Andere tekst', @now, 0);",
            new { id = Guid.NewGuid().ToString(), stageDirectionId, now }));

        await conn.ExecuteAsync(
            "INSERT INTO Quotinator_SoundCueTranslation (Id, SoundCueId, Language, Text, DateCreated, IsDeleted) " +
            "VALUES (@id, @soundCueId, 'nl', 'Tekst', @now, 0);",
            new { id = Guid.NewGuid().ToString(), soundCueId, now });

        await Assert.ThrowsExactlyAsync<SqliteException>(() => conn.ExecuteAsync(
            "INSERT INTO Quotinator_SoundCueTranslation (Id, SoundCueId, Language, Text, DateCreated, IsDeleted) " +
            "VALUES (@id, @soundCueId, 'nl', 'Andere tekst', @now, 0);",
            new { id = Guid.NewGuid().ToString(), soundCueId, now }));
    }

    /// <summary><see cref="ConversationLineType"/> round-trips through Dapper as a real enum, not an int: the <see cref="Quotinator.Data.Helpers.SafeEnumHandler{TEnum}"/> pattern already used for <see cref="Quotinator.Data.Enums.ImportBatchType"/>/<see cref="Quotinator.Data.Enums.ImportBatchStatus"/>.</summary>
    [TestMethod]
    public async Task ConversationLineType_RoundTripsThroughDapper()
    {
        QuotinatorDatabaseInitializer db = CreateInitializer([]);
        await db.InitialiseAsync();

        using SqliteConnection conn = new($"Data Source={_dbPath}");
        await conn.OpenAsync(TestContext.CancellationToken);
        await conn.ExecuteAsync("PRAGMA foreign_keys = OFF;");

        Guid lineId = Guid.NewGuid();
        await conn.ExecuteAsync(
            "INSERT INTO Quotinator_ConversationLine (Id, ConversationId, [Order], LineType, StageDirectionId, DateCreated, IsDeleted) " +
            "VALUES (@id, @conversationId, 1, 'StageDirection', @stageDirectionId, @now, 0);",
            new
            {
                id             = lineId.ToString(),
                conversationId = Guid.NewGuid().ToString(),
                stageDirectionId = Guid.NewGuid().ToString(),
                now            = DateTime.UtcNow.ToString("yyyy-MM-dd HH:mm:ss")
            });

        ConversationLineEntity line = await conn.QuerySingleAsync<ConversationLineEntity>(
            "SELECT * FROM Quotinator_ConversationLine WHERE Id = @id;", new { id = lineId.ToString() });

        Assert.AreEqual(ConversationLineType.StageDirection, line.LineType.Parsed);
    }

    /// <summary>A fresh (zero-table) database takes the baseline path: both version tables end up with exactly one row each, at the final version.</summary>
    [TestMethod]
    public async Task InitialiseAsync_TrulyEmptyDatabase_TakesBaselinePathNotIncremental()
    {
        QuotinatorDatabaseInitializer db = CreateInitializer([]);
        await db.InitialiseAsync();

        using SqliteConnection conn = new($"Data Source={_dbPath}");
        await conn.OpenAsync(TestContext.CancellationToken);
        int dataRows     = await conn.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM System_SchemaVersion;");
        int consumerRows = await conn.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM System_ConsumerSchemaVersion;");

        Assert.AreEqual(1, dataRows,     "Baseline path should insert exactly one row into System_SchemaVersion");
        Assert.AreEqual(1, consumerRows, "Baseline path should insert exactly one row into System_ConsumerSchemaVersion");
        // The claim is that one collapsed row still reports the fully-migrated version, not that the
        // version is any particular number: comparing against the real migration count (rather than a
        // literal that silently goes stale whenever a milestone adds a migration) is what actually
        // rechecks the collapse instead of just restating whatever number was last typed in here.
        Assert.IsGreaterThan(0, db.DataSchemaVersion,
            "The baseline must report a real version, or the single collapsed row above proves nothing.");
        Assert.AreEqual(Quotinator.Core.Database.QuotinatorMigrations.All.Count, db.SchemaVersion);
    }

    /// <summary>
    /// #289: a recorded version higher than this build's own known migration count does not throw.
    /// The real recorded (higher) version is reported rather than the smaller known count, and the
    /// overshoot is flagged for the caller.
    /// <para>
    /// #350 did not change any of that, and these assertions stand unedited: what changed is what the
    /// caller does with the flag. The schema is not known to be complete, only to hold at least what
    /// this build expects, so the consumer degrades on it rather than carrying on.
    /// </para>
    /// </summary>
    [TestMethod]
    public async Task InitialiseAsync_RecordedVersionExceedsKnownMigrations_TreatsAsUpToDateAndFlagsOvershoot()
    {
        QuotinatorDatabaseInitializer db = CreateInitializer([]);
        await db.InitialiseAsync();
        Assert.IsFalse(db.SchemaVersionOvershootDetected, "Sanity check: a normal fresh database has no overshoot");

        using (SqliteConnection conn = new($"Data Source={_dbPath}"))
        {
            await conn.OpenAsync(TestContext.CancellationToken);
            await conn.ExecuteAsync(
                "INSERT INTO System_ConsumerSchemaVersion (Version, AppliedAt) VALUES (@v, @at);",
                new { v = QuotinatorMigrations.All.Count + 1, at = "2026-01-01T00:00:00Z" });
        }

        QuotinatorDatabaseInitializer db2 = CreateInitializer([]);
        await db2.InitialiseAsync();

        Assert.IsTrue(db2.SchemaVersionOvershootDetected, "A recorded version ahead of the known migration list must be flagged");
        Assert.AreEqual(QuotinatorMigrations.All.Count + 1, db2.SchemaVersion,
            "The real recorded (higher) version must be reported, not silently replaced by the smaller known count");
    }

    /// <summary>
    /// #350: the overshoot is logged as a fault whose resolution the operator owns, never as a
    /// complete schema with stale bookkeeping. This build does not know what the migrations it never
    /// saw did, so "complete" is a claim it has no way to support, whichever way the squash #289
    /// reasoned from happens to have gone.
    /// </summary>
    [TestMethod]
    public async Task SchemaVersionOvershoot_IsReportedAsAFaultRatherThanACompleteSchema()
    {
        QuotinatorDatabaseInitializer db = CreateInitializer([]);
        await db.InitialiseAsync();

        using (SqliteConnection conn = new($"Data Source={_dbPath}"))
        {
            await conn.OpenAsync(TestContext.CancellationToken);
            await conn.ExecuteAsync(
                "INSERT INTO System_ConsumerSchemaVersion (Version, AppliedAt) VALUES (@v, @at);",
                new { v = QuotinatorMigrations.All.Count + 1, at = "2026-01-01T00:00:00Z" });
        }

        CapturingLogger<DatabaseInitializer> logger = new();
        QuotinatorDatabaseInitializer db2 = CreateInitializer([], logger: logger);
        await db2.InitialiseAsync();

        string overshoot = logger.Messages.SingleOrDefault(
            m => m.Contains("overshoot", StringComparison.OrdinalIgnoreCase))
            ?? throw new AssertFailedException(
                "the overshoot was never logged at all, so there is no message to hold to anything");

        Assert.DoesNotContain(
            "complete", overshoot, StringComparison.OrdinalIgnoreCase,
            "the message claims the schema is complete, which this build cannot know: the migrations "
            + "it never saw may have added, altered or removed anything");
        Assert.Contains(
            "unknown", overshoot, StringComparison.OrdinalIgnoreCase,
            "what is actually true is that what the unseen migrations meant is unknown, and the message has "
            + "to say so rather than describing stale bookkeeping");
    }

    /// <summary>#289: an ordinary, correctly-migrated database never flags an overshoot.</summary>
    [TestMethod]
    public async Task InitialiseAsync_NoOvershoot_FlagStaysFalse()
    {
        QuotinatorDatabaseInitializer db = CreateInitializer([]);
        await db.InitialiseAsync();
        Assert.IsFalse(db.SchemaVersionOvershootDetected);

        QuotinatorDatabaseInitializer db2 = CreateInitializer([]);
        await db2.InitialiseAsync();
        Assert.IsFalse(db2.SchemaVersionOvershootDetected, "A second, already-up-to-date startup must not flag an overshoot either");
    }

    /// <summary>
    /// A database created before the #143 migration-ownership split has a single System_SchemaVersion
    /// table holding the old combined history (one row per migration, spanning both Data's and the
    /// consumer's migrations together; 13 rows for the schema this test targets, 7 Data + 6 consumer),
    /// with no System_ConsumerSchemaVersion table at all yet. This recorded state doesn't match the
    /// actual on-disk schema (which already has the consumer's columns), so ordinary startup must fail
    /// loudly (no structural check, no message-matching recovery) leaving the database exactly as
    /// it was before the attempt (backup restored). An explicit Reset is the only sanctioned way to
    /// resolve it.
    /// </summary>
    [TestMethod]
    public async Task InitialiseAsync_PreSplitCombinedCounterDatabase_FailsSafelyAndRequiresExplicitReset()
    {
        QuotinatorDatabaseInitializer db = CreateInitializer([AllFilesBatch()]);
        await db.InitialiseAsync();
        int quoteCountBefore = db.QuoteCount;

        using (SqliteConnection conn = new($"Data Source={_dbPath}"))
        {
            await conn.OpenAsync(TestContext.CancellationToken);
            await conn.ExecuteAsync("DROP TABLE System_ConsumerSchemaVersion;");
            await conn.ExecuteAsync("DELETE FROM System_SchemaVersion;");
            for (int v = 1; v <= 13; v++)
                await conn.ExecuteAsync(
                    "INSERT INTO System_SchemaVersion (Version, AppliedAt) VALUES (@v, @at);",
                    new { v, at = $"2026-01-01T00:00:{v:D2}Z" });
        }

        QuotinatorDatabaseInitializer db2 = CreateInitializer([AllFilesBatch()]);
        await Assert.ThrowsExactlyAsync<SqliteException>(() => db2.InitialiseAsync());

        using (SqliteConnection verifyConn = new($"Data Source={_dbPath}"))
        {
            await verifyConn.OpenAsync(TestContext.CancellationToken);
            int quoteCountAfterFailedAttempt = await verifyConn.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM Quotinator_Quote;");
            Assert.AreEqual(quoteCountBefore, quoteCountAfterFailedAttempt,
                "Database must be restored to its pre-attempt state after the failed startup, not left partially migrated");
        }

        QuotinatorDatabaseInitializer db3 = CreateInitializer([AllFilesBatch()]);
        await db3.ResetAsync();
        Assert.AreEqual(9, db3.SchemaVersion, "An explicit Reset must fully resolve the mismatch");
    }

    // ── #179: Series/Universe schema, Character↔Source many-to-many ───────────

    /// <summary>Migration009 adds Universe and Series, both insertable/readable, with Series.UniverseId nullable.</summary>
    [TestMethod]
    public async Task Migration_SeriesUniverseSchema_AddsUniverseAndSeriesTables()
    {
        QuotinatorDatabaseInitializer db = CreateInitializer([]);
        await db.InitialiseAsync();

        using SqliteConnection conn = new($"Data Source={_dbPath}");
        await conn.OpenAsync(TestContext.CancellationToken);
        string now = DateTime.UtcNow.ToString("yyyy-MM-dd HH:mm:ss");

        string universeId = Guid.NewGuid().ToString();
        await conn.ExecuteAsync(
            "INSERT INTO Quotinator_Universe (Id, Name, DateCreated, IsDeleted, CompletenessStatus, NoValueKnown) " +
            "VALUES (@id, 'Middle Earth', @now, 0, 'Incomplete', '[]');",
            new { id = universeId, now });

        string seriesId = Guid.NewGuid().ToString();
        await conn.ExecuteAsync(
            "INSERT INTO Quotinator_Series (Id, Name, UniverseId, DateCreated, IsDeleted, CompletenessStatus, NoValueKnown) " +
            "VALUES (@id, 'The Lord of the Rings', @universeId, @now, 0, 'Incomplete', '[]');",
            new { id = seriesId, universeId, now });

        string standaloneSeriesId = Guid.NewGuid().ToString();
        await conn.ExecuteAsync(
            "INSERT INTO Quotinator_Series (Id, Name, UniverseId, DateCreated, IsDeleted, CompletenessStatus, NoValueKnown) " +
            "VALUES (@id, 'Some Standalone Series', NULL, @now, 0, 'Incomplete', '[]');",
            new { id = standaloneSeriesId, now });

        Assert.AreEqual(1, await conn.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM Quotinator_Universe WHERE Id = @id;", new { id = universeId }));
        Assert.AreEqual(2, await conn.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM Quotinator_Series;"));
        Assert.AreEqual(universeId, await conn.ExecuteScalarAsync<string>("SELECT UniverseId FROM Quotinator_Series WHERE Id = @id;", new { id = seriesId }));
    }

    /// <summary>Migration009 drops Characters.SourceId and its old UNIQUE(SourceId, Name) constraint.</summary>
    [TestMethod]
    public async Task Migration_SeriesUniverseSchema_DropsCharactersSourceIdColumn()
    {
        QuotinatorDatabaseInitializer db = CreateInitializer([]);
        await db.InitialiseAsync();

        using SqliteConnection conn = new($"Data Source={_dbPath}");
        await conn.OpenAsync(TestContext.CancellationToken);

        HashSet<string> columns = (await conn.QueryAsync<string>(
            "SELECT name FROM pragma_table_info('Quotinator_Character');")).ToHashSet(StringComparer.OrdinalIgnoreCase);

        Assert.DoesNotContain("SourceId", columns, "Characters.SourceId must be dropped by Migration009");

        IEnumerable<string> indexes = await conn.QueryAsync<string>("SELECT name FROM pragma_index_list('Quotinator_Character') WHERE [unique] = 1;");
        foreach (string idx in indexes)
        {
            List<string> idxCols = [.. (await conn.QueryAsync<string>($"SELECT name FROM pragma_index_info('{idx}');"))];
            Assert.DoesNotContain("SourceId", idxCols, StringComparer.OrdinalIgnoreCase,
                $"Index '{idx}' still references SourceId: the old UNIQUE(SourceId, Name) constraint must be gone");
        }
    }

    // ── #174: Migration011_CharacterGlobalIdentity (ADR 013) ────────────────────

    /// <summary>
    /// #155: builds the pre-#174 precondition state directly rather than via a partial-migration
    /// checkpoint, since consolidated migration 4 now fuses Series/CharacterSources schema creation
    /// and the character-merge logic into one atomic, non-reentrant migration, there is no longer any
    /// reachable migration-boundary between "schema exists" and "merge has run" to stop at (this was
    /// already true of any *real* upgrade even before consolidation: nothing in migration 4 itself
    /// ever populates Sources.SeriesId, only the app's own later import/seeding path does, so the
    /// merge only ever found real candidates against a database that had *already* progressed through
    /// real usage between two separate release cycles; per #155, no release ever shipped these
    /// migrations separately, so that in-between state never existed in reality either).
    /// <para/>
    /// Per #155: never pass a truncated migration list to a <c>DatabaseInitializer</c>. Building the
    /// v3-equivalent schema here therefore doesn't use <c>CreateInitializer</c>/<c>InitialiseAsync</c>
    /// at all: it executes the three real, frozen Consumer migrations directly against a raw
    /// connection (the same technique <c>ImportBatchesTests</c>' rename test uses), then, as this
    /// class's own precondition doc above explains, no real migration replay can ever reach the exact
    /// moment this test needs (Sources.SeriesId populated but the merge not yet run: a state that
    /// cannot exist for any real upgrading user, since both now happen in the same atomic migration).
    /// So the two migration 4 fragments are likewise executed directly, as the specific pieces of real
    /// production SQL they are, to unit-test <c>CharacterGlobalIdentityMerge</c>'s own logic in
    /// isolation against a hand-built but structurally realistic precondition: never through
    /// <c>CreateInitializer</c>, truncated or otherwise.
    /// </summary>
    private async Task<(string source1Id, string source2Id, string character1Id, string character2Id)> SeedPreMergeCharactersAsync(
        string name = "Gandalf", string? name2 = null, string type1 = "Movie", string type2 = "Movie",
        string? seriesId1 = null, string? seriesId2 = null,
        string completeness1 = "Incomplete", string completeness2 = "Incomplete",
        string dateCreated1 = "2026-01-01 00:00:00", string dateCreated2 = "2026-01-02 00:00:00")
    {
        name2 ??= name;

        string source1Id    = Guid.NewGuid().ToString();
        string source2Id    = Guid.NewGuid().ToString();
        string character1Id = Guid.NewGuid().ToString();
        string character2Id = Guid.NewGuid().ToString();

        using (SqliteConnection conn = new($"Data Source={_dbPath}"))
        {
            await conn.OpenAsync(TestContext.CancellationToken);
            await conn.ExecuteAsync(QuotinatorMigrations.Migration001_InitialSchema);
            await conn.ExecuteAsync(QuotinatorMigrations.Migration002_ReseedGenres);
            await conn.ExecuteAsync(QuotinatorMigrations.Migration003_ImportBatches);

            await conn.ExecuteAsync(
                "INSERT INTO Sources (Id, Title, Type, DateCreated, IsDeleted) VALUES (@id, @title, @type, @now, 0);",
                new { id = source1Id, title = "Source One", type = type1, now = dateCreated1 });
            await conn.ExecuteAsync(
                "INSERT INTO Sources (Id, Title, Type, DateCreated, IsDeleted) VALUES (@id, @title, @type, @now, 0);",
                new { id = source2Id, title = "Source Two", type = type2, now = dateCreated2 });

            await conn.ExecuteAsync(
                "INSERT INTO Characters (Id, SourceId, Name, DateCreated, IsDeleted) VALUES (@id, @sourceId, @name, @now, 0);",
                new { id = character1Id, sourceId = source1Id, name, now = dateCreated1 });
            await conn.ExecuteAsync(
                "INSERT INTO Characters (Id, SourceId, Name, DateCreated, IsDeleted) VALUES (@id, @sourceId, @name, @now, 0);",
                new { id = character2Id, sourceId = source2Id, name = name2, now = dateCreated2 });

            // Migration009's own Characters rebuild carries CompletenessStatus across from the
            // pre-existing row, but that column doesn't exist yet at true v3 (it's added by an
            // earlier part of migration 4 than the rebuild, applied moments from now). Set it
            // directly after the schema-creation portion runs, before the merge portion reads it.
            await conn.ExecuteAsync(QuotinatorMigrations.Migration004_ConsolidatedSinceV172Core);

            await conn.ExecuteAsync(
                "UPDATE Characters SET CompletenessStatus = @completeness WHERE Id = @id;",
                new { id = character1Id, completeness = completeness1 });
            await conn.ExecuteAsync(
                "UPDATE Characters SET CompletenessStatus = @completeness WHERE Id = @id;",
                new { id = character2Id, completeness = completeness2 });

            // Sources.SeriesId is never populated by any migration itself: only the app's own later
            // import/seeding path does this in reality. Simulate that here for whichever Sources this
            // specific test wants linked into a (real or shared) Series.
            foreach (string? seriesId in new[] { seriesId1, seriesId2 }.Where(s => s is not null).Distinct())
                await conn.ExecuteAsync(
                    "INSERT OR IGNORE INTO Series (Id, Name, DateCreated, IsDeleted) VALUES (@id, @name, @now, 0);",
                    new { id = seriesId, name = $"Series {seriesId}", now = dateCreated1 });
            if (seriesId1 is not null)
                await conn.ExecuteAsync("UPDATE Sources SET SeriesId = @seriesId WHERE Id = @id;", new { id = source1Id, seriesId = seriesId1 });
            if (seriesId2 is not null)
                await conn.ExecuteAsync("UPDATE Sources SET SeriesId = @seriesId WHERE Id = @id;", new { id = source2Id, seriesId = seriesId2 });

            await conn.ExecuteAsync(QuotinatorMigrations.CharacterGlobalIdentityMerge);
        }

        return (source1Id, source2Id, character1Id, character2Id);
    }

    [TestMethod]
    public async Task Migration_CharacterGlobalIdentity_ConsolidatesSameNameRowsWithinKnownSeries()
    {
        string seriesId = Guid.NewGuid().ToString();
        (string _, string _, string? character1Id, string? character2Id) =
            await SeedPreMergeCharactersAsync(seriesId1: seriesId, seriesId2: seriesId);

        using SqliteConnection conn = new($"Data Source={_dbPath}");
        await conn.OpenAsync(TestContext.CancellationToken);

        int survivorCount = await conn.ExecuteScalarAsync<int>(
            "SELECT COUNT(*) FROM Characters WHERE Name = 'Gandalf' AND IsDeleted = 0;");
        Assert.AreEqual(1, survivorCount, "Two same-named Characters whose Sources share a Series must consolidate into one row");

        string? survivorId = await conn.ExecuteScalarAsync<string>(
            "SELECT Id FROM Characters WHERE Name = 'Gandalf' AND IsDeleted = 0;");
        Assert.AreEqual(character1Id, survivorId, "The earlier-DateCreated row must survive");

        int linkedSourceCount = await conn.ExecuteScalarAsync<int>(
            "SELECT COUNT(*) FROM CharacterSources WHERE CharacterId = @id AND IsDeleted = 0;", new { id = survivorId });
        Assert.AreEqual(2, linkedSourceCount, "The survivor must carry links to both original Sources");

        int mergedAwayDeleted = await conn.ExecuteScalarAsync<int>(
            "SELECT IsDeleted FROM Characters WHERE Id = @id;", new { id = character2Id });
        Assert.AreEqual(1, mergedAwayDeleted, "The merged-away row must be soft-deleted, never hard-deleted");
    }

    /// <summary>
    /// Character storage always preserves the exact casing a Name was originally written with, but the
    /// merge-candidate comparison itself is case-insensitive (confirmed directly by the developer
    /// during ADR 013's authoring: corrects an initial draft that wrongly extended Sources.Title's
    /// case-sensitive precedent to Character).
    /// </summary>
    [TestMethod]
    public async Task Migration_CharacterGlobalIdentity_MergesDespiteDifferingNameCasing()
    {
        string seriesId = Guid.NewGuid().ToString();
        (string _, string _, string? character1Id, string? character2Id) = await SeedPreMergeCharactersAsync(
            name: "Gandalf", name2: "GANDALF", seriesId1: seriesId, seriesId2: seriesId);

        using SqliteConnection conn = new($"Data Source={_dbPath}");
        await conn.OpenAsync(TestContext.CancellationToken);

        int survivorCount = await conn.ExecuteScalarAsync<int>(
            "SELECT COUNT(*) FROM Characters WHERE LOWER(Name) = 'gandalf' AND IsDeleted = 0;");
        Assert.AreEqual(1, survivorCount, "Differing casing of the same Name must still merge: only storage preserves original casing, not the comparison");

        string? survivorName = await conn.ExecuteScalarAsync<string>(
            "SELECT Name FROM Characters WHERE Id = @id;", new { id = character1Id });
        Assert.AreEqual("Gandalf", survivorName, "The surviving row's own original casing must be preserved, never rewritten to match the merged-away row's casing");

        int mergedAwayDeleted = await conn.ExecuteScalarAsync<int>(
            "SELECT IsDeleted FROM Characters WHERE Id = @id;", new { id = character2Id });
        Assert.AreEqual(1, mergedAwayDeleted);
    }

    [TestMethod]
    public async Task Migration_CharacterGlobalIdentity_NeverMergesAcrossDifferingSourceType()
    {
        string seriesId = Guid.NewGuid().ToString();
        await SeedPreMergeCharactersAsync(name: "Gandalf", type1: "Movie", type2: "Book",
            seriesId1: seriesId, seriesId2: seriesId);

        using SqliteConnection conn = new($"Data Source={_dbPath}");
        await conn.OpenAsync(TestContext.CancellationToken);

        int survivorCount = await conn.ExecuteScalarAsync<int>(
            "SELECT COUNT(*) FROM Characters WHERE Name = 'Gandalf' AND IsDeleted = 0;");
        Assert.AreEqual(2, survivorCount, "A shared Series must never override the Source.Type anchor invariant (ADR 011)");
    }

    [TestMethod]
    public async Task Migration_CharacterGlobalIdentity_LeavesUnrelatedSameNameRowsUnmergedWhenNoSeriesKnown()
    {
        await SeedPreMergeCharactersAsync(name: "Sam", seriesId1: null, seriesId2: null);

        using SqliteConnection conn = new($"Data Source={_dbPath}");
        await conn.OpenAsync(TestContext.CancellationToken);

        int survivorCount = await conn.ExecuteScalarAsync<int>(
            "SELECT COUNT(*) FROM Characters WHERE Name = 'Sam' AND IsDeleted = 0;");
        Assert.AreEqual(2, survivorCount, "Same Name, same Type, but no known Series relationship: conservative default must leave both rows separate");
    }

    /// <summary>
    /// Per #155: no <c>CreateInitializer</c>/<c>InitialiseAsync</c> call anywhere in this test, same
    /// reasoning as <see cref="SeedPreMergeCharactersAsync"/> above: the real, frozen Consumer
    /// migrations build the base schema, migration 4's schema-creation fragment builds the
    /// Series/CharacterSources shape, then <see cref="QuotinatorMigrations.CharacterGlobalIdentityMerge"/>
    /// runs directly to unit-test its own quote-repointing behaviour against a hand-built precondition
    /// that (as documented above) can never arise from a real migration replay.
    /// </summary>
    [TestMethod]
    public async Task Migration_CharacterGlobalIdentity_RepointsQuoteCharacterIdToMergedRow()
    {
        string seriesId = Guid.NewGuid().ToString();

        string source1Id    = Guid.NewGuid().ToString();
        string source2Id    = Guid.NewGuid().ToString();
        string character1Id = Guid.NewGuid().ToString();
        string character2Id = Guid.NewGuid().ToString();
        string quoteId       = Guid.NewGuid().ToString();

        using (SqliteConnection conn = new($"Data Source={_dbPath}"))
        {
            await conn.OpenAsync(TestContext.CancellationToken);
            await conn.ExecuteAsync(QuotinatorMigrations.Migration001_InitialSchema);
            await conn.ExecuteAsync(QuotinatorMigrations.Migration002_ReseedGenres);
            await conn.ExecuteAsync(QuotinatorMigrations.Migration003_ImportBatches);
            await conn.ExecuteAsync(QuotinatorMigrations.Migration004_ConsolidatedSinceV172Core);

            await conn.ExecuteAsync(
                "INSERT INTO Series (Id, Name, DateCreated, IsDeleted) VALUES (@id, @name, '2026-01-01 00:00:00', 0);",
                new { id = seriesId, name = $"Series {seriesId}" });
            await conn.ExecuteAsync(
                "INSERT INTO Sources (Id, Title, Type, SeriesId, DateCreated, IsDeleted) VALUES (@id, 'Source One', 'Movie', @seriesId, '2026-01-01 00:00:00', 0);",
                new { id = source1Id, seriesId });
            await conn.ExecuteAsync(
                "INSERT INTO Sources (Id, Title, Type, SeriesId, DateCreated, IsDeleted) VALUES (@id, 'Source Two', 'Movie', @seriesId, '2026-01-02 00:00:00', 0);",
                new { id = source2Id, seriesId });
            await conn.ExecuteAsync(
                "INSERT INTO Characters (Id, Name, CompletenessStatus, DateCreated, IsDeleted) VALUES (@id, 'Gandalf', 'Incomplete', '2026-01-01 00:00:00', 0);",
                new { id = character1Id });
            await conn.ExecuteAsync(
                "INSERT INTO Characters (Id, Name, CompletenessStatus, DateCreated, IsDeleted) VALUES (@id, 'Gandalf', 'Incomplete', '2026-01-02 00:00:00', 0);",
                new { id = character2Id });
            await conn.ExecuteAsync(
                "INSERT INTO CharacterSources (Id, CharacterId, SourceId, DateCreated, IsDeleted) VALUES (@id, @characterId, @sourceId, '2026-01-01 00:00:00', 0);",
                new { id = Guid.NewGuid().ToString(), characterId = character1Id, sourceId = source1Id });
            await conn.ExecuteAsync(
                "INSERT INTO CharacterSources (Id, CharacterId, SourceId, DateCreated, IsDeleted) VALUES (@id, @characterId, @sourceId, '2026-01-02 00:00:00', 0);",
                new { id = Guid.NewGuid().ToString(), characterId = character2Id, sourceId = source2Id });
            await conn.ExecuteAsync(
                "INSERT INTO Quotes (Id, QuoteText, OriginalLanguage, SourceId, CharacterId, DateCreated, IsDeleted) VALUES (@id, 'A line.', 'en', @sourceId, @characterId, '2026-01-02 00:00:00', 0);",
                new { id = quoteId, sourceId = source2Id, characterId = character2Id });

            await conn.ExecuteAsync(QuotinatorMigrations.CharacterGlobalIdentityMerge);
        }

        using SqliteConnection verifyConn = new($"Data Source={_dbPath}");
        await verifyConn.OpenAsync(TestContext.CancellationToken);

        string? resolvedCharacterId = await verifyConn.ExecuteScalarAsync<string>(
            "SELECT CharacterId FROM Quotes WHERE Id = @id;", new { id = quoteId });
        Assert.AreEqual(character1Id, resolvedCharacterId, "The quote's CharacterId must be re-pointed to the surviving row, not left dangling on the merged-away one");
    }

    [TestMethod]
    public async Task Migration_CharacterGlobalIdentity_PreservesCompletenessStatusPerAlgorithm()
    {
        string seriesId = Guid.NewGuid().ToString();
        (string _, string _, string? character1Id, string _) = await SeedPreMergeCharactersAsync(
            seriesId1: seriesId, seriesId2: seriesId,
            completeness1: "Incomplete", completeness2: "Complete");

        using SqliteConnection conn = new($"Data Source={_dbPath}");
        await conn.OpenAsync(TestContext.CancellationToken);

        string? survivorStatus = await conn.ExecuteScalarAsync<string>(
            "SELECT CompletenessStatus FROM Characters WHERE Id = @id;", new { id = character1Id });
        Assert.AreEqual("Complete", survivorStatus, "The most-reviewed CompletenessStatus across the merged group must win");
    }

    [TestMethod]
    public async Task Migration_CharacterGlobalIdentity_BackfillsSourceTypeColumnFromLinkedSource()
    {
        (string _, string _, string? character1Id, string? character2Id) = await SeedPreMergeCharactersAsync(
            name: "Sam", type1: "Movie", type2: "Book", seriesId1: null, seriesId2: null);

        using SqliteConnection conn = new($"Data Source={_dbPath}");
        await conn.OpenAsync(TestContext.CancellationToken);

        string? type1 = await conn.ExecuteScalarAsync<string>("SELECT SourceType FROM Characters WHERE Id = @id;", new { id = character1Id });
        string? type2 = await conn.ExecuteScalarAsync<string>("SELECT SourceType FROM Characters WHERE Id = @id;", new { id = character2Id });
        Assert.AreEqual("Movie", type1);
        Assert.AreEqual("Book", type2);
    }

    /// <summary>Every table added by #179 carries RecordBase's four audit columns: ADR 002 applies without exception, including the CharacterSources junction table.</summary>
    [TestMethod]
    public async Task SeriesUniverseTables_AllHaveRecordBaseColumns()
    {
        QuotinatorDatabaseInitializer db = CreateInitializer([]);
        await db.InitialiseAsync();

        using SqliteConnection conn = new($"Data Source={_dbPath}");
        await conn.OpenAsync(TestContext.CancellationToken);

        foreach (string? table in new[] { "Quotinator_Universe", "Quotinator_Series", "Quotinator_CharacterSource" })
        {
            HashSet<string> columns = (await conn.QueryAsync<string>(
                $"SELECT name FROM pragma_table_info('{table}');")).ToHashSet(StringComparer.OrdinalIgnoreCase);

            foreach (string? recordBaseColumn in new[] { "Id", "DateCreated", "DateModified", "DateDeleted", "IsDeleted" })
                Assert.Contains(recordBaseColumn, columns, $"{table} is missing RecordBase column {recordBaseColumn}");
        }
    }

    // ── #180: curated series/universe overlay: end-to-end through the real bundled-seed path ──
    // Unlike SqliteQuoteImportService.ImportAsync (the live POST /import endpoint), the bundled
    // seed path's own LoadSourceFileAsync has no "at least one quote" requirement: appropriate
    // here since this overlay file's whole purpose is Source/Series/Universe enrichment with an
    // intentionally empty quotes[] section, matching data/sources/quotinator-series-universe.json's
    // own real shape.
    //
    // Confirmed with the developer (2026-07-16): under this file's Review policy, PlanSourcesAsync's
    // changed-field check has no "empty-existing-side is not a real conflict" special case (that
    // logic exists in FieldMergeResolver for MergeOurs/MergeTheirs and decide-time auto-resolution,
    // but not for the Review "should this even go Pending" gate), so a first-time null-to-value
    // SeriesId fill stages Pending exactly like a genuine disagreement does. This is accepted as-is
    // for #180, matching the plan doc's original "a human decides" intent, at the cost of a fresh
    // install staging one Pending action per Source the overlay touches (see the real
    // data/sources/quotinator-series-universe.json's ~75 entries) until each is decided and applied.

    /// <summary>A Source with no existing SeriesId still stages a Pending action under this file's Review policy: the review gate has no first-time-fill exception, so nothing is silently applied.</summary>
    [TestMethod]
    public async Task SeedSeriesUniverseOverlay_NoExistingSeriesId_StagesPendingUnderReviewPolicy()
    {
        string sourceId = Quotinator.Core.Import.EntityIdentity.SourceId("Test Movie", "Movie");
        string quotesFile = Path.Combine(_tempDir.Path, "quotes.json");
        File.WriteAllText(quotesFile, """[{"id":"11111111-1111-1111-1111-111111111111","quote":"Hello there.","source":"Test Movie","type":"movie"}]""");
        string overlayFile = Path.Combine(_tempDir.Path, "overlay.json");
        File.WriteAllText(overlayFile, $$"""
            {
              "quotes": [],
              "sources": [{"id":"{{sourceId}}","title":"Test Movie","type":"movie","seriesName":"Test Series"}],
              "series": [{"name":"Test Series"}]
            }
            """);

        SeedBatch batch = new(
            [new SeedFile(quotesFile, null), new SeedFile(overlayFile, null, Policy: new ManifestPolicy(DuplicateResolutionPolicy.Review))],
            ManifestPolicy.HardcodedDefault, "overlay-test");
        QuotinatorDatabaseInitializer db = CreateInitializer([batch]);
        await db.InitialiseAsync();

        using SqliteConnection conn = new($"Data Source={_dbPath}");
        await conn.OpenAsync(TestContext.CancellationToken);

        int pendingCount = (await new ImportActionReader(new SqliteConnectionFactory(_dbPath)).GetPagedAsync(null, "Pending", "Source", 1, 0)).TotalCount;
        Assert.AreEqual(1, pendingCount, "Review policy stages Pending for any changed field, including a first-time null-to-value SeriesId fill");

        string? seriesId = await conn.ExecuteScalarAsync<string?>(
            "SELECT SeriesId FROM Quotinator_Source WHERE Id = @id;", new { id = sourceId });
        Assert.IsNull(seriesId, "Nothing applied yet: SeriesId stays null until the Pending action is decided and applied");
    }

    /// <summary>Re-seeding the exact same overlay content a second time is a true no-op: SeriesId already matches, so nothing is staged at all.</summary>
    [TestMethod]
    public async Task SeedSeriesUniverseOverlay_AlreadyTagged_NoActionStaged()
    {
        string sourceId = Quotinator.Core.Import.EntityIdentity.SourceId("Test Movie", "Movie");
        string quotesFile = Path.Combine(_tempDir.Path, "quotes.json");
        File.WriteAllText(quotesFile, """[{"id":"11111111-1111-1111-1111-111111111111","quote":"Hello there.","source":"Test Movie","type":"movie"}]""");
        string overlayFile = Path.Combine(_tempDir.Path, "overlay.json");
        File.WriteAllText(overlayFile, $$"""
            {
              "quotes": [],
              "sources": [{"id":"{{sourceId}}","title":"Test Movie","type":"movie","seriesName":"Test Series"}],
              "series": [{"name":"Test Series"}]
            }
            """);

        SeedBatch batch = new(
            [new SeedFile(quotesFile, null), new SeedFile(overlayFile, null, Policy: new ManifestPolicy(DuplicateResolutionPolicy.NewestWins))],
            ManifestPolicy.HardcodedDefault, "overlay-test-seed");
        QuotinatorDatabaseInitializer db = CreateInitializer([batch]);
        await db.InitialiseAsync();

        using SqliteConnection conn = new($"Data Source={_dbPath}");
        await conn.OpenAsync(TestContext.CancellationToken);
        string? seriesId = await conn.ExecuteScalarAsync<string?>("SELECT SeriesId FROM Quotinator_Source WHERE Id = @id;", new { id = sourceId });
        Assert.IsNotNull(seriesId, "Sanity check: NewestWins applies immediately, so SeriesId must already be set before the second pass");

        Guid reapplyBatchId = Guid.NewGuid();
        using SqliteConnection reapplyConn = new($"Data Source={_dbPath}");
        await reapplyConn.OpenAsync(TestContext.CancellationToken);
        IReadOnlyList<ImportActionEntity> actions = await Quotinator.Core.Database.ImportActionPlanner.PlanAsync(
            (SqliteConnection)reapplyConn, [], reapplyBatchId, DuplicateResolutionPolicy.Review,
            sources: [new Quotinator.Core.Import.SourceEntryDto { Id = sourceId, Title = "Test Movie", Type = Quotinator.Core.Enums.QuoteType.Movie, SeriesName = "Test Series" }]);

        // #373: scoped to exclude Unchanged. "No change" is still exactly what this asserts: an
        // Unchanged action stages none; it records that the row arrived and already matched.
        Assert.AreEqual(0, actions.Count(a => a.EntityType == "Source" && a.ActionType.Parsed != ImportActionKind.Unchanged),
            "Identical content: no change staged");
    }

    // -------------------------------------------------------------------------
    #region #277: backup real-work gating and storage pre-flight check

    // Restoring a WAL-mode backup (RestoreBackup reopens the backup file to read it) can leave
    // transient -shm/-wal sidecar files alongside the real backup: count only the .db files
    // themselves, one per actual CreateBackup call.
    private int BackupFileCount() => Directory.Exists(_backups) ? Directory.GetFiles(_backups, "*.db").Length : 0;

    private SeedBatch SimpleQuoteBatch() => QuotinatorTestInitializer.SimpleQuoteBatch(_tempDir.Path);

    private sealed class ThrowingAuditEntryWriter : IAuditEntryWriter
    {
        public Task WriteAsync(AuditEntryEntity entry, IDbConnection connection, IDbTransaction? transaction = null)
            => throw new InvalidOperationException("simulated execute-step failure");
        public Task WriteAsync(IReadOnlyList<AuditEntryEntity> entries, IDbConnection connection, IDbTransaction? transaction = null) => Task.CompletedTask;
        public Task WriteAsync(AuditEntryEntity entry) => Task.CompletedTask;
        public Task ClearAsync(string? table = null) => Task.CompletedTask;
    }

    [TestMethod]
    public async Task InitialiseAsync_AlreadySeeded_TakesNoBackup()
    {
        SeedBatch batch = SimpleQuoteBatch();
        QuotinatorDatabaseInitializer db1 = CreateInitializer([batch], useBaseline: true);
        await db1.InitialiseAsync();

        int before = BackupFileCount();

        QuotinatorDatabaseInitializer db2 = CreateInitializer([batch], useBaseline: true);
        await db2.InitialiseAsync();

        Assert.AreEqual(before, BackupFileCount(), "A restart against an already-seeded database must take no backup");
    }

    /// <summary>
    /// #277's own subject, that a start with genuine content-seed work ahead of it backs up first,
    /// rebuilt by #423 on the one case that still qualifies. An empty quote table used to be that case;
    /// it no longer is, because a start that did not create the database no longer seeds. What remains
    /// is <c>ReSeedGenresIfEmptyAsync</c>, which acts when genres are empty and quotes are not, so the
    /// genres are deleted here to produce exactly that state.
    /// </summary>
    [TestMethod]
    public async Task InitialiseAsync_ContentSeedNeeded_TakesBackup()
    {
        SeedBatch batch = SimpleQuoteBatch();
        QuotinatorDatabaseInitializer db1 = CreateInitializer([batch], useBaseline: true);
        await db1.InitialiseAsync();
        Assert.AreEqual(0, BackupFileCount(), "Sanity check: the baseline path itself never backs up");

        using (SqliteConnection connection = new($"Data Source={_dbPath}"))
        {
            await connection.OpenAsync(TestContext.CancellationToken);
            await connection.ExecuteAsync("DELETE FROM Quotinator_QuoteGenre;");
        }

        QuotinatorDatabaseInitializer db2 = CreateInitializer([batch], useBaseline: true);
        await db2.InitialiseAsync();

        Assert.AreEqual(1, BackupFileCount(), "A database still needing content-seed work must take a backup");
    }

    /// <summary>
    /// #423 inverted this. #277 asserted that the start immediately after a Reset backs up, because
    /// content-seed had real work to do there. That work is exactly what #423 removes, so the backup has
    /// nothing left to protect. The assertion is kept rather than deleted because it is the one that
    /// would catch the seed creeping back in: a backup here means something is about to write content.
    /// </summary>
    [TestMethod]
    public async Task InitialiseAsync_AfterReset_ContentSeedNeeded_TakesBackup()
    {
        SeedBatch batch = SimpleQuoteBatch();
        QuotinatorDatabaseInitializer db = CreateInitializer([batch], useBaseline: true);
        await db.InitialiseAsync();
        Assert.AreEqual(0, BackupFileCount(), "Sanity check: the baseline path itself never backs up");

        await db.ResetAsync();
        Assert.IsNull(db.MigrationApplied, "Reset sets schema-version counters directly via the baseline path: MigrationApplied stays null");
        int afterReset = BackupFileCount();
        Assert.AreEqual(1, afterReset, "Reset's own backup must still fire");

        await db.InitialiseAsync();

        Assert.AreEqual(afterReset, BackupFileCount(),
            "The startup after a Reset seeds nothing (#423), so there is no content-seed work for a backup to protect.");
    }

    [TestMethod]
    public async Task InitialiseAsync_MigrationPending_TakesBackup()
    {
        // Truncating QuotinatorMigrations.All would drop its own last entry (the domain-prefix
        // rename to Quotinator_Quote), breaking every later query in this test: instead, append a
        // harmless extra migration so db2 sees a genuinely pending migration on top of an otherwise
        // fully-migrated, correctly-named database.
        QuotinatorDatabaseInitializer db1 = CreateInitializer([], QuotinatorMigrations.All, useBaseline: true);
        await db1.InitialiseAsync();

        SchemaMigration extraMigration = new()
        {
            Version = QuotinatorMigrations.All.Count + 1,
            Sql     = "CREATE TABLE IF NOT EXISTS Test_277_Dummy (Id INTEGER);",
            Description = "Adds the #277 fixture's dummy table.",
        };
        List<SchemaMigration> extendedMigrations = [.. QuotinatorMigrations.All, extraMigration];

        int before = BackupFileCount();
        QuotinatorDatabaseInitializer db2 = CreateInitializer([], extendedMigrations, useBaseline: true);
        await db2.InitialiseAsync();

        Assert.IsGreaterThan(before, BackupFileCount(), "A database with a pending migration must take a backup");
    }

    /// <summary>
    /// #348: a migration changes the schema in a way this database cannot undo on its own, and the backup
    /// is what would undo it, so with no backup possible no migration runs.
    /// </summary>
    [TestMethod]
    public async Task InitialiseAsync_MigrationPendingWithNoBackupPossible_IsRefused()
    {
        DatabaseOperationResult result = await InitialiseWithMigrationPendingAndNoDiskSpaceAsync();

        Assert.IsFalse(result.Succeeded);
    }

    [TestMethod]
    public async Task InitialiseAsync_MigrationPendingWithNoBackupPossible_NamesTheObstacle()
    {
        DatabaseOperationResult result = await InitialiseWithMigrationPendingAndNoDiskSpaceAsync();

        Assert.AreEqual(BackupOutcome.InsufficientDiskSpace, result.BackupObstacle);
    }

    /// <summary>A refused migration leaves the schema behind the build, which the caller reports differently from a refused content load.</summary>
    [TestMethod]
    public async Task InitialiseAsync_MigrationPendingWithNoBackupPossible_NamesTheMigrationStep()
    {
        DatabaseOperationResult result = await InitialiseWithMigrationPendingAndNoDiskSpaceAsync();

        Assert.AreEqual(BackupGuardedStep.Migration, result.RefusedStep);
    }

    [TestMethod]
    public async Task InitialiseAsync_MigrationPendingWithNoBackupPossible_AppliesNoMigration()
    {
        await InitialiseWithMigrationPendingAndNoDiskSpaceAsync();

        using SqliteConnection conn = new($"Data Source={_dbPath}");
        await conn.OpenAsync(TestContext.CancellationToken);
        int tables = await conn.ExecuteScalarAsync<int>($"SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = '{PendingMigrationTable}';");
        Assert.AreEqual(0, tables, "the pending migration's table was created, so the migration ran without a backup");
    }

    /// <summary>
    /// #490 step 17 (developer, 2026-11-16): with no room there can be no backup, so the operator is asked to
    /// confirm, and <c>allowNoBackup</c> is that confirmation: the migration runs without one.
    /// </summary>
    [TestMethod]
    public async Task InitialiseAsync_MigrationPendingWithNoBackupPossible_WithOverride_Migrates()
    {
        DatabaseOperationResult result = await InitialiseWithMigrationPendingAndNoDiskSpaceAsync(allowNoBackup: true);

        Assert.IsTrue(result.Succeeded, $"The confirmed migration was refused ({result.BackupObstacle}, {result.RefusedStep}).");
        Assert.AreEqual(1, await PendingMigrationTableCountAsync(), "The confirmed migration did not run.");
    }

    /// <summary>The confirmed migration says it left no restore point, and why, so the skip can be recorded.</summary>
    [TestMethod]
    public async Task InitialiseAsync_MigrationPendingWithNoBackupPossible_WithOverride_ReportsTheSkippedBackup()
    {
        DatabaseOperationResult result = await InitialiseWithMigrationPendingAndNoDiskSpaceAsync(allowNoBackup: true);

        Assert.IsTrue(result.BackupSkippedByOverride, "The result does not say the backup was skipped.");
        Assert.AreEqual(BackupOutcome.InsufficientDiskSpace, result.RestorePoint?.Obstacle);
    }

    /// <summary>The override accepts going without a backup; it never asks to. A backup that can be taken is taken.</summary>
    [TestMethod]
    public async Task InitialiseAsync_MigrationPendingWithRoom_WithOverride_StillTakesTheBackup()
    {
        QuotinatorDatabaseInitializer db1 = CreateInitializer([SimpleQuoteBatch()], QuotinatorMigrations.All, useBaseline: true);
        await db1.InitialiseAsync();
        int before = BackupFileCount();

        DatabaseOperationResult result = await CreateInitializer([], [.. QuotinatorMigrations.All, PendingMigration()], useBaseline: true)
            .InitialiseAsync(allowNoBackup: true);

        Assert.IsTrue(result.Succeeded);
        Assert.IsGreaterThan(before, BackupFileCount(), "The override skipped a backup that could be taken.");
        Assert.IsFalse(result.BackupSkippedByOverride, "The result says a backup was skipped although one was taken.");
    }

    /// <summary>
    /// The confirmation covers the migration's backup only: a content load refused for want of its own backup
    /// is still refused, since it is a second data decision the operator did not make (CLAUDE.md's endpoint
    /// side-effect policy).
    /// </summary>
    [TestMethod]
    public async Task InitialiseAsync_ContentLoadWithNoBackupPossible_WithOverride_IsStillRefused()
    {
        DatabaseOperationResult result = await InitialiseWithContentPendingAndNoDiskSpaceAsync(allowNoBackup: true);

        Assert.AreEqual(BackupGuardedStep.ContentLoad, result.RefusedStep);
    }

    private async Task<int> PendingMigrationTableCountAsync()
    {
        using SqliteConnection conn = new($"Data Source={_dbPath};Pooling=False");
        await conn.OpenAsync(TestContext.CancellationToken);
        return await conn.ExecuteScalarAsync<int>($"SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = '{PendingMigrationTable}';");
    }

    /// <summary>A refused content load leaves the schema intact, which the caller reports differently from a refused migration.</summary>
    [TestMethod]
    public async Task InitialiseAsync_ContentLoadWithNoBackupPossible_NamesTheContentLoadStep()
    {
        DatabaseOperationResult result = await InitialiseWithContentPendingAndNoDiskSpaceAsync();

        Assert.AreEqual(BackupGuardedStep.ContentLoad, result.RefusedStep);
    }

    private const string PendingMigrationTable = "Test_348_PendingMigration";

    /// <summary>
    /// A fully migrated database with its content already loaded, then a build carrying one more migration,
    /// started with no free disk space: the migration is the only guarded step pending, and no backup can be
    /// taken. Loading content first matters: an empty database would also refuse its content load, and that
    /// refusal would satisfy these tests whether or not the migration refused.
    /// </summary>
    private async Task<DatabaseOperationResult> InitialiseWithMigrationPendingAndNoDiskSpaceAsync(bool allowNoBackup = false)
    {
        QuotinatorDatabaseInitializer db1 = CreateInitializer([SimpleQuoteBatch()], QuotinatorMigrations.All, useBaseline: true);
        await db1.InitialiseAsync();

        QuotinatorDatabaseInitializer db2 = CreateInitializer(
            [], [.. QuotinatorMigrations.All, PendingMigration()], useBaseline: true, diskSpaceProvider: new FakeDiskSpaceProvider(0));
        return await db2.InitialiseAsync(allowNoBackup);
    }

    private static SchemaMigration PendingMigration() => new()
    {
        Version = QuotinatorMigrations.All.Count + 1,
        Sql     = $"CREATE TABLE IF NOT EXISTS {PendingMigrationTable} (Id INTEGER);",
        Description = "Adds the fixture table that makes a migration pending.",
    };

    /// <summary>
    /// #348: loading content writes what this database cannot get back if it goes wrong, and the backup is
    /// the only thing that could have got it back, so with no backup possible the load does not run.
    /// </summary>
    [TestMethod]
    public async Task InitialiseAsync_ContentLoadWithNoBackupPossible_IsRefused()
    {
        DatabaseOperationResult result = await InitialiseWithContentPendingAndNoDiskSpaceAsync();

        Assert.IsFalse(result.Succeeded);
    }

    [TestMethod]
    public async Task InitialiseAsync_ContentLoadWithNoBackupPossible_NamesTheObstacle()
    {
        DatabaseOperationResult result = await InitialiseWithContentPendingAndNoDiskSpaceAsync();

        Assert.AreEqual(BackupOutcome.InsufficientDiskSpace, result.BackupObstacle);
    }

    /// <summary>
    /// The database is left untouched rather than half-loaded with no restore point. The pending load is
    /// the genre re-seed since #423, so the genres are what must still be absent.
    /// </summary>
    [TestMethod]
    public async Task InitialiseAsync_ContentLoadWithNoBackupPossible_LoadsNothing()
    {
        await InitialiseWithContentPendingAndNoDiskSpaceAsync();

        Assert.AreEqual(0, await GenreCountAsync(),
            "The refused load is the genre re-seed, so no genre row may have been written.");
    }

    /// <summary>
    /// #348: the refusal is reported where the operator looks, not only in the log. The schema is intact,
    /// so writing the notification is safe.
    /// </summary>
    [TestMethod]
    public async Task InitialiseAsync_ContentLoadWithNoBackupPossible_RaisesABackupRefusedNotification()
    {
        await InitialiseWithContentPendingAndNoDiskSpaceAsync();

        Assert.HasCount(1, await BackupRefusedNotificationsAsync());
    }

    [TestMethod]
    public async Task InitialiseAsync_ContentLoadWithNoBackupPossible_TheNotificationRequiresAction()
    {
        await InitialiseWithContentPendingAndNoDiskSpaceAsync();

        Assert.Contains(n => n.Type.Parsed == NotificationType.ActionRequired, await BackupRefusedNotificationsAsync());
    }

    /// <summary>Content arriving is what resolves it, which is exactly what the existing Reseed trigger means.</summary>
    [TestMethod]
    public async Task InitialiseAsync_ContentLoadWithNoBackupPossible_TheNotificationClearsOnReseed()
    {
        await InitialiseWithContentPendingAndNoDiskSpaceAsync();

        Assert.Contains(n => n.DismissTriggerKey.Parsed == NotificationDismissTrigger.Reseed, await BackupRefusedNotificationsAsync());
    }

    /// <summary>The obstacle decides which options can be offered, so it travels as data, not only as prose.</summary>
    [TestMethod]
    public async Task InitialiseAsync_ContentLoadWithNoBackupPossible_TheNotificationNamesTheObstacle()
    {
        await InitialiseWithContentPendingAndNoDiskSpaceAsync();

        Assert.Contains(p => p.Obstacle == BackupOutcome.InsufficientDiskSpace, await BackupRefusedPayloadsAsync());
    }

    [TestMethod]
    public async Task InitialiseAsync_ContentLoadWithNoBackupPossible_TheNotificationNamesTheContentLoadStep()
    {
        await InitialiseWithContentPendingAndNoDiskSpaceAsync();

        Assert.Contains(p => p.Step == BackupGuardedStep.ContentLoad, await BackupRefusedPayloadsAsync());
    }

    /// <summary>The refusal recurs on every start until resolved; it is one unresolved condition, not one per start.</summary>
    [TestMethod]
    public async Task InitialiseAsync_ContentLoadRefusedOnTwoStarts_RaisesOneNotification()
    {
        await InitialiseWithContentPendingAndNoDiskSpaceAsync();
        await CreateInitializer([_pendingContentBatch], useBaseline: true, diskSpaceProvider: new FakeDiskSpaceProvider(0)).InitialiseAsync();

        Assert.HasCount(1, await BackupRefusedNotificationsAsync());
    }

    /// <summary>
    /// A reseed resolves nothing on its own. Its first file landing is not a positive result for the
    /// run, so the notification stays active until whoever ran the reseed has it back successfully.
    /// </summary>
    [TestMethod]
    public async Task ReseedAsync_LeavesTheRefusalForItsCallerToResolve()
    {
        await InitialiseWithContentPendingAndNoDiskSpaceAsync();

        await CreateInitializer([_pendingContentBatch], useBaseline: true).ReseedAsync();

        Assert.Contains(n => !n.IsDismissed, await BackupRefusedNotificationsAsync());
    }

    /// <summary>A later start that does load the content has resolved the refusal, once the load has finished.</summary>
    [TestMethod]
    public async Task InitialiseAsync_ContentLoadedAfterAnEarlierRefusal_ResolvesTheRefusal()
    {
        await InitialiseWithContentPendingAndNoDiskSpaceAsync();

        await CreateInitializer([_pendingContentBatch], useBaseline: true).InitialiseAsync();

        Assert.Contains(n => n.IsDismissed && n.Resolution.Parsed == NotificationResolution.Reseeded, await BackupRefusedNotificationsAsync());
    }

    private async Task<List<NotificationEntity>> BackupRefusedNotificationsAsync() =>
        [.. (await NotificationsAsync()).Where(n => n.MetadataKind.Parsed == NotificationMetadataKind.BackupRefused)];

    /// <summary>
    /// Asserted over the set rather than on a single row, so no notification at all fails the assertion
    /// instead of throwing; how many there are is its own test.
    /// </summary>
    private async Task<List<BackupRefusedMetadataDto>> BackupRefusedPayloadsAsync() =>
        [.. (await BackupRefusedNotificationsAsync())
            .Select(n => NotificationMetadataKinds.TryDeserialize(n.MetadataKind.Parsed, n.Metadata))
            .OfType<BackupRefusedMetadataDto>()];

    /// <summary>
    /// The batch <see cref="ContentSeedPendingDatabaseAsync"/> seeded, so a follow-up start loads the
    /// same file rather than a fresh one: <see cref="SimpleQuoteBatch"/> writes a new file with a new
    /// quote id on every call, and the genre re-seed only has work to do for quotes already stored.
    /// </summary>
    private SeedBatch _pendingContentBatch = null!;

    /// <summary>
    /// A database whose content-seed step genuinely has work left to do on a start that did not create
    /// it. Since #423 that is one state, not two: quotes present and genres empty, which is what
    /// <c>ReSeedGenresIfEmptyAsync</c> acts on. An empty quote table used to produce it and no longer
    /// does, because a start that did not create the database no longer loads the configured files.
    /// </summary>
    /// <summary>
    /// #305: makes the genre re-seed fail on its own insert without making the schema differ from its
    /// version. The integrity check reports the trigger as an extra object, which never stops startup, so
    /// the failure reaches the seeding backstop these tests are about.
    /// </summary>
    private const string RefuseGenreInsertsTrigger =
        "CREATE TRIGGER Test_RefuseGenreInserts BEFORE INSERT ON Quotinator_QuoteGenre " +
        "BEGIN SELECT RAISE(ABORT, 'genre insert refused by the test'); END;";

    private async Task<SeedBatch> ContentSeedPendingDatabaseAsync()
    {
        SeedBatch batch = SimpleQuoteBatch();
        QuotinatorDatabaseInitializer db = CreateInitializer([batch], useBaseline: true);
        await db.InitialiseAsync();

        using SqliteConnection connection = new($"Data Source={_dbPath}");
        await connection.OpenAsync(TestContext.CancellationToken);
        await connection.ExecuteAsync("DELETE FROM Quotinator_QuoteGenre;");

        return batch;
    }

    private async Task<DatabaseOperationResult> InitialiseWithContentPendingAndNoDiskSpaceAsync(bool allowNoBackup = false)
    {
        _pendingContentBatch = await ContentSeedPendingDatabaseAsync();

        QuotinatorDatabaseInitializer db2 = CreateInitializer([_pendingContentBatch], useBaseline: true, diskSpaceProvider: new FakeDiskSpaceProvider(0));
        return await db2.InitialiseAsync(allowNoBackup);
    }

    private async Task<int> GenreCountAsync()
    {
        using SqliteConnection connection = new($"Data Source={_dbPath}");
        await connection.OpenAsync(TestContext.CancellationToken);
        return await connection.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM Quotinator_QuoteGenre;");
    }

    [TestMethod]
    public async Task CreateBackup_SufficientStorageSpace_ProceedsNormally()
    {
        SeedBatch batch = await ContentSeedPendingDatabaseAsync();
        Assert.AreEqual(0, BackupFileCount(), "Sanity check: the baseline path itself never backs up");

        QuotinatorDatabaseInitializer db2 = CreateInitializer([batch], useBaseline: true, diskSpaceProvider: NoOpDiskSpaceProvider.Instance);
        await db2.InitialiseAsync();

        Assert.AreEqual(1, BackupFileCount(), "Backup must be written when both budget and real free space are sufficient");
    }

    /// <summary>
    /// An unwritable destination is detected, not unforeseen, so it is reported rather than thrown, and as
    /// its own obstacle, distinguishable from a full quota or an unreadable source.
    /// </summary>
    [TestMethod]
    public async Task InitialiseAsync_ContentLoadWithAnUnwritableBackupDestination_NamesTheObstacle()
    {
        SeedBatch batch = await ContentSeedPendingDatabaseAsync();

        // A file where the backups directory belongs, so creating it as a directory throws IOException.
        File.WriteAllText(_backups, "blocker");

        QuotinatorDatabaseInitializer db2 = CreateInitializer([batch], useBaseline: true);
        DatabaseOperationResult result = await db2.InitialiseAsync();

        Assert.AreEqual(BackupOutcome.DestinationDirectoryNotWritable, result.BackupObstacle);
    }

    /// <summary>
    /// #423 re-based the injection, not the subject. A throwing audit writer used to fail the quote
    /// import that an empty quote table triggered; that start no longer imports, and the genre re-seed
    /// which replaced it writes no audit entry, so nothing threw. It also cannot be failed through its
    /// files, since <c>LoadSourceFileAsync</c> treats a missing file and invalid JSON as outcomes rather
    /// than exceptions. The genre table refusing its insert is the remaining way in: the step fails on its
    /// own insert, after a backup that succeeded.
    /// <para>
    /// #305 re-based it again. This test dropped the genre table, which the integrity check now finds
    /// before seeding starts, so the step it is about never ran. The backstop it covers is kept for what the
    /// check cannot foresee (ADR 022), so the failure now comes from an extra trigger that aborts every
    /// insert: the check reports it as extra and does not stop, and the insert fails as a real condition
    /// would. The counting query no longer throws on this path, so <c>SafeHasPendingContentSeedAsync</c>'s
    /// fail-safe is not reached here: a table missing is now the check's to find first.
    /// </para>
    /// </summary>
    [TestMethod]
    public async Task InitialiseAsync_ExecuteStepFails_SurfacesDistinctFailureReason()
    {
        SeedBatch batch = await ContentSeedPendingDatabaseAsync();
        Assert.AreEqual(0, BackupFileCount(), "Sanity check: the baseline path itself never backs up");

        using (SqliteConnection connection = new($"Data Source={_dbPath}"))
        {
            await connection.OpenAsync(TestContext.CancellationToken);
            await connection.ExecuteAsync(RefuseGenreInsertsTrigger);
        }

        QuotinatorDatabaseInitializer db2 = CreateInitializer([batch], useBaseline: true);

        await Assert.ThrowsExactlyAsync<SqliteException>(() => db2.InitialiseAsync());

        Assert.AreEqual(1, BackupFileCount(), "The backup must have succeeded before the execute step failed: distinguishing this from a backup-write failure");
    }

    #endregion

    #region #371: what this startup created, and which migrations it applied

    /// <summary>
    /// #371: a run that found no table at all reports that it created the database, which is the
    /// signal the creation notification is written from.
    /// </summary>
    [TestMethod]
    public async Task FreshDatabase_ReportsItWasCreatedFromBaseline()
    {
        QuotinatorDatabaseInitializer db = CreateInitializer([]);

        await db.InitialiseAsync();

        Assert.IsTrue(db.DatabaseWasCreated,
            "A database with no table at all before this run was created by it.");
    }

    /// <summary>
    /// #371, the negative: an ordinary restart against an existing, up-to-date database created
    /// nothing, so it must not say it did.
    /// </summary>
    [TestMethod]
    public async Task ExistingUpToDateDatabase_ReportsNoCreation()
    {
        QuotinatorDatabaseInitializer first = CreateInitializer([]);
        await first.InitialiseAsync();
        Assert.IsTrue(first.DatabaseWasCreated, "Precondition: the first run is the one that creates it.");

        QuotinatorDatabaseInitializer second = CreateInitializer([]);
        await second.InitialiseAsync();

        Assert.IsFalse(second.DatabaseWasCreated,
            "A restart against a database that already existed created nothing.");
    }

    /// <summary>
    /// #371: every migration that actually ran is reported on its own, not collapsed into the single
    /// <c>MigrationApplied</c> banner line, which cannot say what any one of them did.
    /// </summary>
    [TestMethod]
    public async Task AppliedMigrations_AreReportedIndividually()
    {
        QuotinatorDatabaseInitializer created = CreateInitializer([]);
        await created.InitialiseAsync();

        List<SchemaMigration> withTwoMore =
        [
            .. QuotinatorMigrations.All,
            new SchemaMigration
            {
                Version     = QuotinatorMigrations.All.Count + 1,
                Sql         = "CREATE TABLE IF NOT EXISTS Test_371_First (Id INTEGER);",
                Description = "Adds the first #371 probe table.",
            },
            new SchemaMigration
            {
                Version     = QuotinatorMigrations.All.Count + 2,
                Sql         = "CREATE TABLE IF NOT EXISTS Test_371_Second (Id INTEGER);",
                Description = "Adds the second #371 probe table.",
            },
        ];

        QuotinatorDatabaseInitializer upgraded = CreateInitializer([], withTwoMore, useBaseline: true);
        await upgraded.InitialiseAsync();

        Assert.HasCount(2, upgraded.MigrationsApplied,
            "Two migrations were pending, so two must be reported: one entry each, not one summary.");
        Assert.AreEqual(QuotinatorMigrations.All.Count + 1, upgraded.MigrationsApplied[0].Version);
        Assert.AreEqual(QuotinatorMigrations.All.Count + 2, upgraded.MigrationsApplied[1].Version);
        Assert.AreEqual(MigrationPhase.App, upgraded.MigrationsApplied[0].Phase,
            "A consumer migration belongs to the App phase, which is what separates it from Data's own list.");
    }

    /// <summary>
    /// #371: the reported entry carries what the migration did. A version number alone is what
    /// <c>System_SchemaVersion</c> already had, and is the whole reason this issue exists.
    /// </summary>
    [TestMethod]
    public async Task AppliedMigration_IsReportedByItsDescriptionNotOnlyItsVersion()
    {
        const string description = "Adds the #371 description probe table.";

        QuotinatorDatabaseInitializer created = CreateInitializer([]);
        await created.InitialiseAsync();

        List<SchemaMigration> withOneMore =
        [
            .. QuotinatorMigrations.All,
            new SchemaMigration
            {
                Version     = QuotinatorMigrations.All.Count + 1,
                Sql         = "CREATE TABLE IF NOT EXISTS Test_371_Described (Id INTEGER);",
                Description = description,
            },
        ];

        QuotinatorDatabaseInitializer upgraded = CreateInitializer([], withOneMore, useBaseline: true);
        await upgraded.InitialiseAsync();

        AppliedMigrationResult applied = upgraded.MigrationsApplied.Single();
        Assert.AreEqual(description, applied.Description,
            "The description on the migration's own record is what the report must carry.");
    }

    /// <summary>
    /// #371, the negative: a database with nothing pending applied no migration, so it reports none.
    /// </summary>
    [TestMethod]
    public async Task NoPendingMigrations_ReportsNoAppliedMigrations()
    {
        QuotinatorDatabaseInitializer first = CreateInitializer([]);
        await first.InitialiseAsync();

        QuotinatorDatabaseInitializer second = CreateInitializer([]);
        await second.InitialiseAsync();

        Assert.IsEmpty(second.MigrationsApplied,
            "Nothing was pending, so nothing was applied, so nothing is reported.");
    }

    /// <summary>
    /// #371 requirement 4, as a control rather than a red test: the initializer only *reports*. The
    /// notification is written by the consumer afterwards, because <c>System_Notification</c> may not
    /// exist while migrations run and a table-rebuild migration may be mid-flight.
    /// </summary>
    /// <remarks>
    /// This asserts behaviour that is already correct and has to stay correct, so it can only go red if
    /// this issue writes the notification from the wrong side.
    /// </remarks>
    [TestMethod]
    public async Task ApplyingMigrations_WritesNoNotificationItself()
    {
        QuotinatorDatabaseInitializer created = CreateInitializer([]);
        await created.InitialiseAsync();

        int before = await CountNotificationsAsync();

        List<SchemaMigration> withOneMore =
        [
            .. QuotinatorMigrations.All,
            new SchemaMigration
            {
                Version     = QuotinatorMigrations.All.Count + 1,
                Sql         = "CREATE TABLE IF NOT EXISTS Test_371_Silent (Id INTEGER);",
                Description = "Adds the #371 silence probe table.",
            },
        ];

        QuotinatorDatabaseInitializer upgraded = CreateInitializer([], withOneMore, useBaseline: true);
        await upgraded.InitialiseAsync();

        Assert.HasCount(1, upgraded.MigrationsApplied, "Precondition: a migration actually ran.");
        Assert.AreEqual(before, await CountNotificationsAsync(),
            "Applying a migration must write no notification from inside the initializer.");
    }

    private async Task<int> CountNotificationsAsync()
    {
        using SqliteConnection connection = new($"Data Source={_dbPath}");
        await connection.OpenAsync(TestContext.CancellationToken);
        return await connection.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM System_Notification;");
    }

    #endregion

    public TestContext TestContext { get; set; }
}
