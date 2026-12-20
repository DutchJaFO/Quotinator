using Quotinator.Data.Enums;
using System.Text;
using System.Text.Json;
using Dapper;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging.Abstractions;
using Quotinator.Data.Connections;
using Quotinator.Data.Database;
using Quotinator.Data.Import;
using Quotinator.Data.Models;
using Quotinator.Data.Repositories;
using Quotinator.Data.Testing.NoOps;
using Quotinator.Core.Database;
using Quotinator.Core.Entities;
using Quotinator.Core.Services;
using Quotinator.Data.Entities;
using Quotinator.Core.Models;
using Quotinator.Data.Testing.Database;

namespace Quotinator.Core.Tests.Services;

/// <summary>
/// Integration tests for <see cref="SqliteQuoteImportService"/> — the live
/// <c>POST /api/v1/import</c>/<c>.../import/preview</c> pipeline. Unlike
/// <see cref="Database.ConflictResolutionTests"/> (which detects duplicates across two files in the
/// same seeding pass), these tests exercise duplicate detection against a quote that already exists
/// in the database from a prior, separate import call — the scenario specific to this service.
/// </summary>
[TestClass]
public class QuoteImportServiceTests
{
    private const string SharedId = "11111111-1111-1111-1111-111111111111";

    private TempDirectory _tempDir = null!;
    private string _dbPath  = null!;
    private string _backups = null!;
    private SqliteConnectionFactory _factory = null!;
    private ChangeReader _changeReader = null!;
    private ImportActionReader _testActionReader = null!;

    [TestInitialize]
    public async Task TestInitialize()
    {
        _tempDir = new TempDirectory("quotinator_import_svc_test_");
        _dbPath  = Path.Combine(_tempDir.Path, "test.db");
        _backups = Path.Combine(_tempDir.Path, "backups");
        _factory = new SqliteConnectionFactory(_dbPath);
        _changeReader = new ChangeReader(_factory);
        _testActionReader = new ImportActionReader(_factory);

        DatabaseOptions options       = new() { DbPath = _dbPath, BackupsPath = _backups };
        SqliteImportBatchRepository importBatches = new(_factory, NoOpAuditEntryWriter.Instance, NoOpCallerContext.Instance);
        ImportActionReader actionReader  = new(_factory);
        ImportActionWriter actionWriter  = new(_factory);
        ImportActionResolutionCoordinator coordinator   = new(actionReader, actionWriter, _factory, importBatches);
        SqliteImportActionService actionService = new(actionReader, coordinator, actionWriter, NoOpAuditEntryWriter.Instance, NoOpChangeWriter.Instance,
            new SqliteRestorableRepository<QuoteEntity>(_factory, NoOpAuditEntryWriter.Instance, NoOpCallerContext.Instance),
            new SqliteRestorableRepository<SourceEntity>(_factory, NoOpAuditEntryWriter.Instance, NoOpCallerContext.Instance),
            new SqliteRestorableRepository<CharacterEntity>(_factory, NoOpAuditEntryWriter.Instance, NoOpCallerContext.Instance),
            new SqliteRestorableRepository<PersonEntity>(_factory, NoOpAuditEntryWriter.Instance, NoOpCallerContext.Instance),
            new SqliteRestorableRepository<ConversationEntity>(_factory, NoOpAuditEntryWriter.Instance, NoOpCallerContext.Instance),
            new SqliteRestorableRepository<StageDirectionEntity>(_factory, NoOpAuditEntryWriter.Instance, NoOpCallerContext.Instance),
            new SqliteRestorableRepository<SoundCueEntity>(_factory, NoOpAuditEntryWriter.Instance, NoOpCallerContext.Instance),
            importBatches, _factory, NoOpNotificationWriter.Instance);
        QuotinatorDatabaseInitializer db = new(
            _factory, options, QuotinatorMigrations.All, [], importBatches,
            coordinator, actionService, actionWriter,
            NoOpAuditEntryWriter.Instance, NoOpCallerContext.Instance,
            NullLogger<DatabaseInitializer>.Instance, NoOpSourceCacheUpdater.Instance,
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

    private SqliteQuoteImportService CreateService(
        IChangeWriter? changeLogWriter = null,
        IReadOnlyDictionary<string, IQuoteSourceConverter>? converters = null,
        ManifestPolicy? configPolicy = null)
    {
        SqliteImportBatchRepository importBatches  = new(_factory, NoOpAuditEntryWriter.Instance, NoOpCallerContext.Instance);
        ImportActionReader actionReader   = new(_factory);
        ImportActionWriter actionWriter   = new(_factory);
        ImportActionResolutionCoordinator coordinator    = new(actionReader, actionWriter, _factory, importBatches);
        SqliteImportActionService actionService  = new(actionReader, coordinator, actionWriter, NoOpAuditEntryWriter.Instance, changeLogWriter ?? NoOpChangeWriter.Instance,
            new SqliteRestorableRepository<QuoteEntity>(_factory, NoOpAuditEntryWriter.Instance, NoOpCallerContext.Instance),
            new SqliteRestorableRepository<SourceEntity>(_factory, NoOpAuditEntryWriter.Instance, NoOpCallerContext.Instance),
            new SqliteRestorableRepository<CharacterEntity>(_factory, NoOpAuditEntryWriter.Instance, NoOpCallerContext.Instance),
            new SqliteRestorableRepository<PersonEntity>(_factory, NoOpAuditEntryWriter.Instance, NoOpCallerContext.Instance),
            new SqliteRestorableRepository<ConversationEntity>(_factory, NoOpAuditEntryWriter.Instance, NoOpCallerContext.Instance),
            new SqliteRestorableRepository<StageDirectionEntity>(_factory, NoOpAuditEntryWriter.Instance, NoOpCallerContext.Instance),
            new SqliteRestorableRepository<SoundCueEntity>(_factory, NoOpAuditEntryWriter.Instance, NoOpCallerContext.Instance),
            importBatches, _factory, NoOpNotificationWriter.Instance);
        return new SqliteQuoteImportService(
            _factory, importBatches, coordinator, actionService, actionReader,
            converters ?? new Dictionary<string, IQuoteSourceConverter>(StringComparer.OrdinalIgnoreCase),
            configPolicy ?? new ManifestPolicy(DuplicateResolutionPolicy.NewestWins),
            NoOpFileResourceRepository.Instance);
    }

    private static MemoryStream JsonStream(string json) => new(Encoding.UTF8.GetBytes(json));

    private static string OneQuoteJson(string quote, string source, string? character = null, string[]? genres = null) =>
        JsonSerializer.Serialize(new[]
        {
            new { id = SharedId, quote, source, character, genres = genres ?? [] }
        });

    private async Task<int> CountAsync(string table)
    {
        using SqliteConnection conn = new($"Data Source={_dbPath}");
        conn.Open();
        return await conn.ExecuteScalarAsync<int>($"SELECT COUNT(*) FROM {table}");
    }

    private async Task<string> ReadQuoteTextAsync()
    {
        using SqliteConnection conn = new($"Data Source={_dbPath}");
        conn.Open();
        return (await conn.ExecuteScalarAsync<string>("SELECT QuoteText FROM Quotinator_Quote WHERE Id = @id", new { id = SharedId }))!;
    }

    // ── Fresh insert ─────────────────────────────────────────────────────────

    [TestMethod]
    public async Task ImportAsync_FreshDatabase_InsertsNewQuote()
    {
        SqliteQuoteImportService service = CreateService();

        ImportResultResponse result = await service.ImportAsync(JsonStream(OneQuoteJson("A quote.", "A Source")), "test.json", null, preview: false, cancellationToken: TestContext.CancellationToken);

        Assert.AreEqual(1, result.Summary.Total);
        Assert.AreEqual(1, result.Summary.Imported);
        Assert.AreEqual(0, result.Summary.Updated);
        Assert.AreEqual(0, result.Summary.Errors);
        Assert.IsNotNull(result.BatchId);
        Assert.IsEmpty(result.Conflicts, "A brand-new quote is an Add action, never surfaced as a conflict entry — this is what makes a zero-conflict import map to 200, not 202");
        Assert.AreEqual(1, await CountAsync("Quotinator_Quote"));
        Assert.AreEqual(1, await CountAsync("Import_Batch"));
        Assert.AreEqual("newest-wins", result.ConflictPolicy, "Response-facing wire value must be kebab-case, matching every other DuplicateResolutionPolicy JSON value in this API");
    }

    /// <summary>#221: ImportAsync's response includes a per-file, per-entity-type Report built from
    /// the same actions the rest of the response already summarised — a brand-new quote against an
    /// empty database is a single "new" Quote action, and the report's own FileName matches the
    /// caller-supplied file name.</summary>
    [TestMethod]
    public async Task ImportAsync_FreshDatabase_ReportShowsOneNewQuoteAction()
    {
        SqliteQuoteImportService service = CreateService();

        ImportResultResponse result = await service.ImportAsync(JsonStream(OneQuoteJson("A quote.", "A Source")), "test.json", null, preview: false, cancellationToken: TestContext.CancellationToken);

        Assert.AreEqual("test.json", result.Report.FileName);
        Assert.AreEqual(1, result.Report.EntityTypes["Quote"].New);
        Assert.AreEqual(0, result.Report.EntityTypes["Quote"].Modified);
    }

    /// <summary>#221: ApplyStagedBatchAsync (the batchId-mode alias for POST /import?batchId=) also
    /// includes a Report, built from the already-staged actions it applies rather than a fresh
    /// PlanAsync call — labelled with the batch's own stored file name, not a fresh upload's.</summary>
    [TestMethod]
    public async Task ApplyStagedBatchAsync_PreviouslyStagedBatch_ReportShowsOneNewQuoteAction()
    {
        SqliteQuoteImportService service = CreateService();
        ImportResultResponse staged  = await service.ImportAsync(JsonStream(OneQuoteJson("A quote.", "A Source")), "staged.json", null, preview: true, cancellationToken: TestContext.CancellationToken);

        ImportResultResponse result = await service.ApplyStagedBatchAsync(staged.BatchId!.Value, cancellationToken: TestContext.CancellationToken);

        Assert.AreEqual("staged.json", result.Report.FileName);
        Assert.AreEqual(1, result.Report.EntityTypes["Quote"].New);
    }

    // ── Conflict policies against a pre-existing DB row (not a second file) ────

    [TestMethod]
    public async Task ImportAsync_Skip_KeepsExistingRowUnchanged()
    {
        SqliteQuoteImportService service = CreateService();
        await service.ImportAsync(JsonStream(OneQuoteJson("Original.", "A Source")), "first.json", null, preview: false, cancellationToken: TestContext.CancellationToken);

        ImportSettingsDto settings = new() { DuplicateResolution = new ManifestPolicyDto { Default = DuplicateResolutionPolicy.Skip } };
        ImportResultResponse result = await service.ImportAsync(JsonStream(OneQuoteJson("Updated.", "A Source")), "second.json", settings, preview: false, cancellationToken: TestContext.CancellationToken);

        Assert.AreEqual(0, result.Summary.Imported);
        Assert.AreEqual(0, result.Summary.Updated);
        Assert.AreEqual(1, result.Summary.Skipped);
        Assert.AreEqual("Original.", await ReadQuoteTextAsync());
    }

    [TestMethod]
    public async Task ImportAsync_NewestWins_ReplacesExistingRow()
    {
        SqliteQuoteImportService service = CreateService();
        await service.ImportAsync(JsonStream(OneQuoteJson("Original.", "A Source")), "first.json", null, preview: false, cancellationToken: TestContext.CancellationToken);

        ImportSettingsDto settings = new() { DuplicateResolution = new ManifestPolicyDto { Default = DuplicateResolutionPolicy.NewestWins } };
        ImportResultResponse result = await service.ImportAsync(JsonStream(OneQuoteJson("Updated.", "A Source")), "second.json", settings, preview: false, cancellationToken: TestContext.CancellationToken);

        Assert.AreEqual(1, result.Summary.Updated);
        Assert.AreEqual("Updated.", await ReadQuoteTextAsync());
        Assert.AreEqual("resolved", result.Conflicts.Single().Status, "NewestWins auto-resolves immediately — a real conflict can be present without leaving anything pending, so this must still map to 200, not 202");
    }

    [TestMethod]
    public async Task ImportAsync_MergeOurs_TrueConflictKeepsExisting()
    {
        SqliteQuoteImportService service = CreateService();
        await service.ImportAsync(JsonStream(OneQuoteJson("Original.", "A Source")), "first.json", null, preview: false, cancellationToken: TestContext.CancellationToken);

        ImportSettingsDto settings = new() { DuplicateResolution = new ManifestPolicyDto { Default = DuplicateResolutionPolicy.MergeOurs } };
        ImportResultResponse result = await service.ImportAsync(JsonStream(OneQuoteJson("Updated.", "A Source")), "second.json", settings, preview: false, cancellationToken: TestContext.CancellationToken);

        // #377: MergeOurs keeps the existing side on a true conflict, so nothing is written — and this
        // test's own second assertion has always said so. Reporting it as Updated claimed a write that
        // the same test proves did not happen; it now has a count of its own instead.
        Assert.AreEqual(0, result.Summary.Updated, "Nothing was written, so nothing was updated.");
        Assert.AreEqual(1, result.Summary.ResolvedToExisting, "…and the row is still accounted for, rather than appearing in Total and nowhere else.");
        Assert.AreEqual(result.Summary.Total,
            result.Summary.Imported + result.Summary.Updated + result.Summary.Skipped + result.Summary.ResolvedToExisting + result.Summary.Errors,
            "The summary must add up — the reason this count exists rather than being folded into a neighbour.");
        Assert.AreEqual("Original.", await ReadQuoteTextAsync());
    }

    [TestMethod]
    public async Task ImportAsync_MergeTheirs_TrueConflictTakesIncoming()
    {
        SqliteQuoteImportService service = CreateService();
        await service.ImportAsync(JsonStream(OneQuoteJson("Original.", "A Source")), "first.json", null, preview: false, cancellationToken: TestContext.CancellationToken);

        ImportSettingsDto settings = new() { DuplicateResolution = new ManifestPolicyDto { Default = DuplicateResolutionPolicy.MergeTheirs } };
        ImportResultResponse result = await service.ImportAsync(JsonStream(OneQuoteJson("Updated.", "A Source")), "second.json", settings, preview: false, cancellationToken: TestContext.CancellationToken);

        // #377's negative half for ImportAsync_MergeOurs_TrueConflictKeepsExisting: the same fixture
        // under the opposite merge direction is a genuine write, and must still count as one.
        Assert.AreEqual(1, result.Summary.Updated);
        Assert.AreEqual(0, result.Summary.ResolvedToExisting, "A real write is not a no-op.");
        Assert.AreEqual("Updated.", await ReadQuoteTextAsync());
        Assert.AreEqual("merge-theirs", result.Conflicts.Single().AppliedPolicy, "Response-facing wire value must be kebab-case, matching every other DuplicateResolutionPolicy JSON value in this API");
    }

    /// <summary>
    /// #409: the planner compares <c>quoteText</c> case-sensitively, so a case-only change under
    /// merge-theirs takes the incoming text. The response must say so rather than report the field kept.
    /// </summary>
    [TestMethod]
    public async Task ImportAsync_MergeTheirs_QuoteTextDiffersOnlyByCase_ReportsQuoteTextFromIncoming()
    {
        SqliteQuoteImportService service = CreateService();
        await service.ImportAsync(JsonStream(OneQuoteJson("Original.", "A Source")), "first.json", null, preview: false, cancellationToken: TestContext.CancellationToken);

        ImportSettingsDto settings = new() { DuplicateResolution = new ManifestPolicyDto { Default = DuplicateResolutionPolicy.MergeTheirs } };
        ImportResultResponse result = await service.ImportAsync(JsonStream(OneQuoteJson("ORIGINAL.", "A Source")), "second.json", settings, preview: false, cancellationToken: TestContext.CancellationToken);

        Assert.AreEqual("ORIGINAL.", await ReadQuoteTextAsync(), "Precondition: the planner took the incoming casing");
        Assert.AreEqual("theirs", result.Conflicts.Single().MergedFields!["quoteText"]);
    }

    // ── #55/#165: CompletenessStatus / NoValueKnown ──────────────────────────

    [TestMethod]
    public async Task ImportAsync_FreshDatabase_NoValueKnownEmptyAndCompletenessAlreadyNeedsReview()
    {
        SqliteQuoteImportService service = CreateService();
        await service.ImportAsync(JsonStream(OneQuoteJson("A quote.", "A Source")), "test.json", null, preview: false, cancellationToken: TestContext.CancellationToken);

        using SqliteConnection conn = new($"Data Source={_dbPath}");
        conn.Open();
        (string? completenessStatus, string? noValueKnown) = await conn.QuerySingleAsync<(string CompletenessStatus, string NoValueKnown)>(
            "SELECT CompletenessStatus, NoValueKnown FROM Quotinator_Quote WHERE Id = @id", new { id = SharedId });

        // #165: nothing currently populates NoValueKnown with real per-field markers at creation, so
        // it's always empty for a brand-new row — which CompletenessGuard.ComputeNextStatus correctly
        // treats the same as "every field just got filled in," transitioning straight to NeedsReview
        // rather than sitting as Incomplete forever with nothing to ever trigger a later transition.
        Assert.AreEqual("NeedsReview", completenessStatus);
        Assert.AreEqual("[]", noValueKnown, "A brand-new row must default NoValueKnown to an empty JSON array");
    }

    /// <summary>
    /// #168: prior to that fix, this test asserted the opposite of what it's named — a `Complete` row
    /// was silently rewritten by any non-Skip/Review policy, and only the completeness columns
    /// themselves were checked as "surviving." Rewritten to assert what "survives reimport unchanged"
    /// actually requires: the row itself, not only its completeness bookkeeping, must be untouched
    /// until a human decides the held action. `MergeOurs` is deliberately excluded from this DataRow
    /// set — see <see cref="ImportAsync_ExistingRowMarkedComplete_MergeOursPolicy_NeverBlocksSinceExistingWins"/>
    /// for why it behaves differently.
    /// </summary>
    [TestMethod]
    [DataRow(DuplicateResolutionPolicy.NewestWins)]
    [DataRow(DuplicateResolutionPolicy.MergeTheirs)]
    public async Task ImportAsync_ExistingRowMarkedComplete_SurvivesReimportUnchanged(DuplicateResolutionPolicy policy)
    {
        SqliteQuoteImportService service = CreateService();
        await service.ImportAsync(JsonStream(OneQuoteJson("Original.", "A Source")), "first.json", null, preview: false, cancellationToken: TestContext.CancellationToken);

        using (SqliteConnection conn = new($"Data Source={_dbPath}"))
        {
            conn.Open();
            await conn.ExecuteAsync(
                "UPDATE Quotinator_Quote SET CompletenessStatus = 'Complete', NoValueKnown = '[\"date\"]' WHERE Id = @id",
                new { id = SharedId });
        }

        ImportSettingsDto settings = new() { DuplicateResolution = new ManifestPolicyDto { Default = policy } };
        ImportResultResponse result = await service.ImportAsync(JsonStream(OneQuoteJson("Updated.", "A Source")), "second.json", settings, preview: false, cancellationToken: TestContext.CancellationToken);

        Assert.AreEqual(0, result.Summary.Updated, "A Complete row's field change must be held, not silently applied, regardless of policy");
        Assert.HasCount(1, result.PendingActionIds, "The held action must be surfaced as pending/blocked");

        using SqliteConnection conn2 = new($"Data Source={_dbPath}");
        conn2.Open();
        (string? quoteText, string? completenessStatus, string? noValueKnown) = await conn2.QuerySingleAsync<(string QuoteText, string CompletenessStatus, string NoValueKnown)>(
            "SELECT QuoteText, CompletenessStatus, NoValueKnown FROM Quotinator_Quote WHERE Id = @id", new { id = SharedId });

        Assert.AreEqual("Original.", quoteText, "The row itself must be untouched — this is what 'survives reimport unchanged' actually means");
        Assert.AreEqual("Complete", completenessStatus, "A human's completed review must survive a held re-import attempt");
        Assert.AreEqual("[\"date\"]", noValueKnown, "Confirmed no-value-known markers must survive a held re-import attempt");
    }

    /// <summary>
    /// #168: <c>MergeOurs</c> resolves any true conflict (both sides non-empty and differing) by
    /// keeping the existing value — so against a <c>Complete</c> row, the resolved write is always
    /// identical to what's already there. Nothing would actually change, so <c>ShouldBlock</c>
    /// correctly never triggers; this is not a gap, it's `MergeOurs`'s own semantics already
    /// protecting a human-confirmed value on every conflicting field.
    /// </summary>
    [TestMethod]
    public async Task ImportAsync_ExistingRowMarkedComplete_MergeOursPolicy_NeverBlocksSinceExistingWins()
    {
        SqliteQuoteImportService service = CreateService();
        await service.ImportAsync(JsonStream(OneQuoteJson("Original.", "A Source")), "first.json", null, preview: false, cancellationToken: TestContext.CancellationToken);

        using (SqliteConnection conn = new($"Data Source={_dbPath}"))
        {
            conn.Open();
            await conn.ExecuteAsync("UPDATE Quotinator_Quote SET CompletenessStatus = 'Complete' WHERE Id = @id", new { id = SharedId });
        }

        ImportSettingsDto settings = new() { DuplicateResolution = new ManifestPolicyDto { Default = DuplicateResolutionPolicy.MergeOurs } };
        ImportResultResponse result = await service.ImportAsync(JsonStream(OneQuoteJson("Updated.", "A Source")), "second.json", settings, preview: false, cancellationToken: TestContext.CancellationToken);

        Assert.IsEmpty(result.PendingActionIds, "MergeOurs keeps the existing value on every conflicting field, so there is nothing to hold");

        using SqliteConnection conn2 = new($"Data Source={_dbPath}");
        conn2.Open();
        string? quoteText = await conn2.ExecuteScalarAsync<string>("SELECT QuoteText FROM Quotinator_Quote WHERE Id = @id", new { id = SharedId });
        Assert.AreEqual("Original.", quoteText, "MergeOurs must keep the existing (Complete) value, not the incoming one");
    }

    /// <summary>
    /// #165 regression guard, found live via T2: importing a batch containing a <c>Blocked</c> Source
    /// action (a <c>sources[]</c> correction against an already-<c>Complete</c> row) must report
    /// <c>PendingActionIds</c> non-empty and must genuinely hold the whole batch — an unrelated
    /// brand-new quote sharing the same batch must not be written either. The bug this guards against:
    /// <c>ImportResultResponse</c> originally only reflected Quote-specific <c>Conflicts</c>, so a
    /// batch held purely by a Source Blocked action silently reported success with nothing actually
    /// applied.
    /// </summary>
    [TestMethod]
    public async Task ImportAsync_BlockedSourceInBatch_PendingActionIdsNonEmptyAndWholeBatchHeld()
    {
        SqliteQuoteImportService service = CreateService();
        const string sourceId = "bbbbbbbb-2222-4222-8222-222222222222";

        string firstFile = """
            {
              "quotes": [{"id":"__SHARED_ID__","quote":"Original.","source":"T2 Regression Movie","type":"movie","originalLanguage":"en","genres":[],"translations":{}}],
              "sources": [{"id":"__SOURCE_ID__","title":"T2 Regression Movie","type":"movie"}]
            }
            """
            .Replace("__SHARED_ID__", SharedId).Replace("__SOURCE_ID__", sourceId);
        await service.ImportAsync(JsonStream(firstFile), "first.json", null, preview: false, cancellationToken: TestContext.CancellationToken);

        using (SqliteConnection conn = new($"Data Source={_dbPath}"))
        {
            conn.Open();
            // #209: the row is stored under its canonicalized (uppercase) id, not the lowercase id
            // this test declared — UPPER() makes the update tolerant of either.
            await conn.ExecuteAsync("UPDATE Quotinator_Source SET CompletenessStatus = 'Complete' WHERE UPPER(Id) = UPPER(@id)", new { id = sourceId });
        }

        string unrelatedQuoteId = "dddddddd-4444-4444-8444-444444444444";
        string secondFile = """
            {
              "quotes": [
                {"id":"__SHARED_ID__","quote":"Original.","source":"T2 Regression Movie","type":"movie","originalLanguage":"en","genres":[],"translations":{}},
                {"id":"__UNRELATED_ID__","quote":"An unrelated new quote.","source":"T2 Unrelated Movie","type":"movie","originalLanguage":"en","genres":[],"translations":{}}
              ],
              "sources": [{"id":"__SOURCE_ID__","title":"T2 Regression Movie (Corrected)","type":"movie"}]
            }
            """
            .Replace("__SHARED_ID__", SharedId).Replace("__SOURCE_ID__", sourceId).Replace("__UNRELATED_ID__", unrelatedQuoteId);
        ImportResultResponse result = await service.ImportAsync(JsonStream(secondFile), "second.json", null, preview: false, cancellationToken: TestContext.CancellationToken);

        Assert.IsNotEmpty(result.PendingActionIds, "A Blocked Source action must be reflected in PendingActionIds");

        using SqliteConnection verifyConn = new($"Data Source={_dbPath}");
        verifyConn.Open();
        int unrelatedQuoteCount = await verifyConn.ExecuteScalarAsync<int>(
            "SELECT COUNT(*) FROM Quotinator_Quote WHERE Id = @id", new { id = unrelatedQuoteId });
        Assert.AreEqual(0, unrelatedQuoteCount, "The whole batch must be held — an unrelated quote sharing the batch must not be written either");
    }


    [TestMethod]
    public async Task ImportAsync_Review_BehavesLikeSkip()
    {
        SqliteQuoteImportService service = CreateService();
        await service.ImportAsync(JsonStream(OneQuoteJson("Original.", "A Source")), "first.json", null, preview: false, cancellationToken: TestContext.CancellationToken);

        ImportSettingsDto settings = new() { DuplicateResolution = new ManifestPolicyDto { Default = DuplicateResolutionPolicy.Review } };
        ImportResultResponse result = await service.ImportAsync(JsonStream(OneQuoteJson("Updated.", "A Source")), "second.json", settings, preview: false, cancellationToken: TestContext.CancellationToken);

        Assert.AreEqual(1, result.Summary.Skipped);
        Assert.AreEqual("Original.", await ReadQuoteTextAsync());
        Assert.AreEqual("pending", result.Conflicts.Single().Status);
    }

    // ── #56: Audit_Change ────────────────────────────────────────────────

    [TestMethod]
    public async Task ImportAsync_FreshDatabase_WritesCreatedChangeLogRowWithImportInitiator()
    {
        ChangeWriter changeLogWriter = new(_factory);
        SqliteQuoteImportService service = CreateService(changeLogWriter: changeLogWriter);

        ImportResultResponse result = await service.ImportAsync(JsonStream(OneQuoteJson("A quote.", "A Source")), "test.json", null, preview: false, cancellationToken: TestContext.CancellationToken);

        ChangeEntity row = (await _changeReader.GetHistoryAsync("quote", SharedId)).Single();

        Assert.AreEqual(InitiatorType.Import, row.InitiatedByType.Parsed);
        Assert.AreEqual(result.BatchId!.Value.ToString("D"), row.InitiatedById);
        Assert.AreEqual(ChangeAction.Created, row.Action.Parsed);
    }

    [TestMethod]
    public async Task ImportAsync_NewestWins_WritesModifiedChangeLogRowWithSameImportBatchId()
    {
        ChangeWriter changeLogWriter = new(_factory);
        SqliteQuoteImportService service = CreateService(changeLogWriter: changeLogWriter);
        await service.ImportAsync(JsonStream(OneQuoteJson("Original.", "A Source")), "first.json", null, preview: false, cancellationToken: TestContext.CancellationToken);

        ImportSettingsDto settings = new() { DuplicateResolution = new ManifestPolicyDto { Default = DuplicateResolutionPolicy.NewestWins } };
        ImportResultResponse result = await service.ImportAsync(JsonStream(OneQuoteJson("Updated.", "A Source")), "second.json", settings, preview: false, cancellationToken: TestContext.CancellationToken);

        List<ChangeEntity> rows = [.. (await _changeReader.GetHistoryAsync("quote", SharedId)).OrderBy(r => r.OccurredAt)];

        Assert.HasCount(2, rows, "One Created row from the first import, one Modified row from the newest-wins rewrite");
        Assert.AreEqual(ChangeAction.Created, rows[0].Action.Parsed);
        Assert.AreEqual(ChangeAction.Modified, rows[1].Action.Parsed);
        Assert.AreEqual(result.BatchId!.Value.ToString("D"), rows[1].InitiatedById,
            "The Modified row's InitiatedById must be the second import's own batch, not the first");
    }

    [TestMethod]
    public async Task ImportAsync_Skip_WritesNoModifiedChangeLogRow()
    {
        ChangeWriter changeLogWriter = new(_factory);
        SqliteQuoteImportService service = CreateService(changeLogWriter: changeLogWriter);
        await service.ImportAsync(JsonStream(OneQuoteJson("Original.", "A Source")), "first.json", null, preview: false, cancellationToken: TestContext.CancellationToken);

        ImportSettingsDto settings = new() { DuplicateResolution = new ManifestPolicyDto { Default = DuplicateResolutionPolicy.Skip } };
        await service.ImportAsync(JsonStream(OneQuoteJson("Updated.", "A Source")), "second.json", settings, preview: false, cancellationToken: TestContext.CancellationToken);

        List<ChangeAction?> actions = [.. (await _changeReader.GetHistoryAsync("quote", SharedId)).Select(r => r.Action.Parsed)];

        Assert.AreSequenceEqual([ChangeAction.Created], actions, "Skip never executes the UPDATE, so no Modified row should exist");
    }

    [TestMethod]
    public async Task ImportAsync_PreviewWithNewRow_NoChangeLogRowPersisted()
    {
        ChangeWriter changeLogWriter = new(_factory);
        SqliteQuoteImportService service = CreateService(changeLogWriter: changeLogWriter);

        await service.ImportAsync(JsonStream(OneQuoteJson("A quote.", "A Source")), "test.json", null, preview: true, cancellationToken: TestContext.CancellationToken);

        Assert.IsEmpty(await _changeReader.GetHistoryAsync("quote", SharedId), "Rolled back — no change-log row persisted for a preview run");
    }

    // ── Preview ──────────────────────────────────────────────────────────────

    // #154 revision: preview now stages a real, inspectable batch instead of rolling everything
    // back — "nothing persisted" is no longer the contract (see 154-import-staging-plan.md Section
    // "Explicit behavior changes"). These two tests are updated, not left unmodified, because they
    // directly assert the old rollback contract.

    [TestMethod]
    public async Task ImportAsync_Preview_StagesButNeverApplies()
    {
        SqliteQuoteImportService service = CreateService();

        ImportResultResponse result = await service.ImportAsync(JsonStream(OneQuoteJson("A quote.", "A Source")), "test.json", null, preview: true, cancellationToken: TestContext.CancellationToken);

        Assert.IsTrue(result.Preview);
        Assert.IsNotNull(result.BatchId, "Preview now stages a real batch, unlike the old rollback contract");
        Assert.AreEqual(1, result.Summary.Imported, "Response still reports what would have happened");
        Assert.AreEqual(0, await CountAsync("Quotinator_Quote"), "Staging never applies — no quote written");
        Assert.AreEqual(1, await CountAsync("Import_Batch"), "The batch itself is durably staged");
        Assert.HasCount(2, await _testActionReader.GetAllForBatchAsync(result.BatchId!.Value.ToString("D")), "The planned Quote and Source Add actions are both durably staged");
    }

    [TestMethod]
    public async Task ImportAsync_PreviewWithConflict_StagesButDoesNotApply()
    {
        SqliteQuoteImportService service = CreateService();
        await service.ImportAsync(JsonStream(OneQuoteJson("Original.", "A Source")), "first.json", null, preview: false, cancellationToken: TestContext.CancellationToken);

        ImportResultResponse result = await service.ImportAsync(JsonStream(OneQuoteJson("Updated.", "A Source")), "second.json", null, preview: true, cancellationToken: TestContext.CancellationToken);

        Assert.HasCount(1, result.Conflicts, "Response reflects the conflict that would have been detected");
        Assert.IsNotEmpty(await _testActionReader.GetAllForBatchAsync(result.BatchId!.Value.ToString("D")), "The Modify action is durably staged, not rolled back");
        Assert.AreEqual("Original.", await ReadQuoteTextAsync(), "Never applied — original row untouched");
    }

    // ── ApplyStagedBatchAsync — batchId mode, the alias for POST /import/actions/apply ─────────

    [TestMethod]
    public async Task ApplyStagedBatchAsync_PreviouslyStagedBatch_AppliesItAndReturns200Shape()
    {
        SqliteQuoteImportService service = CreateService();
        ImportResultResponse previewResult = await service.ImportAsync(JsonStream(OneQuoteJson("A quote.", "A Source")), "test.json", null, preview: true, cancellationToken: TestContext.CancellationToken);
        Assert.AreEqual(0, await CountAsync("Quotinator_Quote"), "Still just staged, not applied");

        ImportResultResponse applyResult = await service.ApplyStagedBatchAsync(previewResult.BatchId!.Value, cancellationToken: TestContext.CancellationToken);

        Assert.AreEqual(previewResult.BatchId, applyResult.BatchId);
        Assert.IsFalse(applyResult.Preview);
        Assert.AreEqual(1, applyResult.Summary.Imported);
        Assert.AreEqual(0, applyResult.Conflicts.Count(c => c.Status == "pending"), "Nothing pending — endpoint would return 200");
        Assert.AreEqual(1, await CountAsync("Quotinator_Quote"), "Applying the staged batch actually writes the quote");
    }

    [TestMethod]
    public async Task ApplyStagedBatchAsync_BatchWithPendingConflict_StillReportsItPending()
    {
        SqliteQuoteImportService service = CreateService();
        await service.ImportAsync(JsonStream(OneQuoteJson("Original.", "A Source")), "first.json", null, preview: false, cancellationToken: TestContext.CancellationToken);
        ImportResultResponse previewResult = await service.ImportAsync(
            JsonStream(OneQuoteJson("Updated.", "A Source")), "second.json",
            new ImportSettingsDto { DuplicateResolution = new ManifestPolicyDto { Default = DuplicateResolutionPolicy.Review } },
            preview: true, cancellationToken: TestContext.CancellationToken);

        ImportResultResponse applyResult = await service.ApplyStagedBatchAsync(previewResult.BatchId!.Value, cancellationToken: TestContext.CancellationToken);

        Assert.ContainsSingle(c => c.Status == "pending", applyResult.Conflicts, "Still pending — endpoint would return 202, not silently succeed");
        Assert.AreEqual("Original.", await ReadQuoteTextAsync(), "Never applied — original row untouched");
    }

    [TestMethod]
    public async Task ApplyStagedBatchAsync_UnknownBatchId_ThrowsImportBatchNotFoundException()
    {
        SqliteQuoteImportService service = CreateService();

        await Assert.ThrowsExactlyAsync<ImportBatchNotFoundException>(
            () => service.ApplyStagedBatchAsync(Guid.NewGuid(), cancellationToken: TestContext.CancellationToken));
    }

    // ── Row-level error tolerance ────────────────────────────────────────────

    [TestMethod]
    public async Task ImportAsync_OneRowMissingSource_SkipsItButImportsTheRest()
    {
        SqliteQuoteImportService service = CreateService();
        string json = """
            [
              {"id":"11111111-1111-1111-1111-111111111111","quote":"Missing a source","source":""},
              {"id":"22222222-2222-2222-2222-222222222222","quote":"A real quote.","source":"A Real Source"}
            ]
            """;

        ImportResultResponse result = await service.ImportAsync(JsonStream(json), "test.json", null, preview: false, cancellationToken: TestContext.CancellationToken);

        Assert.AreEqual(2, result.Summary.Total);
        Assert.AreEqual(1, result.Summary.Imported);
        Assert.AreEqual(1, result.Summary.Errors);
        Assert.AreEqual(1, result.Errors.Single().Row);
        Assert.AreEqual(1, await CountAsync("Quotinator_Quote"));
    }

    [TestMethod]
    public async Task ImportAsync_FileWithNoQuotes_ThrowsQuoteImportValidationException()
    {
        SqliteQuoteImportService service = CreateService();

        await Assert.ThrowsExactlyAsync<QuoteImportValidationException>(
            () => service.ImportAsync(JsonStream("[]"), "test.json", null, preview: false, cancellationToken: TestContext.CancellationToken));
    }

    [TestMethod]
    public async Task ImportAsync_MalformedJson_ThrowsQuoteImportValidationException()
    {
        SqliteQuoteImportService service = CreateService();

        await Assert.ThrowsExactlyAsync<QuoteImportValidationException>(
            () => service.ImportAsync(JsonStream("{ not json"), "test.json", null, preview: false, cancellationToken: TestContext.CancellationToken));
    }

    // ── Converter path ───────────────────────────────────────────────────────

    [TestMethod]
    public async Task ImportAsync_UnknownConverterName_ThrowsUnknownConverterException()
    {
        SqliteQuoteImportService service = CreateService();
        ImportSettingsDto settings = new() { Converter = "does-not-exist" };

        UnknownConverterException ex = await Assert.ThrowsExactlyAsync<UnknownConverterException>(
            () => service.ImportAsync(JsonStream("irrelevant"), "test.json", settings, preview: false, cancellationToken: TestContext.CancellationToken));
        Assert.AreEqual("does-not-exist", ex.ConverterName);
    }

    // ── #68: conversations via POST /import ────────────────────────────────

    private static string ConversationJson(string conversationId, string quoteId, string stageDirectionId) =>
        $$"""
        {
          "quotes": [{"id":"{{quoteId}}","quote":"A quote.","source":"A Source"}],
          "stageDirections": [{"id":"{{stageDirectionId}}","text":"[A stage direction]"}],
          "conversations": [{
            "id":"{{conversationId}}",
            "lines":[
              {"order":1,"type":"stage_direction","stageDirectionId":"{{stageDirectionId}}"},
              {"order":2,"type":"quote","quoteId":"{{quoteId}}"}
            ]
          }]
        }
        """;

    [TestMethod]
    public async Task ImportAsync_ExtendedFormatFile_StagesAndAppliesConversationAndStageDirection()
    {
        SqliteQuoteImportService service = CreateService();
        const string conversationId   = "aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa";
        const string quoteId          = "bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb";
        const string stageDirectionId = "cccccccc-cccc-cccc-cccc-cccccccccccc";

        ImportResultResponse result = await service.ImportAsync(
            JsonStream(ConversationJson(conversationId, quoteId, stageDirectionId)), "conversation.json", null, preview: false, cancellationToken: TestContext.CancellationToken);

        Assert.AreEqual(0, result.Summary.Errors);
        Assert.AreEqual(1, await CountAsync("Quotinator_Conversation"));
        Assert.AreEqual(1, await CountAsync("Quotinator_StageDirection"));
        Assert.AreEqual(2, await CountAsync("Quotinator_ConversationLine"));

        List<string> actionTypes = [.. (await _testActionReader.GetAllForBatchAsync(result.BatchId!.Value.ToString("D")))
            .Select(a => a.EntityType)
            .Where(t => t is "Conversation" or "StageDirection")
            .Distinct()];
        Assert.AreSequenceEqual(["Conversation", "StageDirection"], actionTypes, Microsoft.VisualStudio.TestTools.UnitTesting.SequenceOrder.InAnyOrder);
    }

    [TestMethod]
    public async Task ImportAsync_SameExtendedFormatFileImportedTwice_DoesNotDuplicateConversationOrStageDirection()
    {
        SqliteQuoteImportService service = CreateService();
        const string conversationId   = "aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa";
        const string quoteId          = "bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb";
        const string stageDirectionId = "cccccccc-cccc-cccc-cccc-cccccccccccc";
        string json = ConversationJson(conversationId, quoteId, stageDirectionId);

        await service.ImportAsync(JsonStream(json), "first.json", null, preview: false, cancellationToken: TestContext.CancellationToken);
        // NewestWins (this fixture's default policy) re-applies the Quote as a Modify — harmless
        // here — but Conversation/StageDirection are Add-only and id-keyed, so re-staging the same
        // ids a second time must detect they already exist and skip, not violate a PK/UNIQUE constraint.
        await service.ImportAsync(JsonStream(json), "second.json", null, preview: false, cancellationToken: TestContext.CancellationToken);

        Assert.AreEqual(1, await CountAsync("Quotinator_Conversation"));
        Assert.AreEqual(1, await CountAsync("Quotinator_StageDirection"));
        Assert.AreEqual(2, await CountAsync("Quotinator_ConversationLine"), "Re-importing must not double the line count either");
    }

    [TestMethod]
    public async Task ImportAsync_RegisteredConverter_ConvertsBeforeImporting()
    {
        Dictionary<string, IQuoteSourceConverter> converters = new(StringComparer.OrdinalIgnoreCase)
        {
            ["passthrough"] = new PassthroughTestConverter()
        };
        SqliteQuoteImportService service = CreateService(converters: converters);
        ImportSettingsDto settings = new() { Converter = "passthrough" };

        ImportResultResponse result = await service.ImportAsync(
            JsonStream(OneQuoteJson("Converted quote.", "A Source")), "raw.txt", settings, preview: false, cancellationToken: TestContext.CancellationToken);

        Assert.AreEqual(1, result.Summary.Imported);
        Assert.AreEqual("Converted quote.", await ReadQuoteTextAsync());
    }

    [TestMethod]
    public async Task ImportAsync_ConverterWithOptions_PassesOptionsToConvertAsync()
    {
        PassthroughTestConverter passthrough = new();
        Dictionary<string, IQuoteSourceConverter> converters = new(StringComparer.OrdinalIgnoreCase)
        {
            ["passthrough"] = passthrough
        };
        SqliteQuoteImportService service = CreateService(converters: converters);
        JsonElement converterOptions = JsonSerializer.Deserialize<JsonElement>("""{"propertyMapping": {"source": "movie"}}""");
        ImportSettingsDto settings = new() { Converter = "passthrough", ConverterOptions = converterOptions };

        await service.ImportAsync(
            JsonStream(OneQuoteJson("Converted quote.", "A Source")), "raw.txt", settings, preview: false, cancellationToken: TestContext.CancellationToken);

        Assert.IsNotNull(passthrough.LastReceivedOptions);
        Assert.AreEqual("movie", passthrough.LastReceivedOptions!.Value.GetProperty("propertyMapping").GetProperty("source").GetString());
    }

    /// <summary>Trivial converter that copies its input verbatim — the input is already canonical JSON for this test's purposes.</summary>
    private sealed class PassthroughTestConverter : IQuoteSourceConverter
    {
        public string Name => "passthrough";

        public JsonElement? LastReceivedOptions { get; private set; }

        public async Task ConvertAsync(string inputPath, string outputPath, JsonElement? options = null, CancellationToken cancellationToken = default)
        {
            LastReceivedOptions = options;
            await File.WriteAllTextAsync(outputPath, await File.ReadAllTextAsync(inputPath, cancellationToken), cancellationToken);
        }
    }

    public TestContext TestContext { get; set; }
}
