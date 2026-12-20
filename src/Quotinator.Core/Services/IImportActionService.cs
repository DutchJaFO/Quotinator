using Quotinator.Core.Models;
using Quotinator.Data.Enums;
using Quotinator.Data.Import;
using Quotinator.Data.Models;

namespace Quotinator.Core.Services;

/// <summary>
/// Unified staging workflow (#154) — decides, undoes, applies, and discards
/// <c>Import_Action</c> batches. A thin, Quotinator-specific wrapper over
/// <see cref="Quotinator.Data.Import.IImportActionCoordinator"/>: this class supplies the one
/// domain-specific piece the coordinator needs (how a resolved action of each entity type actually gets
/// written) — everything else (staging, undo, batch-readiness checking, the atomic
/// apply transaction) is the coordinator's generic machinery.
/// </summary>
public interface IImportActionService
{
    /// <summary>
    /// Returns a paged, filtered list of staged actions — the conflict-review surface for
    /// <c>GET /api/v1/import/actions</c>. Each row's <c>RelatedActionIds</c> links a Quote action to
    /// the Source/Character/Person actions in the same batch it depends on; <c>AmbiguousFields</c> is
    /// populated only for a <c>Pending</c> Quote action.
    /// </summary>
    Task<PagedItems<ImportActionSummaryResponse>> GetPagedAsync(string? batchId, string? status, string? entityType, int page, int pageSize, CancellationToken cancellationToken = default);

    /// <summary>
    /// Returns one <see cref="ImportActionFieldRowResponse"/> per decidable field, across every <c>Modify</c>
    /// action sharing <paramref name="batchId"/> whose status is <c>Pending</c>, <c>Decided</c>,
    /// <c>Blocked</c> (#163), or <c>Stale</c> (#153) — the flat export format <c>GET /import/actions/export</c> serialises to
    /// CSV or JSON. An already-<c>Decided</c> action's <c>Decision</c>/<c>CustomValue</c> reflect the
    /// caller's actual prior per-field choice (from the stored <c>OriginalDecision</c>), not an
    /// inference from the resolved value.
    /// </summary>
    Task<IReadOnlyList<ImportActionFieldRowResponse>> ExportBatchAsync(string batchId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Applies a bulk-decide file's already-parsed rows (#163) — the reverse of
    /// <see cref="ExportBatchAsync"/>. Rows are grouped by <c>ActionId</c>; each group is validated
    /// (belongs to <paramref name="batchId"/>, <c>EntityType</c> matches the action's actual stored
    /// type) and turned into a <see cref="ConflictDecisionRequest"/> via
    /// <see cref="Quotinator.Core.Database.ImportActionFieldRowMapper.BuildRequest"/>, then applied
    /// through the same <see cref="DecideAsync"/> every other decide path uses — no new validation
    /// logic. A group that fails is reported in the response's <c>Errors</c> list without aborting the
    /// rest of the file, matching <c>POST /import</c>'s existing "one bad row never aborts the rest"
    /// model. Deciding a <c>Blocked</c> or <c>Stale</c> action works exactly like deciding a <c>Pending</c> one.
    /// </summary>
    Task<BulkDecideResponse> BulkDecideAsync(string batchId, IReadOnlyList<ImportActionFieldRowDto> rows, CancellationToken cancellationToken = default);

    /// <summary>
    /// Resolves every still-undecided action in <paramref name="batchId"/> the same way — the coarse,
    /// whole-batch form of the two options #303's review page offers per action. Returns how many
    /// actions were decided.
    /// </summary>
    /// <remarks>
    /// Resolves only each action's <b>conflicted</b> fields, exactly as the per-action controls do: the
    /// degenerate case of git's <c>--ours</c>/<c>--theirs</c>, which settle the conflicted hunks and
    /// leave the rest of the merge alone. An action held for review without conflicting values — a
    /// <c>Blocked</c> completeness hold — has nothing for this to settle and is left untouched rather
    /// than being reported as decided.
    /// </remarks>
    /// <param name="batchId">The batch to resolve.</param>
    /// <param name="choice">Which side wins for every conflicted field in the batch.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    Task<int> DecideBatchAsync(string batchId, FieldResolutionChoice choice, CancellationToken cancellationToken = default);

    /// <summary>
    /// Stages a decision for one Modify action of a decidable entity type — a Quote, Source,
    /// StageDirection, SoundCue, Conversation, Person, Character, Series or Universe. Validates
    /// immediately: a genuinely ambiguous field left undecided stores nothing. An Add is never decided
    /// here (#410): one held for review waits on its file or a rule. Every condition here is already
    /// checked, so each is reported in the result rather than thrown (ADR 022).
    /// </summary>
    /// <returns>
    /// What staging the decision produced — <see cref="ImportActionDecideOutcome.Decided"/>, or
    /// <see cref="ImportActionDecideOutcome.NotFound"/>, <see cref="ImportActionDecideOutcome.AlreadyResolved"/>,
    /// <see cref="ImportActionDecideOutcome.NotDecidable"/>, <see cref="ImportActionDecideOutcome.HeldForReview"/> or
    /// <see cref="ImportActionDecideOutcome.UnresolvedFields"/>.
    /// </returns>
    Task<ImportActionDecideResult> DecideAsync(Guid actionId, ConflictDecisionRequest request, CancellationToken cancellationToken = default);

    /// <summary>Reverts a staged decision back to pending.</summary>
    Task UndoDecisionAsync(Guid actionId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Attempts to apply every action sharing <paramref name="batchId"/>, through
    /// <see cref="IImportActionCoordinator.TryApplyBatchAsync"/>. A batch that does not exist (#469) changes
    /// nothing: no action is applied, no notification dismissed, nothing purged. <paramref name="initiatedByType"/>
    /// records who's applying it (the live import endpoint, startup seeding, or a manual apply of an
    /// already-decided batch) in every <c>System_ChangeLog</c> row this produces.
    /// </summary>
    /// <returns>
    /// <see cref="ImportActionApplyBatchOutcome.Applied"/>, <see cref="ImportActionApplyBatchOutcome.StillPending"/>
    /// with the ids still pending a decision, or <see cref="ImportActionApplyBatchOutcome.BatchNotFound"/>.
    /// </returns>
    /// <param name="batchId">The batch to apply.</param>
    /// <param name="initiatedByType">Recorded in every <c>System_ChangeLog</c> row this produces.</param>
    /// <param name="purgeOnSuccess">
    /// #249: when <c>true</c> and the batch applies fully (<see cref="ImportActionApplyBatchOutcome.Applied"/>), that batch's
    /// <c>Import_Action</c> rows are hard-deleted immediately as part of this same call, with an
    /// <c>Audit_Entry</c> row recording the purge. Has no effect when the batch still has pending
    /// actions. Forfeits <c>ReverseBatchAsync</c> for this batch — its resolution-tracking rows are
    /// gone, and <see cref="ReverseBatchAsync"/> requires them to exist.
    /// </param>
    /// <param name="resolution">
    /// #308: how a notification's own action settled this batch, recorded on the alert this apply
    /// dismisses. Only a caller that chose a side wholesale supplies one — the REST path decides per
    /// field and has no single answer, so it passes <see langword="null"/>.
    /// </param>
    /// <param name="cancellationToken">Cancellation token.</param>
    Task<ImportActionApplyBatchResult> ApplyBatchAsync(string batchId, InitiatorType initiatedByType = InitiatorType.WriteEndpoint, bool purgeOnSuccess = false, NotificationResolution? resolution = null, CancellationToken cancellationToken = default);

    /// <summary>
    /// Discards every action sharing <paramref name="batchId"/> that still awaits a decision. A plan-time
    /// no-op the planner staged as applied is left as recorded (#389). Never touches any domain table.
    /// </summary>
    Task DiscardBatchAsync(string batchId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Reverses (undoes) every <c>Applied</c> action sharing <paramref name="batchId"/> — #59.
    /// <c>Add</c> actions are soft-deleted; <c>Modify</c> actions are restored to their pre-change
    /// snapshot. Batches undo as a strict global LIFO stack — only the most recently applied batch
    /// still live may be reversed. On success, the batch's own <c>ImportBatch</c> row is itself
    /// soft-deleted, which is the sole signal that its effects are no longer live (its
    /// <c>Import_Action</c> rows stay <c>Applied</c> permanently, an accurate historical
    /// record).
    /// </summary>
    /// <param name="batchId">The batch to reverse.</param>
    /// <param name="preview">
    /// When <c>true</c>, runs every blocking check (batch exists, is <c>Applied</c>, is the top of
    /// the stack, has actions to reverse) and returns without writing anything — a caller can tell
    /// whether the real call would succeed without anything changing.
    /// </param>
    /// <param name="initiatedByType">Recorded in every <c>System_ChangeLog</c> row this produces.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <exception cref="ImportBatchNotFoundException">The batch doesn't exist, or is already reversed.</exception>
    /// <exception cref="ImportBatchStateException">The batch isn't currently <c>Applied</c>, isn't the top of the stack, has no actions, or a Modify's original Source/Character/Person linkage can no longer be resolved.</exception>
    Task ReverseBatchAsync(string batchId, bool preview = false, InitiatorType initiatedByType = InitiatorType.WriteEndpoint, CancellationToken cancellationToken = default);
}
