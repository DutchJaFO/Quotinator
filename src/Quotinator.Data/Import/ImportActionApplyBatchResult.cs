using Quotinator.Data.Enums;

namespace Quotinator.Data.Import;

/// <summary>
/// What applying an import batch produced. Returned in place of throwing for the conditions the apply path has
/// already checked (ADR 022): a batch that does not exist, and actions still holding the batch.
/// </summary>
/// <param name="BatchId">The batch id the apply was asked for, as the caller gave it.</param>
/// <param name="Outcome">What happened.</param>
/// <param name="PendingActionIds">The actions still holding the batch; empty unless <see cref="Outcome"/> is <see cref="ImportActionApplyBatchOutcome.StillPending"/>.</param>
public sealed record ImportActionApplyBatchResult(
    string BatchId,
    ImportActionApplyBatchOutcome Outcome,
    IReadOnlyList<Guid> PendingActionIds)
{
    /// <summary>The batch applied.</summary>
    /// <param name="batchId">The batch.</param>
    public static ImportActionApplyBatchResult Applied(string batchId) => new(batchId, ImportActionApplyBatchOutcome.Applied, []);

    /// <summary>Actions still hold the batch, and nothing was applied.</summary>
    /// <param name="batchId">The batch.</param>
    /// <param name="pendingActionIds">The actions holding it.</param>
    public static ImportActionApplyBatchResult StillPending(string batchId, IReadOnlyList<Guid> pendingActionIds) =>
        new(batchId, ImportActionApplyBatchOutcome.StillPending, pendingActionIds);

    /// <summary>No batch exists with that id.</summary>
    /// <param name="batchId">The id looked up.</param>
    public static ImportActionApplyBatchResult BatchNotFound(string batchId) => new(batchId, ImportActionApplyBatchOutcome.BatchNotFound, []);
}
