using Quotinator.Data.Enums;
using System.Data;
using Quotinator.Data.Connections;
using Quotinator.Data.Entities;
using Quotinator.Data.Models;
using Quotinator.Data.Repositories;

namespace Quotinator.Data.Import;

/// <summary>SQLite-backed implementation of <see cref="IImportActionCoordinator"/>.</summary>
/// <remarks>Initialises the coordinator with the reader/writer it orchestrates and a connection factory for its own transactions.</remarks>
/// <param name="reader">Reader used to look up staged import actions and their current state.</param>
/// <param name="writer">Writer used to stage, decide, and apply/discard import actions.</param>
/// <param name="factory">Factory used to open connections and transactions for operations with no caller-supplied connection.</param>
/// <param name="importBatches">Repository used to look a batch up before applying it, and to mark it applied (#469).</param>
public sealed class ImportActionResolutionCoordinator(IImportActionReader reader, IImportActionWriter writer, IDbConnectionFactory factory, IImportBatchRepository importBatches) : IImportActionCoordinator
{
    private readonly IImportActionReader _reader = reader;
    private readonly IImportActionWriter _writer = writer;
    private readonly IDbConnectionFactory _factory = factory;
    private readonly IImportBatchRepository _importBatches = importBatches;

    /// <inheritdoc/>
    public async Task StageAsync(IEnumerable<ImportActionEntity> actions, IDbConnection? connection = null, IDbTransaction? transaction = null)
    {
        IReadOnlyCollection<ImportActionEntity> list = actions as IReadOnlyCollection<ImportActionEntity> ?? [.. actions];
        if (list.Count == 0) return;

        if (connection is not null)
        {
            await _writer.WriteManyAsync(list, connection, transaction);
            return;
        }

        using IDbConnection conn = _factory.CreateConnection();
        conn.Open();
        await _writer.WriteManyAsync(list, conn);
    }

    /// <inheritdoc/>
    public async Task<ImportActionDecideResult> DecideAsync(Guid actionId, string decisionsJson, CompletenessStatus? markCompletenessAs = null, string? originalDecisionJson = null, IDbConnection? connection = null, IDbTransaction? transaction = null)
    {
        ImportActionEntity? action = await _reader.GetByIdAsync(actionId);
        if (action is null)
            return ImportActionDecideResult.NotFound(actionId);
        if (action.Status.Parsed == ImportActionStatus.Applied || action.Status.Parsed == ImportActionStatus.Discarded)
            return ImportActionDecideResult.AlreadyResolved(actionId, action.Status.Raw);

        if (connection is not null)
        {
            await _writer.MarkDecidedAsync(actionId, decisionsJson, markCompletenessAs, originalDecisionJson, connection, transaction);
            return ImportActionDecideResult.Decided(actionId);
        }

        using IDbConnection conn = _factory.CreateConnection();
        conn.Open();
        await _writer.MarkDecidedAsync(actionId, decisionsJson, markCompletenessAs, originalDecisionJson, conn);
        return ImportActionDecideResult.Decided(actionId);
    }

    /// <inheritdoc/>
    public async Task UndoDecisionAsync(Guid actionId, IDbConnection? connection = null, IDbTransaction? transaction = null)
    {
        ImportActionEntity action = await _reader.GetByIdAsync(actionId) ?? throw new ImportActionNotFoundException(actionId);
        if (action.Status.Parsed != ImportActionStatus.Decided)
            throw new ImportActionStateException(actionId, action.Status.Raw);

        if (connection is not null)
        {
            await _writer.ClearDecisionAsync(actionId, connection, transaction);
            return;
        }

        using IDbConnection conn = _factory.CreateConnection();
        conn.Open();
        await _writer.ClearDecisionAsync(actionId, conn);
    }

    /// <inheritdoc/>
    public async Task<ImportActionApplyBatchResult> TryApplyBatchAsync(
        string batchId,
        Func<ImportActionEntity, IDbConnection, IDbTransaction, Task> applyResolvedAction,
        CancellationToken cancellationToken = default)
    {
        // #469: an id that names no batch is told apart from a batch with nothing left to apply. Both used to
        // return the same answer, and every consumer ran its success path for a batch that does not exist.
        ImportBatchEntity? batch = await FindBatchAsync(batchId);
        if (batch is null)
            return ImportActionApplyBatchResult.BatchNotFound(batchId);

        IReadOnlyList<ImportActionEntity> actions = await _reader.GetAllForBatchAsync(batchId);

        // Blocked and Pending (#165) hold the whole batch exactly like Stale — a row a human has marked
        // Complete must never be silently modified, and that protection must not be bypassable just
        // because the rest of the batch happens to be ready. Stale (#153) holds it the same way — a
        // rule whose recorded snapshot no longer matches reality must never be silently reapplied.
        //
        // #374: a Blocked or Pending Add is the one exception, decided narrowly rather than added as a
        // new status. Every other Blocked/Pending action in this codebase pairs with Modify — it
        // protects an *existing* row from being silently changed, which is a property of that row and
        // reasonably holds the whole batch until a human looks at it. A Blocked/Pending Add protects
        // nothing that already exists; it means this one brand-new thing needs its own review (e.g. two
        // quotes with identical text under one Source, or a series-capable Source's own date conflict)
        // — unrelated Adds/Modifies elsewhere in the same batch have no logical dependency on it and
        // must not wait on it. Found live: without this extended to Pending too, three tv-date-conflict
        // quotes held an entire 1,200+-quote reseed to nothing applied at all.
        //
        // #374 (second exception): a Blocked or Pending *Modify* whose ExistingBatchId equals its own
        // BatchId protects nothing that already exists either — its "existing" side is itself just an
        // earlier row from this same batch (e.g. two lines in one import file that hash to the same id
        // and disagree only by case), not a genuinely stored, previously-committed row. A real
        // DB-backed Modify's ExistingBatchId always names whichever earlier batch actually wrote that
        // row, so this can never be mistaken for the protection the general rule above exists to give.
        // Found live: a case-only same-file duplicate newly staged as Pending (per the case-sensitive
        // content-field rule) held an entire cold-start seed to zero rows written.
        List<Guid> pending = [.. actions
            .Where(a => a.Status.Parsed is ImportActionStatus.Stale
                || (a.Status.Parsed is ImportActionStatus.Blocked or ImportActionStatus.Pending
                    && a.ActionType.Parsed is not ImportActionKind.Add
                    && a.ExistingBatchId != a.BatchId))
            .Select(a => a.Id)];
        if (pending.Count > 0)
            return ImportActionApplyBatchResult.StillPending(batchId, pending);

        List<ImportActionEntity> decided = [.. actions.Where(a => a.Status.Parsed == ImportActionStatus.Decided)];
        if (decided.Count == 0)
        {
            // Nothing left to apply: the batch was already applied or discarded, or its actions were purged.
            MarkApplied(batch);
            await _importBatches.UpdateAsync(batch);
            return ImportActionApplyBatchResult.Applied(batchId);
        }

        using IDbConnection conn = _factory.CreateConnection();
        conn.Open();
        using IDbTransaction tx = conn.BeginTransaction();

        foreach (ImportActionEntity action in decided)
        {
            cancellationToken.ThrowIfCancellationRequested();
            await applyResolvedAction(action, conn, tx);
            await _writer.MarkAppliedAsync(action.Id, conn, tx);
        }

        // #469: in the actions' own transaction, so a batch is never marked applied without them, nor they without it.
        MarkApplied(batch);
        await _importBatches.UpdateAsync(batch, new SqliteUnitOfWork(conn, tx));

        tx.Commit();
        return ImportActionApplyBatchResult.Applied(batchId);
    }

    /// <inheritdoc/>
    public async Task<bool> BatchExistsAsync(string batchId) => await FindBatchAsync(batchId) is not null;

    /// <summary>
    /// Looks a batch up by the id its actions carry. A soft-deleted batch, such as a reversed one, reads as
    /// absent, as it does to every other read of <see cref="IImportBatchRepository"/>.
    /// </summary>
    /// <param name="batchId">The batch's id, as its actions carry it.</param>
    /// <returns>The batch, or <see langword="null"/> when none has that id or the id is not one.</returns>
    private async Task<ImportBatchEntity?> FindBatchAsync(string batchId)
        => Guid.TryParse(batchId, out Guid id) ? await _importBatches.GetByIdAsync(id) : null;

    /// <summary>
    /// Sets a batch's status to <see cref="ImportBatchStatus.Applied"/>, stamped now. Every applied batch
    /// needs it, or it can never satisfy reversal's <c>Status == Applied</c> precondition (#177).
    /// </summary>
    /// <param name="batch">The batch to mark.</param>
    private static void MarkApplied(ImportBatchEntity batch)
    {
        batch.Status    = new SafeValue<ImportBatchStatus?>(ImportBatchStatus.Applied.ToString(), ImportBatchStatus.Applied);
        batch.AppliedAt = DateTime.UtcNow.ToString(SafeDateValue.TimestampFormat);
    }

    /// <inheritdoc/>
    public async Task DiscardBatchAsync(string batchId, CancellationToken cancellationToken = default)
    {
        IReadOnlyList<ImportActionEntity> actions = await _reader.GetAllForBatchAsync(batchId);
        if (actions.Count == 0)
            throw new ImportBatchStateException(batchId, "has no staged actions to discard.");

        // A kind that cannot be read counts as real work: refusing is the side a wrong guess recovers from.
        if (actions.Any(a => a.Status.Parsed == ImportActionStatus.Applied && a.ActionType.Parsed?.IsPlanTimeNoOp() != true))
            throw new ImportBatchStateException(batchId, "has already been applied and cannot be discarded.");

        if (actions.All(a => a.Status.Parsed == ImportActionStatus.Discarded))
            throw new ImportBatchStateException(batchId, "has already been discarded.");

        if (actions.All(a => a.Status.Parsed is ImportActionStatus.Applied or ImportActionStatus.Discarded))
            throw new ImportBatchStateException(batchId, "has nothing awaiting a decision to discard.");

        using IDbConnection conn = _factory.CreateConnection();
        conn.Open();
        await _writer.MarkBatchDiscardedAsync(batchId, conn);
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<Guid>?> TryReverseBatchAsync(
        string batchId,
        Func<IReadOnlyList<ImportActionEntity>, IDbConnection, IDbTransaction, Task> reverseActions,
        CancellationToken cancellationToken = default)
    {
        IReadOnlyList<ImportActionEntity> actions = await _reader.GetAllForBatchAsync(batchId);

        List<Guid> notApplied = [.. actions.Where(a => a.Status.Parsed != ImportActionStatus.Applied).Select(a => a.Id)];
        if (notApplied.Count > 0)
            return notApplied;

        if (actions.Count == 0)
            return null; // Nothing to reverse — caller (Engine) is responsible for treating an unknown/empty batch as its own error.

        using IDbConnection conn = _factory.CreateConnection();
        conn.Open();
        using IDbTransaction tx = conn.BeginTransaction();

        cancellationToken.ThrowIfCancellationRequested();
        await reverseActions(actions, conn, tx);

        tx.Commit();
        return null;
    }
}
