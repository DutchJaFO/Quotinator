using Quotinator.Data.Entities;
using Quotinator.Data.Enums;

namespace Quotinator.Data.Queries;

/// <summary>Generic infrastructure SQL — schema/version bookkeeping, join helpers, and the System_-prefixed tables Quotinator.Data itself owns.</summary>
/// <remarks>
/// Quotinator-domain SQL (Quotes, Sources, Characters, Conversations, etc.) lives in
/// <c>Quotinator.Core.Queries.Sql</c> instead — Quotinator.Data must stay domain-agnostic
/// (ADR 004). Everything in this file is reusable infrastructure with no dependency on any
/// Quotinator-specific table shape.
/// <para>
/// Static constants cover fixed queries. Static factory methods cover queries where dynamic
/// clauses (WHERE, field-filter) are appended at call time — every factory method is tested
/// directly in a guard test with the full set of clause variants.
/// </para>
/// PRAGMA statements are excluded; they are defined inline and carry no aggregate-vulnerability risk.
/// DDL that runs outside the versioned migration list (e.g. the SchemaVersion bootstrap table) is
/// included so the inventory is complete. Migration constants remain private inside DatabaseInitializer
/// so their text is frozen at migration time.
/// </remarks>
internal static class Sql
{
    /// <summary>
    /// System_SchemaVersion (Quotinator.Data's own migrations) and System_ConsumerSchemaVersion
    /// (the consuming project's migrations) — two independent version-tracking tables, each with
    /// its own stable, locally-numbered history. Kept separate so "version N" always means the
    /// same specific migration for whichever side owns it, unaffected by the other side's
    /// migration count changing over time.
    /// </summary>
    internal static class Schema
    {
        /// <summary>
        /// Moves every committed transaction from the <c>-wal</c> into the main file and truncates the <c>-wal</c>
        /// to zero bytes (#490), so a check after a migration reads the main file directly.
        /// https://www.sqlite.org/pragma.html#pragma_wal_checkpoint
        /// </summary>
        internal const string CheckpointTruncate = "PRAGMA wal_checkpoint(TRUNCATE);";

        // Bootstrap-only, one-time legacy detection — not part of the numbered migration list.
        // Runs before the current version is even known, since SchemaVersion itself is what the
        // numbered migration system depends on to know what to apply. Idempotent by construction:
        // once the split below has happened, sqlite_master no longer contains a table literally
        // named SchemaVersion, so this check is a no-op on every subsequent startup.
        internal const string LegacySchemaVersionExists =
            "SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = 'SchemaVersion';";

        // #155: the legacy, pre-#143 SchemaVersion table held one row per version, versions 1-4
        // (InitialSchema, ReseedGenres, ImportBatches, CreateAuditEntriesTable — v1.7.2's real,
        // shipped migration list). Versions 1-3 are genuinely Consumer-owned under the current split;
        // version 4 is Data-owned migration 1 (renumbered, since Data's own list starts fresh at 1).
        // A bare table rename (this project's original #143 approach) copied the raw stored version
        // number straight into System_SchemaVersion, which every later Data migration then read as
        // "already applied" purely by numeric coincidence with Data's own 1-4 — silently skipping
        // migrations 2-4 on any real v1.7.2 upgrade. Splitting explicitly, by hardcoded version
        // number, avoids this: no other historical shape of the legacy table has ever existed, since
        // nothing has shipped between v1.7.2 and the #143 split that introduced these two tables.
        internal const string SplitLegacySchemaVersionIntoConsumer =
            "INSERT INTO System_ConsumerSchemaVersion (Version, AppliedAt) " +
            "SELECT Version, AppliedAt FROM SchemaVersion WHERE Version IN (1, 2, 3);";
        internal const string SplitLegacySchemaVersionIntoData =
            "INSERT INTO System_SchemaVersion (Version, AppliedAt) " +
            "SELECT 1, AppliedAt FROM SchemaVersion WHERE Version = 4;";
        internal const string DropLegacySchemaVersionTable =
            "DROP TABLE SchemaVersion;";

        // Detects a completely empty database — zero tables of any kind, including the version
        // tables themselves. Used to decide whether a fresh database can take the one-step baseline
        // path instead of replaying migration history. Every table counts, the version tables
        // included: a database containing only an empty version table is not "empty" for baseline
        // purposes.
        internal const string AnyTableExists =
            "SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name NOT LIKE 'sqlite_%';";

        internal const string CreateDataVersionTable = "CREATE TABLE IF NOT EXISTS System_SchemaVersion (Version INTEGER NOT NULL, AppliedAt TEXT NOT NULL);";
        internal const string GetDataCurrentVersion  = "SELECT COALESCE(MAX(Version), 0) FROM System_SchemaVersion;";
        internal const string InsertDataVersion      = "INSERT INTO System_SchemaVersion (Version, AppliedAt) VALUES (@v, @at);";
        internal const string DeleteAllDataVersions  = "DELETE FROM System_SchemaVersion;";
        internal const string GetAllDataVersions     = "SELECT Version, AppliedAt FROM System_SchemaVersion;";

        internal const string CreateConsumerVersionTable = "CREATE TABLE IF NOT EXISTS System_ConsumerSchemaVersion (Version INTEGER NOT NULL, AppliedAt TEXT NOT NULL);";
        internal const string GetConsumerCurrentVersion  = "SELECT COALESCE(MAX(Version), 0) FROM System_ConsumerSchemaVersion;";
        internal const string InsertConsumerVersion      = "INSERT INTO System_ConsumerSchemaVersion (Version, AppliedAt) VALUES (@v, @at);";
        internal const string DeleteAllConsumerVersions  = "DELETE FROM System_ConsumerSchemaVersion;";
        internal const string GetAllConsumerVersions     = "SELECT Version, AppliedAt FROM System_ConsumerSchemaVersion;";
    }

    /// <summary>
    /// Version-tracking bookkeeping for the separate changelog database (#309, ADR 018) — its own
    /// <c>Changelog_SchemaVersion</c> table, independent of <see cref="Schema"/>'s
    /// <c>System_SchemaVersion</c>/<c>System_ConsumerSchemaVersion</c> (those track the main
    /// database only). Consumed by <see cref="Database.ChangelogDatabaseInitializer"/>.
    /// </summary>
    internal static class ChangelogSchema
    {
        // Same empty-database detection as Schema.AnyTableExists above, scoped to whichever
        // connection it runs against — reused as a factory-free constant since the changelog
        // database has no table-name overlap with the main database to disambiguate.
        internal const string AnyTableExists =
            "SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name NOT LIKE 'sqlite_%';";

        internal const string CreateVersionTable =
            "CREATE TABLE IF NOT EXISTS Changelog_SchemaVersion (Version INTEGER NOT NULL, AppliedAt TEXT NOT NULL);";
        internal const string GetCurrentVersion =
            "SELECT COALESCE(MAX(Version), 0) FROM Changelog_SchemaVersion;";
        internal const string InsertVersion =
            "INSERT INTO Changelog_SchemaVersion (Version, AppliedAt) VALUES (@v, @at);";
    }

    /// <summary>
    /// Content SQL for the separate changelog database's own <c>Changelog_Entry</c>/<c>Changelog_Line</c>
    /// tables (#309, ADR 018) — both the bulk refresh (write) SQL consumed by
    /// <see cref="Import.ChangelogSystemContentImporter"/> and the flattening read query consumed by
    /// <see cref="ChangelogWithLinesStrategy"/>/<see cref="Repositories.ChangelogReader"/>. Separate
    /// from <see cref="ChangelogSchema"/> — that class covers schema/version bookkeeping, this one
    /// covers the domain content itself.
    /// </summary>
    internal static class ChangelogContent
    {
        // Child before parent — FK enforcement (PRAGMA foreign_keys) is off by default on this
        // project's connections (only toggled on where a specific operation needs it), so deleting
        // Changelog_Entry first would silently orphan Changelog_Line rows rather than fail loudly.
        internal const string ClearLines      = "DELETE FROM Changelog_Line;";
        internal const string ClearChangelogs = "DELETE FROM Changelog_Entry;";

        /// <summary>
        /// Every <c>Changelog_Entry</c> row LEFT JOINed with its <c>Changelog_Line</c> children, flattened
        /// into <see cref="ChangelogLineRow"/> — a row with no lines still appears once, with every
        /// line-only column <c>NULL</c>. No language filter: the whole dataset (bounded by release
        /// count × line count, a handful of KB in practice) is pulled into memory once and grouped in
        /// C#, reusing <c>IChangelogService.GetForCulture</c>'s own normalise-then-fallback-to-en
        /// logic rather than duplicating it as a second SQL-side implementation.
        /// </summary>
        internal static string SelectAllWithLines() => $"""
            SELECT {IdClauses.SelectColumn("[c].[Id]", "ChangelogEntryId")},
                   [c].[Language], [c].[Version], [c].[Date], [c].[MachineTranslated],
                   [c].[QuoteText], [c].[QuoteAttribution],
                   [l].[Kind], [l].[AudienceKey], [l].[Value], [l].[SortOrder]
            FROM   [Changelog_Entry] [c]
            LEFT JOIN [Changelog_Line] [l] ON {IdClauses.Join("[l].[ChangelogEntryId]", "[c].[Id]")} AND [l].[IsDeleted] = 0
            WHERE  [c].[IsDeleted] = 0
            ORDER BY [c].[Language], [c].[Version], [l].[Kind], [l].[SortOrder]
            """;
    }

    /// <summary>JOIN fragment helpers — assembles INNER JOIN and LEFT JOIN clauses with bracket-quoted identifiers.</summary>
    /// <remarks>
    /// Parameters must always be compile-time string literals — never user input, never runtime strings.
    /// Bracket quoting is a defence-in-depth measure, not a licence to pass dynamic values.
    /// </remarks>
    internal static class Joins
    {
        /// <summary>Returns an INNER JOIN clause with all identifiers bracket-quoted.</summary>
        internal static string Inner(string rightTable, string rightAlias, string leftAlias, string leftKey, string rightKey)
            => $"INNER JOIN [{rightTable}] [{rightAlias}] ON [{leftAlias}].[{leftKey}] = [{rightAlias}].[{rightKey}]";

        /// <summary>Returns a LEFT JOIN clause with all identifiers bracket-quoted.</summary>
        internal static string Left(string rightTable, string rightAlias, string leftAlias, string leftKey, string rightKey)
            => $"LEFT JOIN [{rightTable}] [{rightAlias}] ON [{leftAlias}].[{leftKey}] = [{rightAlias}].[{rightKey}]";
    }

    /// <summary>Full query factory methods for join queries — assembled from <see cref="Joins"/> fragments.</summary>
    internal static class Queries
    {
        /// <summary>Canonical Widget-with-Owner join query — example of the <c>IJoinStrategy&lt;TResult&gt;</c> pattern.</summary>
        internal static string WidgetWithOwner() => $"""
            SELECT {IdClauses.SelectColumn("[w].[Id]", "WidgetId")}, [w].[Label],
                   [o].[Name] AS OwnerName
            FROM   [Widgets] [w]
            {Joins.Inner("Owners", "o", "w", "OwnerId", "Id")}
            WHERE  [w].[IsDeleted] = 0
            """;
    }

    /// <summary>
    /// Import_Batch table (formerly ImportBatches — #253/ADR 015). Never interacts with a
    /// consumer-defined entity — pure import/seed bookkeeping (which batch, when, by what policy,
    /// how many records, current lifecycle status), the same category as
    /// <c>SeedBatch</c>/<c>ManifestPolicy</c> (see ADR 004's consumer-entity-interaction test, issue
    /// #158).
    /// </summary>
    internal static class ImportBatches
    {
        // #212: built by reflecting over ImportBatch's own properties (Repositories.ReflectedColumnMetadata),
        // not hand-typed — never needs updating when a property is added, removed, or renamed on
        // ImportBatch, the same flexibility SELECT * provided, now combined with an explicit,
        // guard-visible column list. Every *Id-suffixed column found this way is wrapped via
        // IdClauses.SelectColumn. Not a const because this involves reflection + method calls, evaluated
        // once per process (ReflectedColumnMetadata caches per-Type internally).
        private static readonly string SelectColumns =
            Repositories.RepositorySql.BuildSelectColumns(Repositories.ReflectedColumnMetadata.For(typeof(Entities.ImportBatchEntity)));

        // ImportedAt has only whole-second precision, so two batches created within the same second
        // (routine in tests, and possible in fast-successive real API calls) tie under ORDER BY
        // ImportedAt DESC alone — SQLite does not guarantee a stable order for ties. ROWID DESC breaks
        // the tie deterministically in insertion order (a consumer's own strict batch-undo stack may
        // rely on this ordering being exact, not just "usually right" — found via a genuinely red test).
        // Column names come from ImportBatchEntity via nameof — see AppVersion below for the convention,
        // and for why the table name and every Dapper parameter name stay literal. `ROWID` is SQLite's own
        // pseudo-column rather than a property, so it stays literal too.
        private const string Table = "Import_Batch";

        internal static readonly string SelectAll =
            $"SELECT {SelectColumns} FROM {Table} WHERE {nameof(ImportBatchEntity.IsDeleted)} = 0 " +
            $"ORDER BY {nameof(ImportBatchEntity.ImportedAt)} DESC, ROWID DESC;";

        internal static readonly string SelectByType =
            $"SELECT {SelectColumns} FROM {Table} WHERE {nameof(ImportBatchEntity.IsDeleted)} = 0 AND {nameof(ImportBatchEntity.Type)} = @type " +
            $"ORDER BY {nameof(ImportBatchEntity.ImportedAt)} DESC, ROWID DESC;";

        // Case-insensitive (#210) via IdClauses — see docs/architecture-decisions/012-canonicalize-entity-ids-at-capture.md.
        internal static readonly string UpdateRecordCount =
            $"UPDATE {Table} SET {nameof(ImportBatchEntity.RecordCount)} = @count, {nameof(ImportBatchEntity.DateModified)} = @now " +
            $"WHERE {IdClauses.Equals(nameof(ImportBatchEntity.Id), "id")};";


        // #372: `DeleteAll` and `SelectAllIds` lived here. Both existed only for the reseed's
        // truncation — one to empty the table, the other to read the ids first so the alerts naming
        // those batches could be marked obsolete. A reseed imports and deletes nothing now, so neither
        // has a caller. Removed rather than kept: a `DeleteAll` sitting in the project's sanctioned SQL
        // home is an invitation to do the exact thing that was just taken out.

        // COUNT base — shared by CountPaged factory method below.
        private const string CountPagedBase = $"SELECT COUNT(*) FROM {Table} WHERE {nameof(ImportBatchEntity.IsDeleted)} = 0";

        /// <summary>Paginated batch listing (#251's own GET endpoint), newest first, with optional filters.</summary>
        internal static string SelectPaged(bool filterType, bool filterStatus)
            => $"SELECT {SelectColumns} FROM {Table} WHERE {nameof(ImportBatchEntity.IsDeleted)} = 0" +
               BuildWhere(filterType, filterStatus) +
               $" ORDER BY {nameof(ImportBatchEntity.ImportedAt)} DESC, ROWID DESC LIMIT @pageSize OFFSET @offset;";

        /// <summary>Total matching count for the paginated batch listing.</summary>
        internal static string CountPaged(bool filterType, bool filterStatus)
            => CountPagedBase + BuildWhere(filterType, filterStatus) + ";";

        // Type/Status comparisons are case-insensitive (project-wide convention — see CLAUDE.md's
        // "GUID/enum/id/Name/Title comparisons are case-insensitive by default").
        private static string BuildWhere(bool filterType, bool filterStatus)
        {
            List<string> parts = [with(2)];
            if (filterType)   parts.Add(TextClauses.Equals(nameof(ImportBatchEntity.Type), "type"));
            if (filterStatus) parts.Add(TextClauses.Equals(nameof(ImportBatchEntity.Status), "status"));
            return parts.Count > 0 ? " AND " + string.Join(" AND ", parts) : string.Empty;
        }
    }

    /// <summary>Audit_Entry table. INSERT is handled by Dapper.Contrib via <see cref="Repositories.AuditEntryWriter"/>.</summary>
    internal static class SystemAudit
    {
        // Column names come from AuditEntryEntity via nameof — see AppVersion below for the convention,
        // and for why the table name and every Dapper parameter name stay literal.
        private const string Table = "Audit_Entry";

        // Column list shared by SelectPaged and SelectInRange. Every id column is read through LOWER(...)
        // (ADR 012). Not a const because IdClauses.SelectColumn is a method call.
        private static readonly string SelectColumns =
            $"{IdClauses.SelectColumn(nameof(AuditEntryEntity.Id))}, {nameof(AuditEntryEntity.TableName)}, " +
            $"{IdClauses.SelectColumn(nameof(AuditEntryEntity.RecordId))}, {nameof(AuditEntryEntity.Operation)}, " +
            $"{nameof(AuditEntryEntity.Agent)}, {nameof(AuditEntryEntity.PerformedAt)}";

        /// <summary>Removes all audit entries.</summary>
        internal const string DeleteAll     = $"DELETE FROM {Table};";

        /// <summary>Removes audit entries for a specific table name. Case-insensitive (#216) — a
        /// lowercase <c>?table=</c> (the natural spelling given this endpoint's own JSON casing
        /// conventions) previously matched nothing and silently deleted zero rows, looking like
        /// success while doing nothing.</summary>
        internal static readonly string DeleteByTable = $"DELETE FROM {Table} WHERE {TextClauses.Equals(nameof(AuditEntryEntity.TableName), "table")};";

        // COUNT base — shared by CountPaged factory method below.
        private const string CountPagedBase = $"SELECT COUNT(*) FROM {Table}";

        /// <summary>
        /// Paginated audit entry listing, newest first, with optional filters. Every id column
        /// (<c>Id</c>, <c>RecordId</c>) is read through <c>LOWER(...)</c> — PK and FK alike, regardless
        /// of what C# type ultimately receives it — so a row written under any prior casing convention
        /// still renders consistently, without needing a data migration to re-case already-stored rows.
        /// </summary>
        internal static string SelectPaged(bool filterTable, bool filterRecordId)
            => $"SELECT {SelectColumns} FROM {Table}" +
               BuildWhere(filterTable, filterRecordId) +
               $" ORDER BY {nameof(AuditEntryEntity.PerformedAt)} DESC LIMIT @pageSize OFFSET @offset;";

        /// <summary>Total matching count for the audit list endpoint.</summary>
        internal static string CountPaged(bool filterTable, bool filterRecordId)
            => CountPagedBase + BuildWhere(filterTable, filterRecordId) + ";";

        // RecordId comparison is case-insensitive (#210): a caller's ?recordId= query-string value is
        // never canonicalized before reaching here — a mismatched-case value (any casing a client
        // happens to send) previously matched nothing. See
        // docs/architecture-decisions/012-canonicalize-entity-ids-at-capture.md.
        // TableName comparison is case-insensitive too (#216) — same reasoning as DeleteByTable above.
        private static string BuildWhere(bool filterTable, bool filterRecordId)
        {
            List<string> parts = [with(2)];
            if (filterTable)    parts.Add(TextClauses.Equals(nameof(AuditEntryEntity.TableName), "table"));
            if (filterRecordId) parts.Add(IdClauses.Equals(nameof(AuditEntryEntity.RecordId), "recordId"));
            return parts.Count > 0 ? " WHERE " + string.Join(" AND ", parts) : string.Empty;
        }

        /// <summary>
        /// Every audit entry within an optional date range, newest first, unpaginated (#249's bulk
        /// export endpoint — a caller already decided it wants the full set, not a page of it).
        /// </summary>
        internal static string SelectInRange(bool filterStart, bool filterEnd)
            => $"SELECT {SelectColumns} FROM {Table}" +
               BuildRangeWhere(filterStart, filterEnd) +
               $" ORDER BY {nameof(AuditEntryEntity.PerformedAt)} DESC;";

        /// <summary>Matching row count for <see cref="SelectInRange"/> — checked against the export row-count cap before assembling the response.</summary>
        internal static string CountInRange(bool filterStart, bool filterEnd)
            => CountPagedBase + BuildRangeWhere(filterStart, filterEnd) + ";";

        /// <summary>Earliest/latest <c>PerformedAt</c> across every audit entry — half of #249's date-range discovery endpoint (paired with <see cref="SystemChangeLog.SelectDateRange"/>).</summary>
        internal const string SelectDateRange =
            $"SELECT MIN({nameof(AuditEntryEntity.PerformedAt)}) AS Earliest, MAX({nameof(AuditEntryEntity.PerformedAt)}) AS Latest FROM {Table};";

        private static string BuildRangeWhere(bool filterStart, bool filterEnd)
        {
            List<string> parts = [with(2)];
            if (filterStart) parts.Add($"{nameof(AuditEntryEntity.PerformedAt)} >= @startDate");
            if (filterEnd)   parts.Add($"{nameof(AuditEntryEntity.PerformedAt)} <= @endDate");
            return parts.Count > 0 ? " WHERE " + string.Join(" AND ", parts) : string.Empty;
        }
    }

    /// <summary>Import_Action table. INSERT is handled by Dapper.Contrib via <see cref="Repositories.ImportActionWriter"/>.</summary>
    internal static class SystemImportActions
    {
        // Column names come from ImportActionEntity via nameof — see AppVersion below for the convention,
        // and for why the table name and every Dapper parameter name stay literal. `rowid` is SQLite's own
        // pseudo-column rather than a property, so it stays literal too.
        private const string Table = "Import_Action";

        // COUNT base — shared by CountPaged factory method below.
        private const string CountPagedBase = $"SELECT COUNT(*) FROM {Table}";

        // Column list shared by every SELECT below. Every id column (Id/BatchId/EntityId/
        // ExistingBatchId) is read through LOWER(...) — PK and FK alike, regardless of what C# type
        // ultimately receives it — so a row written before this project settled on its current casing
        // convention still renders consistently, without needing a data migration to re-case
        // already-stored rows. Not a const because IdClauses.SelectColumn is a method call.
        private static readonly string SelectColumns =
            $"{IdClauses.SelectColumn(nameof(ImportActionEntity.Id))}, {IdClauses.SelectColumn(nameof(ImportActionEntity.BatchId))}, " +
            $"{nameof(ImportActionEntity.ActionType)}, {nameof(ImportActionEntity.EntityType)}, " +
            $"{IdClauses.SelectColumn(nameof(ImportActionEntity.EntityId))}, {IdClauses.SelectColumn(nameof(ImportActionEntity.ExistingBatchId))}, " +
            $"{nameof(ImportActionEntity.ExistingValue)}, {nameof(ImportActionEntity.IncomingValue)}, {nameof(ImportActionEntity.AppliedPolicy)}, " +
            $"{nameof(ImportActionEntity.Status)}, {nameof(ImportActionEntity.MergedFields)}, {nameof(ImportActionEntity.OriginalDecision)}, " +
            $"{nameof(ImportActionEntity.MarkCompletenessAs)}, {nameof(ImportActionEntity.DetectedAt)}, {nameof(ImportActionEntity.AppliedAt)}, " +
            $"{nameof(ImportActionEntity.DiscardedAt)}";

        /// <summary>Paginated action listing, newest first, with optional filters.</summary>
        internal static string SelectPaged(bool filterBatchId, bool filterStatus, bool filterEntityType = false)
            => $"SELECT {SelectColumns} FROM {Table}" +
               BuildWhere(filterBatchId, filterStatus, filterEntityType) +
               $" ORDER BY {nameof(ImportActionEntity.DetectedAt)} DESC LIMIT @pageSize OFFSET @offset;";

        /// <summary>Total matching count for the action list endpoint.</summary>
        internal static string CountPaged(bool filterBatchId, bool filterStatus, bool filterEntityType = false)
            => CountPagedBase + BuildWhere(filterBatchId, filterStatus, filterEntityType) + ";";

        /// <summary>
        /// Single-action lookup by Id (#154's decide/undo/apply/discard flows). Case-insensitive
        /// (#210) — found live during the IdClauses refactor: this was declared as a property, not a
        /// field, which meant it silently evaded every guard test's reflection-based enumeration
        /// (both scanned only <c>GetFields</c>) despite being a real, reachable comparison via
        /// <see cref="Repositories.ImportActionReader"/>'s own <c>GetByIdAsync</c>. Fixed here, and the
        /// guard tests' reflection was widened to scan properties too so this class of gap can't
        /// recur — see <c>EnumerateSqlConstants</c> in both <c>SqlQueryGuardTests</c> files.
        /// </summary>
        internal static string SelectById =>
            $"SELECT {SelectColumns} FROM {Table} WHERE {IdClauses.Equals(nameof(ImportActionEntity.Id), "id")};";

        /// <summary>
        /// Every action sharing a BatchId, any status — #154's apply-batch readiness check needs the
        /// complete set, not a page. Case-insensitive as a defence-in-depth measure even though stored
        /// <c>BatchId</c> values and .NET's default <c>Guid</c> serialization are both lowercase today
        /// (ADR 012, <see cref="Helpers.GuidExtensions.ToCanonicalId"/>) — a caller round-tripping the
        /// batch id straight from a response should still match regardless of casing.
        /// <c>ORDER BY rowid</c> makes the result deterministic and matches insertion order — the
        /// same reasoning as <see cref="Repositories.ImportActionWriter"/>'s sequential writes,
        /// and load-bearing for a consumer whose <c>applyResolvedAction</c> callback (called once per
        /// action, in whatever order this query returns) may need one action's row to already exist
        /// when a later action in the same batch defensively references it. Relying on insertion order
        /// here is only safe because <c>WriteManyAsync</c> inserts sequentially, in the exact order a
        /// consumer's planner produced — never reordered, never bulk/set-based.
        /// </summary>
        internal static string SelectAllForBatch =>
            $"SELECT {SelectColumns} FROM {Table} WHERE {IdClauses.Equals(nameof(ImportActionEntity.BatchId), "batchId")} ORDER BY rowid ASC;";

        /// <summary>
        /// Stages a per-field decision (#154) — Status→Decided, MergedFields holds the decision
        /// payload. Idempotent: resubmitting overwrites the prior decision.
        /// <c>MarkCompletenessAs</c> (#165) is always written, including <c>NULL</c> — resubmitting
        /// a decide call without the override must clear a previously-set one, not leave it stale.
        /// <c>OriginalDecision</c> (#163) is always written too, including <c>NULL</c> — it stores the
        /// caller's actual per-field <c>Keep</c>/<c>Replace</c>/<c>Custom</c> choices (serialized),
        /// separately from <c>MergedFields</c>'s resolved value, so a later export can show exactly
        /// what was decided rather than inferring it from the resolved value alone.
        /// </summary>
        // Case-insensitive (#210) via IdClauses — see docs/architecture-decisions/012-canonicalize-entity-ids-at-capture.md.
        internal static readonly string MarkDecided =
            $"UPDATE {Table} SET {nameof(ImportActionEntity.Status)} = @status, {nameof(ImportActionEntity.MergedFields)} = @mergedFields, " +
            $"{nameof(ImportActionEntity.MarkCompletenessAs)} = @markCompletenessAs, {nameof(ImportActionEntity.OriginalDecision)} = @originalDecision, " +
            $"{nameof(ImportActionEntity.DateModified)} = @dateModified WHERE {IdClauses.Equals(nameof(ImportActionEntity.Id), "id")};";

        /// <summary>Reverts a staged decision back to Pending (#154's undo-before-apply) — clears MergedFields. Case-insensitive — see <see cref="MarkDecided"/>.</summary>
        internal static readonly string ClearDecision =
            $"UPDATE {Table} SET {nameof(ImportActionEntity.Status)} = @status, {nameof(ImportActionEntity.MergedFields)} = NULL, " +
            $"{nameof(ImportActionEntity.DateModified)} = @dateModified WHERE {IdClauses.Equals(nameof(ImportActionEntity.Id), "id")};";

        /// <summary>Marks an action applied once its batch has been applied (#154) — AppliedAt set. Case-insensitive — see <see cref="MarkDecided"/>.</summary>
        internal static readonly string MarkApplied =
            $"UPDATE {Table} SET {nameof(ImportActionEntity.Status)} = @status, {nameof(ImportActionEntity.AppliedAt)} = @appliedAt, " +
            $"{nameof(ImportActionEntity.DateModified)} = @dateModified WHERE {IdClauses.Equals(nameof(ImportActionEntity.Id), "id")};";

        /// <summary>
        /// Marks discarded, in one statement, every action sharing a BatchId that is not already terminal
        /// (#154, #389) — DiscardedAt set.
        /// <para>
        /// <c>Applied</c> rows are left alone. <see cref="Import.ImportActionResolutionCoordinator.DiscardBatchAsync"/>
        /// refuses any batch holding applied real work, so the only ones that reach this statement are
        /// plan-time no-ops (<see cref="Enums.ImportActionKindExtensions.IsPlanTimeNoOp"/>), which nothing
        /// was ever written for and a discard has nothing of to undo. A row already carrying the status being
        /// set — <c>@status</c>, <c>Discarded</c> — keeps its original <c>DiscardedAt</c>.
        /// </para>
        /// Case-insensitive — see <see cref="SelectAllForBatch"/>.
        /// </summary>
        internal static readonly string MarkBatchDiscarded =
            $"UPDATE {Table} SET {nameof(ImportActionEntity.Status)} = @status, {nameof(ImportActionEntity.DiscardedAt)} = @discardedAt, " +
            $"{nameof(ImportActionEntity.DateModified)} = @dateModified WHERE {IdClauses.Equals(nameof(ImportActionEntity.BatchId), "batchId")} " +
            $"AND NOT ({TextClauses.Equals(nameof(ImportActionEntity.Status), "applied")}) " +
            $"AND NOT ({TextClauses.Equals(nameof(ImportActionEntity.Status), "status")});";

        /// <summary>
        /// Hard-deletes every action sharing a BatchId (#249) — the conflict-resolution-data purge,
        /// once a batch's resolution-tracking rows have served their purpose (zero pending actions).
        /// Unlike <see cref="MarkBatchDiscarded"/>, this genuinely removes the rows; there is no
        /// soft-delete concept for <c>Import_Action</c>. Case-insensitive — see <see cref="SelectAllForBatch"/>.
        /// </summary>
        internal static readonly string DeleteByBatchId =
            $"DELETE FROM {Table} WHERE {IdClauses.Equals(nameof(ImportActionEntity.BatchId), "batchId")};";

        /// <summary>
        /// Case-insensitive on every filter — see <see cref="SelectAllForBatch"/>'s remark for why
        /// <c>BatchId</c> needs it; <c>Status</c>/<c>EntityType</c> need the same treatment because
        /// they arrive as raw query-string values (e.g. <c>?status=pending</c>), and a caller's
        /// casing is never guaranteed to match the enum member name's exact casing as stored.
        /// </summary>
        private static string BuildWhere(bool filterBatchId, bool filterStatus, bool filterEntityType)
        {
            List<string> parts = [with(3)];
            if (filterBatchId)    parts.Add(IdClauses.Equals(nameof(ImportActionEntity.BatchId), "batchId"));
            if (filterStatus)     parts.Add(TextClauses.Equals(nameof(ImportActionEntity.Status), "status"));
            if (filterEntityType) parts.Add(TextClauses.Equals(nameof(ImportActionEntity.EntityType), "entityType"));
            return parts.Count > 0 ? " WHERE " + string.Join(" AND ", parts) : string.Empty;
        }
    }

    /// <summary>Audit_Change table. INSERT is handled by Dapper.Contrib via <see cref="Repositories.ChangeWriter"/>.</summary>
    internal static class SystemChangeLog
    {
        // Column names come from ChangeEntity via nameof — see AppVersion below for the convention, and
        // for why the table name and every Dapper parameter name stay literal.
        private const string Table = "Audit_Change";

        // Column list shared by SelectByEntity and SelectInRange. InitiatedById is deliberately not
        // wrapped in LOWER(...) — see SelectByEntity. Not a const because IdClauses.SelectColumn is a method call.
        private static readonly string SelectColumns =
            $"{IdClauses.SelectColumn(nameof(ChangeEntity.Id))}, {nameof(ChangeEntity.EntityType)}, {IdClauses.SelectColumn(nameof(ChangeEntity.EntityId))}, " +
            $"{nameof(ChangeEntity.InitiatedByType)}, {nameof(ChangeEntity.InitiatedById)}, {nameof(ChangeEntity.Action)}, {nameof(ChangeEntity.Field)}, " +
            $"{nameof(ChangeEntity.OldValue)}, {nameof(ChangeEntity.NewValue)}, {nameof(ChangeEntity.OccurredAt)}";

        /// <summary>Removes all change-log rows.</summary>
        internal const string DeleteAll = $"DELETE FROM {Table};";

        /// <summary>
        /// Every change-log entry for a single entity, newest first. <c>EntityId</c> comparison is
        /// case-insensitive (#210) — same reasoning as every other id column in this codebase, applied
        /// even though no endpoint currently exposes this reader over HTTP; <c>ISystemChangeLogReader
        /// .GetHistoryAsync</c> is a real, DI-registered reader regardless. <c>EntityId</c> is also read
        /// through <c>LOWER(...)</c> in the SELECT list — the same read-time presentation-normalization
        /// mechanism as <c>Sql.SystemAudit.SelectPaged</c>/<c>Sql.SystemImportActions.SelectColumns</c>
        /// (ADR 012). <c>InitiatedById</c> is deliberately NOT wrapped: unlike <c>EntityId</c>, which is
        /// always an id, <c>InitiatedById</c> is polymorphic (an import batch UUID, an HTTP route, or an
        /// enrichment provider name — see <see cref="Entities.ChangeEntity.InitiatedById"/>), and
        /// forcing it lowercase would corrupt meaningful casing in the non-id cases. <c>EntityType</c>
        /// is case-insensitive too (#216) — same class of gap as <c>EntityId</c> on this very query,
        /// found during a comprehensive audit before any endpoint ever exposed this reader.
        /// </summary>
        internal static readonly string SelectByEntity =
            $"SELECT {SelectColumns} " +
            $"FROM {Table} WHERE {TextClauses.Equals(nameof(ChangeEntity.EntityType), "entityType")} AND {IdClauses.Equals(nameof(ChangeEntity.EntityId), "entityId")} " +
            $"ORDER BY {nameof(ChangeEntity.OccurredAt)} DESC;";

        // COUNT base — shared by CountInRange factory method below.
        private const string CountInRangeBase = $"SELECT COUNT(*) FROM {Table}";

        /// <summary>
        /// Every change-log row within an optional date range, newest first, unpaginated (#249's bulk
        /// export endpoint — paired with <see cref="SystemAudit.SelectInRange"/>). <c>InitiatedById</c>
        /// is deliberately not wrapped, same reasoning as <see cref="SelectByEntity"/>.
        /// </summary>
        internal static string SelectInRange(bool filterStart, bool filterEnd)
            => $"SELECT {SelectColumns} FROM {Table}" +
               BuildRangeWhere(filterStart, filterEnd) +
               $" ORDER BY {nameof(ChangeEntity.OccurredAt)} DESC;";

        /// <summary>Matching row count for <see cref="SelectInRange"/> — checked against the export row-count cap before assembling the response.</summary>
        internal static string CountInRange(bool filterStart, bool filterEnd)
            => CountInRangeBase + BuildRangeWhere(filterStart, filterEnd) + ";";

        /// <summary>Earliest/latest <c>OccurredAt</c> across every change-log row — half of #249's date-range discovery endpoint (paired with <see cref="SystemAudit.SelectDateRange"/>).</summary>
        internal const string SelectDateRange =
            $"SELECT MIN({nameof(ChangeEntity.OccurredAt)}) AS Earliest, MAX({nameof(ChangeEntity.OccurredAt)}) AS Latest FROM {Table};";

        private static string BuildRangeWhere(bool filterStart, bool filterEnd)
        {
            List<string> parts = [with(2)];
            if (filterStart) parts.Add($"{nameof(ChangeEntity.OccurredAt)} >= @startDate");
            if (filterEnd)   parts.Add($"{nameof(ChangeEntity.OccurredAt)} <= @endDate");
            return parts.Count > 0 ? " WHERE " + string.Join(" AND ", parts) : string.Empty;
        }
    }

    /// <summary>
    /// Import_SourceFileOverride table (#153). INSERT/UPDATE are handled by Dapper.Contrib via
    /// <see cref="Repositories.SourceFileOverrideRegistry"/>; only the lookup needs hand-written SQL.
    /// </summary>
    internal static class SystemSourceFileOverrides
    {
        /// <summary>
        /// The one row for a given (FileName, Origin) pair, if a generated override has ever been
        /// registered for it. Case-insensitive on both — a filename/origin round-tripped through a
        /// caller is never guaranteed to match the exact casing originally stored.
        /// </summary>
        internal static readonly string SelectByFileNameAndOrigin =
            $"SELECT {IdClauses.SelectColumn("Id")}, FileName, Origin, ContentHash, {IdClauses.SelectColumn("SourceBatchId")}, DateCreated, DateModified, DateDeleted, IsDeleted " +
            $"FROM Import_SourceFileOverride WHERE {TextClauses.Equals("FileName", "fileName")} AND {TextClauses.Equals("Origin", "origin")} AND IsDeleted = 0;";
    }

    /// <summary>
    /// Import_FileResource/Import_FileResourceLine/Import_FileResourceBatch tables (#251). INSERT of
    /// the parent row and its line rows are handled by Dapper.Contrib via
    /// <see cref="Repositories.SqliteFileResourceRepository"/>; hand-written SQL covers the dedup
    /// lookup, ordered line read, download read, and the per-FileName prune sweep.
    /// </summary>
    internal static class FileResources
    {
        // Column names come from FileResourceEntity, FileResourceLineEntity and FileResourceBatchEntity via
        // nameof — see AppVersion below for the convention, and for why table names, the `fr`/`frb` alias
        // prefixes and every Dapper parameter name stay literal. `rowid` is SQLite's own pseudo-column
        // rather than a property, so it stays literal too.
        private const string Table      = "Import_FileResource";
        private const string LineTable  = "Import_FileResourceLine";
        private const string BatchTable = "Import_FileResourceBatch";

        // Column list shared by SelectByContentHash and SelectById. Not a const because
        // IdClauses.SelectColumn is a method call.
        private static readonly string SelectColumns =
            $"{IdClauses.SelectColumn(nameof(FileResourceEntity.Id))}, {nameof(FileResourceEntity.FileName)}, {nameof(FileResourceEntity.OriginalFolderPath)}, " +
            $"{nameof(FileResourceEntity.Origin)}, {nameof(FileResourceEntity.HomeDirectoryKey)}, {nameof(FileResourceEntity.ContentHash)}, " +
            $"{nameof(FileResourceEntity.LineEnding)}, {nameof(FileResourceEntity.EndsWithTrailingNewline)}, {nameof(FileResourceEntity.Converter)}, " +
            $"{nameof(FileResourceEntity.ConverterOptions)}, {nameof(FileResourceEntity.FirstSeenAtUtc)}, {nameof(FileResourceEntity.LastSeenAtUtc)}, " +
            $"{nameof(FileResourceEntity.DateCreated)}, {nameof(FileResourceEntity.DateModified)}, {nameof(FileResourceEntity.DateDeleted)}, " +
            $"{nameof(FileResourceEntity.IsDeleted)}";

        /// <summary>The one row for a given content hash, if this exact content has been captured before.</summary>
        internal static readonly string SelectByContentHash =
            $"SELECT {SelectColumns} " +
            $"FROM {Table} WHERE {nameof(FileResourceEntity.ContentHash)} = @contentHash AND {nameof(FileResourceEntity.IsDeleted)} = 0;";

        /// <summary>A single file resource by id, for the download endpoint. Case-insensitive per this project's id-comparison convention.</summary>
        internal static readonly string SelectById =
            $"SELECT {SelectColumns} " +
            $"FROM {Table} WHERE {IdClauses.Equals(nameof(FileResourceEntity.Id), "id")} AND {nameof(FileResourceEntity.IsDeleted)} = 0;";

        /// <summary>
        /// Touches an existing row's LastSeenAtUtc/DateModified and overwrites Converter/ConverterOptions
        /// with the latest capture's values — content already captured, seen again, possibly under
        /// different converter settings than last time (see FileResourceMigrations' own correction note).
        /// </summary>
        internal static readonly string UpdateLastSeenAtUtc =
            $"UPDATE {Table} SET {nameof(FileResourceEntity.LastSeenAtUtc)} = @lastSeenAtUtc, {nameof(FileResourceEntity.Converter)} = @converter, " +
            $"{nameof(FileResourceEntity.ConverterOptions)} = @converterOptions, {nameof(FileResourceEntity.DateModified)} = @dateModified " +
            $"WHERE {IdClauses.Equals(nameof(FileResourceEntity.Id), "id")};";

        /// <summary>Every line of a file resource's content, in order — used to reconstruct it.</summary>
        internal static readonly string SelectLinesByFileResourceId =
            $"SELECT {IdClauses.SelectColumn(nameof(FileResourceLineEntity.Id))}, {IdClauses.SelectColumn(nameof(FileResourceLineEntity.FileResourceId))}, " +
            $"{nameof(FileResourceLineEntity.LineNumber)}, {nameof(FileResourceLineEntity.Text)}, {nameof(FileResourceLineEntity.DateCreated)}, " +
            $"{nameof(FileResourceLineEntity.DateModified)}, {nameof(FileResourceLineEntity.DateDeleted)}, {nameof(FileResourceLineEntity.IsDeleted)} " +
            $"FROM {LineTable} WHERE {IdClauses.Equals(nameof(FileResourceLineEntity.FileResourceId), "fileResourceId")} " +
            $"AND {nameof(FileResourceLineEntity.IsDeleted)} = 0 ORDER BY {nameof(FileResourceLineEntity.LineNumber)};";

        /// <summary>
        /// Ids of every Import_FileResource row beyond the <c>keepPerFile</c> most-recently-seen
        /// (by LastSeenAtUtc) distinct rows per FileName — the set a prune sweep hard-deletes.
        /// Secondary sort on the table's own implicit <c>rowid</c> (insertion order) breaks ties —
        /// LastSeenAtUtc has only second-level precision (SafeValue.TimestampFormat), so two writes
        /// within the same second would otherwise leave SQLite's own tie-break order unspecified.
        /// </summary>
        internal static readonly string SelectIdsBeyondRetentionPerFileName =
            $"SELECT {IdClauses.SelectColumn(nameof(FileResourceEntity.Id))} FROM (" +
            $"  SELECT {IdClauses.SelectColumn(nameof(FileResourceEntity.Id))}, ROW_NUMBER() OVER (PARTITION BY {nameof(FileResourceEntity.FileName)} " +
            $"ORDER BY {nameof(FileResourceEntity.LastSeenAtUtc)} DESC, rowid DESC) AS rn " +
            $"  FROM {Table} WHERE {nameof(FileResourceEntity.IsDeleted)} = 0" +
            ") WHERE rn > @keepPerFile;";

        /// <summary>
        /// Hard-deletes the given Import_FileResource rows — relies on the schema's own
        /// ON DELETE CASCADE to remove the matching Import_FileResourceLine/Import_FileResourceBatch
        /// rows, which requires the issuing connection to have foreign_keys = ON (the caller's
        /// responsibility; off by default per connection).
        /// </summary>
        internal static readonly string DeleteByIds =
            $"DELETE FROM {Table} WHERE {IdClauses.In(nameof(FileResourceEntity.Id), "ids")};";

        /// <summary>Ids of every batch a file resource is linked to, most recent first — the detail endpoint's <c>linkedBatchIds</c>.</summary>
        internal static readonly string SelectBatchIdsForFileResource =
            $"SELECT {IdClauses.SelectColumn(nameof(FileResourceBatchEntity.ImportBatchId))} FROM {BatchTable} " +
            $"WHERE {IdClauses.Equals(nameof(FileResourceBatchEntity.FileResourceId), "fileResourceId")} AND {nameof(FileResourceBatchEntity.IsDeleted)} = 0 " +
            $"ORDER BY {nameof(FileResourceBatchEntity.ImportedAt)} DESC;";

        // COUNT base — shared by CountPage factory method below. Aliased "fr" even without a join, so
        // CountPage and SelectPage below can share the same BuildWhere.
        private const string CountPageBase = $"SELECT COUNT(*) FROM {Table} fr WHERE fr.{nameof(FileResourceEntity.IsDeleted)} = 0";

        /// <summary>Total matching count for the paginated file-resource listing.</summary>
        internal static string CountPage(bool filterFileName, bool filterOrigin)
            => CountPageBase + BuildWhere(filterFileName, filterOrigin) + ";";

        /// <summary>
        /// Paginated file-resource listing (#251's own GET endpoint) with each row's linked-batch count.
        /// Deliberately a correlated scalar subquery, not an outer join with a row-grouping clause — the
        /// latter is exactly the aggregate-plus-grouping shape <c>SqlAggregateGuard</c> flags for
        /// CVE-2025-6965 review (see docs/sql-safety.md), and a per-row scalar subquery avoids the
        /// question entirely (no grouping clause anywhere in the statement) while still costing one
        /// index-backed lookup per row, the same as the join would — chosen to sidestep the guard rather
        /// than argue past it. Avoids the N+1 a separate follow-up query per row would cost (matching
        /// #195's own N+1-avoidance rule for pagination generally). No line content — that stays on the
        /// dedicated download endpoint.
        /// </summary>
        internal static string SelectPage(bool filterFileName, bool filterOrigin)
            => $"SELECT {IdClauses.SelectColumn($"fr.{nameof(FileResourceEntity.Id)}")}, fr.{nameof(FileResourceEntity.FileName)}, " +
               $"fr.{nameof(FileResourceEntity.OriginalFolderPath)}, fr.{nameof(FileResourceEntity.Origin)}, fr.{nameof(FileResourceEntity.HomeDirectoryKey)}, " +
               $"fr.{nameof(FileResourceEntity.ContentHash)}, fr.{nameof(FileResourceEntity.LineEnding)}, fr.{nameof(FileResourceEntity.EndsWithTrailingNewline)}, " +
               $"fr.{nameof(FileResourceEntity.Converter)}, fr.{nameof(FileResourceEntity.ConverterOptions)}, " +
               $"fr.{nameof(FileResourceEntity.FirstSeenAtUtc)}, fr.{nameof(FileResourceEntity.LastSeenAtUtc)}, " +
               $"(SELECT COUNT(*) FROM {BatchTable} frb " +
               $"WHERE {IdClauses.Join($"frb.{nameof(FileResourceBatchEntity.FileResourceId)}", $"fr.{nameof(FileResourceEntity.Id)}")} " +
               $"AND frb.{nameof(FileResourceBatchEntity.IsDeleted)} = 0) AS LinkedBatchCount " +
               $"FROM {Table} fr " +
               $"WHERE fr.{nameof(FileResourceEntity.IsDeleted)} = 0" + BuildWhere(filterFileName, filterOrigin) +
               $" ORDER BY fr.{nameof(FileResourceEntity.FileName)} ASC, fr.{nameof(FileResourceEntity.LastSeenAtUtc)} DESC LIMIT @pageSize OFFSET @offset;";

        // FileName/Origin comparisons are case-insensitive (project-wide convention).
        private static string BuildWhere(bool filterFileName, bool filterOrigin)
        {
            List<string> parts = [with(2)];
            if (filterFileName) parts.Add(TextClauses.Equals($"fr.{nameof(FileResourceEntity.FileName)}", "fileName"));
            if (filterOrigin)   parts.Add(TextClauses.Equals($"fr.{nameof(FileResourceEntity.Origin)}", "origin"));
            return parts.Count > 0 ? " AND " + string.Join(" AND ", parts) : string.Empty;
        }
    }

    /// <summary>System_Notification table (#278). INSERT is handled by Dapper.Contrib via <see cref="Repositories.NotificationWriter"/>.</summary>
    internal static class Notifications
    {
        // Column names come from the entities via nameof, the same convention as AppVersion below and for
        // the same reason: the property name is the column name, so a rename propagates here. The table
        // and alias prefixes, the JSON path, and every Dapper parameter name stay literal — see AppVersion
        // for why none of those can come from a constant that ties both ends together.
        private const string Table = "System_Notification";

        /// <summary>
        /// #319: Title/Body resolve to the requested language's translation when one exists, falling
        /// back per field to the notification's own original text. Mirrors <c>Sql.Quotes.SelectBase</c>
        /// exactly, including the <c>EffectiveLanguage</c> <c>CASE</c>.
        /// <para>
        /// <c>@lang</c> must be bound on every query using this projection — <see langword="null"/>
        /// when no language is requested, exactly as the quote queries do.
        /// </para>
        /// </summary>
        private static readonly string SelectColumns =
            $"{IdClauses.SelectColumn("n." + nameof(NotificationEntity.Id), nameof(NotificationEntity.Id))}, n.{nameof(NotificationEntity.Type)}, " +
            $"COALESCE(t.{nameof(NotificationTranslationEntity.Title)}, n.{nameof(NotificationEntity.Title)}) AS {nameof(NotificationEntity.Title)}, " +
            $"COALESCE(t.{nameof(NotificationTranslationEntity.Body)},  n.{nameof(NotificationEntity.Body)})  AS {nameof(NotificationEntity.Body)}, " +
            $"n.{nameof(NotificationEntity.Metadata)}, n.{nameof(NotificationEntity.MetadataKind)}, " +
            $"{IdClauses.SelectColumn("n." + nameof(NotificationEntity.AppVersionId), nameof(NotificationEntity.AppVersionId))}, " +
            $"n.{nameof(NotificationEntity.ExpiresAt)}, n.{nameof(NotificationEntity.IsDismissed)}, n.{nameof(NotificationEntity.DismissedAt)}, " +
            $"n.{nameof(NotificationEntity.DismissTriggerKey)}, n.{nameof(NotificationEntity.DismissReason)}, n.{nameof(NotificationEntity.Resolution)}, " +
            $"n.{nameof(NotificationEntity.DateCreated)}, n.{nameof(NotificationEntity.DateModified)}, n.{nameof(NotificationEntity.DateDeleted)}, " +
            $"n.{nameof(NotificationEntity.IsDeleted)}, n.{nameof(NotificationEntity.OriginalLanguage)}, " +
            $"CASE WHEN t.{nameof(NotificationTranslationEntity.Body)} IS NOT NULL THEN LOWER(@lang) " +
            $"ELSE n.{nameof(NotificationEntity.OriginalLanguage)} END AS {nameof(NotificationEntity.EffectiveLanguage)}";

        // TextClauses.Equals on Language rather than a hand-written LOWER(...) = LOWER(...): a
        // translation's Language is never canonicalised at capture, so the SQL side needs its own wrap
        // even though InputValidation.TryNormalizeLang already lowercases the request's value.
        private static readonly string FromWithTranslation =
            $"FROM {Table} n " +
            "LEFT JOIN System_NotificationTranslation t " +
            $"ON {IdClauses.Join("t." + nameof(NotificationTranslationEntity.NotificationId), "n." + nameof(NotificationEntity.Id))} " +
            $"AND {TextClauses.Equals("t." + nameof(NotificationTranslationEntity.Language), "lang")} " +
            $"AND t.{nameof(NotificationTranslationEntity.IsDeleted)} = 0";

        /// <summary>
        /// Undismissed, unexpired, non-deleted notifications, newest first — the set surfaced in the
        /// startup modals. <c>@now</c> must be formatted with <see cref="Models.SafeDateValue.TimestampFormat"/>
        /// to sort/compare correctly against the TEXT-stored <c>ExpiresAt</c> column.
        /// </summary>
        internal static readonly string SelectActive =
            $"SELECT {SelectColumns} {FromWithTranslation} " +
            $"WHERE n.{nameof(NotificationEntity.IsDismissed)} = 0 AND n.{nameof(NotificationEntity.IsDeleted)} = 0 " +
            $"AND (n.{nameof(NotificationEntity.ExpiresAt)} IS NULL OR n.{nameof(NotificationEntity.ExpiresAt)} > @now) " +
            $"ORDER BY n.{nameof(NotificationEntity.DateCreated)} DESC;";

        /// <summary>Full notification history (including dismissed/expired), paginated, newest first — backs the REST list endpoint and the Blazor Notifications page.</summary>
        internal static readonly string SelectPage =
            $"SELECT {SelectColumns} {FromWithTranslation} WHERE n.{nameof(NotificationEntity.IsDeleted)} = 0 " +
            $"ORDER BY n.{nameof(NotificationEntity.DateCreated)} DESC LIMIT @pageSize OFFSET @offset;";

        /// <summary>Total non-deleted row count, for <see cref="SelectPage"/>'s pagination envelope.</summary>
        internal const string CountAll = $"SELECT COUNT(*) FROM {Table} WHERE {nameof(NotificationEntity.IsDeleted)} = 0;";

        /// <summary>
        /// Every non-deleted notification of one metadata kind, dismissed and expired included, newest
        /// first (#369) — how a caller recovers what a notification recorded about something that has
        /// since gone. Binds <c>@kind</c> and <c>@lang</c>.
        /// </summary>
        internal static readonly string SelectByMetadataKind =
            $"SELECT {SelectColumns} {FromWithTranslation} " +
            $"WHERE n.{nameof(NotificationEntity.IsDeleted)} = 0 " +
            $"AND {TextClauses.Equals("n." + nameof(NotificationEntity.MetadataKind), "kind")} " +
            $"ORDER BY n.{nameof(NotificationEntity.DateCreated)} DESC;";

        /// <summary>Single-notification lookup by Id — backs the dismiss endpoint's existence check.</summary>
        internal static readonly string SelectById =
            $"SELECT {SelectColumns} {FromWithTranslation} WHERE {IdClauses.Equals("n." + nameof(NotificationEntity.Id), "id")};";

        /// <summary>
        /// Marks one notification dismissed by Id, recording why (#304). Idempotent — dismissing an
        /// already-dismissed row is a no-op in effect, not an error.
        /// </summary>
        internal static readonly string UpdateDismissById =
            $"UPDATE {Table} SET {nameof(NotificationEntity.IsDismissed)} = 1, {nameof(NotificationEntity.DismissedAt)} = @dismissedAt, " +
            $"{nameof(NotificationEntity.DismissReason)} = @dismissReason, {nameof(NotificationEntity.DateModified)} = @dateModified " +
            $"WHERE {IdClauses.Equals(nameof(NotificationEntity.Id), "id")};";

        /// <summary>
        /// Marks every active (undismissed, non-deleted) notification carrying a given
        /// <c>DismissTriggerKey</c> as dismissed — #278's "dismiss on related action" mechanism.
        /// A no-op (zero rows affected) when nothing matches. Case-insensitive, matching this
        /// project's project-wide enum-comparison convention.
        /// </summary>
        internal static readonly string UpdateDismissByTrigger =
            $"UPDATE {Table} SET {nameof(NotificationEntity.IsDismissed)} = 1, {nameof(NotificationEntity.DismissedAt)} = @dismissedAt, " +
            $"{nameof(NotificationEntity.DismissReason)} = @dismissReason, {nameof(NotificationEntity.Resolution)} = @resolution, " +
            $"{nameof(NotificationEntity.DateModified)} = @dateModified " +
            $"WHERE {nameof(NotificationEntity.IsDismissed)} = 0 AND {nameof(NotificationEntity.IsDeleted)} = 0 " +
            $"AND {TextClauses.Equals(nameof(NotificationEntity.DismissTriggerKey), "trigger")};";

        /// <summary>
        /// Dismisses only those active notifications that carry <c>DismissTriggerKey</c> <b>and</b> name
        /// a specific batch in their own metadata payload (#303).
        /// <para>
        /// The trigger alone cannot select here, which is the whole reason this query exists:
        /// <see cref="UpdateDismissByTrigger"/> clears every row carrying the trigger, so with two files
        /// each leaving a batch awaiting review, resolving one batch would wipe the other's alert too.
        /// The batch id in the payload is the selector; the trigger stays the classifier.
        /// </para>
        /// <para>
        /// <c>json_extract</c> rather than a <c>LIKE</c> over the raw column: the payload is JSON this
        /// project writes and reads through typed DTOs, and a substring match would also hit a batch id
        /// that merely appeared inside some other field. The comparison is case-insensitive per this
        /// project's id-comparison convention.
        /// </para>
        /// </summary>
        internal static readonly string UpdateDismissByTriggerAndBatch =
            $"UPDATE {Table} SET {nameof(NotificationEntity.IsDismissed)} = 1, {nameof(NotificationEntity.DismissedAt)} = @dismissedAt, " +
            $"{nameof(NotificationEntity.DismissReason)} = @dismissReason, {nameof(NotificationEntity.Resolution)} = @resolution, " +
            $"{nameof(NotificationEntity.DateModified)} = @dateModified " +
            $"WHERE {nameof(NotificationEntity.IsDismissed)} = 0 AND {nameof(NotificationEntity.IsDeleted)} = 0 " +
            $"AND {TextClauses.Equals(nameof(NotificationEntity.DismissTriggerKey), "trigger")} " +
            $"AND {IdClauses.Equals("json_extract(" + nameof(NotificationEntity.Metadata) + ", '$.batchId')", "batchId")};";
    }

    /// <summary>
    /// <c>System_AppVersion</c> (#81) — tracks the last app version that completed a healthy startup.
    /// Exactly one non-deleted row is an application-level invariant enforced by
    /// <see cref="Repositories.AppVersionTracker"/>'s own upsert logic, not the schema.
    /// </summary>
    internal static class AppVersion
    {
        // Column names come from AppVersionEntity via nameof rather than as literals: the property
        // name IS the column name, mechanically — ReflectedColumnMetadata builds ValidColumnNames from
        // type.GetProperties().Select(p => p.Name) — so a rename refactor propagates here instead of
        // silently leaving these queries pointing at a column that no longer exists. The table name
        // stays a literal: it comes from [Table("System_AppVersion")], which nameof cannot reach.
        private const string Table = "System_AppVersion";

        // The Dapper parameter names below stay bare literals deliberately. They must match the
        // anonymous-object member names in AppVersionTracker (new { application, version }), and an
        // anonymous type's members are identifiers, not values a constant can supply — so no constant
        // can actually tie the two ends together, and a single-use one would only look like it did.

        /// <summary>
        /// The most recently recorded row — "the version that ran last" now that #312 made this table
        /// an append-only history rather than one upserted row.
        /// <para>
        /// Ordered by <c>SequenceNumber</c> alone, deliberately: recording order is precisely the
        /// question being asked, so the explicit counter is the whole answer and no timestamp
        /// tie-breaking is involved. <c>DateCreated</c> is not consulted at all — at second resolution
        /// it cannot separate rows written within the same second, which is exactly the case this
        /// query has to get right.
        /// </para>
        /// </summary>
        internal static readonly string SelectMostRecent =
            $"SELECT {IdClauses.SelectColumn(nameof(AppVersionEntity.Id))}, " +
            $"{nameof(AppVersionEntity.Application)}, {nameof(AppVersionEntity.Version)} FROM {Table} " +
            $"WHERE {nameof(AppVersionEntity.IsDeleted)} = 0 " +
            $"ORDER BY {nameof(AppVersionEntity.SequenceNumber)} DESC LIMIT 1;";

        /// <summary>
        /// The sequence number a new row must take. Deliberately spans soft-deleted rows too — the
        /// uniqueness index covers the whole table, so skipping them would collide.
        /// </summary>
        internal static readonly string SelectNextSequenceNumber =
            $"SELECT COALESCE(MAX({nameof(AppVersionEntity.SequenceNumber)}), 0) + 1 FROM {Table};";

        /// <summary>
        /// Looks up an existing row for one application+version pair, so recording the same pair twice
        /// appends nothing. Case-insensitive on both columns per this project's own comparison rule.
        /// A legacy row written by #81's version-only tracker carries no application name and therefore
        /// never matches — deliberately, since the running application genuinely did not record itself
        /// on that row; the first boot after #312 appends a properly attributed row instead of
        /// retroactively claiming the legacy one.
        /// </summary>
        internal static readonly string SelectByApplicationAndVersion =
            $"SELECT {IdClauses.SelectColumn(nameof(AppVersionEntity.Id))}, " +
            $"{nameof(AppVersionEntity.Application)}, {nameof(AppVersionEntity.Version)} FROM {Table} " +
            $"WHERE {nameof(AppVersionEntity.IsDeleted)} = 0 " +
            $"AND {TextClauses.Equals(nameof(AppVersionEntity.Version), "version")} " +
            $"AND {TextClauses.Equals(nameof(AppVersionEntity.Application), "application")} " +
            "LIMIT 1;";
    }

    /// <summary>
    /// The metadata reads behind the integrity check's snapshot (#305), consumed only by
    /// <see cref="Quotinator.Data.Schema.SqliteSchemaSnapshotReader"/>. Engine-specific by nature, which is why ADR 003's
    /// design goal 5 confines them here, to one reader behind an interface.
    /// </summary>
    /// <remarks>
    /// The table-valued pragma functions are read in their own order (<c>cid</c>, <c>id</c>/<c>seq</c>,
    /// <c>seqno</c>) without selecting those numbers: a foreign key's rows are grouped by <c>seq</c>
    /// restarting at 0, and nothing downstream needs the engine's internal numbering.
    /// </remarks>
    internal static class SchemaMetadata
    {
        /// <summary>Every user table: names starting <c>sqlite_</c> are the engine's own bookkeeping.</summary>
        internal const string SelectTables =
            "SELECT name FROM sqlite_master WHERE type = 'table' AND name NOT LIKE 'sqlite!_%' ESCAPE '!' ORDER BY name;";

        /// <summary>One table's columns, in declaration order.</summary>
        internal const string SelectColumns =
            "SELECT name, type, \"notnull\", dflt_value, pk FROM pragma_table_info(@table) ORDER BY cid;";

        /// <summary>One table's foreign keys, one row per column, each key's columns consecutive and in order.</summary>
        internal const string SelectForeignKeys =
            "SELECT seq, \"table\", \"from\", \"to\", on_update, on_delete FROM pragma_foreign_key_list(@table) ORDER BY id, seq;";

        /// <summary>One table's indexes: <c>origin</c> is <c>c</c> for a created index, otherwise the engine made it for a constraint.</summary>
        internal const string SelectIndexes =
            "SELECT name, \"unique\", origin, partial FROM pragma_index_list(@table) ORDER BY name;";

        /// <summary>One index's columns, in order. An expression column has no name.</summary>
        internal const string SelectIndexColumns =
            "SELECT name FROM pragma_index_info(@index) ORDER BY seqno;";

        /// <summary>One index's stored definition, from which a partial index's filter is taken.</summary>
        internal static readonly string SelectIndexDefinition =
            $"SELECT sql FROM sqlite_master WHERE type = 'index' AND {TextClauses.Equals("name", "index")};";

        /// <summary>Every view or trigger, by <c>@type</c>, with the table it belongs to.</summary>
        internal const string SelectObjectsOfType =
            "SELECT name, tbl_name FROM sqlite_master WHERE type = @type ORDER BY name;";

        /// <summary>
        /// The Pages layer's check (#490, ADR 028): every page read and every record well-formed, without
        /// comparing index content with table content. A healthy result is a single row, <c>ok</c>.
        /// https://www.sqlite.org/pragma.html#pragma_quick_check
        /// </summary>
        internal const string QuickCheck = "PRAGMA quick_check;";

        /// <summary>
        /// The Indexes layer's check (#490, ADR 028): what <see cref="QuickCheck"/> checks, plus that indexes
        /// agree with their tables and unique constraints hold. A healthy result is a single row, <c>ok</c>.
        /// https://www.sqlite.org/pragma.html#pragma_integrity_check
        /// </summary>
        internal const string IntegrityCheck = "PRAGMA integrity_check;";

        /// <summary>
        /// The References layer's check (#490, ADR 028): one row per violated foreign key constraint, whatever
        /// the connection's <c>foreign_keys</c> setting. https://www.sqlite.org/pragma.html#pragma_foreign_key_check
        /// </summary>
        internal const string ForeignKeyCheck = "PRAGMA foreign_key_check;";

        /// <summary>
        /// The page number of one table's or index's root b-tree page, by <c>@name</c> (fileformat.html §2.6).
        /// Read by the database check's test fixtures (#490), which locate a page to damage through it.
        /// </summary>
        internal static readonly string SelectRootPage =
            $"SELECT rootpage FROM sqlite_master WHERE {TextClauses.Equals("name", "name")};";

        /// <summary>Whether a table named <c>@name</c> exists: 1 or 0.</summary>
        internal static readonly string TableExists =
            $"SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND {TextClauses.Equals("name", "name")};";

        /// <summary>The name of a version table (#490), for <see cref="TableExists"/> and for a finding to name.</summary>
        /// <param name="table">The version table.</param>
        internal static string VersionTableName(SchemaVersionTable table) => table switch
        {
            SchemaVersionTable.Data      => "System_SchemaVersion",
            SchemaVersionTable.Consumer  => "System_ConsumerSchemaVersion",
            SchemaVersionTable.Changelog => "Changelog_SchemaVersion",
            _ => throw new ArgumentOutOfRangeException(nameof(table), table, "no such version table"),
        };

        /// <summary>
        /// The highest version a version table records (#490), the same query its own initializer uses. Run only
        /// once <see cref="TableExists"/> has found the table.
        /// </summary>
        /// <param name="table">The version table.</param>
        internal static string SelectRecordedVersion(SchemaVersionTable table) => table switch
        {
            SchemaVersionTable.Data      => Schema.GetDataCurrentVersion,
            SchemaVersionTable.Consumer  => Schema.GetConsumerCurrentVersion,
            SchemaVersionTable.Changelog => ChangelogSchema.GetCurrentVersion,
            _ => throw new ArgumentOutOfRangeException(nameof(table), table, "no such version table"),
        };
    }
}
