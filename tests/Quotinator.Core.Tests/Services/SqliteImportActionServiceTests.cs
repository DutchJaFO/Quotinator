using Quotinator.Core.Enums;
using Quotinator.Data.Enums;
using System.Text.Json;
using Dapper;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging.Abstractions;
using Quotinator.Core.Import;
using Quotinator.Core.Models;
using Quotinator.Data.Connections;
using Quotinator.Data.Csv;
using Quotinator.Data.Database;
using Quotinator.Data.Entities;
using Quotinator.Data.Helpers;
using Quotinator.Data.Import;
using Quotinator.Data.Models;
using Quotinator.Data.Notifications;
using Quotinator.Data.Repositories;
using Quotinator.Data.Testing.Diagnostics;
using Quotinator.Data.Testing.NoOps;
using Quotinator.Core.Database;
using Quotinator.Core.Entities;
using Quotinator.Core.Helpers;
using Quotinator.Core.Services;
using Quotinator.Data.Testing.Database;

namespace Quotinator.Core.Tests.Services;

/// <summary>
/// Exercises <see cref="SqliteImportActionService"/> against a real, freshly-migrated SQLite schema
/// — the actual decide/apply/discard workflow that replaces #149's conflict-resolution service.
/// </summary>
[TestClass]
public class SqliteImportActionServiceTests
{
    private TempDirectory _tempDir = null!;
    private string _dbPath  = null!;
    private SqliteConnectionFactory _factory = null!;
    private ImportActionReader _actionReader = null!;
    private ImportActionWriter _actionWriter = null!;
    private ImportActionResolutionCoordinator _coordinator = null!;
    private SqliteImportActionService _service = null!;

    private readonly RecordingNotificationWriter _notificationWriter = new();

    /// <summary>
    /// Records which triggers were dismissed. Local to this class rather than shared: only #304's
    /// import-side dismiss needs to observe this here, and a helper generalised against one consumer
    /// tends to be wrong in ways the second one reveals.
    /// </summary>
    private sealed class RecordingNotificationWriter : INotificationWriter
    {
        public List<NotificationDismissTrigger> DismissByTriggerCalls { get; } = [];

        public Task<NotificationEntity> WriteAsync(
            NotificationType type, string body, Guid? appVersionId, string? title = null,
            DateTime? expiresAt = null, NotificationDismissTrigger? dismissTrigger = null,
            string? metadata = null, NotificationMetadataKind? metadataKind = null,
            IReadOnlyList<NotificationTranslation>? translations = null)
            => Task.FromResult(new NotificationEntity { Body = body });

        public Task<NotificationEntity?> DismissAsync(Guid id, string? language = null)
            => Task.FromResult<NotificationEntity?>(null);

        public Task<int> DismissByTriggerAsync(NotificationDismissTrigger trigger, NotificationResolution? resolution = null)
        {
            DismissByTriggerCalls.Add(trigger);
            return Task.FromResult(0);
        }

        /// <summary>
        /// Records every batch-scoped dismissal, which is what #303's per-batch alerts depend on —
        /// including the resolution that settled it, which #308 added and this fake originally dropped.
        /// A fake that accepts a parameter and records only some of it reports a partial call as a
        /// complete one, and no assertion above it can tell the difference.
        /// </summary>
        public List<(NotificationDismissTrigger Trigger, string BatchId, NotificationDismissReason Reason, NotificationResolution? Resolution)> DismissByTriggerAndBatchCalls { get; } = [];

        public Task<int> DismissByTriggerAndBatchAsync(NotificationDismissTrigger trigger, string batchId, NotificationDismissReason reason, NotificationResolution? resolution = null)
        {
            DismissByTriggerAndBatchCalls.Add((trigger, batchId, reason, resolution));
            return Task.FromResult(0);
        }
    }

    [TestInitialize]
    public async Task TestInitialize()
    {
        _tempDir = new TempDirectory("quotinator_action_service_test_");
        _dbPath  = Path.Combine(_tempDir.Path, "test.db");
        _factory = new SqliteConnectionFactory(_dbPath);

        DatabaseOptions options       = new() { DbPath = _dbPath, BackupsPath = Path.Combine(_tempDir.Path, "backups") };
        SqliteImportBatchRepository importBatches = new(_factory, NoOpAuditEntryWriter.Instance, NoOpCallerContext.Instance);

        _actionReader = new ImportActionReader(_factory);
        _actionWriter = new ImportActionWriter(_factory);
        _coordinator  = new ImportActionResolutionCoordinator(_actionReader, _actionWriter, _factory, importBatches);
        _service      = new SqliteImportActionService(_actionReader, _coordinator, _actionWriter, NoOpAuditEntryWriter.Instance, new ChangeWriter(_factory),
            new SqliteRestorableRepository<QuoteEntity>(_factory, NoOpAuditEntryWriter.Instance, NoOpCallerContext.Instance),
            new SqliteRestorableRepository<SourceEntity>(_factory, NoOpAuditEntryWriter.Instance, NoOpCallerContext.Instance),
            new SqliteRestorableRepository<CharacterEntity>(_factory, NoOpAuditEntryWriter.Instance, NoOpCallerContext.Instance),
            new SqliteRestorableRepository<PersonEntity>(_factory, NoOpAuditEntryWriter.Instance, NoOpCallerContext.Instance),
            new SqliteRestorableRepository<ConversationEntity>(_factory, NoOpAuditEntryWriter.Instance, NoOpCallerContext.Instance),
            new SqliteRestorableRepository<StageDirectionEntity>(_factory, NoOpAuditEntryWriter.Instance, NoOpCallerContext.Instance),
            new SqliteRestorableRepository<SoundCueEntity>(_factory, NoOpAuditEntryWriter.Instance, NoOpCallerContext.Instance),
            importBatches, _factory, _notificationWriter);

        QuotinatorDatabaseInitializer db = new(_factory, options, QuotinatorMigrations.All, [], importBatches,
            _coordinator, _service, _actionWriter, NoOpAuditEntryWriter.Instance,
            NoOpCallerContext.Instance, NullLogger<DatabaseInitializer>.Instance, NoOpSourceCacheUpdater.Instance,
            autoUpdateSources: false,
            autoPurgeBundledImportActions: false, autoPurgeUserImportActions: false,
            NoOpRuleFileOverridePathResolver.Instance, NoOpSourceFileOverrideRegistry.Instance, NoOpFileResourceRepository.Instance,
            NoOpNotificationReader.Instance, NoOpNotificationWriter.Instance, NoOpNotificationTextSource.Instance,
            new AppVersionTracker(_factory), new VersionService(), NoOpDiskSpaceProvider.Instance,
            TestDatabaseChecks.ForMain(options.DbPath, QuotinatorMigrations.All, QuotinatorMigrations.Baseline),
            QuotinatorMigrations.Baseline);
        await db.InitialiseAsync();
    }

    [TestCleanup]
    public void TestCleanup()
    {
        _tempDir.Dispose();
    }

    private static SourceQuoteDto BuildQuote(string id, string source = "Casablanca", string? character = "Rick Blaine", string quoteText = "Here's looking at you, kid.", string[]? genres = null) => new()
    {
        Id               = id,
        QuoteText        = quoteText,
        OriginalLanguage = "en",
        Source           = source,
        Character        = character,
        Type             = QuoteType.Movie,
        Genres           = genres ?? [],
    };

    private async Task<IReadOnlyList<ImportActionEntity>> PlanAndStageAsync(
        IReadOnlyList<SourceQuoteDto> quotes, Guid batchId, DuplicateResolutionPolicy policy,
        IReadOnlyList<SourceEntryDto>? sources = null,
        IReadOnlyList<SourceStageDirectionDto>? stageDirections = null,
        IReadOnlyList<SourceSoundCueDto>? soundCues = null,
        IReadOnlyList<SourceConversationDto>? conversations = null,
        IReadOnlyList<PersonEntryDto>? people = null,
        IReadOnlyList<SeriesEntryDto>? series = null,
        IReadOnlyList<UniverseEntryDto>? universe = null,
        IReadOnlyList<CharacterEntryDto>? characters = null,
        ConflictRuleLookup? conflictRules = null,
        SourceAliasLookup? sourceAliases = null)
    {
        using SqliteConnection conn = new($"Data Source={_dbPath}");
        await conn.OpenAsync(TestContext.CancellationToken);

        // Sources.ImportBatchId (and Characters/People/Quotes) is a real FK to ImportBatches — the
        // applier's writes need a genuine row to reference, same as production's own batch-first flow.
        // #177: Status must be set explicitly to 'Staged' here, matching what SqliteQuoteImportService
        // and QuotinatorDatabaseInitializer both do at real batch creation — the ImportBatches.Status
        // column's own schema default is 'Applied' (added retroactively for pre-#154 rows), so omitting
        // it here silently gave every batch this helper creates a starting Status of 'Applied' before
        // anything was ever actually applied, masking #177's own bug from every test in this file that
        // exercises ReverseBatchAsync without going through the real production insert path.
        string now = DateTime.UtcNow.ToString("yyyy-MM-dd HH:mm:ss");
        await conn.ExecuteAsync(
            "INSERT INTO Import_Batch (Id, Name, Type, Status, ImportedAt, DateCreated) VALUES (@Id, 'test', 'Import', 'Staged', @now, @now)",
            new { Id = batchId, now });

        IReadOnlyList<ImportActionEntity> actions = await ImportActionPlanner.PlanAsync(conn, quotes, batchId, policy, sources: sources, stageDirections: stageDirections, soundCues: soundCues, conversations: conversations, people: people, series: series, universe: universe, characters: characters, conflictRules: conflictRules, sourceAliases: sourceAliases);
        await _coordinator.StageAsync(actions);
        return actions;
    }

    [TestMethod]
    public async Task DecideAsync_NonQuoteAction_ReturnsNotDecidableWithoutThrowing()
    {
        Guid batchId = Guid.NewGuid();
        IReadOnlyList<ImportActionEntity> actions = await PlanAndStageAsync([BuildQuote("11111111-1111-4111-8111-111111111111")], batchId, DuplicateResolutionPolicy.NewestWins);
        ImportActionEntity sourceAction = actions.Single(a => a.EntityType == "Source");

        using ThrownExceptionRecorder.Scope scope = ThrownExceptionRecorder.Begin();
        ImportActionDecideResult result = await _service.DecideAsync(sourceAction.Id, new ConflictDecisionRequest(), TestContext.CancellationToken);

        Assert.AreEqual(ImportActionDecideOutcome.NotDecidable, result.Outcome);
        Assert.AreEqual("Source", result.EntityType);
        Assert.IsEmpty(scope.Thrown, ThrownTypes(scope));
    }

    [TestMethod]
    public async Task DecideAsync_UnknownId_ReturnsNotFoundWithoutThrowing()
    {
        using ThrownExceptionRecorder.Scope scope = ThrownExceptionRecorder.Begin();
        ImportActionDecideResult result = await _service.DecideAsync(Guid.NewGuid(), new ConflictDecisionRequest(), TestContext.CancellationToken);

        Assert.AreEqual(ImportActionDecideOutcome.NotFound, result.Outcome);
        Assert.IsEmpty(scope.Thrown, ThrownTypes(scope));
    }

    [TestMethod]
    public async Task DecideAsync_AlreadyAppliedAction_ReturnsAlreadyResolvedWithoutThrowing()
    {
        string id = "22111111-1111-4111-8111-111111111111";
        await SeedExistingQuoteAsync(id, "Original text");
        IReadOnlyList<ImportActionEntity> actions = await PlanAndStageAsync([BuildQuote(id)], Guid.NewGuid(), DuplicateResolutionPolicy.Review);
        ImportActionEntity quoteAction = actions.Single(a => a.EntityType == "Quote");
        ConflictDecisionRequest everyFieldDecided = new() { QuoteText = new FieldDecision { Choice = FieldResolutionChoice.Replace } };
        await _service.DecideAsync(quoteAction.Id, everyFieldDecided, TestContext.CancellationToken);
        await _service.ApplyBatchAsync(quoteAction.BatchId, cancellationToken: TestContext.CancellationToken);

        using ThrownExceptionRecorder.Scope scope = ThrownExceptionRecorder.Begin();
        ImportActionDecideResult result = await _service.DecideAsync(quoteAction.Id, everyFieldDecided, TestContext.CancellationToken);

        Assert.AreEqual(ImportActionDecideOutcome.AlreadyResolved, result.Outcome);
        Assert.AreEqual(nameof(ImportActionStatus.Applied), result.CurrentStatus);
        Assert.IsEmpty(scope.Thrown, ThrownTypes(scope));
    }

    [TestMethod]
    public async Task DecideAsync_AmbiguousFieldLeftUndecided_ReturnsUnresolvedFieldNamesWithoutThrowing()
    {
        string id = "21111111-1111-4111-8111-111111111111";
        await SeedExistingQuoteAsync(id, "Original text");

        IReadOnlyList<ImportActionEntity> actions = await PlanAndStageAsync([BuildQuote(id)], Guid.NewGuid(), DuplicateResolutionPolicy.Review);
        ImportActionEntity quoteAction = actions.Single(a => a.EntityType == "Quote");

        using ThrownExceptionRecorder.Scope scope = ThrownExceptionRecorder.Begin();
        ImportActionDecideResult result = await _service.DecideAsync(quoteAction.Id, new ConflictDecisionRequest(), TestContext.CancellationToken);

        Assert.AreEqual(ImportActionDecideOutcome.UnresolvedFields, result.Outcome);
        Assert.Contains("quoteText", result.UnresolvedFields);
        Assert.IsEmpty(scope.Thrown, ThrownTypes(scope));

        ImportActionEntity? found = await _actionReader.GetByIdAsync(quoteAction.Id);
        Assert.AreEqual(ImportActionStatus.Pending, found!.Status.Parsed, "Nothing is stored for an incomplete decision");
    }

    [TestMethod]
    public async Task DecideAsync_AllFieldsDecided_ReturnsDecided()
    {
        string id = "32111111-1111-4111-8111-111111111111";
        await SeedExistingQuoteAsync(id, "Original text");

        IReadOnlyList<ImportActionEntity> actions = await PlanAndStageAsync([BuildQuote(id)], Guid.NewGuid(), DuplicateResolutionPolicy.Review);
        ImportActionEntity quoteAction = actions.Single(a => a.EntityType == "Quote");

        ImportActionDecideResult result = await _service.DecideAsync(quoteAction.Id, new ConflictDecisionRequest
        {
            QuoteText = new FieldDecision { Choice = FieldResolutionChoice.Replace },
        }, TestContext.CancellationToken);

        Assert.AreEqual(ImportActionDecideOutcome.Decided, result.Outcome);
        Assert.AreEqual(quoteAction.Id, result.ActionId);
    }

    // ── #410 — every Add answers an outcome; a held Quote Add is waiting on its file or a rule ──

    /// <summary>Two new TV quotes from one title under two dates: the second is held for review.</summary>
    private async Task<ImportActionEntity> StageQuoteAddHeldOverASecondDateAsync()
    {
        SourceQuoteDto first  = new() { Id = "41011111-1111-4111-8111-11111111111a", QuoteText = "The first line.", OriginalLanguage = "en", Source = "Fixture Series 410", Date = "2015", Type = QuoteType.Tv };
        SourceQuoteDto second = new() { Id = "41011111-1111-4111-8111-11111111111b", QuoteText = "The second line.", OriginalLanguage = "en", Source = "Fixture Series 410", Date = "2017", Type = QuoteType.Tv };

        IReadOnlyList<ImportActionEntity> actions = await PlanAndStageAsync([first, second], Guid.NewGuid(), DuplicateResolutionPolicy.NewestWins);
        ImportActionEntity held = actions.Single(a => a.EntityType == "Quote" && a.Status.Parsed == ImportActionStatus.Pending);
        Assert.AreEqual(ImportActionKind.Add, held.ActionType.Parsed, "Precondition: the held quote is an Add");
        return held;
    }

    private static void AssertHeldForReview(ImportActionDecideResult result, ThrownExceptionRecorder.Scope scope, string status)
    {
        Assert.IsEmpty(scope.Thrown, ThrownTypes(scope));
        Assert.AreEqual(ImportActionDecideOutcome.HeldForReview, result.Outcome);
        Assert.AreEqual(status, result.CurrentStatus);
    }

    [TestMethod]
    public async Task DecideAsync_QuoteAddHeldOverASecondDate_ReturnsHeldForReviewWithoutThrowing()
    {
        ImportActionEntity held = await StageQuoteAddHeldOverASecondDateAsync();

        using ThrownExceptionRecorder.Scope scope = ThrownExceptionRecorder.Begin();
        ImportActionDecideResult result = await _service.DecideAsync(held.Id, new ConflictDecisionRequest(), TestContext.CancellationToken);

        AssertHeldForReview(result, scope, "Pending");
    }

    [TestMethod]
    public async Task DecideAsync_QuoteAddHeldByARuleMatchingNothing_ReturnsHeldForReviewWithoutThrowing()
    {
        string id = "41011111-1111-4111-8111-11111111111c";
        const string text = "A line a keep rule was written for before it was ever stored.";
        ConflictRuleLookup rules = new([new ConflictResolutionRule
        {
            EntityId       = id,
            ExistingRecord = JsonSerializer.Deserialize<JsonElement>($$"""{"quoteText":"{{text}}"}"""),
            IncomingRecord = JsonSerializer.Deserialize<JsonElement>($$"""{"quoteText":"{{text}}"}"""),
            Fields         = [new ConflictResolutionFieldRule { Field = "quoteText", Resolution = FieldResolutionChoice.Keep, RecordedIncomingValue = JsonSerializer.Deserialize<JsonElement>($"\"{text}\"") }],
        }]);

        IReadOnlyList<ImportActionEntity> actions = await PlanAndStageAsync([BuildQuote(id, quoteText: text)], Guid.NewGuid(), DuplicateResolutionPolicy.Review, conflictRules: rules);
        ImportActionEntity held = actions.Single(a => a.EntityType == "Quote");
        Assert.AreEqual(ImportActionStatus.Pending, held.Status.Parsed, "Precondition: a keep rule matching nothing stored holds the Add");

        using ThrownExceptionRecorder.Scope scope = ThrownExceptionRecorder.Begin();
        ImportActionDecideResult result = await _service.DecideAsync(held.Id, new ConflictDecisionRequest(), TestContext.CancellationToken);

        AssertHeldForReview(result, scope, "Pending");
    }

    [TestMethod]
    public async Task DecideAsync_StaleQuoteAdd_ReturnsHeldForReviewWithoutThrowing()
    {
        // The source the alias's canonical pair hashes to, stored under a title renamed away from it.
        using (SqliteConnection conn = new($"Data Source={_dbPath}"))
        {
            await conn.OpenAsync(TestContext.CancellationToken);
            await conn.ExecuteAsync("INSERT INTO Quotinator_Source (Id, Title, Type, DateCreated) VALUES (@Id, 'Fixture Canon 410 (Renamed)', 'Movie', @now)",
                new { Id = EntityIdentity.SourceId("Fixture Canon 410", "movie"), now = DateTime.UtcNow.ToString("yyyy-MM-dd HH:mm:ss") });
        }
        SourceAliasLookup aliases = new([new SourceAliasRule { Title = "Fixture Alias 410", Type = "movie", CanonicalTitle = "Fixture Canon 410", CanonicalType = "movie" }]);

        IReadOnlyList<ImportActionEntity> actions = await PlanAndStageAsync(
            [BuildQuote("41011111-1111-4111-8111-11111111111d", source: "Fixture Alias 410", character: null)],
            Guid.NewGuid(), DuplicateResolutionPolicy.NewestWins, sourceAliases: aliases);
        ImportActionEntity held = actions.Single(a => a.EntityType == "Quote");
        Assert.AreEqual(ImportActionStatus.Stale, held.Status.Parsed, "Precondition: a renamed canonical source makes the alias stale");

        using ThrownExceptionRecorder.Scope scope = ThrownExceptionRecorder.Begin();
        ImportActionDecideResult result = await _service.DecideAsync(held.Id, new ConflictDecisionRequest(), TestContext.CancellationToken);

        AssertHeldForReview(result, scope, "Stale");
    }

    [TestMethod]
    public async Task DecideAsync_QuoteAddBlockedAsADuplicateOfAStoredQuote_ReturnsHeldForReviewWithoutThrowing()
    {
        await StageAndApplyAsync(BuildQuote("41011111-1111-4111-8111-11111111111e"), DuplicateResolutionPolicy.NewestWins);

        IReadOnlyList<ImportActionEntity> actions = await PlanAndStageAsync([BuildQuote("41011111-1111-4111-8111-11111111111f")], Guid.NewGuid(), DuplicateResolutionPolicy.NewestWins);
        ImportActionEntity held = actions.Single(a => a.EntityType == "Quote");
        Assert.AreEqual(ImportActionStatus.Blocked, held.Status.Parsed, "Precondition: the same text and source as a stored quote blocks the Add");

        using ThrownExceptionRecorder.Scope scope = ThrownExceptionRecorder.Begin();
        ImportActionDecideResult result = await _service.DecideAsync(held.Id, new ConflictDecisionRequest(), TestContext.CancellationToken);

        AssertHeldForReview(result, scope, "Blocked");
    }

    [TestMethod]
    public async Task DecideAsync_QuoteAddBlockedAsADuplicateWithinItsFile_ReturnsHeldForReviewWithoutThrowing()
    {
        IReadOnlyList<ImportActionEntity> actions = await PlanAndStageAsync(
            [BuildQuote("41021111-1111-4111-8111-11111111111a"), BuildQuote("41021111-1111-4111-8111-11111111111b")],
            Guid.NewGuid(), DuplicateResolutionPolicy.NewestWins);
        ImportActionEntity held = actions.Single(a => a.EntityType == "Quote" && a.Status.Parsed == ImportActionStatus.Blocked);

        using ThrownExceptionRecorder.Scope scope = ThrownExceptionRecorder.Begin();
        ImportActionDecideResult result = await _service.DecideAsync(held.Id, new ConflictDecisionRequest(), TestContext.CancellationToken);

        AssertHeldForReview(result, scope, "Blocked");
    }

    [TestMethod]
    public async Task DecideAsync_AppliedQuoteAdd_ReturnsAlreadyResolvedWithoutThrowing()
    {
        Guid batchId = await StageAndApplyAsync(BuildQuote("41031111-1111-4111-8111-11111111111a"), DuplicateResolutionPolicy.NewestWins);
        ImportActionEntity applied = (await _actionReader.GetAllForBatchAsync(batchId.ToCanonicalId())).Single(a => a.EntityType == "Quote");

        using ThrownExceptionRecorder.Scope scope = ThrownExceptionRecorder.Begin();
        ImportActionDecideResult result = await _service.DecideAsync(applied.Id, new ConflictDecisionRequest(), TestContext.CancellationToken);

        Assert.IsEmpty(scope.Thrown, ThrownTypes(scope));
        Assert.AreEqual(ImportActionDecideOutcome.AlreadyResolved, result.Outcome);
    }

    [TestMethod]
    public async Task DecideAsync_DecidedQuoteAdd_ReturnsNotDecidableWithoutThrowing()
    {
        IReadOnlyList<ImportActionEntity> actions = await PlanAndStageAsync([BuildQuote("41031111-1111-4111-8111-11111111111b")], Guid.NewGuid(), DuplicateResolutionPolicy.NewestWins);
        ImportActionEntity decided = actions.Single(a => a.EntityType == "Quote");
        Assert.AreEqual(ImportActionStatus.Decided, decided.Status.Parsed, "Precondition: a new quote with nothing in its way is staged Decided");

        using ThrownExceptionRecorder.Scope scope = ThrownExceptionRecorder.Begin();
        ImportActionDecideResult result = await _service.DecideAsync(decided.Id, new ConflictDecisionRequest(), TestContext.CancellationToken);

        Assert.IsEmpty(scope.Thrown, ThrownTypes(scope));
        Assert.AreEqual(ImportActionDecideOutcome.NotDecidable, result.Outcome);
        Assert.AreEqual("Add", result.ActionType);
    }

    [TestMethod]
    [DataRow("Source")]
    [DataRow("Character")]
    public async Task DecideAsync_AppliedNonQuoteAdd_ReturnsAlreadyResolved(string entityType)
    {
        Guid batchId = await StageAndApplyAsync(BuildQuote("41031111-1111-4111-8111-11111111111c"), DuplicateResolutionPolicy.NewestWins);
        ImportActionEntity applied = (await _actionReader.GetAllForBatchAsync(batchId.ToCanonicalId())).Single(a => a.EntityType == entityType);

        ImportActionDecideResult result = await _service.DecideAsync(applied.Id, new ConflictDecisionRequest(), TestContext.CancellationToken);

        Assert.AreEqual(ImportActionDecideOutcome.AlreadyResolved, result.Outcome);
    }

    [TestMethod]
    public async Task BulkDecideAsync_HeldQuoteAdd_ReportedAsRowErrorWithoutThrowing()
    {
        ImportActionEntity held = await StageQuoteAddHeldOverASecondDateAsync();
        ImportActionFieldRowDto row = Field(held.Id, held.EntityId, ImportActionEntityTypes.Quote, "quoteText", FieldResolutionChoice.Replace);

        using ThrownExceptionRecorder.Scope scope = ThrownExceptionRecorder.Begin();
        BulkDecideResponse response = await _service.BulkDecideAsync(held.BatchId, [row], TestContext.CancellationToken);

        Assert.IsEmpty(scope.Thrown, ThrownTypes(scope));
        Assert.AreEqual(0, response.ActionsDecided);
        BulkDecideRowError error = response.Errors.Single();
        Assert.AreEqual(held.Id, error.ActionId);
        Assert.Contains("held for review", error.Message);
    }

    [TestMethod]
    public async Task BulkDecideAsync_AmbiguousFieldLeftUndecided_ReportedAsRowErrorWithoutThrowing()
    {
        string id = "23111111-1111-4111-8111-111111111111";
        await SeedExistingQuoteAsync(id, "Original text");

        IReadOnlyList<ImportActionEntity> actions = await PlanAndStageAsync([BuildQuote(id, character: "Someone else")], Guid.NewGuid(), DuplicateResolutionPolicy.Review);
        ImportActionEntity quoteAction = actions.Single(a => a.EntityType == "Quote");
        ImportActionFieldRowDto onlyCharacter = Field(quoteAction.Id, quoteAction.EntityId, ImportActionEntityTypes.Quote, "character", FieldResolutionChoice.Keep);

        using ThrownExceptionRecorder.Scope scope = ThrownExceptionRecorder.Begin();
        BulkDecideResponse response = await _service.BulkDecideAsync(quoteAction.BatchId, [onlyCharacter], TestContext.CancellationToken);

        Assert.AreEqual(0, response.ActionsDecided);
        BulkDecideRowError error = response.Errors.Single();
        Assert.AreEqual(quoteAction.Id, error.ActionId);
        Assert.AreEqual("The following fields are ambiguous and need an explicit decision: quoteText", error.Message);
        Assert.IsEmpty(scope.Thrown, ThrownTypes(scope));
    }

    [TestMethod]
    public async Task GetPagedAsync_PendingModifyConflicts_ReportsAmbiguousFieldsWithoutThrowing()
    {
        string id = "24111111-1111-4111-8111-111111111111";
        await SeedExistingQuoteAsync(id, "Original text");
        IReadOnlyList<ImportActionEntity> actions = await PlanAndStageAsync([BuildQuote(id)], Guid.NewGuid(), DuplicateResolutionPolicy.Review);
        string batchId = actions[0].BatchId;

        using ThrownExceptionRecorder.Scope scope = ThrownExceptionRecorder.Begin();
        PagedItems<ImportActionSummaryResponse> page = await _service.GetPagedAsync(batchId, "Pending", null, 1, 0, TestContext.CancellationToken);

        ImportActionSummaryResponse quote = page.Items.Single(a => a.EntityType == "Quote");
        Assert.Contains("quoteText", quote.AmbiguousFields, "Control: the listing still reports what needs deciding");
        Assert.IsEmpty(scope.Thrown, ThrownTypes(scope));
    }

    // ── #409 — a case-only change is held for review, so every later step must see it too ──

    private const string CaseOnlyQuoteText = "HERE'S LOOKING AT YOU, KID.";

    /// <summary>
    /// Stores <see cref="BuildQuote"/>'s quote by importing and applying it, then stages
    /// <paramref name="incoming"/> under review. Imported rather than inserted, because
    /// <see cref="SeedExistingQuoteAsync"/> stores no character.
    /// </summary>
    private async Task<ImportActionEntity> StageCaseOnlyChangeAsync(string id, SourceQuoteDto incoming)
    {
        await StageAndApplyAsync(BuildQuote(id), DuplicateResolutionPolicy.NewestWins);

        IReadOnlyList<ImportActionEntity> actions = await PlanAndStageAsync([incoming], Guid.NewGuid(), DuplicateResolutionPolicy.Review);
        ImportActionEntity quoteAction = actions.Single(a => a.EntityType == "Quote");
        Assert.AreEqual(ImportActionStatus.Pending, quoteAction.Status.Parsed, "Precondition: the case-only change is held for review");
        return quoteAction;
    }

    [TestMethod]
    public async Task GetPagedAsync_QuoteTextDiffersOnlyByCase_ReportsQuoteTextAsAmbiguous()
    {
        string id = "40911111-1111-4111-8111-11111111111a";
        ImportActionEntity quoteAction = await StageCaseOnlyChangeAsync(id, BuildQuote(id, quoteText: CaseOnlyQuoteText));

        PagedItems<ImportActionSummaryResponse> page = await _service.GetPagedAsync(quoteAction.BatchId, "Pending", null, 1, 0, TestContext.CancellationToken);

        Assert.AreSequenceEqual(["quoteText"], page.Items.Single(a => a.EntityType == "Quote").AmbiguousFields);
    }

    [TestMethod]
    public async Task GetPagedAsync_CharacterDiffersOnlyByCase_ReportsCharacterAsAmbiguous()
    {
        string id = "40911111-1111-4111-8111-11111111111b";
        ImportActionEntity quoteAction = await StageCaseOnlyChangeAsync(id, BuildQuote(id, character: "RICK BLAINE"));

        PagedItems<ImportActionSummaryResponse> page = await _service.GetPagedAsync(quoteAction.BatchId, "Pending", null, 1, 0, TestContext.CancellationToken);

        Assert.AreSequenceEqual(["character"], page.Items.Single(a => a.EntityType == "Quote").AmbiguousFields);
    }

    [TestMethod]
    public async Task DecideAsync_QuoteTextDiffersOnlyByCase_NoDecision_IsRefused()
    {
        string id = "40911111-1111-4111-8111-11111111111c";
        ImportActionEntity quoteAction = await StageCaseOnlyChangeAsync(id, BuildQuote(id, quoteText: CaseOnlyQuoteText));

        ImportActionDecideResult result = await _service.DecideAsync(quoteAction.Id, new ConflictDecisionRequest(), TestContext.CancellationToken);

        Assert.AreEqual(ImportActionDecideOutcome.UnresolvedFields, result.Outcome);
        Assert.AreSequenceEqual(["quoteText"], result.UnresolvedFields);
        ImportActionEntity? found = await _actionReader.GetByIdAsync(quoteAction.Id);
        Assert.AreEqual(ImportActionStatus.Pending, found!.Status.Parsed, "Nobody chose a side, so nothing is decided");
    }

    /// <summary>The positive half of <see cref="DecideAsync_QuoteTextDiffersOnlyByCase_NoDecision_IsRefused"/>: an explicit choice settles it, and applying stores the chosen casing.</summary>
    [TestMethod]
    public async Task DecideAsync_QuoteTextDiffersOnlyByCase_Replace_TakesIncomingText()
    {
        string id = "40911111-1111-4111-8111-11111111111d";
        ImportActionEntity quoteAction = await StageCaseOnlyChangeAsync(id, BuildQuote(id, quoteText: CaseOnlyQuoteText));

        ImportActionDecideResult result = await _service.DecideAsync(quoteAction.Id, new ConflictDecisionRequest
        {
            QuoteText = new FieldDecision { Choice = FieldResolutionChoice.Replace },
        }, TestContext.CancellationToken);
        await _service.ApplyBatchAsync(quoteAction.BatchId, cancellationToken: TestContext.CancellationToken);

        Assert.AreEqual(ImportActionDecideOutcome.Decided, result.Outcome);
        Assert.AreEqual(CaseOnlyQuoteText, await ReadStoredQuoteTextAsync(id));
    }

    /// <summary>The pending-review notification's "Take incoming" goes through <see cref="SqliteImportActionService.DecideBatchAsync"/>.</summary>
    [TestMethod]
    public async Task DecideBatchAsync_QuoteTextDiffersOnlyByCase_DecidesIt()
    {
        string id = "40911111-1111-4111-8111-11111111111e";
        ImportActionEntity quoteAction = await StageCaseOnlyChangeAsync(id, BuildQuote(id, quoteText: CaseOnlyQuoteText));

        int decided = await _service.DecideBatchAsync(quoteAction.BatchId, FieldResolutionChoice.Replace, TestContext.CancellationToken);

        Assert.AreEqual(1, decided);
        ImportActionEntity? found = await _actionReader.GetByIdAsync(quoteAction.Id);
        Assert.AreEqual(ImportActionStatus.Decided, found!.Status.Parsed);
    }

    private async Task<string> ReadStoredQuoteTextAsync(string id)
    {
        using SqliteConnection conn = new($"Data Source={_dbPath}");
        await conn.OpenAsync(TestContext.CancellationToken);
        return await conn.ExecuteScalarAsync<string>("SELECT QuoteText FROM Quotinator_Quote WHERE LOWER(Id) = LOWER(@id)", new { id }) ?? string.Empty;
    }

    [TestMethod]
    public async Task ExportBatchAsync_PendingModifyConflicts_ReportsAmbiguousFieldsWithoutThrowing()
    {
        string id = "25111111-1111-4111-8111-111111111111";
        await SeedExistingQuoteAsync(id, "Original text");
        IReadOnlyList<ImportActionEntity> actions = await PlanAndStageAsync([BuildQuote(id)], Guid.NewGuid(), DuplicateResolutionPolicy.Review);
        string batchId = actions[0].BatchId;

        using ThrownExceptionRecorder.Scope scope = ThrownExceptionRecorder.Begin();
        IReadOnlyList<ImportActionFieldRowResponse> rows = await _service.ExportBatchAsync(batchId, TestContext.CancellationToken);

        Assert.Contains(r => r.EntityType == "Quote" && r.Field == "quoteText", rows,
            "Control: the export still carries the ambiguous field as a row to decide");
        Assert.IsEmpty(scope.Thrown, ThrownTypes(scope));
    }

    private static string ThrownTypes(ThrownExceptionRecorder.Scope scope) =>
        $"Thrown: {string.Join(", ", scope.Thrown.Select(e => e.GetType().Name))}";

    [TestMethod]
    public async Task DecideAsync_AllFieldsDecided_TransitionsToDecidedWithResolvedMergedFields()
    {
        string id = "31111111-1111-4111-8111-111111111111";
        await SeedExistingQuoteAsync(id, "Original text");

        IReadOnlyList<ImportActionEntity> actions = await PlanAndStageAsync([BuildQuote(id)], Guid.NewGuid(), DuplicateResolutionPolicy.Review);
        ImportActionEntity quoteAction = actions.Single(a => a.EntityType == "Quote");

        await _service.DecideAsync(quoteAction.Id, new ConflictDecisionRequest
        {
            QuoteText = new FieldDecision { Choice = FieldResolutionChoice.Replace },
        }, TestContext.CancellationToken);

        ImportActionEntity? found = await _actionReader.GetByIdAsync(quoteAction.Id);
        Assert.AreEqual(ImportActionStatus.Decided, found!.Status.Parsed);
        Assert.IsNotNull(found.MergedFields);
    }

    [TestMethod]
    public async Task ApplyBatchAsync_MarkCompletenessAsProvided_OverridesAutoCompute()
    {
        string id = "31211111-1111-4111-8111-111111111111";
        await SeedExistingQuoteAsync(id, "Original text");

        IReadOnlyList<ImportActionEntity> actions = await PlanAndStageAsync([BuildQuote(id)], Guid.NewGuid(), DuplicateResolutionPolicy.Review);
        ImportActionEntity quoteAction = actions.Single(a => a.EntityType == "Quote");
        string batchId = quoteAction.BatchId;

        await _service.DecideAsync(quoteAction.Id, new ConflictDecisionRequest
        {
            QuoteText = new FieldDecision { Choice = FieldResolutionChoice.Replace },
            MarkCompletenessAs = CompletenessStatus.Complete,
        }, TestContext.CancellationToken);
        await _service.ApplyBatchAsync(batchId, cancellationToken: TestContext.CancellationToken);

        using SqliteConnection conn = new($"Data Source={_dbPath}");
        conn.Open();
        string? completenessStatus = await conn.ExecuteScalarAsync<string>("SELECT CompletenessStatus FROM Quotinator_Quote WHERE Id = @id", new { id });
        Assert.AreEqual("Complete", completenessStatus, "The decide-time override must win at apply, regardless of the row's prior status");
    }

    [TestMethod]
    public async Task ApplyBatchAsync_QuoteAlreadyComplete_MarkCompletenessAsOmitted_StatusUnchanged()
    {
        string id = "31311111-1111-4111-8111-111111111111";
        await SeedExistingQuoteAsync(id, "Original text");
        using (SqliteConnection conn = new($"Data Source={_dbPath}"))
        {
            conn.Open();
            await conn.ExecuteAsync("UPDATE Quotinator_Quote SET CompletenessStatus = 'Complete' WHERE Id = @id", new { id });
        }

        IReadOnlyList<ImportActionEntity> actions = await PlanAndStageAsync([BuildQuote(id)], Guid.NewGuid(), DuplicateResolutionPolicy.Review);
        ImportActionEntity quoteAction = actions.Single(a => a.EntityType == "Quote");
        string batchId = quoteAction.BatchId;

        // #168: a changed field on a Complete row must stage Blocked, not Pending — even under
        // Review, which would otherwise have staged Pending regardless of completeness.
        Assert.AreEqual(ImportActionStatus.Blocked, quoteAction.Status.Parsed, "A Complete quote's changed field must block, not silently stage as Pending/Modify");

        using (SqliteConnection preDecideConn = new($"Data Source={_dbPath}"))
        {
            preDecideConn.Open();
            string? textBeforeDecide = await preDecideConn.ExecuteScalarAsync<string>("SELECT QuoteText FROM Quotinator_Quote WHERE Id = @id", new { id });
            Assert.AreEqual("Original text", textBeforeDecide, "The overwrite itself must not have happened yet — only staged, not applied");
        }

        await _service.DecideAsync(quoteAction.Id, new ConflictDecisionRequest
        {
            QuoteText = new FieldDecision { Choice = FieldResolutionChoice.Replace },
        }, TestContext.CancellationToken);
        await _service.ApplyBatchAsync(batchId, cancellationToken: TestContext.CancellationToken);

        using SqliteConnection verifyConn = new($"Data Source={_dbPath}");
        verifyConn.Open();
        string? completenessStatus = await verifyConn.ExecuteScalarAsync<string>("SELECT CompletenessStatus FROM Quotinator_Quote WHERE Id = @id", new { id });
        Assert.AreEqual("Complete", completenessStatus, "Omitting the override must never reset an already-Complete row back to Incomplete/NeedsReview");
        string? textAfterApply = await verifyConn.ExecuteScalarAsync<string>("SELECT QuoteText FROM Quotinator_Quote WHERE Id = @id", new { id });
        Assert.AreEqual("Here's looking at you, kid.", textAfterApply, "An explicit human decision on the Blocked action must still apply once made");
    }

    [TestMethod]
    public async Task ApplyBatchAsync_Success_DismissesReseedRecommendation()
    {
        Guid batchId = Guid.NewGuid();
        await PlanAndStageAsync([BuildQuote("41111111-1111-4111-8111-111111111111")], batchId, DuplicateResolutionPolicy.NewestWins);

        await _service.ApplyBatchAsync(batchId.ToString("D"), cancellationToken: TestContext.CancellationToken);

        Assert.Contains(NotificationDismissTrigger.Reseed, _notificationWriter.DismissByTriggerCalls,
            "An import that populates content resolves the recommendation just as a reseed does — without "
            + "this, an operator who imports rather than reseeds leaves it active, and the next occurrence "
            + "is silently deduped against it.");
    }

    /// <summary>
    /// A batch that could not fully apply leaves actions pending, so the content gap it was meant to
    /// close is still there and the recommendation must survive. The positive control's counterpart:
    /// a dismiss wired outside the success path would fire here too.
    /// </summary>
    [TestMethod]
    public async Task ApplyBatchAsync_LeavesActionsPending_DoesNotDismissReseedRecommendation()
    {
        // An existing quote plus a Review-policy reimport of the same id is what actually leaves an
        // action undecided — a brand-new quote has nothing to review and applies straight through.
        const string id = "51111111-1111-4111-8111-111111111111";
        await SeedExistingQuoteAsync(id, "Original text");

        Guid batchId = Guid.NewGuid();
        await PlanAndStageAsync([BuildQuote(id)], batchId, DuplicateResolutionPolicy.Review);

        ImportActionApplyBatchResult pending =
            await _service.ApplyBatchAsync(batchId.ToString("D"), cancellationToken: TestContext.CancellationToken);

        Assert.AreEqual(ImportActionApplyBatchOutcome.StillPending, pending.Outcome, "This batch is staged for review, so it must report pending actions rather than applying.");
        Assert.IsEmpty(_notificationWriter.DismissByTriggerCalls,
            "Nothing was applied, so nothing resolved the recommendation.");
    }

    /// <summary>
    /// #469: a batch that does not exist changes nothing. Before, it read as applied, and the success path
    /// dismissed a reseed recommendation that was still true, with nothing imported.
    /// </summary>
    [TestMethod]
    public async Task ApplyBatchAsync_UnknownBatch_DoesNotDismissReseedRecommendation()
    {
        string unknown = Guid.NewGuid().ToString("D");

        ImportActionApplyBatchResult result = await _service.ApplyBatchAsync(unknown, cancellationToken: TestContext.CancellationToken);

        Assert.AreEqual(ImportActionApplyBatchOutcome.BatchNotFound, result.Outcome);
        Assert.IsEmpty(_notificationWriter.DismissByTriggerCalls, "Nothing was imported, so nothing resolved the recommendation.");
        Assert.IsEmpty(_notificationWriter.DismissByTriggerAndBatchCalls, "No batch was reviewed, so no review alert was resolved.");
        using SqliteConnection conn = new($"Data Source={_dbPath}");
        await conn.OpenAsync(TestContext.CancellationToken);
        Assert.AreEqual(0, await conn.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM Import_Batch WHERE LOWER(Id) = LOWER(@id)", new { id = unknown }),
            "Nothing may be written for a batch that does not exist.");
    }

    /// <summary>
    /// #469: the control for the lookup. A batch that exists with no actions left, as after <c>purgeOnSuccess</c>,
    /// still applies as it did: reported applied, the recommendation dismissed. A fix that refused every empty
    /// batch would fail here.
    /// </summary>
    [TestMethod]
    public async Task ApplyBatchAsync_ExistingBatchWithNoActions_KeepsItsCurrentBehaviour()
    {
        Guid batchId = Guid.NewGuid();
        await PlanAndStageAsync([], batchId, DuplicateResolutionPolicy.NewestWins);

        ImportActionApplyBatchResult result = await _service.ApplyBatchAsync(batchId.ToString("D"), cancellationToken: TestContext.CancellationToken);

        Assert.AreEqual(ImportActionApplyBatchOutcome.Applied, result.Outcome);
        Assert.Contains(NotificationDismissTrigger.Reseed, _notificationWriter.DismissByTriggerCalls);
    }

    /// <summary>
    /// #303: applying the batch ends the review it was reported for, so that alert is resolved — and
    /// scoped to this batch, because the trigger alone would clear every file's alert at once.
    /// </summary>
    [TestMethod]
    public async Task ApplyBatch_WhenFullyResolved_DismissesItsOwnReviewAlert()
    {
        Guid batchId = Guid.NewGuid();
        await PlanAndStageAsync([BuildQuote("61111111-1111-4111-8111-111111111111")], batchId, DuplicateResolutionPolicy.NewestWins);

        await _service.ApplyBatchAsync(batchId.ToString("D"), cancellationToken: TestContext.CancellationToken);

        Assert.Contains(
            (NotificationDismissTrigger.ImportReviewResolved, batchId.ToString("D"), NotificationDismissReason.Resolved, (NotificationResolution?)null),
            _notificationWriter.DismissByTriggerAndBatchCalls,
            "The review this batch was reported for is over, and the alert has to say it was resolved rather than dismissed. "
            + "The resolution is null here deliberately: the REST path decides per field, so it has no single answer to state (#308).");
    }

    /// <summary>
    /// The control that makes the scoping real: another batch's alert must survive. Without it, a
    /// trigger-wide dismissal would satisfy the test above while silently clearing unrelated alerts.
    /// </summary>
    [TestMethod]
    public async Task ApplyBatch_DoesNotDismissAnotherBatchesReviewAlert()
    {
        Guid applied = Guid.NewGuid();
        Guid untouched = Guid.NewGuid();
        await PlanAndStageAsync([BuildQuote("71111111-1111-4111-8111-111111111111")], applied, DuplicateResolutionPolicy.NewestWins);

        await _service.ApplyBatchAsync(applied.ToString("D"), cancellationToken: TestContext.CancellationToken);

        // Positive control first: without it, "the untouched batch was not dismissed" is trivially true
        // of a build that dismisses nothing at all, and the test would pass against the very defect it
        // exists to catch.
        Assert.IsNotEmpty(
            _notificationWriter.DismissByTriggerAndBatchCalls.Where(c =>
                string.Equals(c.BatchId, applied.ToString("D"), StringComparison.OrdinalIgnoreCase)),
            "The applied batch's own alert must have been dismissed, or this test proves nothing about scoping.");

        Assert.IsEmpty(
            _notificationWriter.DismissByTriggerAndBatchCalls.Where(c =>
                string.Equals(c.BatchId, untouched.ToString("D"), StringComparison.OrdinalIgnoreCase)),
            "Only the applied batch's alert may be dismissed — another batch is still genuinely awaiting review.");
    }

    /// <summary>
    /// #303: discarding resolves the review too. The operator dealt with the batch by keeping none of
    /// it, and leaving the alert active would ask them to review actions already thrown away.
    /// </summary>
    [TestMethod]
    public async Task DiscardBatch_DismissesItsOwnReviewAlert()
    {
        Guid batchId = Guid.NewGuid();
        await PlanAndStageAsync([BuildQuote("81111111-1111-4111-8111-111111111111")], batchId, DuplicateResolutionPolicy.NewestWins);

        await _service.DiscardBatchAsync(batchId.ToString("D"), TestContext.CancellationToken);

        Assert.Contains(
            (NotificationDismissTrigger.ImportReviewResolved, batchId.ToString("D"), NotificationDismissReason.Resolved, (NotificationResolution?)null),
            _notificationWriter.DismissByTriggerAndBatchCalls,
            "A discarded batch has no review left to perform, and no side was chosen — so it states no resolution.");
    }

    [TestMethod]
    public async Task ApplyBatchAsync_BrandNewQuote_WritesQuoteAndSourceRows()
    {
        Guid batchId = Guid.NewGuid();
        await PlanAndStageAsync([BuildQuote("41111111-1111-4111-8111-111111111111")], batchId, DuplicateResolutionPolicy.NewestWins);

        ImportActionApplyBatchResult result =await _service.ApplyBatchAsync(batchId.ToString("D").ToUpperInvariant(), cancellationToken: TestContext.CancellationToken);

        Assert.AreEqual(ImportActionApplyBatchOutcome.Applied, result.Outcome,"Nothing pending — the whole batch must apply");
        using SqliteConnection conn = new($"Data Source={_dbPath}");
        conn.Open();
        Assert.AreEqual(1, await conn.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM Quotinator_Quote"));
        Assert.AreEqual(1, await conn.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM Quotinator_Source"));
        Assert.AreEqual(1, await conn.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM Quotinator_Character"));
    }

    /// <summary>
    /// Regression guard (found during T1 manual testing): <c>ImportResultResponse.BatchId</c> is a
    /// <c>Guid</c>, which .NET serializes lowercase by default, but stored <c>BatchId</c> values are
    /// always uppercase. A caller round-tripping the batch id straight from that response — the
    /// documented workflow — must still find and apply the batch, not silently match nothing and
    /// report success having applied zero actions.
    /// </summary>
    [TestMethod]
    public async Task GetPagedAsync_And_ApplyBatchAsync_LowercaseBatchId_StillMatchesUppercaseStoredValue()
    {
        Guid batchId = Guid.NewGuid();
        await PlanAndStageAsync([BuildQuote("d1111111-1111-4111-8111-111111111111", character: null)], batchId, DuplicateResolutionPolicy.NewestWins);
        string lowercaseBatchId = batchId.ToString("D");

        PagedItems<ImportActionSummaryResponse> page = await _service.GetPagedAsync(lowercaseBatchId, null, null, 1, 50, TestContext.CancellationToken);
        Assert.AreEqual(2, page.TotalCount, "Quote + Source actions for a brand-new quote with no character");

        ImportActionApplyBatchResult result =await _service.ApplyBatchAsync(lowercaseBatchId, cancellationToken: TestContext.CancellationToken);

        Assert.AreEqual(ImportActionApplyBatchOutcome.Applied, result.Outcome,"Nothing pending — the whole batch must apply despite the lowercase batch id");
        using SqliteConnection conn = new($"Data Source={_dbPath}");
        conn.Open();
        Assert.AreEqual(1, await conn.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM Quotinator_Quote"));
    }

    [TestMethod]
    public async Task ApplyBatchAsync_SomethingPending_ReturnsPendingIdsAndWritesNothing()
    {
        string id = "51111111-1111-4111-8111-111111111111";
        await SeedExistingQuoteAsync(id, "Original text");

        Guid batchId = Guid.NewGuid();
        await PlanAndStageAsync([BuildQuote(id)], batchId, DuplicateResolutionPolicy.Review);

        ImportActionApplyBatchResult result =await _service.ApplyBatchAsync(batchId.ToString("D").ToUpperInvariant(), cancellationToken: TestContext.CancellationToken);

        Assert.AreEqual(ImportActionApplyBatchOutcome.StillPending, result.Outcome);
        Assert.HasCount(1, result.PendingActionIds);
    }

    /// <summary>
    /// #177: the two-phase review→decide→apply flow must set <c>ImportBatches.Status</c> to
    /// <c>Applied</c> (and populate <c>AppliedAt</c>) the same way the single-shot direct-apply path
    /// already does — previously only <see cref="SqliteQuoteImportService"/>'s own callers did this,
    /// leaving a batch applied entirely through <see cref="SqliteImportActionService.ApplyBatchAsync"/>
    /// (i.e. via <c>POST /import/actions/apply</c>) stuck at <c>Pending</c> forever.
    /// </summary>
    [TestMethod]
    public async Task ApplyBatchAsync_TwoPhaseFlow_MarksImportBatchStatusApplied()
    {
        string id = "c1111111-1111-4111-8111-111111111111";
        await SeedExistingQuoteAsync(id, "Original text");

        IReadOnlyList<ImportActionEntity> actions = await PlanAndStageAsync([BuildQuote(id)], Guid.NewGuid(), DuplicateResolutionPolicy.Review);
        ImportActionEntity quoteAction = actions.Single(a => a.EntityType == "Quote");
        string batchId = quoteAction.BatchId;

        await _service.DecideAsync(quoteAction.Id, new ConflictDecisionRequest
        {
            QuoteText = new FieldDecision { Choice = FieldResolutionChoice.Replace },
        }, TestContext.CancellationToken);
        ImportActionApplyBatchResult result =await _service.ApplyBatchAsync(batchId, cancellationToken: TestContext.CancellationToken);
        Assert.AreEqual(ImportActionApplyBatchOutcome.Applied, result.Outcome,"The batch's only action was decided — nothing should remain pending");

        using SqliteConnection conn = new($"Data Source={_dbPath}");
        conn.Open();
        string? status    = await conn.ExecuteScalarAsync<string>("SELECT Status FROM Import_Batch WHERE UPPER(Id) = UPPER(@id)", new { id = batchId });
        string? appliedAt = await conn.ExecuteScalarAsync<string?>("SELECT AppliedAt FROM Import_Batch WHERE UPPER(Id) = UPPER(@id)", new { id = batchId });
        Assert.AreEqual("Applied", status);
        Assert.IsNotNull(appliedAt);
    }

    // ── #249: purgeOnSuccess ─────────────────────────────────────────────────

    [TestMethod]
    public async Task ApplyBatchAsync_PurgeOnSuccessTrue_FullyApplied_PurgesImportActionRows()
    {
        string id = "d1111111-1111-4111-8111-111111111111";
        IReadOnlyList<ImportActionEntity> actions = await PlanAndStageAsync([BuildQuote(id)], Guid.NewGuid(), DuplicateResolutionPolicy.NewestWins);
        string batchId = actions[0].BatchId;

        ImportActionApplyBatchResult result =await _service.ApplyBatchAsync(batchId, purgeOnSuccess: true, cancellationToken: TestContext.CancellationToken);

        Assert.AreEqual(ImportActionApplyBatchOutcome.Applied, result.Outcome,"a single unambiguous Add applies fully — nothing should remain pending");
        IReadOnlyList<ImportActionEntity> remaining = await _actionReader.GetAllForBatchAsync(batchId);
        Assert.IsEmpty(remaining, "purgeOnSuccess=true on a fully-applied batch must purge its Import_Action rows");
    }

    [TestMethod]
    public async Task ApplyBatchAsync_PurgeOnSuccessFalse_FullyApplied_RetainsImportActionRows()
    {
        string id = "d2111111-1111-4111-8111-111111111111";
        IReadOnlyList<ImportActionEntity> actions = await PlanAndStageAsync([BuildQuote(id)], Guid.NewGuid(), DuplicateResolutionPolicy.NewestWins);
        string batchId = actions[0].BatchId;

        ImportActionApplyBatchResult result =await _service.ApplyBatchAsync(batchId, cancellationToken: TestContext.CancellationToken);

        Assert.AreEqual(ImportActionApplyBatchOutcome.Applied, result.Outcome);
        IReadOnlyList<ImportActionEntity> remaining = await _actionReader.GetAllForBatchAsync(batchId);
        Assert.IsNotEmpty(remaining, "the default (purgeOnSuccess=false) must never purge — this is the pre-#249 behaviour every existing caller relies on");
    }

    [TestMethod]
    public async Task ApplyBatchAsync_PurgeOnSuccessTrue_BatchStillPending_NeverPurges()
    {
        string id = "d3111111-1111-4111-8111-111111111111";
        await SeedExistingQuoteAsync(id, "Original text");
        IReadOnlyList<ImportActionEntity> actions = await PlanAndStageAsync([BuildQuote(id)], Guid.NewGuid(), DuplicateResolutionPolicy.Review);
        string batchId = actions[0].BatchId;

        ImportActionApplyBatchResult result =await _service.ApplyBatchAsync(batchId, purgeOnSuccess: true, cancellationToken: TestContext.CancellationToken);

        Assert.AreEqual(ImportActionApplyBatchOutcome.StillPending, result.Outcome, "an undecided Review-policy Modify must still be pending");
        IReadOnlyList<ImportActionEntity> remaining = await _actionReader.GetAllForBatchAsync(batchId);
        Assert.IsNotEmpty(remaining, "purgeOnSuccess must have no effect when the batch didn't fully apply");
    }

    [TestMethod]
    public async Task ApplyBatchAsync_PurgeOnSuccessTrue_WritesAuditEntryRecordingThePurge()
    {
        string id = "d4111111-1111-4111-8111-111111111111";
        IReadOnlyList<ImportActionEntity> actions = await PlanAndStageAsync([BuildQuote(id)], Guid.NewGuid(), DuplicateResolutionPolicy.NewestWins);
        string batchId = actions[0].BatchId;

        AuditEntryWriter auditWriter = new(_factory, NoOpCallerContext.Instance);
        SqliteImportActionService serviceWithRealAudit = new(_actionReader, _coordinator, _actionWriter, auditWriter, new ChangeWriter(_factory),
            new SqliteRestorableRepository<QuoteEntity>(_factory, NoOpAuditEntryWriter.Instance, NoOpCallerContext.Instance),
            new SqliteRestorableRepository<SourceEntity>(_factory, NoOpAuditEntryWriter.Instance, NoOpCallerContext.Instance),
            new SqliteRestorableRepository<CharacterEntity>(_factory, NoOpAuditEntryWriter.Instance, NoOpCallerContext.Instance),
            new SqliteRestorableRepository<PersonEntity>(_factory, NoOpAuditEntryWriter.Instance, NoOpCallerContext.Instance),
            new SqliteRestorableRepository<ConversationEntity>(_factory, NoOpAuditEntryWriter.Instance, NoOpCallerContext.Instance),
            new SqliteRestorableRepository<StageDirectionEntity>(_factory, NoOpAuditEntryWriter.Instance, NoOpCallerContext.Instance),
            new SqliteRestorableRepository<SoundCueEntity>(_factory, NoOpAuditEntryWriter.Instance, NoOpCallerContext.Instance),
            new SqliteImportBatchRepository(_factory, NoOpAuditEntryWriter.Instance, NoOpCallerContext.Instance), _factory,
            NoOpNotificationWriter.Instance);

        ImportActionApplyBatchResult result =await serviceWithRealAudit.ApplyBatchAsync(batchId, purgeOnSuccess: true, cancellationToken: TestContext.CancellationToken);
        Assert.AreEqual(ImportActionApplyBatchOutcome.Applied, result.Outcome);

        using SqliteConnection conn = new($"Data Source={_dbPath}");
        await conn.OpenAsync(TestContext.CancellationToken);
        int purgeCount = await conn.ExecuteScalarAsync<int>(
            "SELECT COUNT(*) FROM Audit_Entry WHERE TableName = 'Import_Action' AND Operation = 'Purged' AND UPPER(RecordId) = UPPER(@batchId)",
            new { batchId });
        Assert.AreEqual(1, purgeCount, "a purge must leave a permanent trace in the audit trail, even though the resolution data itself is gone");
    }

    [TestMethod]
    public async Task ApplyBatchAsync_PurgeOnSuccessTrue_ThenReverseBatchAsync_ThrowsHasNoActionsException()
    {
        string id = "d5111111-1111-4111-8111-111111111111";
        IReadOnlyList<ImportActionEntity> actions = await PlanAndStageAsync([BuildQuote(id)], Guid.NewGuid(), DuplicateResolutionPolicy.NewestWins);
        string batchId = actions[0].BatchId;

        ImportActionApplyBatchResult result =await _service.ApplyBatchAsync(batchId, purgeOnSuccess: true, cancellationToken: TestContext.CancellationToken);
        Assert.AreEqual(ImportActionApplyBatchOutcome.Applied, result.Outcome);

        ImportBatchStateException ex = await Assert.ThrowsExactlyAsync<ImportBatchStateException>(
            () => _service.ReverseBatchAsync(batchId, cancellationToken: TestContext.CancellationToken));
        Assert.Contains("has no actions and cannot be reversed", ex.Message);
    }

    [TestMethod]
    public async Task ApplyBatchAsync_TwoBatchesReferencingSameNewSource_IdempotentNoDuplicateSourceRow()
    {
        Guid batch1 = Guid.NewGuid();
        Guid batch2 = Guid.NewGuid();
        await PlanAndStageAsync([BuildQuote("61111111-1111-4111-8111-111111111111", character: "Rick Blaine")], batch1, DuplicateResolutionPolicy.NewestWins);
        await PlanAndStageAsync([BuildQuote("71111111-1111-4111-8111-111111111111", character: "Ilsa Lund", quoteText: "We'll always have Paris.")], batch2, DuplicateResolutionPolicy.NewestWins);

        await _service.ApplyBatchAsync(batch1.ToString("D").ToUpperInvariant(), cancellationToken: TestContext.CancellationToken);
        await _service.ApplyBatchAsync(batch2.ToString("D").ToUpperInvariant(), cancellationToken: TestContext.CancellationToken);

        using SqliteConnection conn = new($"Data Source={_dbPath}");
        conn.Open();
        Assert.AreEqual(1, await conn.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM Quotinator_Source"), "Both batches staged an Add for the same Source — only one row must land");
        Assert.AreEqual(2, await conn.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM Quotinator_Character"), "Different characters — both must land");
        Assert.AreEqual(2, await conn.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM Quotinator_Quote"));
    }

    /// <summary>
    /// #59 — before undo existed, nothing in the codebase ever soft-deleted a Quotes/Sources/
    /// Characters/People row. Every existence check the planner relies on for duplicate detection
    /// filters <c>IsDeleted = 0</c>, and all four insert statements are <c>INSERT OR IGNORE</c> — so
    /// once a row is soft-deleted, re-importing the same content would compute the same deterministic
    /// id, find nothing (soft-deleted rows are invisible), stage a fresh Add, and have that Add
    /// silently no-op against the still-occupied primary key. This test proves the fix (hard-delete
    /// the stale soft-deleted row immediately before the insert) actually resurrects the row instead.
    /// </summary>
    [TestMethod]
    public async Task ApplyResolvedActionAsync_ReAddAfterSoftDelete_ResurrectsSoftDeletedRow()
    {
        string quoteId = "81111111-1111-4111-8111-111111111111";
        SourceQuoteDto quote   = BuildQuote(quoteId);
        Guid batch1  = Guid.NewGuid();
        await PlanAndStageAsync([quote], batch1, DuplicateResolutionPolicy.NewestWins);
        await _service.ApplyBatchAsync(batch1.ToString("D").ToUpperInvariant(), cancellationToken: TestContext.CancellationToken);

        using (SqliteConnection conn = new($"Data Source={_dbPath}"))
        {
            conn.Open();
            Guid sourceId    = await conn.ExecuteScalarAsync<Guid>("SELECT SourceId FROM Quotinator_Quote WHERE Id = @id", new { id = quoteId });
            Guid characterId = await conn.ExecuteScalarAsync<Guid>("SELECT CharacterId FROM Quotinator_Quote WHERE Id = @id", new { id = quoteId });
            string now = DateTime.UtcNow.ToString("yyyy-MM-dd HH:mm:ss");
            await conn.ExecuteAsync("UPDATE Quotinator_Quote SET IsDeleted = 1, DateDeleted = @now WHERE Id = @id", new { id = quoteId, now });
            await conn.ExecuteAsync("UPDATE Quotinator_Source SET IsDeleted = 1, DateDeleted = @now WHERE Id = @id", new { id = sourceId, now });
            await conn.ExecuteAsync("UPDATE Quotinator_Character SET IsDeleted = 1, DateDeleted = @now WHERE Id = @id", new { id = characterId, now });
        }

        Guid batch2 = Guid.NewGuid();
        await PlanAndStageAsync([quote], batch2, DuplicateResolutionPolicy.NewestWins);
        ImportActionApplyBatchResult result =await _service.ApplyBatchAsync(batch2.ToString("D").ToUpperInvariant(), cancellationToken: TestContext.CancellationToken);

        Assert.AreEqual(ImportActionApplyBatchOutcome.Applied, result.Outcome,"Nothing pending — re-adding previously soft-deleted content must apply cleanly");
        using SqliteConnection verifyConn = new($"Data Source={_dbPath}");
        verifyConn.Open();
        Assert.AreEqual(0, await verifyConn.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM Quotinator_Quote WHERE Id = @id AND IsDeleted = 1", new { id = quoteId }));
        Assert.AreEqual(1, await verifyConn.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM Quotinator_Quote WHERE Id = @id AND IsDeleted = 0", new { id = quoteId }),
            "The quote must be resurrected as a live row, not left soft-deleted with the Add silently no-op'ing");
        Assert.AreEqual(0, await verifyConn.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM Quotinator_Source WHERE IsDeleted = 1"));
        Assert.AreEqual(0, await verifyConn.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM Quotinator_Character WHERE IsDeleted = 1"));
    }

    /// <summary>
    /// Found live (T2 Docker smoke test), not by the unit suite — every prior resurrection test used
    /// a genre-less quote. <c>QuoteGenres</c> carries a hard FK to <c>Quotes(Id)</c>; a Quote-Add
    /// reversal only soft-deletes the Quote row itself, leaving its genre rows physically present,
    /// which then blocked <c>ClearStaleAddTargetsAsync</c>'s hard-delete on re-import with
    /// <c>SQLite Error 19: FOREIGN KEY constraint failed</c>. Goes through the real
    /// <see cref="SqliteImportActionService.ReverseBatchAsync"/> endpoint (not a manual soft-delete),
    /// matching exactly how the live bug was produced.
    /// </summary>
    [TestMethod]
    public async Task ReverseBatchAsync_ThenReImport_QuoteWithGenres_ResurrectsWithoutForeignKeyViolation()
    {
        SourceQuoteDto quote   = BuildQuote("b2111111-1111-4111-8111-111111111111", genres: ["comedy"]);
        Guid batchId = await StageAndApplyAsync(quote, DuplicateResolutionPolicy.NewestWins);

        await _service.ReverseBatchAsync(batchId.ToString("D").ToUpperInvariant(), cancellationToken: TestContext.CancellationToken);

        Guid batch2 = Guid.NewGuid();
        await PlanAndStageAsync([quote], batch2, DuplicateResolutionPolicy.NewestWins);
        ImportActionApplyBatchResult result =await _service.ApplyBatchAsync(batch2.ToString("D").ToUpperInvariant(), cancellationToken: TestContext.CancellationToken);

        Assert.AreEqual(ImportActionApplyBatchOutcome.Applied, result.Outcome,"Re-import after reversal must apply cleanly, not throw a FOREIGN KEY constraint error");
        using SqliteConnection conn = new($"Data Source={_dbPath}");
        conn.Open();
        Assert.AreEqual(1, await conn.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM Quotinator_Quote WHERE UPPER(Id) = UPPER(@id) AND IsDeleted = 0", new { id = quote.Id }));
        Assert.AreEqual(1, await conn.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM Quotinator_QuoteGenre WHERE UPPER(QuoteId) = UPPER(@id) AND Genre = 'Comedy'", new { id = quote.Id }));
    }

    [TestMethod]
    public async Task GetPagedAsync_BrandNewQuote_QuoteActionRelatesToItsSourceAndCharacterActions()
    {
        Guid batchId = Guid.NewGuid();
        await PlanAndStageAsync([BuildQuote("91111111-1111-4111-8111-111111111111")], batchId, DuplicateResolutionPolicy.NewestWins);

        PagedItems<ImportActionSummaryResponse> page = await _service.GetPagedAsync(batchId.ToString("D").ToUpperInvariant(), null, null, 1, 50, TestContext.CancellationToken);

        ImportActionSummaryResponse quoteItem     = page.Items.Single(i => i.EntityType == "Quote");
        ImportActionSummaryResponse sourceItem    = page.Items.Single(i => i.EntityType == "Source");
        ImportActionSummaryResponse characterItem = page.Items.Single(i => i.EntityType == "Character");

        Assert.AreSequenceEqual([sourceItem.Id, characterItem.Id], [.. quoteItem.RelatedActionIds], Microsoft.VisualStudio.TestTools.UnitTesting.SequenceOrder.InAnyOrder);
        Assert.IsEmpty(sourceItem.RelatedActionIds, "Source actions never relate to other actions");
    }

    [TestMethod]
    public async Task GetPagedAsync_PendingModify_ComputesAmbiguousFields()
    {
        string id = "a1111111-1111-4111-8111-111111111111";
        await SeedExistingQuoteAsync(id, "Original text");

        Guid batchId = Guid.NewGuid();
        await PlanAndStageAsync([BuildQuote(id)], batchId, DuplicateResolutionPolicy.Review);

        PagedItems<ImportActionSummaryResponse> page = await _service.GetPagedAsync(batchId.ToString("D").ToUpperInvariant(), null, null, 1, 50, TestContext.CancellationToken);
        ImportActionSummaryResponse quoteItem = page.Items.Single(i => i.EntityType == "Quote");

        Assert.AreEqual("Pending", quoteItem.Status);
        Assert.Contains("quoteText", [.. quoteItem.AmbiguousFields]);
    }

    /// <summary>
    /// Found live (T2 Docker verification, #374) — a real NikhilNamal17 reseed with a genuine tv
    /// second-date conflict crashed <c>GET /import/actions</c> with a 500 (<c>ArgumentNullException</c>
    /// on a null <c>ExistingValue</c>) because <c>ComputeAmbiguousFields</c> assumed every Pending action
    /// is a Modify with two rows to diff. A Pending Add has no existing row at all — the reviewer is
    /// deciding where the whole new quote belongs, not resolving a per-field disagreement.
    /// </summary>
    [TestMethod]
    public async Task GetPagedAsync_PendingAdd_AmbiguousFieldsIsEmpty()
    {
        SourceQuoteDto q1 = new()
        {
            Id = "d1111111-1111-4111-8111-111111111111",
            QuoteText = "Oliver Queen's line.",
            OriginalLanguage = "en",
            Source = "Arrow",
            Character = "Oliver Queen",
            Date = "2015",
            Type = QuoteType.Tv,
        };
        SourceQuoteDto q2 = new()
        {
            Id = "d2111111-1111-4111-8111-111111111111",
            QuoteText = "Felicity Smoak's line.",
            OriginalLanguage = "en",
            Source = "Arrow",
            Character = "Felicity Smoak",
            Date = "2017",
            Type = QuoteType.Tv,
        };

        Guid batchId = Guid.NewGuid();
        await PlanAndStageAsync([q1, q2], batchId, DuplicateResolutionPolicy.NewestWins);

        PagedItems<ImportActionSummaryResponse> page = await _service.GetPagedAsync(batchId.ToString("D").ToUpperInvariant(), null, null, 1, 50, TestContext.CancellationToken);
        ImportActionSummaryResponse pendingQuote = page.Items.Single(i => i.EntityType == "Quote" && i.Status == "Pending");

        Assert.IsEmpty(pendingQuote.AmbiguousFields, "A Pending Add has no existing row to diff against");
    }

    /// <summary>
    /// Found live (T2 Docker, #374) — a real Shawshank Redemption duplicate crashed
    /// <c>GET /import/actions</c> with a 500 (<c>JsonException</c>, "missing required properties
    /// including: 'SourceId'") the moment its <c>Blocked</c> collision action was paged. Step 7's
    /// collision detection stores <c>ExistingValue = {"conflictingQuoteId": "..."}</c> for a Blocked
    /// Add — a small marker referencing the colliding row's id, not a full <c>QuoteActionPayloadDto</c>
    /// — but <c>ToSummaryAsync</c> unconditionally tried to deserialize every Quote action's
    /// <c>ExistingValue</c> as one. An Add's <c>ExistingValue</c> is never a full payload by
    /// construction (only a Modify's is), which is the same class of bug the earlier
    /// <c>ComputeAmbiguousFields</c> fix (<see cref="GetPagedAsync_PendingAdd_AmbiguousFieldsIsEmpty"/>)
    /// addressed in a different method.
    /// </summary>
    [TestMethod]
    public async Task GetPagedAsync_BlockedCollisionAgainstAnExistingQuote_DoesNotCrash()
    {
        SourceQuoteDto original = BuildQuote("f5111111-1111-4111-8111-111111111111", source: "The Shawshank Redemption", quoteText: "Hope is a good thing, maybe the best of things, and no good thing ever dies.");
        Guid firstBatch = Guid.NewGuid();
        await PlanAndStageAsync([original], firstBatch, DuplicateResolutionPolicy.NewestWins);
        await _service.ApplyBatchAsync(firstBatch.ToString("D").ToUpperInvariant(), cancellationToken: TestContext.CancellationToken);

        SourceQuoteDto duplicate = BuildQuote("f5211111-1111-4111-8111-111111111111", source: "The Shawshank Redemption", quoteText: "Hope is a good thing, maybe the best of things, and no good thing ever dies.");
        Guid secondBatch = Guid.NewGuid();
        await PlanAndStageAsync([duplicate], secondBatch, DuplicateResolutionPolicy.NewestWins);

        PagedItems<ImportActionSummaryResponse> page = await _service.GetPagedAsync(secondBatch.ToString("D").ToUpperInvariant(), null, null, 1, 50, TestContext.CancellationToken);
        ImportActionSummaryResponse blockedQuote = page.Items.Single(i => i.EntityType == "Quote" && i.Status == "Blocked");

        Assert.IsNull(blockedQuote.ExistingFields, "A Blocked collision's ExistingValue is a conflictingQuoteId marker, not a real row's fields");
    }

    [TestMethod]
    public async Task GetPagedAsync_DecidedAction_AmbiguousFieldsIsEmpty()
    {
        Guid batchId = Guid.NewGuid();
        await PlanAndStageAsync([BuildQuote("b1111111-1111-4111-8111-111111111111")], batchId, DuplicateResolutionPolicy.NewestWins);

        PagedItems<ImportActionSummaryResponse> page = await _service.GetPagedAsync(batchId.ToString("D").ToUpperInvariant(), null, null, 1, 50, TestContext.CancellationToken);
        ImportActionSummaryResponse quoteItem = page.Items.Single(i => i.EntityType == "Quote");

        Assert.IsEmpty(quoteItem.AmbiguousFields, "A Decided Add is never ambiguous");
    }

    [TestMethod]
    public async Task GetPagedAsync_FilterByEntityType_ReturnsOnlyMatchingRows()
    {
        Guid batchId = Guid.NewGuid();
        await PlanAndStageAsync([BuildQuote("c1111111-1111-4111-8111-111111111111")], batchId, DuplicateResolutionPolicy.NewestWins);

        PagedItems<ImportActionSummaryResponse> page = await _service.GetPagedAsync(batchId.ToString("D").ToUpperInvariant(), null, "Source", 1, 50, TestContext.CancellationToken);

        Assert.IsNotEmpty(page.Items);
        Assert.IsTrue(page.Items.All(i => i.EntityType == "Source"));
    }

    [TestMethod]
    public async Task GetPagedAsync_FilterByEntityTypeLowercase_StillMatchesUppercaseStoredValue()
    {
        Guid batchId = Guid.NewGuid();
        await PlanAndStageAsync([BuildQuote("e1111111-1111-4111-8111-111111111111")], batchId, DuplicateResolutionPolicy.NewestWins);

        PagedItems<ImportActionSummaryResponse> page = await _service.GetPagedAsync(batchId.ToString("D").ToUpperInvariant(), null, "source", 1, 50, TestContext.CancellationToken);

        Assert.IsNotEmpty(page.Items);
        Assert.IsTrue(page.Items.All(i => i.EntityType == "Source"));
    }

    [TestMethod]
    public async Task GetPagedAsync_FilterByStatusLowercase_StillMatchesStoredValue()
    {
        Guid batchId = Guid.NewGuid();
        await PlanAndStageAsync([BuildQuote("f1111111-1111-4111-8111-111111111111")], batchId, DuplicateResolutionPolicy.NewestWins);

        PagedItems<ImportActionSummaryResponse> page = await _service.GetPagedAsync(batchId.ToString("D").ToUpperInvariant(), "decided", null, 1, 50, TestContext.CancellationToken);

        Assert.IsNotEmpty(page.Items);
        Assert.IsTrue(page.Items.All(i => i.Status == "Decided"));
    }

    [TestMethod]
    public async Task DiscardBatchAsync_MarksActionsDiscarded_WritesNoDomainRows()
    {
        Guid batchId = Guid.NewGuid();
        await PlanAndStageAsync([BuildQuote("81111111-1111-4111-8111-111111111111")], batchId, DuplicateResolutionPolicy.NewestWins);

        await _service.DiscardBatchAsync(batchId.ToString("D").ToUpperInvariant(), TestContext.CancellationToken);

        using SqliteConnection conn = new($"Data Source={_dbPath}");
        conn.Open();
        Assert.AreEqual(0, await conn.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM Quotinator_Quote"));
        Assert.AreEqual(0, await conn.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM Quotinator_Source"));

        IReadOnlyList<ImportActionEntity> actions = await _actionReader.GetAllForBatchAsync(batchId.ToString("D").ToUpperInvariant());
        Assert.IsTrue(actions.All(a => a.Status.Parsed == ImportActionStatus.Discarded));
    }

    /// <summary>
    /// #369, a control: discarding does not need the batch row. <c>DiscardBatchAsync</c> reads and writes
    /// <c>Import_Action</c> only, which is what makes it the right terminal state for a review row whose
    /// batch is gone. It passes before and after #369 — it pins the property the page's dismiss relies
    /// on, rather than testing anything the issue changes.
    /// </summary>
    [TestMethod]
    public async Task DiscardBatchAsync_BatchRowMissing_MarksActionsDiscarded()
    {
        Guid batchId = Guid.NewGuid();
        await PlanAndStageAsync([BuildQuote("81111111-1111-4111-8111-11111111111a")], batchId, DuplicateResolutionPolicy.NewestWins);

        using SqliteConnection conn = new($"Data Source={_dbPath}");
        conn.Open();
        int deleted = await conn.ExecuteAsync(
            "DELETE FROM Import_Batch WHERE LOWER(Id) = LOWER(@id)", new { id = batchId.ToString("D") });
        Assert.AreEqual(1, deleted,
            "Fixture guard — the batch row must actually be gone, or this proves nothing about a missing parent.");

        await _service.DiscardBatchAsync(batchId.ToString("D"), TestContext.CancellationToken);

        IReadOnlyList<ImportActionEntity> actions = await _actionReader.GetAllForBatchAsync(batchId.ToString("D"));
        Assert.IsNotEmpty(actions, "Fixture guard — the actions outlive their batch, which is the orphan state itself.");
        Assert.IsTrue(actions.All(a => a.Status.Parsed == ImportActionStatus.Discarded));
    }

    private async Task SeedExistingQuoteAsync(string id, string quoteText)
    {
        using SqliteConnection conn = new($"Data Source={_dbPath}");
        await conn.OpenAsync(TestContext.CancellationToken);
        string now      = DateTime.UtcNow.ToString("yyyy-MM-dd HH:mm:ss");
        Guid sourceId = Guid.NewGuid();
        await conn.ExecuteAsync("INSERT INTO Quotinator_Source (Id, Title, Type, DateCreated) VALUES (@Id, 'Casablanca', 'Movie', @now)", new { Id = sourceId, now });
        await conn.ExecuteAsync(
            "INSERT INTO Quotinator_Quote (Id, QuoteText, OriginalLanguage, SourceId, DateCreated) VALUES (@Id, @quoteText, 'en', @SourceId, @now)",
            new { Id = id, quoteText, SourceId = sourceId, now });
    }

    // ── #59 — ReverseBatchAsync ──────────────────────────────────────────────

    /// <summary>
    /// #177: previously followed by a test-only raw-SQL <c>UPDATE ImportBatches SET Status =
    /// 'Applied'</c> workaround — removed now that <see cref="SqliteImportActionService.ApplyBatchAsync"/>
    /// itself sets <c>Status</c>/<c>AppliedAt</c> once nothing remains pending.
    /// </summary>
    private async Task<Guid> StageAndApplyAsync(SourceQuoteDto quote, DuplicateResolutionPolicy policy)
    {
        Guid batchId = Guid.NewGuid();
        await PlanAndStageAsync([quote], batchId, policy);
        await _service.ApplyBatchAsync(batchId.ToString("D").ToUpperInvariant(), cancellationToken: TestContext.CancellationToken);
        return batchId;
    }

    /// <summary>#68: stages+applies a Quote, one StageDirection, and a Conversation whose only line is that StageDirection, in one batch.</summary>
    private async Task<Guid> StageAndApplyConversationAsync(string quoteId, string stageDirectionId, string conversationId)
    {
        Guid batchId = Guid.NewGuid();
        SourceQuoteDto quote = BuildQuote(quoteId);
        SourceStageDirectionDto stageDirection = new() { Id = stageDirectionId, Text = "[A stage direction]" };
        SourceConversationDto conversation = new()
        {
            Id = conversationId,
            Lines =
            [
                new SourceConversationLineDto { Order = 1, Type = ConversationLineType.StageDirection, StageDirectionId = stageDirectionId },
                new SourceConversationLineDto { Order = 2, Type = ConversationLineType.Quote, QuoteId = quoteId },
            ],
        };
        await PlanAndStageAsync([quote], batchId, DuplicateResolutionPolicy.NewestWins, stageDirections: [stageDirection], conversations: [conversation]);
        await _service.ApplyBatchAsync(batchId.ToString("D").ToUpperInvariant(), cancellationToken: TestContext.CancellationToken);
        return batchId;
    }

    /// <summary>
    /// #177: a batch applied entirely through the two-phase review→decide→apply flow (no call to the
    /// test-only raw-SQL status-override workaround) must be reversible — proves
    /// <see cref="SqliteImportActionService.ApplyBatchAsync"/> itself now sets
    /// <c>ImportBatches.Status = Applied</c>, which <see cref="SqliteImportActionService.ReverseBatchAsync"/>
    /// requires before it will proceed.
    /// </summary>
    [TestMethod]
    public async Task ReverseBatchAsync_TwoPhaseFlowBatch_SucceedsWithoutManualStatusOverride()
    {
        string id = "c2111111-1111-4111-8111-111111111111";
        await SeedExistingQuoteAsync(id, "Original text");

        IReadOnlyList<ImportActionEntity> actions = await PlanAndStageAsync([BuildQuote(id)], Guid.NewGuid(), DuplicateResolutionPolicy.Review);
        ImportActionEntity quoteAction = actions.Single(a => a.EntityType == "Quote");
        string batchId = quoteAction.BatchId;

        await _service.DecideAsync(quoteAction.Id, new ConflictDecisionRequest
        {
            QuoteText = new FieldDecision { Choice = FieldResolutionChoice.Replace },
        }, TestContext.CancellationToken);
        await _service.ApplyBatchAsync(batchId, cancellationToken: TestContext.CancellationToken);

        await _service.ReverseBatchAsync(batchId, cancellationToken: TestContext.CancellationToken);

        using SqliteConnection conn = new($"Data Source={_dbPath}");
        conn.Open();
        string? textAfterReverse = await conn.ExecuteScalarAsync<string>("SELECT QuoteText FROM Quotinator_Quote WHERE Id = @id", new { id });
        Assert.AreEqual("Original text", textAfterReverse, "Reversal must restore the original field value");
    }

    /// <summary>
    /// #68: reversing a batch that introduced a Conversation and the StageDirection it references
    /// soft-deletes both — Conversation reverses first (order tier 0, alongside Quote), so
    /// StageDirection's active-reference check (joined through Conversations) correctly finds no
    /// live references left by the time it runs (order tier 4).
    /// </summary>
    [TestMethod]
    public async Task ReverseBatchAsync_ConversationAdd_SoftDeletesConversationAndOrphanedStageDirection()
    {
        string quoteId          = "d1111111-1111-4111-8111-111111111111";
        string stageDirectionId = "d2222222-2222-4222-8222-222222222222";
        string conversationId   = "d3333333-3333-4333-8333-333333333333";
        Guid batchId = await StageAndApplyConversationAsync(quoteId, stageDirectionId, conversationId);

        await _service.ReverseBatchAsync(batchId.ToString("D").ToUpperInvariant(), cancellationToken: TestContext.CancellationToken);

        using SqliteConnection conn = new($"Data Source={_dbPath}");
        conn.Open();
        // #209: the applied rows are now stored under their canonicalized (uppercase) id, not the
        // lowercase id this test declared — UPPER() makes the verification query tolerant of either.
        Assert.AreEqual(1, await conn.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM Quotinator_Conversation WHERE UPPER(Id) = UPPER(@id) AND IsDeleted = 1", new { id = conversationId }));
        Assert.AreEqual(1, await conn.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM Quotinator_StageDirection WHERE UPPER(Id) = UPPER(@id) AND IsDeleted = 1", new { id = stageDirectionId }));
    }

    /// <summary>
    /// A StageDirection reused (not re-Added — Add-detection is by id, so the second batch's own
    /// action list never contains a StageDirection entry for an id that already exists) by a second
    /// conversation must survive reversal of that second batch — reversal only ever touches entities
    /// its own batch actually introduced, never one it merely referenced. Complements
    /// <see cref="ReverseBatchAsync_ConversationAdd_SoftDeletesConversationAndOrphanedStageDirection"/>,
    /// which is what actually exercises <c>Sql.StageDirections.CountActiveReferences</c>' join-through-
    /// Conversations logic (both rows introduced by the same reversed batch).
    /// </summary>
    [TestMethod]
    public async Task ReverseBatchAsync_StageDirectionStillReferencedByAnotherConversation_IsKeptNotSoftDeleted()
    {
        string sharedStageDirectionId = "d4444444-4444-4444-8444-444444444444";
        string quote1Id = "d5555555-5555-4555-8555-555555555555";
        string quote2Id = "d6666666-6666-4666-8666-666666666666";
        string conversation1Id = "d7777777-7777-4777-8777-777777777777";
        string conversation2Id = "d8888888-8888-4888-8888-888888888888";

        await StageAndApplyConversationAsync(quote1Id, sharedStageDirectionId, conversation1Id);

        // A second batch reuses the same StageDirection id in its own conversation — Add-detection by
        // id means only the Conversation and Quote are genuinely new here; the StageDirection Add is
        // skipped (already exists), matching how re-seeding avoids duplicating a reused stage direction.
        Guid newerBatchId = Guid.NewGuid();
        SourceQuoteDto quote2 = BuildQuote(quote2Id, quoteText: "We'll always have Paris.");
        SourceConversationDto conversation2 = new()
        {
            Id = conversation2Id,
            Lines =
            [
                new SourceConversationLineDto { Order = 1, Type = ConversationLineType.StageDirection, StageDirectionId = sharedStageDirectionId },
                new SourceConversationLineDto { Order = 2, Type = ConversationLineType.Quote, QuoteId = quote2Id },
            ],
        };
        await PlanAndStageAsync([quote2], newerBatchId, DuplicateResolutionPolicy.NewestWins,
            stageDirections: [new SourceStageDirectionDto { Id = sharedStageDirectionId, Text = "[A stage direction]" }],
            conversations: [conversation2]);
        await _service.ApplyBatchAsync(newerBatchId.ToString("D").ToUpperInvariant(), cancellationToken: TestContext.CancellationToken);

        await _service.ReverseBatchAsync(newerBatchId.ToString("D").ToUpperInvariant(), cancellationToken: TestContext.CancellationToken);

        using SqliteConnection conn = new($"Data Source={_dbPath}");
        conn.Open();
        // #209: applied rows are stored under their canonicalized (uppercase) id — UPPER() makes the
        // verification query tolerant of the lowercase id this test declared.
        Assert.AreEqual(1, await conn.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM Quotinator_Conversation WHERE UPPER(Id) = UPPER(@id) AND IsDeleted = 1", new { id = conversation2Id }), "Newer conversation is reversed");
        Assert.AreEqual(0, await conn.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM Quotinator_StageDirection WHERE UPPER(Id) = UPPER(@id) AND IsDeleted = 1", new { id = sharedStageDirectionId }), "StageDirection must survive — still referenced by the older, non-reversed conversation");
    }

    [TestMethod]
    public async Task ReverseBatchAsync_QuoteAdd_SoftDeletesQuote()
    {
        string id = "a1111111-1111-4111-8111-111111111111";
        Guid batchId = await StageAndApplyAsync(BuildQuote(id), DuplicateResolutionPolicy.NewestWins);

        await _service.ReverseBatchAsync(batchId.ToString("D").ToUpperInvariant(), cancellationToken: TestContext.CancellationToken);

        using SqliteConnection conn = new($"Data Source={_dbPath}");
        conn.Open();
        // #210: applied rows are stored under their canonicalized (uppercase) id — UPPER() makes the
        // verification query tolerant of the lowercase id this test declared.
        Assert.AreEqual(1, await conn.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM Quotinator_Quote WHERE UPPER(Id) = UPPER(@id) AND IsDeleted = 1", new { id }));
    }

    [TestMethod]
    public async Task ReverseBatchAsync_QuoteAdd_SoftDeletesOrphanedSourceAndCharacter()
    {
        string id = "a2111111-1111-4111-8111-111111111111";
        Guid batchId = await StageAndApplyAsync(BuildQuote(id), DuplicateResolutionPolicy.NewestWins);

        await _service.ReverseBatchAsync(batchId.ToString("D").ToUpperInvariant(), cancellationToken: TestContext.CancellationToken);

        using SqliteConnection conn = new($"Data Source={_dbPath}");
        conn.Open();
        Assert.AreEqual(1, await conn.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM Quotinator_Source WHERE IsDeleted = 1"));
        Assert.AreEqual(1, await conn.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM Quotinator_Character WHERE IsDeleted = 1"));
    }

    [TestMethod]
    public async Task ReverseBatchAsync_SourceStillReferencedByAnotherBatch_IsKeptNotSoftDeleted()
    {
        // Mirrors ApplyBatchAsync_TwoBatchesReferencingSameNewSource_IdempotentNoDuplicateSourceRow's
        // setup — two batches concurrently stage an Add for the same not-yet-existing Source; only
        // reversing the newer (top-of-stack) one must leave the Source alone, since the older batch's
        // own quote is still an active reference.
        string olderId = "a3111111-1111-4111-8111-111111111111";
        string newerId = "a4111111-1111-4111-8111-111111111111";
        Guid olderBatch = Guid.NewGuid();
        Guid newerBatch = Guid.NewGuid();
        await PlanAndStageAsync([BuildQuote(olderId, character: "Rick Blaine")], olderBatch, DuplicateResolutionPolicy.NewestWins);
        await PlanAndStageAsync([BuildQuote(newerId, character: "Ilsa Lund", quoteText: "We'll always have Paris.")], newerBatch, DuplicateResolutionPolicy.NewestWins);
        await _service.ApplyBatchAsync(olderBatch.ToString("D").ToUpperInvariant(), cancellationToken: TestContext.CancellationToken);
        await _service.ApplyBatchAsync(newerBatch.ToString("D").ToUpperInvariant(), cancellationToken: TestContext.CancellationToken);

        await _service.ReverseBatchAsync(newerBatch.ToString("D").ToUpperInvariant(), cancellationToken: TestContext.CancellationToken);

        using SqliteConnection conn = new($"Data Source={_dbPath}");
        conn.Open();
        Assert.AreEqual(0, await conn.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM Quotinator_Source WHERE IsDeleted = 1"), "The older batch's quote still actively references this Source — it must be kept");
        // #210: applied rows are stored under their canonicalized (uppercase) id — UPPER() makes the
        // verification query tolerant of the lowercase id this test declared.
        Assert.AreEqual(1, await conn.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM Quotinator_Quote WHERE UPPER(Id) = UPPER(@id) AND IsDeleted = 1", new { id = newerId }));
        Assert.AreEqual(1, await conn.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM Quotinator_Quote WHERE UPPER(Id) = UPPER(@id) AND IsDeleted = 0", new { id = olderId }));
    }

    [TestMethod]
    public async Task ReverseBatchAsync_QuoteModify_RestoresExistingFields()
    {
        string id = "a5111111-1111-4111-8111-111111111111";
        await SeedExistingQuoteAsync(id, "Original text");

        Guid batchId = await StageAndApplyAsync(BuildQuote(id, character: null, quoteText: "Modified text"), DuplicateResolutionPolicy.NewestWins);

        await _service.ReverseBatchAsync(batchId.ToString("D").ToUpperInvariant(), cancellationToken: TestContext.CancellationToken);

        using SqliteConnection conn = new($"Data Source={_dbPath}");
        conn.Open();
        string? text = await conn.ExecuteScalarAsync<string>("SELECT QuoteText FROM Quotinator_Quote WHERE Id = @id", new { id });
        Assert.AreEqual("Original text", text);
    }

    [TestMethod]
    public async Task ReverseBatchAsync_QuoteModify_SourceTextChanged_RestoresOriginalLinkage()
    {
        string id = "a6111111-1111-4111-8111-111111111111";
        Guid originalSourceId;
        await SeedExistingQuoteAsync(id, "Casablanca line");
        using (SqliteConnection conn = new($"Data Source={_dbPath}"))
        {
            conn.Open();
            originalSourceId = await conn.ExecuteScalarAsync<Guid>("SELECT SourceId FROM Quotinator_Quote WHERE Id = @id", new { id });
        }

        Guid batchId = await StageAndApplyAsync(
            BuildQuote(id, source: "A Different Movie", character: null, quoteText: "Casablanca line"),
            DuplicateResolutionPolicy.NewestWins);

        using (SqliteConnection conn = new($"Data Source={_dbPath}"))
        {
            conn.Open();
            Guid changedSourceId = await conn.ExecuteScalarAsync<Guid>("SELECT SourceId FROM Quotinator_Quote WHERE Id = @id", new { id });
            Assert.AreNotEqual(originalSourceId, changedSourceId, "Sanity check: the Modify must actually have changed the Source linkage before reversal can prove anything");
        }

        await _service.ReverseBatchAsync(batchId.ToString("D").ToUpperInvariant(), cancellationToken: TestContext.CancellationToken);

        using SqliteConnection verifyConn = new($"Data Source={_dbPath}");
        verifyConn.Open();
        Guid restoredSourceId = await verifyConn.ExecuteScalarAsync<Guid>("SELECT SourceId FROM Quotinator_Quote WHERE Id = @id", new { id });
        Assert.AreEqual(originalSourceId, restoredSourceId, "Reversal must restore the original Source linkage, not the incoming quote's resolved SourceId stored on the action");
    }

    /// <summary>
    /// Under #59's own invariants (strict LIFO stack + bottom-up ordering) this specific failure is
    /// not reachable through the ordinary API surface — reversing a batch that modified quote X's
    /// Source can only happen after any later batch has already been reversed, at which point quote X
    /// (and its original Source reference) would already be restored. This test proves the defensive
    /// check itself works correctly regardless — by directly corrupting the database state after
    /// staging (deleting the original Source outright), not by trying to orchestrate the scenario
    /// through the normal flow.
    /// </summary>
    [TestMethod]
    public async Task ReverseBatchAsync_QuoteModify_OriginalSourceNoLongerExists_ThrowsImportBatchStateException()
    {
        string id = "b3111111-1111-4111-8111-111111111111";
        await SeedExistingQuoteAsync(id, "Casablanca line");

        Guid batchId = await StageAndApplyAsync(
            BuildQuote(id, source: "A Different Movie", character: null, quoteText: "Casablanca line"),
            DuplicateResolutionPolicy.NewestWins);

        using (SqliteConnection conn = new($"Data Source={_dbPath}"))
        {
            conn.Open();
            await conn.ExecuteAsync("DELETE FROM Quotinator_Source WHERE Title = 'Casablanca'");
        }

        await Assert.ThrowsExactlyAsync<ImportBatchStateException>(
            () => _service.ReverseBatchAsync(batchId.ToString("D").ToUpperInvariant(), cancellationToken: TestContext.CancellationToken));
    }

    [TestMethod]
    public async Task ReverseBatchAsync_QuoteModify_RestoresExistingBatchId()
    {
        string id = "a7111111-1111-4111-8111-111111111111";
        await SeedExistingQuoteAsync(id, "Original text");
        using SqliteConnection setupConn = new($"Data Source={_dbPath}");
        setupConn.Open();
        Guid originalBatchId = Guid.NewGuid();
        await setupConn.ExecuteAsync(
            "INSERT INTO Import_Batch (Id, Name, Type, ImportedAt, DateCreated, Status) VALUES (@Id, 'original', 'Import', @now, @now, 'Applied')",
            new { Id = originalBatchId, now = DateTime.UtcNow.ToString("yyyy-MM-dd HH:mm:ss") });
        await setupConn.ExecuteAsync("UPDATE Quotinator_Quote SET ImportBatchId = @batchId WHERE Id = @id", new { batchId = originalBatchId, id });

        Guid modifyBatchId = await StageAndApplyAsync(BuildQuote(id, character: null, quoteText: "Modified text"), DuplicateResolutionPolicy.NewestWins);

        await _service.ReverseBatchAsync(modifyBatchId.ToString("D").ToUpperInvariant(), cancellationToken: TestContext.CancellationToken);

        using SqliteConnection conn = new($"Data Source={_dbPath}");
        conn.Open();
        Guid restoredBatchId = await conn.ExecuteScalarAsync<Guid>("SELECT ImportBatchId FROM Quotinator_Quote WHERE Id = @id", new { id });
        Assert.AreEqual(originalBatchId, restoredBatchId, "Reversal must restore ImportBatchId to the batch that actually owns the restored content, not the batch being reversed");
    }

    /// <summary>
    /// #168: a `Complete` row's Modify can no longer reach Applied at all (it stages `Blocked`
    /// instead) — so this test now uses `NeedsReview`, the highest completeness status a genuine
    /// Modify can still reach. The scenario it protects (reversal must not clobber completeness
    /// flags via the `ExistingValue` snapshot restore) is unaffected by which non-`Complete` status is used.
    /// </summary>
    [TestMethod]
    public async Task ReverseBatchAsync_QuoteModify_PreservesCompletenessFlags()
    {
        string id = "a8111111-1111-4111-8111-111111111111";
        await SeedExistingQuoteAsync(id, "Original text");
        using (SqliteConnection conn = new($"Data Source={_dbPath}"))
        {
            conn.Open();
            await conn.ExecuteAsync("UPDATE Quotinator_Quote SET CompletenessStatus = 'NeedsReview' WHERE Id = @id", new { id });
        }

        Guid batchId = await StageAndApplyAsync(BuildQuote(id, character: null, quoteText: "Modified text"), DuplicateResolutionPolicy.NewestWins);

        await _service.ReverseBatchAsync(batchId.ToString("D").ToUpperInvariant(), cancellationToken: TestContext.CancellationToken);

        using SqliteConnection verifyConn = new($"Data Source={_dbPath}");
        verifyConn.Open();
        string? completenessStatus = await verifyConn.ExecuteScalarAsync<string>("SELECT CompletenessStatus FROM Quotinator_Quote WHERE Id = @id", new { id });
        Assert.AreEqual("NeedsReview", completenessStatus, "Reversal must never reset CompletenessStatus/NoValueKnown — ExistingValue's snapshot never captured them");
    }

    [TestMethod]
    public async Task ReverseBatchAsync_SkipPolicyModify_NoWriteButReversesCleanly()
    {
        string id = "a9111111-1111-4111-8111-111111111111";
        await SeedExistingQuoteAsync(id, "Original text");

        Guid batchId = await StageAndApplyAsync(BuildQuote(id, character: null, quoteText: "Would-be modified text"), DuplicateResolutionPolicy.Skip);

        using (SqliteConnection conn = new($"Data Source={_dbPath}"))
        {
            conn.Open();
            string? text = await conn.ExecuteScalarAsync<string>("SELECT QuoteText FROM Quotinator_Quote WHERE Id = @id", new { id });
            Assert.AreEqual("Original text", text, "Sanity check: Skip must never have written anything");
        }

        await _service.ReverseBatchAsync(batchId.ToString("D").ToUpperInvariant(), cancellationToken: TestContext.CancellationToken);

        using SqliteConnection verifyConn = new($"Data Source={_dbPath}");
        verifyConn.Open();
        string? textAfter = await verifyConn.ExecuteScalarAsync<string>("SELECT QuoteText FROM Quotinator_Quote WHERE Id = @id AND IsDeleted = 0", new { id });
        Assert.AreEqual("Original text", textAfter, "Reversing a Skip-policy Modify is a no-op write, not an error");
    }

    [TestMethod]
    public async Task ReverseBatchAsync_NotApplied_ThrowsImportBatchStateException()
    {
        Guid batchId = Guid.NewGuid();
        await PlanAndStageAsync([BuildQuote("aa111111-1111-4111-8111-111111111111")], batchId, DuplicateResolutionPolicy.NewestWins);
        // Never applied — ImportBatches.Status stays whatever PlanAndStageAsync's raw insert left it as, never 'Applied'.

        await Assert.ThrowsExactlyAsync<ImportBatchStateException>(
            () => _service.ReverseBatchAsync(batchId.ToString("D").ToUpperInvariant(), cancellationToken: TestContext.CancellationToken));
    }

    [TestMethod]
    public async Task ReverseBatchAsync_UnknownBatchId_ThrowsImportBatchNotFoundException()
        => await Assert.ThrowsExactlyAsync<ImportBatchNotFoundException>(
            () => _service.ReverseBatchAsync(Guid.NewGuid().ToString("D"), cancellationToken: TestContext.CancellationToken));

    [TestMethod]
    public async Task ReverseBatchAsync_MalformedBatchId_ThrowsImportBatchNotFoundException()
        => await Assert.ThrowsExactlyAsync<ImportBatchNotFoundException>(
            () => _service.ReverseBatchAsync("not-a-guid", cancellationToken: TestContext.CancellationToken));

    [TestMethod]
    public async Task ReverseBatchAsync_AlreadyReversed_ThrowsImportBatchNotFoundException()
    {
        Guid batchId = await StageAndApplyAsync(BuildQuote("ab111111-1111-4111-8111-111111111111"), DuplicateResolutionPolicy.NewestWins);
        await _service.ReverseBatchAsync(batchId.ToString("D").ToUpperInvariant(), cancellationToken: TestContext.CancellationToken);

        await Assert.ThrowsExactlyAsync<ImportBatchNotFoundException>(
            () => _service.ReverseBatchAsync(batchId.ToString("D").ToUpperInvariant(), cancellationToken: TestContext.CancellationToken));
    }

    [TestMethod]
    public async Task ReverseBatchAsync_NotTopOfStack_ThrowsImportBatchStateException()
    {
        Guid olderBatch = await StageAndApplyAsync(BuildQuote("ac111111-1111-4111-8111-111111111111", character: "Rick Blaine"), DuplicateResolutionPolicy.NewestWins);
        await StageAndApplyAsync(BuildQuote("ad111111-1111-4111-8111-111111111111", character: "Ilsa Lund", quoteText: "We'll always have Paris."), DuplicateResolutionPolicy.NewestWins);

        ImportBatchStateException ex = await Assert.ThrowsExactlyAsync<ImportBatchStateException>(
            () => _service.ReverseBatchAsync(olderBatch.ToString("D").ToUpperInvariant(), cancellationToken: TestContext.CancellationToken));
        Assert.Contains("most recently applied", ex.Message);
    }

    [TestMethod]
    public async Task ReverseBatchAsync_TopOfStack_ThenNextOldest_BothSucceedInOrder()
    {
        Guid olderBatch = await StageAndApplyAsync(BuildQuote("ae111111-1111-4111-8111-111111111111", character: "Rick Blaine"), DuplicateResolutionPolicy.NewestWins);
        Guid newerBatch = await StageAndApplyAsync(BuildQuote("af111111-1111-4111-8111-111111111111", character: "Ilsa Lund", quoteText: "We'll always have Paris."), DuplicateResolutionPolicy.NewestWins);

        await _service.ReverseBatchAsync(newerBatch.ToString("D").ToUpperInvariant(), cancellationToken: TestContext.CancellationToken);
        await _service.ReverseBatchAsync(olderBatch.ToString("D").ToUpperInvariant(), cancellationToken: TestContext.CancellationToken);

        using SqliteConnection conn = new($"Data Source={_dbPath}");
        conn.Open();
        Assert.AreEqual(0, await conn.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM Quotinator_Quote WHERE IsDeleted = 0"));
    }

    [TestMethod]
    public async Task ReverseBatchAsync_ImportBatchIsSoftDeleted_ActionsRemainApplied()
    {
        string id = "b0111111-1111-4111-8111-111111111111";
        Guid batchId = await StageAndApplyAsync(BuildQuote(id), DuplicateResolutionPolicy.NewestWins);

        await _service.ReverseBatchAsync(batchId.ToString("D").ToUpperInvariant(), cancellationToken: TestContext.CancellationToken);

        using SqliteConnection conn = new($"Data Source={_dbPath}");
        conn.Open();
        Assert.AreEqual(1, await conn.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM Import_Batch WHERE Id = @id AND IsDeleted = 1", new { id = batchId }));

        IReadOnlyList<ImportActionEntity> actions = await _actionReader.GetAllForBatchAsync(batchId.ToString("D").ToUpperInvariant());
        Assert.IsNotEmpty(actions);
        Assert.IsTrue(actions.All(a => a.Status.Parsed == ImportActionStatus.Applied), "ImportActionEntity rows stay Applied permanently — no Reversed status is introduced");
    }

    [TestMethod]
    public async Task ReverseBatchAsync_WritesSystemChangeLogEntries()
    {
        Guid batchId = await StageAndApplyAsync(BuildQuote("b1111111-1111-4111-8111-111111111111"), DuplicateResolutionPolicy.NewestWins);

        await _service.ReverseBatchAsync(batchId.ToString("D").ToUpperInvariant(), cancellationToken: TestContext.CancellationToken);

        using SqliteConnection conn = new($"Data Source={_dbPath}");
        conn.Open();
        List<(string EntityType, string Action)> rows = [.. (await conn.QueryAsync<(string EntityType, string Action)>(
            "SELECT EntityType, Action FROM Audit_Change"))];
        Console.WriteLine(string.Join("; ", rows.Select(r => $"{r.EntityType}:{r.Action}")));
        int sourceDeleted = await conn.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM Quotinator_Source WHERE IsDeleted = 1");
        Console.WriteLine($"Sources soft-deleted: {sourceDeleted}");

        Assert.Contains(r => r.EntityType == "quote" && r.Action == "SoftDelete", rows);
        Assert.Contains(r => r.EntityType == "source" && r.Action == "SoftDelete", rows);
    }

    // ── #162 — Source decidability ───────────────────────────────────────────

    private async Task SeedExplicitSourceAsync(string id, string title = "Casablanca", string type = "Movie", string? date = "1942")
    {
        using SqliteConnection conn = new($"Data Source={_dbPath}");
        await conn.OpenAsync(TestContext.CancellationToken);
        string now = DateTime.UtcNow.ToString("yyyy-MM-dd HH:mm:ss");
        await conn.ExecuteAsync(
            "INSERT INTO Quotinator_Source (Id, Title, Type, Date, DateCreated) VALUES (@Id, @Title, @Type, @Date, @now)",
            new { Id = id, Title = title, Type = type, Date = date, now });
    }

    [TestMethod]
    public async Task DecideImportAction_SourceType_AcceptsTitleTypeDateDecisions()
    {
        string id = "c8111111-1111-4111-8111-111111111111";
        await SeedExplicitSourceAsync(id, title: "Casablanca");

        IReadOnlyList<ImportActionEntity> actions = await PlanAndStageAsync([], Guid.NewGuid(), DuplicateResolutionPolicy.Review,
            sources: [new SourceEntryDto { Id = id, Title = "Casablanca (1942)", Type = QuoteType.Movie, Date = "1942-11-26" }]);
        ImportActionEntity sourceAction = actions.Single(a => a.EntityType == "Source");
        Assert.AreEqual(ImportActionStatus.Pending, sourceAction.Status.Parsed, "Review policy leaves the Modify pending");

        await _service.DecideAsync(sourceAction.Id, new ConflictDecisionRequest
        {
            SourceTitle = new FieldDecision { Choice = FieldResolutionChoice.Replace },
            SourceType  = new FieldDecision { Choice = FieldResolutionChoice.Keep },
            SourceDate  = new FieldDecision { Choice = FieldResolutionChoice.Replace },
        }, TestContext.CancellationToken);

        ImportActionEntity? found = await _actionReader.GetByIdAsync(sourceAction.Id);
        Assert.AreEqual(ImportActionStatus.Decided, found!.Status.Parsed);
        Assert.IsNotNull(found.MergedFields);
    }

    [TestMethod]
    public async Task ApplyBatchAsync_SourceModify_WritesResolvedFields()
    {
        string id = "c9111111-1111-4111-8111-111111111111";
        await SeedExplicitSourceAsync(id, title: "Casablanca", date: "1942");

        IReadOnlyList<ImportActionEntity> actions = await PlanAndStageAsync([], Guid.NewGuid(), DuplicateResolutionPolicy.NewestWins,
            sources: [new SourceEntryDto { Id = id, Title = "Casablanca (1942)", Type = QuoteType.Movie, Date = "1942-11-26" }]);
        ImportActionEntity sourceAction = actions.Single(a => a.EntityType == "Source");
        Assert.AreEqual(ImportActionStatus.Decided, sourceAction.Status.Parsed, "NewestWins resolves immediately");

        ImportActionApplyBatchResult result =await _service.ApplyBatchAsync(sourceAction.BatchId, cancellationToken: TestContext.CancellationToken);
        Assert.AreEqual(ImportActionApplyBatchOutcome.Applied, result.Outcome);

        using SqliteConnection conn = new($"Data Source={_dbPath}");
        conn.Open();
        (string? title, string? date) = await conn.QuerySingleAsync<(string Title, string Date)>(
            "SELECT Title, Date FROM Quotinator_Source WHERE Id = @id", new { id });
        Assert.AreEqual("Casablanca (1942)", title);
        Assert.AreEqual("1942-11-26", date);
    }

    [TestMethod]
    public async Task ApplyBatchAsync_SourceModifyWithAbsentDate_LeavesExistingDateIntact()
    {
        string id = "c9111111-1111-4111-8111-111111111112";
        await SeedExplicitSourceAsync(id, title: "Casablanca", date: "1942");

        // Title changes; Date is never mentioned — must survive the apply untouched (#190).
        IReadOnlyList<ImportActionEntity> actions = await PlanAndStageAsync([], Guid.NewGuid(), DuplicateResolutionPolicy.NewestWins,
            sources: [new SourceEntryDto { Id = id, Title = "Casablanca (1942)", Type = QuoteType.Movie }]);
        ImportActionEntity sourceAction = actions.Single(a => a.EntityType == "Source");
        Assert.AreEqual(ImportActionStatus.Decided, sourceAction.Status.Parsed);

        ImportActionApplyBatchResult result =await _service.ApplyBatchAsync(sourceAction.BatchId, cancellationToken: TestContext.CancellationToken);
        Assert.AreEqual(ImportActionApplyBatchOutcome.Applied, result.Outcome);

        using SqliteConnection conn = new($"Data Source={_dbPath}");
        conn.Open();
        (string? title, string? date) = await conn.QuerySingleAsync<(string Title, string Date)>(
            "SELECT Title, Date FROM Quotinator_Source WHERE Id = @id", new { id });
        Assert.AreEqual("Casablanca (1942)", title);
        Assert.AreEqual("1942", date, "An omitted 'date' must never be reset — the real value must survive the apply unchanged");
    }

    [TestMethod]
    public async Task ApplyBatchAsync_SourceModifyWithExplicitNullDate_ClearsDate()
    {
        string id = "c9111111-1111-4111-8111-111111111113";
        await SeedExplicitSourceAsync(id, title: "Casablanca", date: "1942");

        IReadOnlyList<ImportActionEntity> actions = await PlanAndStageAsync([], Guid.NewGuid(), DuplicateResolutionPolicy.NewestWins,
            sources: [new SourceEntryDto { Id = id, Title = "Casablanca", Type = QuoteType.Movie, Date = Optional<string>.Of(null) }]);
        ImportActionEntity sourceAction = actions.Single(a => a.EntityType == "Source");
        Assert.AreEqual(ImportActionStatus.Decided, sourceAction.Status.Parsed);

        ImportActionApplyBatchResult result =await _service.ApplyBatchAsync(sourceAction.BatchId, cancellationToken: TestContext.CancellationToken);
        Assert.AreEqual(ImportActionApplyBatchOutcome.Applied, result.Outcome);

        using SqliteConnection conn = new($"Data Source={_dbPath}");
        conn.Open();
        string? date = await conn.QuerySingleAsync<string?>("SELECT Date FROM Quotinator_Source WHERE Id = @id", new { id });
        Assert.IsNull(date, "An explicit 'date: null' must genuinely clear the stored value on apply");
    }

    /// <summary>
    /// #180 regression guard, found live via T2: <c>DecideAsync</c>'s Source branch reconstructed
    /// <see cref="SourceActionPayloadDto"/> with only Title/Type/Date, silently dropping SeriesId to its
    /// default null even though <c>FieldMergeResolver</c> had already resolved it correctly — every
    /// decided Source SeriesId Modify applied as null. This is the one test in the whole suite that
    /// exercises the full plan → stage → decide → apply → verify-on-disk pipeline for SeriesId; the
    /// planner-level and Blocked/Pending-only tests elsewhere never actually apply the resolved value.
    /// </summary>
    [TestMethod]
    public async Task ApplyBatchAsync_SourceSeriesIdDecided_WritesResolvedSeriesId()
    {
        string id = "cb111111-1111-4111-8111-111111111111";
        await SeedExplicitSourceAsync(id, title: "Casablanca");

        IReadOnlyList<ImportActionEntity> actions = await PlanAndStageAsync([], Guid.NewGuid(), DuplicateResolutionPolicy.Review,
            sources: [new SourceEntryDto { Id = id, Title = "Casablanca", Type = QuoteType.Movie, SeriesName = "Test Series" }],
            series: [new SeriesEntryDto { Name = "Test Series" }]);
        ImportActionEntity sourceAction = actions.Single(a => a.EntityType == "Source" && a.ActionType.Parsed == ImportActionKind.Modify);
        ImportActionEntity seriesAction = actions.Single(a => a.EntityType == "Series");
        Assert.AreEqual(ImportActionStatus.Pending, sourceAction.Status.Parsed, "First-time SeriesId fill under Review still stages Pending");

        await _service.DecideAsync(sourceAction.Id, new ConflictDecisionRequest
        {
            SourceSeriesId = new FieldDecision { Choice = FieldResolutionChoice.Replace },
        }, TestContext.CancellationToken);

        ImportActionApplyBatchResult result =await _service.ApplyBatchAsync(sourceAction.BatchId, cancellationToken: TestContext.CancellationToken);
        Assert.AreEqual(ImportActionApplyBatchOutcome.Applied, result.Outcome,"Every action in the batch (the Series Add and the now-Decided Source Modify) must apply cleanly");

        using SqliteConnection conn = new($"Data Source={_dbPath}");
        conn.Open();
        string? storedSeriesId = await conn.QuerySingleAsync<string?>("SELECT SeriesId FROM Quotinator_Source WHERE Id = @id", new { id });
        Assert.AreEqual(seriesAction.EntityId, storedSeriesId, "The resolved SeriesId must actually be written to the Sources row, not silently dropped to null");
    }

    [TestMethod]
    public async Task ReverseAppliedActionsAsync_SourceModify_RestoresExistingValue()
    {
        string id = "ca111111-1111-4111-8111-111111111111";
        await SeedExplicitSourceAsync(id, title: "Casablanca", date: "1942");

        Guid batchId = Guid.NewGuid();
        await PlanAndStageAsync([], batchId, DuplicateResolutionPolicy.NewestWins,
            sources: [new SourceEntryDto { Id = id, Title = "Casablanca (Corrected)", Type = QuoteType.Movie, Date = "1942-11-26" }]);
        await _service.ApplyBatchAsync(batchId.ToString("D").ToUpperInvariant(), cancellationToken: TestContext.CancellationToken);

        await _service.ReverseBatchAsync(batchId.ToString("D").ToUpperInvariant(), cancellationToken: TestContext.CancellationToken);

        using SqliteConnection conn = new($"Data Source={_dbPath}");
        conn.Open();
        (string? title, string? date) = await conn.QuerySingleAsync<(string Title, string Date)>(
            "SELECT Title, Date FROM Quotinator_Source WHERE Id = @id", new { id });
        Assert.AreEqual("Casablanca", title, "Reversal must restore the pre-Modify title");
        Assert.AreEqual("1942", date, "Reversal must restore the pre-Modify date");
    }

    [TestMethod]
    public async Task ReverseAppliedActionsAsync_SourceAdd_StillSoftDeletesIfUnreferenced()
    {
        string newFileId = "cb111111-1111-4111-8111-111111111111";
        Guid batchId = Guid.NewGuid();
        await PlanAndStageAsync([], batchId, DuplicateResolutionPolicy.NewestWins,
            sources: [new SourceEntryDto { Id = newFileId, Title = "A Brand New Film", Type = QuoteType.Movie }]);
        await _service.ApplyBatchAsync(batchId.ToString("D").ToUpperInvariant(), cancellationToken: TestContext.CancellationToken);

        await _service.ReverseBatchAsync(batchId.ToString("D").ToUpperInvariant(), cancellationToken: TestContext.CancellationToken);

        using SqliteConnection conn = new($"Data Source={_dbPath}");
        conn.Open();
        // #209: the row is stored under its canonicalized (uppercase) id, not the lowercase id this
        // test declared — UPPER() makes the verification query tolerant of either.
        Assert.AreEqual(1, await conn.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM Quotinator_Source WHERE UPPER(Id) = UPPER(@id) AND IsDeleted = 1", new { id = newFileId }));
    }

    /// <summary>
    /// Regression guard, found live via T2: a lowercase, explicit file-authored Source id (from a
    /// <c>sources[]</c> entry, added in one import batch alongside a quote that references it) must
    /// resolve to the exact same row on a later, separate import batch that corrects that Source's
    /// Title — not a second, duplicate row. The bug: <c>ResolveSourceAsync</c>'s natural-key lookup
    /// read the matched id through <c>Guid?</c>-typed Dapper mapping and then force-uppercased it
    /// (<c>foundId.ToString("D").ToUpperInvariant()</c>) — safe before #162, when every Source id was
    /// either <c>Guid.NewGuid()</c>-based or <c>EntityIdentity</c>-derived, both always stored
    /// uppercase. A lowercase file-authored id broke that assumption: <c>Guid</c> has no memory of
    /// original string casing, so re-casing the natural-key match produced a string that didn't match
    /// the actual stored row, and the Quote's own defensive <c>EnsureSourceExistsAsync</c> call
    /// silently created a second Source row with the wrong-cased id.
    /// </summary>
    [TestMethod]
    public async Task ApplyBatchAsync_LowercaseExplicitSourceId_SecondBatchCorrection_NeverCreatesDuplicateRow()
    {
        string sourceId = "bbbbbbbb-2222-4222-8222-222222222222";
        string quoteId  = "cc111111-1111-4111-8111-111111111111";
        SourceQuoteDto quote    = BuildQuote(quoteId, source: "T2 Regression Movie", character: null);

        Guid batch1 = Guid.NewGuid();
        await PlanAndStageAsync([quote], batch1, DuplicateResolutionPolicy.NewestWins,
            sources: [new SourceEntryDto { Id = sourceId, Title = "T2 Regression Movie", Type = QuoteType.Movie }]);
        await _service.ApplyBatchAsync(batch1.ToString("D").ToUpperInvariant(), cancellationToken: TestContext.CancellationToken);

        Guid batch2 = Guid.NewGuid();
        await PlanAndStageAsync([quote], batch2, DuplicateResolutionPolicy.NewestWins,
            sources: [new SourceEntryDto { Id = sourceId, Title = "T2 Regression Movie (Corrected)", Type = QuoteType.Movie }]);
        await _service.ApplyBatchAsync(batch2.ToString("D").ToUpperInvariant(), cancellationToken: TestContext.CancellationToken);

        using SqliteConnection conn = new($"Data Source={_dbPath}");
        conn.Open();
        int count = await conn.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM Quotinator_Source WHERE Title LIKE 'T2 Regression Movie%'");
        Assert.AreEqual(1, count, "Must be exactly one Source row — the correction must have found and updated the original, not created a second one");

        // #209: the row is stored under its canonicalized (uppercase) id, not the lowercase id this
        // test declared — UPPER() makes the verification query tolerant of either.
        string? title = await conn.ExecuteScalarAsync<string>("SELECT Title FROM Quotinator_Source WHERE UPPER(Id) = UPPER(@id)", new { id = sourceId });
        Assert.AreEqual("T2 Regression Movie (Corrected)", title);
    }

    // ── #209 — canonicalize explicit ids at capture ──────────────────────────

    public static IEnumerable<object[]> ExplicitIdCapableEntityInsertCases()
    {
        const string now = "2026-01-01 00:00:00";
        return
        [
            ["Quotinator_Source", (Func<SqliteConnection, string, Task>)(async (conn, id) =>
                await conn.ExecuteAsync("INSERT INTO Quotinator_Source (Id, Title, Type, DateCreated) VALUES (@Id, 'Storage Guard Source', 'Movie', @now)", new { Id = id, now }))],
            ["Quotinator_Person", (Func<SqliteConnection, string, Task>)(async (conn, id) =>
                await conn.ExecuteAsync("INSERT INTO Quotinator_Person (Id, Name, DateCreated) VALUES (@Id, 'Storage Guard Person', @now)", new { Id = id, now }))],
            ["Quotinator_StageDirection", (Func<SqliteConnection, string, Task>)(async (conn, id) =>
                await conn.ExecuteAsync("INSERT INTO Quotinator_StageDirection (Id, Text, DateCreated) VALUES (@Id, 'Storage guard direction.', @now)", new { Id = id, now }))],
            ["Quotinator_SoundCue", (Func<SqliteConnection, string, Task>)(async (conn, id) =>
                await conn.ExecuteAsync("INSERT INTO Quotinator_SoundCue (Id, Text, DateCreated) VALUES (@Id, 'Storage guard cue.', @now)", new { Id = id, now }))],
            ["Quotinator_Conversation", (Func<SqliteConnection, string, Task>)(async (conn, id) =>
                await conn.ExecuteAsync("INSERT INTO Quotinator_Conversation (Id, Description, DateCreated) VALUES (@Id, 'Storage guard conversation.', @now)", new { Id = id, now }))],
        ];
    }

    /// <summary>
    /// Storage-layer invariant guard (ADR 012) — canonicalize an uppercase-cased raw id via
    /// <see cref="EntityIdCanonicalizer"/>, insert it directly into each explicit-id-capable table via
    /// minimal raw SQL, then assert a <see cref="Guid"/>-typed lookup (which <c>GuidHandler</c>
    /// re-renders to lowercase) still finds it. Proves the invariant a canonicalized capture-point fix
    /// relies on — a canonically-written row is always reachable via a Guid-typed lookup regardless of
    /// the lookup value's own original casing — independent of whichever entity-specific planner logic
    /// produced the write.
    /// </summary>
    [TestMethod]
    [DynamicData(nameof(ExplicitIdCapableEntityInsertCases))]
    public async Task CanonicalizedLowercaseId_InsertedDirectly_FoundByGuidTypedLookup(string tableName, Func<SqliteConnection, string, Task> insertRow)
    {
        using SqliteConnection conn = new($"Data Source={_dbPath}");
        await conn.OpenAsync(TestContext.CancellationToken);

        string rawUppercaseId = Guid.NewGuid().ToString("D").ToUpperInvariant();
        string canonicalId = EntityIdCanonicalizer.CanonicalizeLowercase(rawUppercaseId);
        await insertRow(conn, canonicalId);

        Guid? found = await conn.QuerySingleOrDefaultAsync<Guid?>($"SELECT Id FROM {tableName} WHERE Id = @id", new { id = Guid.Parse(rawUppercaseId) });
        Assert.IsNotNull(found, $"{tableName}: a canonically-written row must be findable via a Guid-typed lookup regardless of the lookup value's own original casing");
    }

    [TestMethod]
    public async Task ApplyBatchAsync_LowercaseExplicitSourceId_QuoteJoinStillResolves()
    {
        string lowercaseSourceId = "f0111111-1111-4111-8111-111111111209";
        string quoteId = "f1111111-1111-4111-8111-111111111209";
        SourceQuoteDto quote = BuildQuote(quoteId, source: "Canonicalization Join Test Film", character: null);

        Guid batchId = Guid.NewGuid();
        await PlanAndStageAsync([quote], batchId, DuplicateResolutionPolicy.NewestWins,
            sources: [new SourceEntryDto { Id = lowercaseSourceId, Title = "Canonicalization Join Test Film", Type = QuoteType.Movie, Date = "1999" }]);
        await _service.ApplyBatchAsync(batchId.ToString("D").ToUpperInvariant(), cancellationToken: TestContext.CancellationToken);

        using SqliteConnection conn = new($"Data Source={_dbPath}");
        await conn.OpenAsync(TestContext.CancellationToken);
        (string? title, string? date) = await conn.QuerySingleAsync<(string Title, string Date)>(
            "SELECT s.Title, s.Date FROM Quotinator_Quote q JOIN Quotinator_Source s ON s.Id = q.SourceId WHERE UPPER(q.Id) = UPPER(@id)", new { id = quoteId });
        Assert.AreEqual("Canonicalization Join Test Film", title, "The Quote->Source join must still resolve after the Source's explicit id was canonicalized at capture");
        Assert.AreEqual("1999", date);
    }

    [TestMethod]
    public async Task ApplyBatchAsync_LowercaseExplicitSourceId_MasterdataRepositoryLookupResolves()
    {
        string lowercaseSourceId = "f2111111-1111-4111-8111-111111111209";

        Guid batchId = Guid.NewGuid();
        await PlanAndStageAsync([], batchId, DuplicateResolutionPolicy.NewestWins,
            sources: [new SourceEntryDto { Id = lowercaseSourceId, Title = "Canonicalization Repository Test Film", Type = QuoteType.Movie }]);
        await _service.ApplyBatchAsync(batchId.ToString("D").ToUpperInvariant(), cancellationToken: TestContext.CancellationToken);

        // The exact call the masterdata GET /sources/{id} endpoint makes (SourceEndpoints.GetById).
        SqliteRestorableRepository<SourceEntity> repository = new(_factory, NoOpAuditEntryWriter.Instance, NoOpCallerContext.Instance);
        SourceEntity? source = await repository.GetByIdAsync(Guid.Parse(lowercaseSourceId));
        Assert.IsNotNull(source, "The masterdata repository's Guid-typed lookup must resolve a Source whose explicit id was file-authored in lowercase");
        Assert.AreEqual("Canonicalization Repository Test Film", source!.Title);
    }

    /// <summary>
    /// #209 regression guard: a Conversation's <c>lines[].stageDirectionId</c>/<c>soundCueId</c> is a
    /// curator-typed reference to another entry declared elsewhere in the same file — it is under no
    /// obligation to match that entry's own explicit id's casing exactly. Once #209 canonicalizes
    /// StageDirections.Id/SoundCues.Id to uppercase at capture, a cross-reference using a *different*
    /// casing than the declaration must still resolve, or ConversationLines' real FOREIGN KEY
    /// constraint to StageDirections(Id)/SoundCues(Id) fails outright — found live via the bundled
    /// curated file's own real seeding data during this issue's own verification pass.
    /// </summary>
    [TestMethod]
    public async Task ApplyBatchAsync_ConversationLineReferencesDifferentlyCasedStageDirectionAndSoundCue_ForeignKeyHolds()
    {
        string stageDirectionId = "f3111111-1111-4111-8111-111111111209";
        string soundCueId       = "f4111111-1111-4111-8111-111111111209";
        string conversationId   = "f5111111-1111-4111-8111-111111111209";

        SourceConversationDto conversation = new()
        {
            Id = conversationId,
            Lines =
            [
                // Deliberately uppercase references against lowercase-declared entries below —
                // the exact mismatch #209's own canonicalization would otherwise introduce.
                new SourceConversationLineDto { Order = 1, Type = ConversationLineType.StageDirection, StageDirectionId = stageDirectionId.ToUpperInvariant() },
                new SourceConversationLineDto { Order = 2, Type = ConversationLineType.SoundCue, SoundCueId = soundCueId.ToUpperInvariant() },
            ],
        };

        Guid batchId = Guid.NewGuid();
        await PlanAndStageAsync([], batchId, DuplicateResolutionPolicy.NewestWins,
            stageDirections: [new SourceStageDirectionDto { Id = stageDirectionId, Text = "A shot rings out." }],
            soundCues: [new SourceSoundCueDto { Id = soundCueId, Text = "Distant thunder." }],
            conversations: [conversation]);

        // Must not throw SQLite Error 19 (FOREIGN KEY constraint failed).
        await _service.ApplyBatchAsync(batchId.ToString("D").ToUpperInvariant(), cancellationToken: TestContext.CancellationToken);

        using SqliteConnection conn = new($"Data Source={_dbPath}");
        await conn.OpenAsync(TestContext.CancellationToken);
        int lineCount = await conn.ExecuteScalarAsync<int>(
            "SELECT COUNT(*) FROM Quotinator_ConversationLine WHERE UPPER(ConversationId) = UPPER(@id) AND IsDeleted = 0", new { id = conversationId });
        Assert.AreEqual(2, lineCount, "Both lines must have actually been written — a caught-and-swallowed FK failure would leave this at 0, not just throw");
    }

    // ── #171 — StageDirection decidability ───────────────────────────────────

    private async Task SeedExplicitStageDirectionAsync(string id, string text = "A shot rings out.", string? imageUrl = null, string completenessStatus = "Incomplete")
    {
        using SqliteConnection conn = new($"Data Source={_dbPath}");
        await conn.OpenAsync(TestContext.CancellationToken);
        string now = DateTime.UtcNow.ToString("yyyy-MM-dd HH:mm:ss");
        await conn.ExecuteAsync(
            "INSERT INTO Quotinator_StageDirection (Id, Text, ImageUrl, CompletenessStatus, DateCreated) VALUES (@Id, @Text, @ImageUrl, @CompletenessStatus, @now)",
            new { Id = id, Text = text, ImageUrl = imageUrl, CompletenessStatus = completenessStatus, now });
    }

    [TestMethod]
    public async Task DecideAsync_StageDirectionModify_ResolvesFieldDecisions()
    {
        string id = "e1111111-1111-4111-8111-111111111111";
        await SeedExplicitStageDirectionAsync(id, text: "A shot rings out.");

        IReadOnlyList<ImportActionEntity> actions = await PlanAndStageAsync([], Guid.NewGuid(), DuplicateResolutionPolicy.Review,
            stageDirections: [new SourceStageDirectionDto { Id = id, Text = "A single shot rings out.", ImageUrl = "https://example.com/still.jpg" }]);
        ImportActionEntity action = actions.Single(a => a.EntityType == "StageDirection");
        Assert.AreEqual(ImportActionStatus.Pending, action.Status.Parsed, "Review policy leaves the Modify pending");

        await _service.DecideAsync(action.Id, new ConflictDecisionRequest
        {
            StageDirectionText     = new FieldDecision { Choice = FieldResolutionChoice.Replace },
            StageDirectionImageUrl = new FieldDecision { Choice = FieldResolutionChoice.Replace },
        }, TestContext.CancellationToken);

        ImportActionEntity? found = await _actionReader.GetByIdAsync(action.Id);
        Assert.AreEqual(ImportActionStatus.Decided, found!.Status.Parsed);
        Assert.IsNotNull(found.MergedFields);
    }

    [TestMethod]
    public async Task ReverseBatchAsync_StageDirectionModify_RestoresExistingValue()
    {
        string id = "e2111111-1111-4111-8111-111111111111";
        await SeedExplicitStageDirectionAsync(id, text: "A shot rings out.", imageUrl: "https://example.com/original.jpg");
        using (SqliteConnection seedConn = new($"Data Source={_dbPath}"))
        {
            await seedConn.OpenAsync(TestContext.CancellationToken);
            string now = DateTime.UtcNow.ToString("yyyy-MM-dd HH:mm:ss");
            await seedConn.ExecuteAsync(
                "INSERT INTO Quotinator_StageDirectionTranslation (Id, StageDirectionId, Language, Text, DateCreated) VALUES (@Id, @StageDirectionId, 'nl', 'Er klinkt een schot.', @now)",
                new { Id = Guid.NewGuid().ToString(), StageDirectionId = id, now });
        }

        Guid batchId = Guid.NewGuid();
        await PlanAndStageAsync([], batchId, DuplicateResolutionPolicy.NewestWins,
            stageDirections: [new SourceStageDirectionDto { Id = id, Text = "A different action entirely.", ImageUrl = "https://example.com/corrected.jpg" }]);
        await _service.ApplyBatchAsync(batchId.ToString("D").ToUpperInvariant(), cancellationToken: TestContext.CancellationToken);

        await _service.ReverseBatchAsync(batchId.ToString("D").ToUpperInvariant(), cancellationToken: TestContext.CancellationToken);

        using SqliteConnection conn = new($"Data Source={_dbPath}");
        conn.Open();
        (string? text, string? imageUrl) = await conn.QuerySingleAsync<(string Text, string ImageUrl)>(
            "SELECT Text, ImageUrl FROM Quotinator_StageDirection WHERE Id = @id", new { id });
        Assert.AreEqual("A shot rings out.", text, "Reversal must restore the pre-Modify text");
        Assert.AreEqual("https://example.com/original.jpg", imageUrl, "Reversal must restore the pre-Modify image URL");

        string? translationText = await conn.ExecuteScalarAsync<string>(
            "SELECT Text FROM Quotinator_StageDirectionTranslation WHERE StageDirectionId = @id AND Language = 'nl'", new { id });
        Assert.AreEqual("Er klinkt een schot.", translationText, "Translations are out of scope for Modify — must survive untouched");
    }

    // ── #172 — SoundCue decidability ─────────────────────────────────────────

    private async Task SeedExplicitSoundCueAsync(string id, string text = "Distant thunder.", string? soundFileUrl = null, string? imageUrl = null, string completenessStatus = "Incomplete")
    {
        using SqliteConnection conn = new($"Data Source={_dbPath}");
        await conn.OpenAsync(TestContext.CancellationToken);
        string now = DateTime.UtcNow.ToString("yyyy-MM-dd HH:mm:ss");
        await conn.ExecuteAsync(
            "INSERT INTO Quotinator_SoundCue (Id, Text, SoundFileUrl, ImageUrl, CompletenessStatus, DateCreated) VALUES (@Id, @Text, @SoundFileUrl, @ImageUrl, @CompletenessStatus, @now)",
            new { Id = id, Text = text, SoundFileUrl = soundFileUrl, ImageUrl = imageUrl, CompletenessStatus = completenessStatus, now });
    }

    [TestMethod]
    public async Task DecideAsync_SoundCueModify_ResolvesFieldDecisions()
    {
        string id = "e3111111-1111-4111-8111-111111111111";
        await SeedExplicitSoundCueAsync(id, text: "Distant thunder.");

        IReadOnlyList<ImportActionEntity> actions = await PlanAndStageAsync([], Guid.NewGuid(), DuplicateResolutionPolicy.Review,
            soundCues: [new SourceSoundCueDto { Id = id, Text = "Rolling thunder.", SoundFileUrl = "https://example.com/thunder.mp3", ImageUrl = "https://example.com/storm.jpg" }]);
        ImportActionEntity action = actions.Single(a => a.EntityType == "SoundCue");
        Assert.AreEqual(ImportActionStatus.Pending, action.Status.Parsed, "Review policy leaves the Modify pending");

        await _service.DecideAsync(action.Id, new ConflictDecisionRequest
        {
            SoundCueText         = new FieldDecision { Choice = FieldResolutionChoice.Replace },
            SoundCueSoundFileUrl = new FieldDecision { Choice = FieldResolutionChoice.Replace },
            SoundCueImageUrl     = new FieldDecision { Choice = FieldResolutionChoice.Replace },
        }, TestContext.CancellationToken);

        ImportActionEntity? found = await _actionReader.GetByIdAsync(action.Id);
        Assert.AreEqual(ImportActionStatus.Decided, found!.Status.Parsed);
        Assert.IsNotNull(found.MergedFields);
    }

    [TestMethod]
    public async Task ReverseBatchAsync_SoundCueModify_RestoresExistingValue()
    {
        string id = "e4111111-1111-4111-8111-111111111111";
        await SeedExplicitSoundCueAsync(id, text: "Distant thunder.", soundFileUrl: "https://example.com/original.mp3");
        using (SqliteConnection seedConn = new($"Data Source={_dbPath}"))
        {
            await seedConn.OpenAsync(TestContext.CancellationToken);
            string now = DateTime.UtcNow.ToString("yyyy-MM-dd HH:mm:ss");
            await seedConn.ExecuteAsync(
                "INSERT INTO Quotinator_SoundCueTranslation (Id, SoundCueId, Language, Text, DateCreated) VALUES (@Id, @SoundCueId, 'nl', 'Ver gerommel van de donder.', @now)",
                new { Id = Guid.NewGuid().ToString(), SoundCueId = id, now });
        }

        Guid batchId = Guid.NewGuid();
        await PlanAndStageAsync([], batchId, DuplicateResolutionPolicy.NewestWins,
            soundCues: [new SourceSoundCueDto { Id = id, Text = "A completely different sound.", SoundFileUrl = "https://example.com/corrected.mp3" }]);
        await _service.ApplyBatchAsync(batchId.ToString("D").ToUpperInvariant(), cancellationToken: TestContext.CancellationToken);

        await _service.ReverseBatchAsync(batchId.ToString("D").ToUpperInvariant(), cancellationToken: TestContext.CancellationToken);

        using SqliteConnection conn = new($"Data Source={_dbPath}");
        conn.Open();
        (string? text, string? soundFileUrl) = await conn.QuerySingleAsync<(string Text, string SoundFileUrl)>(
            "SELECT Text, SoundFileUrl FROM Quotinator_SoundCue WHERE Id = @id", new { id });
        Assert.AreEqual("Distant thunder.", text, "Reversal must restore the pre-Modify text");
        Assert.AreEqual("https://example.com/original.mp3", soundFileUrl, "Reversal must restore the pre-Modify sound file URL");

        string? translationText = await conn.ExecuteScalarAsync<string>(
            "SELECT Text FROM Quotinator_SoundCueTranslation WHERE SoundCueId = @id AND Language = 'nl'", new { id });
        Assert.AreEqual("Ver gerommel van de donder.", translationText, "Translations are out of scope for Modify — must survive untouched");
    }

    // ── #176 — Conversation decidability ─────────────────────────────────────

    private async Task SeedExplicitConversationAsync(string id, string? description = "A tense standoff.", string completenessStatus = "Incomplete")
    {
        using SqliteConnection conn = new($"Data Source={_dbPath}");
        await conn.OpenAsync(TestContext.CancellationToken);
        string now = DateTime.UtcNow.ToString("yyyy-MM-dd HH:mm:ss");
        await conn.ExecuteAsync(
            "INSERT INTO Quotinator_Conversation (Id, Description, CompletenessStatus, DateCreated) VALUES (@Id, @Description, @CompletenessStatus, @now)",
            new { Id = id, Description = description, CompletenessStatus = completenessStatus, now });
    }

    [TestMethod]
    public async Task DecideAsync_ConversationModify_ResolvesDescriptionDecision()
    {
        string id = "e5111111-1111-4111-8111-111111111176";
        await SeedExplicitConversationAsync(id, description: "A tense standoff.");

        IReadOnlyList<ImportActionEntity> actions = await PlanAndStageAsync([], Guid.NewGuid(), DuplicateResolutionPolicy.Review,
            conversations: [new SourceConversationDto { Id = id, Description = "A tense standoff in the saloon.", Lines = [] }]);
        ImportActionEntity action = actions.Single(a => a.EntityType == "Conversation");
        Assert.AreEqual(ImportActionStatus.Pending, action.Status.Parsed, "Review policy leaves the Modify pending");

        await _service.DecideAsync(action.Id, new ConflictDecisionRequest
        {
            ConversationDescription = new FieldDecision { Choice = FieldResolutionChoice.Replace },
        }, TestContext.CancellationToken);

        ImportActionEntity? found = await _actionReader.GetByIdAsync(action.Id);
        Assert.AreEqual(ImportActionStatus.Decided, found!.Status.Parsed);
        Assert.IsNotNull(found.MergedFields);
    }

    [TestMethod]
    public async Task ReverseBatchAsync_ConversationModify_RestoresDescriptionOnly()
    {
        string id = "e6111111-1111-4111-8111-111111111176";
        await SeedExplicitConversationAsync(id, description: "A tense standoff.");

        Guid batchId = Guid.NewGuid();
        await PlanAndStageAsync([], batchId, DuplicateResolutionPolicy.NewestWins,
            conversations: [new SourceConversationDto { Id = id, Description = "A completely different scene.", Lines = [] }]);
        await _service.ApplyBatchAsync(batchId.ToString("D").ToUpperInvariant(), cancellationToken: TestContext.CancellationToken);

        await _service.ReverseBatchAsync(batchId.ToString("D").ToUpperInvariant(), cancellationToken: TestContext.CancellationToken);

        using SqliteConnection conn = new($"Data Source={_dbPath}");
        conn.Open();
        string? description = await conn.ExecuteScalarAsync<string>("SELECT Description FROM Quotinator_Conversation WHERE Id = @id", new { id });
        Assert.AreEqual("A tense standoff.", description, "Reversal must restore the pre-Modify description");

        int lineCount = await conn.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM Quotinator_ConversationLine WHERE ConversationId = @id", new { id });
        Assert.AreEqual(0, lineCount, "Lines are never touched by a Modify reversal");
    }

    // ── #173 — Person decidability + explicit id ─────────────────────────────

    private async Task SeedExplicitPersonAsync(string id, string name = "Ada Lovelace", string? dateOfBirth = "1815-12-10", string? dateOfDeath = "1852-11-27", string completenessStatus = "Incomplete")
    {
        using SqliteConnection conn = new($"Data Source={_dbPath}");
        await conn.OpenAsync(TestContext.CancellationToken);
        string now = DateTime.UtcNow.ToString("yyyy-MM-dd HH:mm:ss");
        await conn.ExecuteAsync(
            "INSERT INTO Quotinator_Person (Id, Name, DateOfBirth, DateOfDeath, CompletenessStatus, DateCreated) VALUES (@Id, @Name, @DateOfBirth, @DateOfDeath, @CompletenessStatus, @now)",
            new { Id = id, Name = name, DateOfBirth = dateOfBirth, DateOfDeath = dateOfDeath, CompletenessStatus = completenessStatus, now });
    }

    /// <summary>
    /// Regression guard: a brand-new PersonEntity (Add, not Modify) must persist its <c>dateOfBirth</c>/
    /// <c>dateOfDeath</c> on insert. <c>EnsurePersonExistsAsync</c> previously only ever received
    /// <c>payload.Name</c> and <c>Sql.People.InsertIfNotExists</c> hardcoded both date columns to
    /// <c>NULL</c> in its <c>VALUES</c> clause — found live during a T2 smoke-test pass, unlike the
    /// Modify path (<see cref="ApplyBatchAsync_PersonModify_WritesDateOfBirthAndDateOfDeath"/>), which
    /// was already correct.
    /// </summary>
    [TestMethod]
    public async Task ApplyBatchAsync_PersonAdd_WritesDateOfBirthAndDateOfDeath()
    {
        string id = "e6111111-1111-4111-8111-111111111173";

        IReadOnlyList<ImportActionEntity> actions = await PlanAndStageAsync([], Guid.NewGuid(), DuplicateResolutionPolicy.NewestWins,
            people: [new PersonEntryDto { Id = id, Name = "Ada Lovelace", DateOfBirth = "1815-12-10", DateOfDeath = "1852-11-27" }]);
        ImportActionEntity action = actions.Single(a => a.EntityType == "Person");
        Assert.AreEqual(ImportActionKind.Add, action.ActionType.Parsed);

        ImportActionApplyBatchResult result =await _service.ApplyBatchAsync(action.BatchId, cancellationToken: TestContext.CancellationToken);
        Assert.AreEqual(ImportActionApplyBatchOutcome.Applied, result.Outcome);

        using SqliteConnection conn = new($"Data Source={_dbPath}");
        conn.Open();
        (string? dob, string? dod) = await conn.QuerySingleAsync<(string? DateOfBirth, string? DateOfDeath)>(
            "SELECT DateOfBirth, DateOfDeath FROM Quotinator_Person WHERE UPPER(Id) = UPPER(@id)", new { id });
        Assert.AreEqual("1815-12-10", dob);
        Assert.AreEqual("1852-11-27", dod);
    }

    [TestMethod]
    public async Task ApplyBatchAsync_PersonModify_WritesDateOfBirthAndDateOfDeath()
    {
        string id = "e7111111-1111-4111-8111-111111111173";
        await SeedExplicitPersonAsync(id, name: "Ada Lovelace", dateOfBirth: null, dateOfDeath: null);

        IReadOnlyList<ImportActionEntity> actions = await PlanAndStageAsync([], Guid.NewGuid(), DuplicateResolutionPolicy.NewestWins,
            people: [new PersonEntryDto { Id = id, Name = "Ada Lovelace", DateOfBirth = "1815-12-10", DateOfDeath = "1852-11-27" }]);
        ImportActionEntity action = actions.Single(a => a.EntityType == "Person");
        Assert.AreEqual(ImportActionStatus.Decided, action.Status.Parsed, "NewestWins resolves immediately");

        ImportActionApplyBatchResult result =await _service.ApplyBatchAsync(action.BatchId, cancellationToken: TestContext.CancellationToken);
        Assert.AreEqual(ImportActionApplyBatchOutcome.Applied, result.Outcome);

        using SqliteConnection conn = new($"Data Source={_dbPath}");
        conn.Open();
        (string? dob, string? dod) = await conn.QuerySingleAsync<(string DateOfBirth, string DateOfDeath)>(
            "SELECT DateOfBirth, DateOfDeath FROM Quotinator_Person WHERE Id = @id", new { id });
        Assert.AreEqual("1815-12-10", dob);
        Assert.AreEqual("1852-11-27", dod);
    }

    [TestMethod]
    public async Task DecideAsync_PersonModify_ResolvesFieldDecisions()
    {
        string id = "e8111111-1111-4111-8111-111111111173";
        await SeedExplicitPersonAsync(id, name: "Ada Lovelace");

        IReadOnlyList<ImportActionEntity> actions = await PlanAndStageAsync([], Guid.NewGuid(), DuplicateResolutionPolicy.Review,
            people: [new PersonEntryDto { Id = id, Name = "Augusta Ada King", DateOfBirth = "1815-12-10", DateOfDeath = "1852-11-27" }]);
        ImportActionEntity action = actions.Single(a => a.EntityType == "Person");
        Assert.AreEqual(ImportActionStatus.Pending, action.Status.Parsed, "Review policy leaves the Modify pending");

        await _service.DecideAsync(action.Id, new ConflictDecisionRequest
        {
            PersonName          = new FieldDecision { Choice = FieldResolutionChoice.Replace },
            PersonDateOfBirth   = new FieldDecision { Choice = FieldResolutionChoice.Replace },
            PersonDateOfDeath   = new FieldDecision { Choice = FieldResolutionChoice.Replace },
        }, TestContext.CancellationToken);

        ImportActionEntity? found = await _actionReader.GetByIdAsync(action.Id);
        Assert.AreEqual(ImportActionStatus.Decided, found!.Status.Parsed);
        Assert.IsNotNull(found.MergedFields);
    }

    [TestMethod]
    public async Task ReverseBatchAsync_PersonModify_RestoresExistingValue()
    {
        string id = "e9111111-1111-4111-8111-111111111173";
        await SeedExplicitPersonAsync(id, name: "Ada Lovelace", dateOfBirth: "1815-12-10", dateOfDeath: "1852-11-27");

        Guid batchId = Guid.NewGuid();
        await PlanAndStageAsync([], batchId, DuplicateResolutionPolicy.NewestWins,
            people: [new PersonEntryDto { Id = id, Name = "A Completely Different Name", DateOfBirth = "1900-01-01", DateOfDeath = "1980-01-01" }]);
        await _service.ApplyBatchAsync(batchId.ToString("D").ToUpperInvariant(), cancellationToken: TestContext.CancellationToken);

        await _service.ReverseBatchAsync(batchId.ToString("D").ToUpperInvariant(), cancellationToken: TestContext.CancellationToken);

        using SqliteConnection conn = new($"Data Source={_dbPath}");
        conn.Open();
        (string? name, string? dob, string? dod) = await conn.QuerySingleAsync<(string Name, string DateOfBirth, string DateOfDeath)>(
            "SELECT Name, DateOfBirth, DateOfDeath FROM Quotinator_Person WHERE Id = @id", new { id });
        Assert.AreEqual("Ada Lovelace", name, "Reversal must restore the pre-Modify name");
        Assert.AreEqual("1815-12-10", dob, "Reversal must restore the pre-Modify date of birth");
        Assert.AreEqual("1852-11-27", dod, "Reversal must restore the pre-Modify date of death");
    }

    /// <summary>
    /// Regression guard for #173's required <c>ClearStaleAddTargetsAsync</c> fix: a soft-deleted
    /// Person row at a lowercase, explicit file-authored id must actually be hard-deleted before a
    /// fresh Add re-applies at the same id — the old <c>_personRepository.HardDeleteAsync(Guid.Parse(...))</c>
    /// path force-uppercases via <c>GuidHandler</c> and silently matches zero rows against a
    /// lowercase-stored id, leaving <c>INSERT OR IGNORE</c> to no-op against the still-present stale row.
    /// </summary>
    [TestMethod]
    public async Task ClearStaleAddTargetsAsync_PersonExplicitLowercaseId_HardDeletesCorrectly()
    {
        string id = "ea111111-1111-4111-8111-111111111173"; // lowercase, explicit file-authored id

        Guid batch1 = Guid.NewGuid();
        await PlanAndStageAsync([], batch1, DuplicateResolutionPolicy.NewestWins,
            people: [new PersonEntryDto { Id = id, Name = "Original Name" }]);
        await _service.ApplyBatchAsync(batch1.ToString("D").ToUpperInvariant(), cancellationToken: TestContext.CancellationToken);
        await _service.ReverseBatchAsync(batch1.ToString("D").ToUpperInvariant(), cancellationToken: TestContext.CancellationToken); // soft-deletes the lowercase-id row

        Guid batch2 = Guid.NewGuid();
        await PlanAndStageAsync([], batch2, DuplicateResolutionPolicy.NewestWins,
            people: [new PersonEntryDto { Id = id, Name = "Fresh Name After Undo" }]);
        ImportActionApplyBatchResult result =await _service.ApplyBatchAsync(batch2.ToString("D").ToUpperInvariant(), cancellationToken: TestContext.CancellationToken);
        Assert.AreEqual(ImportActionApplyBatchOutcome.Applied, result.Outcome);

        using SqliteConnection conn = new($"Data Source={_dbPath}");
        conn.Open();
        // #209: the row is stored under its canonicalized (uppercase) id, not the lowercase id this
        // test declared — UPPER() makes the verification query tolerant of either. #209 also means the
        // stale row is now canonical-uppercase from its very first Add, so ClearStaleAddTargetsAsync's
        // Guid.Parse(...)-based HardDeleteAsync naturally matches it; this test still exercises that
        // exact code path end to end (Add -> reverse -> Add again), just on the now-guaranteed-canonical
        // input the original #173 regression could no longer reproduce a mismatch against.
        (string? name, int isDeleted) = await conn.QuerySingleAsync<(string Name, int IsDeleted)>(
            "SELECT Name, IsDeleted FROM Quotinator_Person WHERE UPPER(Id) = UPPER(@id)", new { id });
        Assert.AreEqual(0, isDeleted, "The stale soft-deleted row must be hard-deleted, letting the fresh Add actually insert");
        Assert.AreEqual("Fresh Name After Undo", name);
    }

    // ── #175 — Character explicit id, Modify/decidability ───────────────────

    private async Task<string> SeedExplicitCharacterAsync(string id, string sourceId, string name = "Gandalf", string sourceType = "Movie", string completenessStatus = "Incomplete")
    {
        using SqliteConnection conn = new($"Data Source={_dbPath}");
        await conn.OpenAsync(TestContext.CancellationToken);
        string now = DateTime.UtcNow.ToString("yyyy-MM-dd HH:mm:ss");
        await conn.ExecuteAsync(
            "INSERT INTO Quotinator_Character (Id, Name, SourceType, CompletenessStatus, DateCreated) VALUES (@Id, @Name, @SourceType, @CompletenessStatus, @now)",
            new { Id = id, Name = name, SourceType = sourceType, CompletenessStatus = completenessStatus, now });
        await conn.ExecuteAsync(
            "INSERT INTO Quotinator_CharacterSource (Id, CharacterId, SourceId, DateCreated) VALUES (@Id, @CharacterId, @SourceId, @now)",
            new { Id = Guid.NewGuid().ToString(), CharacterId = id, SourceId = sourceId, now });
        return id;
    }

    [TestMethod]
    public async Task DecideAsync_CharacterModify_ResolvesFieldDecisions()
    {
        string sourceId = "eb111111-1111-4111-8111-111111111175";
        string id = "ec111111-1111-4111-8111-111111111175";
        await SeedExplicitSourceAsync(sourceId, title: "Existing Film");
        await SeedExplicitCharacterAsync(id, sourceId, name: "Gandalf");

        IReadOnlyList<ImportActionEntity> actions = await PlanAndStageAsync([], Guid.NewGuid(), DuplicateResolutionPolicy.Review,
            characters: [new CharacterEntryDto { Id = id, Name = "Gandalf the Grey", SourceTitle = "Existing Film", SourceType = QuoteType.Movie }]);
        ImportActionEntity action = actions.Single(a => a.EntityType == "Character");
        Assert.AreEqual(ImportActionStatus.Pending, action.Status.Parsed, "Review policy leaves the Modify pending");

        await _service.DecideAsync(action.Id, new ConflictDecisionRequest
        {
            CharacterName = new FieldDecision { Choice = FieldResolutionChoice.Replace },
        }, TestContext.CancellationToken);

        ImportActionEntity? found = await _actionReader.GetByIdAsync(action.Id);
        Assert.AreEqual(ImportActionStatus.Decided, found!.Status.Parsed);
        Assert.IsNotNull(found.MergedFields);
    }

    [TestMethod]
    public async Task ReverseBatchAsync_CharacterModify_RestoresExistingValue()
    {
        string sourceId = "ed111111-1111-4111-8111-111111111175";
        string id = "ee111111-1111-4111-8111-111111111175";
        await SeedExplicitSourceAsync(sourceId, title: "Existing Film");
        await SeedExplicitCharacterAsync(id, sourceId, name: "Gandalf");

        Guid batchId = Guid.NewGuid();
        await PlanAndStageAsync([], batchId, DuplicateResolutionPolicy.NewestWins,
            characters: [new CharacterEntryDto { Id = id, Name = "A Completely Different Name", SourceTitle = "Existing Film", SourceType = QuoteType.Movie }]);
        await _service.ApplyBatchAsync(batchId.ToString("D").ToUpperInvariant(), cancellationToken: TestContext.CancellationToken);

        await _service.ReverseBatchAsync(batchId.ToString("D").ToUpperInvariant(), cancellationToken: TestContext.CancellationToken);

        using SqliteConnection conn = new($"Data Source={_dbPath}");
        conn.Open();
        string? name = await conn.ExecuteScalarAsync<string>("SELECT Name FROM Quotinator_Character WHERE Id = @id", new { id });
        Assert.AreEqual("Gandalf", name, "Reversal must restore the pre-Modify name");
    }

    /// <summary>
    /// Written against unmodified code first, per this issue's own plan doc steps 8/9 — a code trace
    /// found the underlying repository/query fixes from this session's #200–205/#176–178 work may
    /// have already made the prescribed raw-SQL switch unnecessary. This test's actual (not assumed)
    /// pass/fail result is the deciding evidence.
    /// </summary>
    [TestMethod]
    public async Task ClearStaleAddTargetsAsync_CharacterExplicitLowercaseId_HardDeletesCorrectly()
    {
        string sourceId = "ef111111-1111-4111-8111-111111111175";
        string id = "f0111111-1111-4111-8111-111111111175"; // lowercase, explicit file-authored id
        await SeedExplicitSourceAsync(sourceId, title: "Existing Film");

        Guid batch1 = Guid.NewGuid();
        await PlanAndStageAsync([], batch1, DuplicateResolutionPolicy.NewestWins,
            characters: [new CharacterEntryDto { Id = id, Name = "Original Name", SourceTitle = "Existing Film", SourceType = QuoteType.Movie }]);
        await _service.ApplyBatchAsync(batch1.ToString("D").ToUpperInvariant(), cancellationToken: TestContext.CancellationToken);
        await _service.ReverseBatchAsync(batch1.ToString("D").ToUpperInvariant(), cancellationToken: TestContext.CancellationToken); // soft-deletes the lowercase-id row

        Guid batch2 = Guid.NewGuid();
        await PlanAndStageAsync([], batch2, DuplicateResolutionPolicy.NewestWins,
            characters: [new CharacterEntryDto { Id = id, Name = "Fresh Name After Undo", SourceTitle = "Existing Film", SourceType = QuoteType.Movie }]);
        ImportActionApplyBatchResult result =await _service.ApplyBatchAsync(batch2.ToString("D").ToUpperInvariant(), cancellationToken: TestContext.CancellationToken);
        Assert.AreEqual(ImportActionApplyBatchOutcome.Applied, result.Outcome);

        using SqliteConnection conn = new($"Data Source={_dbPath}");
        conn.Open();
        (string? name, int isDeleted) = await conn.QuerySingleAsync<(string Name, int IsDeleted)>(
            "SELECT Name, IsDeleted FROM Quotinator_Character WHERE UPPER(Id) = UPPER(@id)", new { id });
        Assert.AreEqual(0, isDeleted, "The stale soft-deleted row must be hard-deleted, letting the fresh Add actually insert");
        Assert.AreEqual("Fresh Name After Undo", name);
    }

    /// <summary>Same re-verification purpose as the test above, for the reversal-of-Add path (step 8's own concern) rather than stale-Add cleanup (step 9's).</summary>
    [TestMethod]
    public async Task ReverseBatchAsync_CharacterAdd_ExplicitLowercaseId_SoftDeletesCorrectly()
    {
        string sourceId = "f1111111-1111-4111-8111-111111111175";
        string id = "f2111111-1111-4111-8111-111111111175"; // lowercase, explicit file-authored id
        await SeedExplicitSourceAsync(sourceId, title: "Existing Film");

        Guid batchId = Guid.NewGuid();
        await PlanAndStageAsync([], batchId, DuplicateResolutionPolicy.NewestWins,
            characters: [new CharacterEntryDto { Id = id, Name = "Gandalf", SourceTitle = "Existing Film", SourceType = QuoteType.Movie }]);
        await _service.ApplyBatchAsync(batchId.ToString("D").ToUpperInvariant(), cancellationToken: TestContext.CancellationToken);

        await _service.ReverseBatchAsync(batchId.ToString("D").ToUpperInvariant(), cancellationToken: TestContext.CancellationToken);

        using SqliteConnection conn = new($"Data Source={_dbPath}");
        conn.Open();
        int isDeleted = await conn.ExecuteScalarAsync<int>("SELECT IsDeleted FROM Quotinator_Character WHERE UPPER(Id) = UPPER(@id)", new { id });
        Assert.AreEqual(1, isDeleted, "The Add's reversal must actually soft-delete the row, not silently no-op against a lowercase explicit id");
    }

    // ── #163: Series/Universe explicit-id Modify/decidability — stage → decide → apply → verify-on-disk ──

    private async Task<string> SeedExplicitSeriesAsync(string id, string name = "The Hobbit", string? universeId = null, string completenessStatus = "Incomplete")
    {
        using SqliteConnection conn = new($"Data Source={_dbPath}");
        await conn.OpenAsync(TestContext.CancellationToken);
        string now = DateTime.UtcNow.ToString("yyyy-MM-dd HH:mm:ss");
        await conn.ExecuteAsync(
            "INSERT INTO Quotinator_Series (Id, Name, UniverseId, CompletenessStatus, DateCreated) VALUES (@Id, @Name, @UniverseId, @CompletenessStatus, @now)",
            new { Id = id, Name = name, UniverseId = universeId, CompletenessStatus = completenessStatus, now });
        return id;
    }

    private async Task<string> SeedExplicitUniverseAsync(string id, string name = "Middle Earth", string completenessStatus = "Incomplete")
    {
        using SqliteConnection conn = new($"Data Source={_dbPath}");
        await conn.OpenAsync(TestContext.CancellationToken);
        string now = DateTime.UtcNow.ToString("yyyy-MM-dd HH:mm:ss");
        await conn.ExecuteAsync(
            "INSERT INTO Quotinator_Universe (Id, Name, CompletenessStatus, DateCreated) VALUES (@Id, @Name, @CompletenessStatus, @now)",
            new { Id = id, Name = name, CompletenessStatus = completenessStatus, now });
        return id;
    }

    [TestMethod]
    public async Task DecideAsync_SeriesModify_ResolvesFieldDecisionsAndAppliesToDisk()
    {
        string id = "f3111111-1111-4111-8111-111111111175";
        await SeedExplicitSeriesAsync(id, name: "The Hobbit");

        IReadOnlyList<ImportActionEntity> actions = await PlanAndStageAsync([], Guid.NewGuid(), DuplicateResolutionPolicy.Review,
            series: [new SeriesEntryDto { Id = id, Name = "The Hobbit Trilogy" }]);
        ImportActionEntity action = actions.Single(a => a.EntityType == "Series");
        Assert.AreEqual(ImportActionStatus.Pending, action.Status.Parsed, "Review policy leaves the Modify pending");

        await _service.DecideAsync(action.Id, new ConflictDecisionRequest
        {
            SeriesName = new FieldDecision { Choice = FieldResolutionChoice.Replace },
        }, TestContext.CancellationToken);
        ImportActionApplyBatchResult stillPending =await _service.ApplyBatchAsync(action.BatchId, cancellationToken: TestContext.CancellationToken);
        Assert.AreEqual(ImportActionApplyBatchOutcome.Applied, stillPending.Outcome,"The batch must apply cleanly once its only action is decided");

        using SqliteConnection conn = new($"Data Source={_dbPath}");
        conn.Open();
        string? name = await conn.ExecuteScalarAsync<string>("SELECT Name FROM Quotinator_Series WHERE Id = @id", new { id });
        Assert.AreEqual("The Hobbit Trilogy", name, "The decided name must actually be written to the Series row");
    }

    [TestMethod]
    public async Task DecideAsync_UniverseModify_ResolvesFieldDecisionsAndAppliesToDisk()
    {
        string id = "f4111111-1111-4111-8111-111111111175";
        await SeedExplicitUniverseAsync(id, name: "Middle Earth");

        IReadOnlyList<ImportActionEntity> actions = await PlanAndStageAsync([], Guid.NewGuid(), DuplicateResolutionPolicy.Review,
            universe: [new UniverseEntryDto { Id = id, Name = "Middle-earth" }]);
        ImportActionEntity action = actions.Single(a => a.EntityType == "Universe");
        Assert.AreEqual(ImportActionStatus.Pending, action.Status.Parsed, "Review policy leaves the Modify pending");

        await _service.DecideAsync(action.Id, new ConflictDecisionRequest
        {
            UniverseName = new FieldDecision { Choice = FieldResolutionChoice.Replace },
        }, TestContext.CancellationToken);
        ImportActionApplyBatchResult stillPending =await _service.ApplyBatchAsync(action.BatchId, cancellationToken: TestContext.CancellationToken);
        Assert.AreEqual(ImportActionApplyBatchOutcome.Applied, stillPending.Outcome,"The batch must apply cleanly once its only action is decided");

        using SqliteConnection conn = new($"Data Source={_dbPath}");
        conn.Open();
        string? name = await conn.ExecuteScalarAsync<string>("SELECT Name FROM Quotinator_Universe WHERE Id = @id", new { id });
        Assert.AreEqual("Middle-earth", name, "The decided name must actually be written to the Universe row");
    }

    [TestMethod]
    public async Task ReverseBatchAsync_SeriesModify_RestoresExistingValue()
    {
        string id = "f5111111-1111-4111-8111-111111111175";
        await SeedExplicitSeriesAsync(id, name: "The Hobbit");

        Guid batchId = Guid.NewGuid();
        await PlanAndStageAsync([], batchId, DuplicateResolutionPolicy.NewestWins,
            series: [new SeriesEntryDto { Id = id, Name = "A Completely Different Name" }]);
        await _service.ApplyBatchAsync(batchId.ToString("D").ToUpperInvariant(), cancellationToken: TestContext.CancellationToken);

        await _service.ReverseBatchAsync(batchId.ToString("D").ToUpperInvariant(), cancellationToken: TestContext.CancellationToken);

        using SqliteConnection conn = new($"Data Source={_dbPath}");
        conn.Open();
        string? name = await conn.ExecuteScalarAsync<string>("SELECT Name FROM Quotinator_Series WHERE Id = @id", new { id });
        Assert.AreEqual("The Hobbit", name, "Reversal must restore the pre-Modify name");
    }

    [TestMethod]
    public async Task ReverseBatchAsync_UniverseModify_RestoresExistingValue()
    {
        string id = "f6111111-1111-4111-8111-111111111175";
        await SeedExplicitUniverseAsync(id, name: "Middle Earth");

        Guid batchId = Guid.NewGuid();
        await PlanAndStageAsync([], batchId, DuplicateResolutionPolicy.NewestWins,
            universe: [new UniverseEntryDto { Id = id, Name = "A Completely Different Name" }]);
        await _service.ApplyBatchAsync(batchId.ToString("D").ToUpperInvariant(), cancellationToken: TestContext.CancellationToken);

        await _service.ReverseBatchAsync(batchId.ToString("D").ToUpperInvariant(), cancellationToken: TestContext.CancellationToken);

        using SqliteConnection conn = new($"Data Source={_dbPath}");
        conn.Open();
        string? name = await conn.ExecuteScalarAsync<string>("SELECT Name FROM Quotinator_Universe WHERE Id = @id", new { id });
        Assert.AreEqual("Middle Earth", name, "Reversal must restore the pre-Modify name");
    }

    /// <summary>
    /// Found in passing during #163's Series/Universe implementation, not part of #163's own scope:
    /// ApplyResolvedActionAsync's defensive EnsureUniverseExistsAsync call (guarding against a Series
    /// action applying before its own linked Universe action within the same batch) used to pass the
    /// Series' own Name as the Universe's name — if the Universe genuinely didn't exist yet, the
    /// defensive insert would create it with the wrong name. Staged directly (bypassing the planner)
    /// to force the out-of-order scenario deterministically: a Series Add referencing a Universe id
    /// that was never itself staged or applied in this batch.
    /// </summary>
    [TestMethod]
    public async Task ApplyBatchAsync_SeriesAddReferencesUnappliedUniverse_EnsuresUniverseWithCorrectName()
    {
        Guid batchId    = Guid.NewGuid();
        string seriesId   = "a3111111-1111-4111-8111-111111111163";
        string universeId = "a4111111-1111-4111-8111-111111111163"; // never staged/applied in this batch — simulates the out-of-order case

        using (SqliteConnection setupConn = new($"Data Source={_dbPath}"))
        {
            await setupConn.OpenAsync(TestContext.CancellationToken);
            string setupNow = DateTime.UtcNow.ToString("yyyy-MM-dd HH:mm:ss");
            await setupConn.ExecuteAsync(
                "INSERT INTO Import_Batch (Id, Name, Type, ImportedAt, DateCreated) VALUES (@Id, 'test', 'Import', @now, @now)",
                new { Id = batchId, now = setupNow });
        }

        SeriesActionPayloadDto payload = new("The Lord of the Rings", universeId, "Middle Earth");
        await _actionWriter.WriteAsync(new ImportActionEntity
        {
            BatchId       = batchId.ToCanonicalId(),
            ActionType    = new SafeValue<ImportActionKind?>(ImportActionKind.Add.ToString(), ImportActionKind.Add),
            EntityType    = ImportActionEntityTypes.Series,
            EntityId      = seriesId,
            IncomingValue = JsonSerializer.Serialize(payload),
            Status        = new SafeValue<ImportActionStatus?>(ImportActionStatus.Decided.ToString(), ImportActionStatus.Decided),
            DetectedAt    = DateTime.UtcNow,
        });

        await _service.ApplyBatchAsync(batchId.ToString("D").ToUpperInvariant(), cancellationToken: TestContext.CancellationToken);

        using SqliteConnection conn = new($"Data Source={_dbPath}");
        conn.Open();
        string? universeName = await conn.ExecuteScalarAsync<string>(
            "SELECT Name FROM Quotinator_Universe WHERE UPPER(Id) = UPPER(@id)", new { id = universeId });
        Assert.AreEqual("Middle Earth", universeName,
            "The defensively-created Universe row must use the Universe's own name, not the Series' name");
    }

    /// <summary>
    /// Same bug as <see cref="ApplyBatchAsync_SeriesAddReferencesUnappliedUniverse_EnsuresUniverseWithCorrectName"/>,
    /// but exercises the real <c>ImportActionPlanner.PlanSeriesAsync</c> construction path instead of a
    /// hand-built <see cref="SeriesActionPayloadDto"/> — proving the planner itself now populates
    /// <c>UniverseName</c> on the incoming-side payload it stages, not just that the applier reads it
    /// correctly when it happens to be present. Only the Series action is staged, simulating its own
    /// Universe action never having applied within this batch.
    /// </summary>
    [TestMethod]
    public async Task ApplyBatchAsync_SeriesAddViaPlanner_ReferencesUnappliedUniverse_EnsuresUniverseWithCorrectName()
    {
        Guid batchId = Guid.NewGuid();

        using SqliteConnection conn = new($"Data Source={_dbPath}");
        await conn.OpenAsync(TestContext.CancellationToken);
        string setupNow = DateTime.UtcNow.ToString("yyyy-MM-dd HH:mm:ss");
        await conn.ExecuteAsync(
            "INSERT INTO Import_Batch (Id, Name, Type, ImportedAt, DateCreated) VALUES (@Id, 'test', 'Import', @now, @now)",
            new { Id = batchId, now = setupNow });

        IReadOnlyList<ImportActionEntity> actions = await ImportActionPlanner.PlanAsync(
            conn, [], batchId, DuplicateResolutionPolicy.NewestWins,
            series: [new SeriesEntryDto { Name = "The Lord of the Rings", UniverseName = "Middle Earth" }],
            universe: [new UniverseEntryDto { Name = "Middle Earth" }]);

        ImportActionEntity seriesAction = actions.Single(a => a.EntityType == ImportActionEntityTypes.Series);
        string? stagedUniverseId = ((SeriesActionPayloadDto)JsonSerializer.Deserialize(seriesAction.IncomingValue!, typeof(SeriesActionPayloadDto))!).UniverseId;

        // Deliberately skip staging the Universe action — simulates it never having applied in this batch.
        await _actionWriter.WriteAsync(seriesAction);

        await _service.ApplyBatchAsync(batchId.ToString("D").ToUpperInvariant(), cancellationToken: TestContext.CancellationToken);

        string? universeName = await conn.ExecuteScalarAsync<string>(
            "SELECT Name FROM Quotinator_Universe WHERE UPPER(Id) = UPPER(@id)", new { id = stagedUniverseId });
        Assert.AreEqual("Middle Earth", universeName,
            "The planner-staged payload must carry the Universe's own name so the defensive insert never uses the Series' name");
    }

    // ── #163: ExportBatchAsync ───────────────────────────────────────────────

    private async Task<ImportActionEntity> StageActionAsync(Guid batchId, string entityType, ImportActionKind kind, ImportActionStatus status,
        string incomingValue, string? existingValue = null, string? mergedFields = null, string? originalDecision = null,
        CompletenessStatus? markCompletenessAs = null)
    {
        ImportActionEntity action = new()
        {
            BatchId            = batchId.ToCanonicalId(),
            ActionType         = new SafeValue<ImportActionKind?>(kind.ToString(), kind),
            EntityType         = entityType,
            EntityId           = Guid.NewGuid().ToString(),
            ExistingValue      = existingValue,
            IncomingValue      = incomingValue,
            MergedFields       = mergedFields,
            OriginalDecision   = originalDecision,
            Status             = new SafeValue<ImportActionStatus?>(status.ToString(), status),
            MarkCompletenessAs = markCompletenessAs is { } mc
                ? new SafeValue<CompletenessStatus?>(mc.ToString(), mc)
                : SafeValue<CompletenessStatus?>.Empty,
            DetectedAt         = DateTime.UtcNow,
        };
        await _actionWriter.WriteAsync(action);
        return action;
    }

    [TestMethod]
    public async Task ExportBatchAsync_PendingDecidedAndBlockedModifyActions_AllIncluded()
    {
        Guid batchId = Guid.NewGuid();
        string incoming = JsonSerializer.Serialize(new PersonActionPayloadDto("New Name"));
        string existing = JsonSerializer.Serialize(new PersonActionPayloadDto("Old Name"));

        await StageActionAsync(batchId, ImportActionEntityTypes.Person, ImportActionKind.Modify, ImportActionStatus.Pending, incoming, existing);
        await StageActionAsync(batchId, ImportActionEntityTypes.Person, ImportActionKind.Modify, ImportActionStatus.Decided, incoming, existing);
        await StageActionAsync(batchId, ImportActionEntityTypes.Person, ImportActionKind.Modify, ImportActionStatus.Blocked, incoming, existing);

        IReadOnlyList<ImportActionFieldRowResponse> rows = await _service.ExportBatchAsync(batchId.ToCanonicalId(), TestContext.CancellationToken);

        int distinctActionIds = rows.Select(r => r.ActionId).Distinct().Count();
        Assert.AreEqual(3, distinctActionIds, "Pending, Decided, and Blocked Modify actions must all be exported");
    }

    [TestMethod]
    public async Task ExportBatchAsync_AddAction_Excluded()
    {
        Guid batchId = Guid.NewGuid();
        await StageActionAsync(batchId, ImportActionEntityTypes.Person, ImportActionKind.Add, ImportActionStatus.Decided,
            JsonSerializer.Serialize(new PersonActionPayloadDto("Brand New")));

        IReadOnlyList<ImportActionFieldRowResponse> rows = await _service.ExportBatchAsync(batchId.ToCanonicalId(), TestContext.CancellationToken);

        Assert.IsEmpty(rows, "Add actions have nothing to decide and must not appear in the export");
    }

    [TestMethod]
    public async Task ExportBatchAsync_AppliedAndDiscardedActions_Excluded()
    {
        Guid batchId = Guid.NewGuid();
        string incoming = JsonSerializer.Serialize(new PersonActionPayloadDto("New Name"));
        await StageActionAsync(batchId, ImportActionEntityTypes.Person, ImportActionKind.Modify, ImportActionStatus.Applied, incoming);
        await StageActionAsync(batchId, ImportActionEntityTypes.Person, ImportActionKind.Modify, ImportActionStatus.Discarded, incoming);

        IReadOnlyList<ImportActionFieldRowResponse> rows = await _service.ExportBatchAsync(batchId.ToCanonicalId(), TestContext.CancellationToken);

        Assert.IsEmpty(rows, "Already-applied or discarded actions are no longer decidable and must not appear in the export");
    }

    [TestMethod]
    public async Task ExportBatchAsync_PersonModify_EmitsOneRowPerDecidableFieldWithExistingAndIncomingValues()
    {
        Guid batchId = Guid.NewGuid();
        string incoming = JsonSerializer.Serialize(new PersonActionPayloadDto("New Name", "1990-01-01", null));
        string existing = JsonSerializer.Serialize(new PersonActionPayloadDto("Old Name", "1980-01-01", null));
        await StageActionAsync(batchId, ImportActionEntityTypes.Person, ImportActionKind.Modify, ImportActionStatus.Pending, incoming, existing);

        IReadOnlyList<ImportActionFieldRowResponse> rows = await _service.ExportBatchAsync(batchId.ToCanonicalId(), TestContext.CancellationToken);

        Assert.HasCount(3, rows, "Person has 3 decidable fields: name, dateOfBirth, dateOfDeath");
        ImportActionFieldRowResponse nameRow = rows.Single(r => r.Field == "name");
        Assert.AreEqual("Old Name", nameRow.ExistingValue);
        Assert.AreEqual("New Name", nameRow.IncomingValue);
        Assert.IsNull(nameRow.Decision, "A Pending action has no recorded decision yet");
    }

    [TestMethod]
    public async Task ExportBatchAsync_DecidedActionWithOriginalDecision_ReflectsActualStoredChoiceNotInferred()
    {
        Guid batchId = Guid.NewGuid();
        string incoming = JsonSerializer.Serialize(new PersonActionPayloadDto("New Name", "1990-01-01", null));
        string existing = JsonSerializer.Serialize(new PersonActionPayloadDto("Old Name", "1980-01-01", null));
        // The resolved value for "name" happens to equal the incoming value, but the caller's actual
        // choice was Custom, not Replace — proves the export reads the real recorded choice rather than
        // inferring Replace-vs-Keep by comparing MergedFields against ExistingValue/IncomingValue.
        string originalDecision = JsonSerializer.Serialize(new Dictionary<string, FieldMergeDecision>
        {
            ["name"] = new FieldMergeDecision(FieldResolutionChoice.Custom, "New Name"),
            ["dateOfBirth"] = new FieldMergeDecision(FieldResolutionChoice.Keep, null),
        });
        string merged = JsonSerializer.Serialize(new PersonActionPayloadDto("New Name", "1980-01-01", null));
        await StageActionAsync(batchId, ImportActionEntityTypes.Person, ImportActionKind.Modify, ImportActionStatus.Decided,
            incoming, existing, merged, originalDecision);

        IReadOnlyList<ImportActionFieldRowResponse> rows = await _service.ExportBatchAsync(batchId.ToCanonicalId(), TestContext.CancellationToken);

        ImportActionFieldRowResponse nameRow = rows.Single(r => r.Field == "name");
        Assert.AreEqual(FieldResolutionChoice.Custom, nameRow.Decision);
        Assert.AreEqual("New Name", nameRow.CustomValue);

        ImportActionFieldRowResponse dobRow = rows.Single(r => r.Field == "dateOfBirth");
        Assert.AreEqual(FieldResolutionChoice.Keep, dobRow.Decision);
        Assert.IsNull(dobRow.CustomValue, "CustomValue is only meaningful for a Custom choice");

        ImportActionFieldRowResponse dodRow = rows.Single(r => r.Field == "dateOfDeath");
        Assert.IsNull(dodRow.Decision, "A field with no entry in OriginalDecision has no recorded choice");
    }

    [TestMethod]
    public async Task ExportBatchAsync_QuoteGenresCustomChoice_RoundTripsThroughSemicolonEncoding()
    {
        Guid batchId = Guid.NewGuid();
        QuoteActionPayloadDto incomingPayload = new() { Fields = new QuoteConflictFieldsDto { QuoteText = "q", OriginalLanguage = "en", Source = "s", Genres = ["drama"] }, SourceId = "s0000001-0000-4000-8000-000000000001" };
        QuoteActionPayloadDto existingPayload = new() { Fields = new QuoteConflictFieldsDto { QuoteText = "q", OriginalLanguage = "en", Source = "s", Genres = ["comedy"] }, SourceId = "s0000001-0000-4000-8000-000000000001" };
        string originalDecision = JsonSerializer.Serialize(new Dictionary<string, FieldMergeDecision>
        {
            ["genres"] = new FieldMergeDecision(FieldResolutionChoice.Custom, new List<string> { "drama", "comedy", "sci-fi" }),
        });
        await StageActionAsync(batchId, ImportActionEntityTypes.Quote, ImportActionKind.Modify, ImportActionStatus.Decided,
            JsonSerializer.Serialize(incomingPayload), JsonSerializer.Serialize(existingPayload),
            originalDecision: originalDecision);

        IReadOnlyList<ImportActionFieldRowResponse> rows = await _service.ExportBatchAsync(batchId.ToCanonicalId(), TestContext.CancellationToken);

        ImportActionFieldRowResponse genresRow = rows.Single(r => r.Field == "genres");
        Assert.AreEqual("comedy", genresRow.ExistingValue);
        Assert.AreEqual("drama", genresRow.IncomingValue);
        Assert.AreEqual(FieldResolutionChoice.Custom, genresRow.Decision);
        Assert.AreEqual("drama;comedy;sci-fi", genresRow.CustomValue);
    }

    [TestMethod]
    public async Task ExportBatchAsync_ConversationModify_EmitsOnlyDescriptionField()
    {
        Guid batchId = Guid.NewGuid();
        string incoming = JsonSerializer.Serialize(new ConversationActionPayloadDto("New description", []));
        string existing = JsonSerializer.Serialize(new ConversationActionPayloadDto("Old description", []));
        await StageActionAsync(batchId, ImportActionEntityTypes.Conversation, ImportActionKind.Modify, ImportActionStatus.Pending, incoming, existing);

        IReadOnlyList<ImportActionFieldRowResponse> rows = await _service.ExportBatchAsync(batchId.ToCanonicalId(), TestContext.CancellationToken);

        Assert.HasCount(1, rows, "Conversation has exactly one decidable field: description");
        Assert.AreEqual("description", rows[0].Field);
        Assert.AreEqual("Old description", rows[0].ExistingValue);
        Assert.AreEqual("New description", rows[0].IncomingValue);
    }

    [TestMethod]
    public async Task ExportBatchAsync_MarkCompletenessAsSetOnAction_PopulatedOnEveryRowInTheGroup()
    {
        Guid batchId = Guid.NewGuid();
        string incoming = JsonSerializer.Serialize(new PersonActionPayloadDto("New Name"));
        await StageActionAsync(batchId, ImportActionEntityTypes.Person, ImportActionKind.Modify, ImportActionStatus.Blocked,
            incoming, markCompletenessAs: CompletenessStatus.Complete);

        IReadOnlyList<ImportActionFieldRowResponse> rows = await _service.ExportBatchAsync(batchId.ToCanonicalId(), TestContext.CancellationToken);

        Assert.IsNotEmpty(rows);
        Assert.IsTrue(rows.All(r => r.MarkCompletenessAs == CompletenessStatus.Complete),
            "MarkCompletenessAs is one value per ActionId group, repeated on every row of that group");
    }

    // ── #163: BulkDecideAsync ────────────────────────────────────────────────

    private static ImportActionFieldRowDto Field(Guid actionId, string entityId, string entityType, string field,
        FieldResolutionChoice? decision = null, string? customValue = null, CompletenessStatus? markCompletenessAs = null) =>
        new()
        {
            ActionId           = actionId,
            EntityId           = entityId,
            EntityType         = entityType,
            Field              = field,
            Decision           = decision,
            CustomValue        = customValue,
            MarkCompletenessAs = markCompletenessAs,
        };

    [TestMethod]
    public async Task BulkDecideAsync_ValidRows_DecidesTheAction()
    {
        Guid batchId = Guid.NewGuid();
        string existing = JsonSerializer.Serialize(new PersonActionPayloadDto("Old Name"));
        string incoming = JsonSerializer.Serialize(new PersonActionPayloadDto("New Name"));
        ImportActionEntity action = await StageActionAsync(batchId, ImportActionEntityTypes.Person, ImportActionKind.Modify, ImportActionStatus.Pending, incoming, existing);

        ImportActionFieldRowDto[] rows = [Field(action.Id, action.EntityId, ImportActionEntityTypes.Person, "name", FieldResolutionChoice.Replace)];
        BulkDecideResponse response = await _service.BulkDecideAsync(batchId.ToCanonicalId(), rows, TestContext.CancellationToken);

        Assert.AreEqual(1, response.RowsProcessed);
        Assert.AreEqual(1, response.ActionsDecided);
        Assert.IsEmpty(response.Errors);

        ImportActionEntity? reread = await _actionReader.GetByIdAsync(action.Id);
        Assert.AreEqual(ImportActionStatus.Decided, reread!.Status.Parsed);
    }

    [TestMethod]
    public async Task BulkDecideAsync_ActionIdNotInBatch_ReportedAsErrorWithoutAbortingOtherRows()
    {
        Guid batchId = Guid.NewGuid();
        string existing = JsonSerializer.Serialize(new PersonActionPayloadDto("Old Name"));
        string incoming = JsonSerializer.Serialize(new PersonActionPayloadDto("New Name"));
        ImportActionEntity action = await StageActionAsync(batchId, ImportActionEntityTypes.Person, ImportActionKind.Modify, ImportActionStatus.Pending, incoming, existing);

        Guid unknownActionId = Guid.NewGuid();
        ImportActionFieldRowDto[] rows =
        [
            Field(unknownActionId, "e0000001-0000-4000-8000-000000000001", ImportActionEntityTypes.Person, "name", FieldResolutionChoice.Replace),
            Field(action.Id, action.EntityId, ImportActionEntityTypes.Person, "name", FieldResolutionChoice.Replace),
        ];
        BulkDecideResponse response = await _service.BulkDecideAsync(batchId.ToCanonicalId(), rows, TestContext.CancellationToken);

        Assert.AreEqual(2, response.RowsProcessed);
        Assert.AreEqual(1, response.ActionsDecided, "The valid action must still be decided despite the other group failing");
        Assert.HasCount(1, response.Errors);
        Assert.AreEqual(unknownActionId, response.Errors[0].ActionId);
    }

    [TestMethod]
    public async Task BulkDecideAsync_EntityTypeMismatch_ReportedAsError()
    {
        Guid batchId = Guid.NewGuid();
        string existing = JsonSerializer.Serialize(new PersonActionPayloadDto("Old Name"));
        string incoming = JsonSerializer.Serialize(new PersonActionPayloadDto("New Name"));
        ImportActionEntity action = await StageActionAsync(batchId, ImportActionEntityTypes.Person, ImportActionKind.Modify, ImportActionStatus.Pending, incoming, existing);

        ImportActionFieldRowDto[] rows = [Field(action.Id, action.EntityId, ImportActionEntityTypes.Character, "name", FieldResolutionChoice.Replace)];
        BulkDecideResponse response = await _service.BulkDecideAsync(batchId.ToCanonicalId(), rows, TestContext.CancellationToken);

        Assert.AreEqual(0, response.ActionsDecided);
        Assert.HasCount(1, response.Errors);
        Assert.AreEqual(action.Id, response.Errors[0].ActionId);
    }

    [TestMethod]
    public async Task BulkDecideAsync_UnknownFieldForEntityType_ReportedAsError()
    {
        Guid batchId = Guid.NewGuid();
        string existing = JsonSerializer.Serialize(new PersonActionPayloadDto("Old Name"));
        string incoming = JsonSerializer.Serialize(new PersonActionPayloadDto("New Name"));
        ImportActionEntity action = await StageActionAsync(batchId, ImportActionEntityTypes.Person, ImportActionKind.Modify, ImportActionStatus.Pending, incoming, existing);

        ImportActionFieldRowDto[] rows = [Field(action.Id, action.EntityId, ImportActionEntityTypes.Person, "quoteText", FieldResolutionChoice.Replace)];
        BulkDecideResponse response = await _service.BulkDecideAsync(batchId.ToCanonicalId(), rows, TestContext.CancellationToken);

        Assert.AreEqual(0, response.ActionsDecided);
        Assert.HasCount(1, response.Errors);
    }

    [TestMethod]
    public async Task BulkDecideAsync_BlockedAction_DecidesJustLikePending()
    {
        Guid batchId = Guid.NewGuid();
        string existing = JsonSerializer.Serialize(new PersonActionPayloadDto("Old Name"));
        string incoming = JsonSerializer.Serialize(new PersonActionPayloadDto("New Name"));
        ImportActionEntity action = await StageActionAsync(batchId, ImportActionEntityTypes.Person, ImportActionKind.Modify, ImportActionStatus.Blocked, incoming, existing);

        ImportActionFieldRowDto[] rows = [Field(action.Id, action.EntityId, ImportActionEntityTypes.Person, "name", FieldResolutionChoice.Replace, markCompletenessAs: CompletenessStatus.Complete)];
        BulkDecideResponse response = await _service.BulkDecideAsync(batchId.ToCanonicalId(), rows, TestContext.CancellationToken);

        Assert.AreEqual(1, response.ActionsDecided);
        Assert.IsEmpty(response.Errors);
    }

    [TestMethod]
    public async Task BulkDecideAsync_MultipleFieldsForSameAction_AppliesAllAsOneDecision()
    {
        Guid batchId = Guid.NewGuid();
        string existing = JsonSerializer.Serialize(new PersonActionPayloadDto("Old Name", "1980-01-01", null));
        string incoming = JsonSerializer.Serialize(new PersonActionPayloadDto("New Name", "1990-01-01", null));
        ImportActionEntity action = await StageActionAsync(batchId, ImportActionEntityTypes.Person, ImportActionKind.Modify, ImportActionStatus.Pending, incoming, existing);

        ImportActionFieldRowDto[] rows =
        [
            Field(action.Id, action.EntityId, ImportActionEntityTypes.Person, "name", FieldResolutionChoice.Replace),
            Field(action.Id, action.EntityId, ImportActionEntityTypes.Person, "dateOfBirth", FieldResolutionChoice.Keep),
        ];
        BulkDecideResponse response = await _service.BulkDecideAsync(batchId.ToCanonicalId(), rows, TestContext.CancellationToken);

        Assert.AreEqual(1, response.ActionsDecided);
        Assert.IsEmpty(response.Errors);
    }

    /// <summary>
    /// #163 spec requirement 7: GET .../export's output round-trips through POST .../bulk-decide
    /// unmodified with zero errors — the baseline correctness check before any real edits are made.
    /// Decides a Pending action for real, exports it (so Decision/CustomValue come from the genuinely
    /// stored OriginalDecision, not a hand-built row), then feeds those exact rows straight back into
    /// BulkDecideAsync and confirms they apply cleanly.
    /// </summary>
    [TestMethod]
    public async Task ExportThenBulkDecide_UnmodifiedExportedRows_RoundTripsWithZeroErrors()
    {
        Guid batchId = Guid.NewGuid();
        string existing = JsonSerializer.Serialize(new PersonActionPayloadDto("Old Name", "1980-01-01", null));
        string incoming = JsonSerializer.Serialize(new PersonActionPayloadDto("New Name", "1990-01-01", null));
        ImportActionEntity action = await StageActionAsync(batchId, ImportActionEntityTypes.Person, ImportActionKind.Modify, ImportActionStatus.Pending, incoming, existing);

        await _service.DecideAsync(action.Id, new ConflictDecisionRequest
        {
            PersonName        = new FieldDecision { Choice = FieldResolutionChoice.Replace },
            PersonDateOfBirth = new FieldDecision { Choice = FieldResolutionChoice.Keep },
        }, TestContext.CancellationToken);

        IReadOnlyList<ImportActionFieldRowResponse> exportedRows = await _service.ExportBatchAsync(batchId.ToCanonicalId(), TestContext.CancellationToken);
        Assert.HasCount(3, exportedRows, "Person has 3 decidable fields: name, dateOfBirth, dateOfDeath");
        Assert.AreEqual(FieldResolutionChoice.Replace, exportedRows.Single(r => r.Field == "name").Decision,
            "Export must reflect the actual recorded decision, not an inference");
        Assert.AreEqual(FieldResolutionChoice.Keep, exportedRows.Single(r => r.Field == "dateOfBirth").Decision);
        Assert.IsNull(exportedRows.Single(r => r.Field == "dateOfDeath").Decision,
            "dateOfDeath was never actually decided (both sides null, auto-resolved) — no entry in OriginalDecision");

        List<ImportActionFieldRowDto> dtoRows = [.. exportedRows.Select(r => new ImportActionFieldRowDto
        {
            ActionId           = r.ActionId,
            EntityId           = r.EntityId,
            EntityType         = r.EntityType,
            Field              = r.Field,
            ExistingValue      = r.ExistingValue,
            IncomingValue      = r.IncomingValue,
            Decision           = r.Decision,
            CustomValue        = r.CustomValue,
            MarkCompletenessAs = r.MarkCompletenessAs,
        })];
        BulkDecideResponse response = await _service.BulkDecideAsync(batchId.ToCanonicalId(), dtoRows, TestContext.CancellationToken);

        Assert.IsEmpty(response.Errors, "The unmodified export must round-trip through bulk-decide with zero errors");
        Assert.AreEqual(1, response.ActionsDecided);
    }

    /// <summary>
    /// Same baseline correctness check as <see cref="ExportThenBulkDecide_UnmodifiedExportedRows_RoundTripsWithZeroErrors"/>,
    /// but through the exact JSON wire serialization <c>GET /import/actions/export</c> and
    /// <c>POST /import/actions/bulk-decide</c> actually use (<see cref="JsonSerializer"/> over
    /// <see cref="ImportActionFieldRowResponse"/>/<see cref="ImportActionFieldRowDto"/>), not the
    /// in-memory C# objects directly — also proves the wire shape is compatible across the
    /// export/Dto split (issue #271).
    /// </summary>
    [TestMethod]
    public async Task ExportThenBulkDecide_ViaJsonWireFormat_RoundTripsWithZeroErrors()
    {
        Guid batchId = Guid.NewGuid();
        string existing = JsonSerializer.Serialize(new PersonActionPayloadDto("Old Name"));
        string incoming = JsonSerializer.Serialize(new PersonActionPayloadDto("New Name"));
        ImportActionEntity action = await StageActionAsync(batchId, ImportActionEntityTypes.Person, ImportActionKind.Modify, ImportActionStatus.Pending, incoming, existing);

        await _service.DecideAsync(action.Id, new ConflictDecisionRequest
        {
            PersonName = new FieldDecision { Choice = FieldResolutionChoice.Replace },
        }, TestContext.CancellationToken);

        IReadOnlyList<ImportActionFieldRowResponse> exportedRows = await _service.ExportBatchAsync(batchId.ToCanonicalId(), TestContext.CancellationToken);
        string json          = JsonSerializer.Serialize(exportedRows);
        List<ImportActionFieldRowDto> deserialized  = JsonSerializer.Deserialize<List<ImportActionFieldRowDto>>(json)!;

        BulkDecideResponse response = await _service.BulkDecideAsync(batchId.ToCanonicalId(), deserialized, TestContext.CancellationToken);

        Assert.IsEmpty(response.Errors, "The JSON-serialized export must round-trip through bulk-decide with zero errors");
        Assert.AreEqual(1, response.ActionsDecided);
    }

    /// <summary>
    /// Same baseline correctness check, through the exact CSV wire format
    /// <c>GET /import/actions/export?format=csv</c> and <c>POST /import/actions/bulk-decide?format=csv</c>
    /// actually use (<see cref="ImportActionFieldRowMapper.ToCsvRow"/>/<see cref="CsvLineWriter"/> writing,
    /// <see cref="CsvLineParser"/>/<see cref="ImportActionFieldRowMapper.FromCsvRow"/> reading).
    /// </summary>
    [TestMethod]
    public async Task ExportThenBulkDecide_ViaCsvWireFormat_RoundTripsWithZeroErrors()
    {
        Guid batchId = Guid.NewGuid();
        QuoteActionPayloadDto existingPayload = new() { Fields = new QuoteConflictFieldsDto { QuoteText = "q", OriginalLanguage = "en", Source = "s", Genres = ["comedy"] }, SourceId = "s0000001-0000-4000-8000-000000000001" };
        QuoteActionPayloadDto incomingPayload = new() { Fields = new QuoteConflictFieldsDto { QuoteText = "q", OriginalLanguage = "en", Source = "s", Genres = ["drama", "sci-fi"] }, SourceId = "s0000001-0000-4000-8000-000000000001" };
        ImportActionEntity action = await StageActionAsync(batchId, ImportActionEntityTypes.Quote, ImportActionKind.Modify, ImportActionStatus.Pending,
            JsonSerializer.Serialize(incomingPayload), JsonSerializer.Serialize(existingPayload));

        await _service.DecideAsync(action.Id, new ConflictDecisionRequest
        {
            Genres = new GenresFieldDecision { Choice = FieldResolutionChoice.Custom, Value = ["drama", "comedy", "sci-fi"] },
        }, TestContext.CancellationToken);

        IReadOnlyList<ImportActionFieldRowResponse> exportedRows = await _service.ExportBatchAsync(batchId.ToCanonicalId(), TestContext.CancellationToken);
        List<IEnumerable<string?>> csvRows = [ImportActionFieldRowMapper.CsvHeader, .. exportedRows.Select(ImportActionFieldRowMapper.ToCsvRow)];
        string csv = CsvLineWriter.Write(csvRows);

        List<List<string>> parsedLines = CsvLineParser.Parse(csv);
        List<ImportActionFieldRowDto> parsedRows  = [.. parsedLines.Skip(1).Select(ImportActionFieldRowMapper.FromCsvRow)];

        BulkDecideResponse response = await _service.BulkDecideAsync(batchId.ToCanonicalId(), parsedRows, TestContext.CancellationToken);

        Assert.IsEmpty(response.Errors, "The CSV-serialized export (including a comma-containing genre list) must round-trip through bulk-decide with zero errors");
        Assert.AreEqual(1, response.ActionsDecided);

        ImportActionFieldRowDto genresRow = parsedRows.Single(r => r.Field == "genres");
        Assert.AreEqual("drama;comedy;sci-fi", genresRow.CustomValue);
    }

    public TestContext TestContext { get; set; }
}
