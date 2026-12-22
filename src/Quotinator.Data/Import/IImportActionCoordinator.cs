using Quotinator.Data.Enums;
using System.Data;
using Quotinator.Data.Entities;

namespace Quotinator.Data.Import;

/// <summary>
/// Generic, domain-agnostic orchestration for a stage → decide/undo → apply/discard workflow over
/// <see cref="ImportActionEntity"/> (#154). A consumer with their own schema needs to supply only
/// two things — the already-classified actions passed to <see cref="StageAsync"/> (produced by the
/// consumer's own classifier) and <c>applyResolvedAction</c> in <see cref="TryApplyBatchAsync"/>
/// (the domain-specific step that writes a decided action's values to the consumer's own tables).
/// Everything else — staging, deciding, undoing a decision, checking that every action in a batch
/// has been decided before anything executes, atomically applying the whole batch, and discarding a
/// batch outright — is fully generic.
/// </summary>
/// <remarks>
/// Nothing in this coordinator knows what a "Quote" is: <see cref="ImportActionEntity.ExistingValue"/>/
/// <see cref="ImportActionEntity.IncomingValue"/>/<see cref="ImportActionEntity.MergedFields"/> are
/// never deserialized here; they stay opaque JSON.
/// </remarks>
public interface IImportActionCoordinator
{
    /// <summary>
    /// Persists every already-classified action for a batch in one call. The caller (a
    /// domain-specific classifier) decides what each action's <see cref="ImportActionEntity.Status"/>
    /// starts as — <see cref="ImportActionStatus.Pending"/> for a genuinely ambiguous Modify,
    /// <see cref="ImportActionStatus.Decided"/> for everything else (an Add, or an unambiguous
    /// Modify) — this method just writes what it's given.
    /// </summary>
    Task StageAsync(IEnumerable<ImportActionEntity> actions, IDbConnection? connection = null, IDbTransaction? transaction = null);

    /// <summary>
    /// Stages a decision for one action — transitions <see cref="ImportActionStatus.Pending"/> to
    /// <see cref="ImportActionStatus.Decided"/> and stores <paramref name="decisionsJson"/> (already
    /// serialized by the caller — this method never inspects its content) in
    /// <see cref="ImportActionEntity.MergedFields"/>. Nothing is written to any domain table.
    /// Idempotent — calling again for the same action overwrites the prior decision.
    /// </summary>
    /// <paramref name="markCompletenessAs"/> (#165) optionally sets the target record's completeness
    /// status directly when this decision is later applied — recorded now, consumed by the caller's
    /// own <c>applyResolvedAction</c> callback at apply time. Always overwrites any previously-set
    /// value, including with <c>null</c>, on a repeated decide call for the same action.
    /// <paramref name="originalDecisionJson"/> (#163) optionally records the caller's actual per-field
    /// choices (already serialized — this method never inspects its content), separately from
    /// <paramref name="decisionsJson"/>'s resolved value, so a later export can show exactly what was
    /// decided rather than inferring it. Always overwrites any previously-set value, including with
    /// <c>null</c>, on a repeated decide call for the same action.
    /// <returns>
    /// What staging the decision produced: <see cref="ImportActionDecideOutcome.NotFound"/> when
    /// <paramref name="actionId"/> does not exist, <see cref="ImportActionDecideOutcome.AlreadyResolved"/>
    /// when the action is already <see cref="ImportActionStatus.Applied"/> or <see cref="ImportActionStatus.Discarded"/>,
    /// otherwise <see cref="ImportActionDecideOutcome.Decided"/>.
    /// </returns>
    Task<ImportActionDecideResult> DecideAsync(Guid actionId, string decisionsJson, CompletenessStatus? markCompletenessAs = null, string? originalDecisionJson = null, IDbConnection? connection = null, IDbTransaction? transaction = null);

    /// <summary>
    /// Reverts a staged decision back to <see cref="ImportActionStatus.Pending"/> and clears the
    /// stored decision. Only valid while the action's status is <see cref="ImportActionStatus.Decided"/>.
    /// </summary>
    /// <exception cref="ImportActionNotFoundException"><paramref name="actionId"/> does not exist.</exception>
    /// <exception cref="ImportActionStateException">The action is not currently <see cref="ImportActionStatus.Decided"/>.</exception>
    Task UndoDecisionAsync(Guid actionId, IDbConnection? connection = null, IDbTransaction? transaction = null);

    /// <summary>
    /// Attempts to apply every action sharing <paramref name="batchId"/>. If no <see cref="ImportBatchEntity"/>
    /// exists with that id (#469), or the id is not one, returns <see cref="ImportActionApplyBatchOutcome.BatchNotFound"/>
    /// and changes nothing. If any are still
    /// <see cref="ImportActionStatus.Pending"/>, <see cref="ImportActionStatus.Blocked"/> (#165 —
    /// no decision recorded, or held for completeness review), or <see cref="ImportActionStatus.Stale"/>
    /// (#153 — held because a matching rule's recorded snapshot no longer matches reality), returns
    /// their ids and applies nothing — a <c>Blocked</c> or <c>Stale</c> action holds the entire batch,
    /// not just itself. Otherwise, in one transaction: for every <see cref="ImportActionStatus.Decided"/>
    /// action, invokes <paramref name="applyResolvedAction"/> (the caller-supplied domain-specific step), then marks
    /// the action <see cref="ImportActionStatus.Applied"/>, then marks the batch itself
    /// <see cref="ImportBatchStatus.Applied"/>. Commits once, for the whole batch, only after every action's
    /// callback has completed without throwing. A batch with nothing left to apply is still marked applied.
    /// </summary>
    /// <returns>
    /// <see cref="ImportActionApplyBatchOutcome.Applied"/> if the batch was applied;
    /// <see cref="ImportActionApplyBatchOutcome.StillPending"/> with the ids still <see cref="ImportActionStatus.Pending"/>,
    /// <see cref="ImportActionStatus.Blocked"/>, or <see cref="ImportActionStatus.Stale"/>; or
    /// <see cref="ImportActionApplyBatchOutcome.BatchNotFound"/>.
    /// </returns>
    Task<ImportActionApplyBatchResult> TryApplyBatchAsync(
        string batchId,
        Func<ImportActionEntity, IDbConnection, IDbTransaction, Task> applyResolvedAction,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Whether an <see cref="ImportBatchEntity"/> exists with <paramref name="batchId"/>, by the same lookup
    /// <see cref="TryApplyBatchAsync"/> makes (#469). For a consumer with work of its own to do before applying,
    /// so that it can leave an unknown batch untouched rather than write for it first.
    /// </summary>
    /// <param name="batchId">The batch's id, as its actions carry it.</param>
    /// <returns><see langword="false"/> when no batch has that id, or the id is not one.</returns>
    Task<bool> BatchExistsAsync(string batchId);

    /// <summary>
    /// Marks every action sharing <paramref name="batchId"/> that still awaits a decision as
    /// <see cref="ImportActionStatus.Discarded"/>, in one statement. Never touches any domain table — a
    /// discarded batch's Add actions never created anything to begin with (creation is deferred to apply
    /// time).
    /// <para>
    /// A plan-time no-op, staged <see cref="ImportActionStatus.Applied"/> by the planner
    /// (<see cref="ImportActionKindExtensions.IsPlanTimeNoOp"/>), is left exactly as recorded (#389):
    /// nothing was ever written for it, so a discard has nothing of it to undo, and it does not make the
    /// batch count as applied.
    /// </para>
    /// </summary>
    /// <exception cref="ImportBatchStateException">
    /// The batch has no staged actions; holds an <see cref="ImportActionStatus.Applied"/> action that is not
    /// a plan-time no-op; is already <see cref="ImportActionStatus.Discarded"/>; or has nothing left
    /// awaiting a decision.
    /// </exception>
    Task DiscardBatchAsync(string batchId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Attempts to reverse every action sharing <paramref name="batchId"/> — #59's batch-undo. If
    /// any action isn't <see cref="ImportActionStatus.Applied"/> yet (still <see cref="ImportActionStatus.Pending"/>/
    /// <see cref="ImportActionStatus.Decided"/>, or already <see cref="ImportActionStatus.Discarded"/>),
    /// returns their ids and reverses nothing — the symmetric mirror of <see cref="TryApplyBatchAsync"/>'s
    /// "refuse if anything is still Pending" contract, checking the opposite condition. Otherwise, in
    /// one transaction, invokes <paramref name="reverseActions"/> once with the batch's full action
    /// list (unlike <see cref="TryApplyBatchAsync"/>'s per-action callback — reversal's own entity
    /// ordering requirement needs the whole batch visible at once, which a per-action callback can't
    /// provide without this coordinator knowing entity-type semantics ADR 004 says it shouldn't).
    /// Commits once the callback completes without throwing.
    /// <para/>
    /// Unlike <see cref="ImportActionStatus.Applied"/>, this coordinator never introduces a
    /// <c>Reversed</c> action status — every action stays <see cref="ImportActionStatus.Applied"/>
    /// permanently, an accurate historical record of what was done. Whether a batch's effects are
    /// still live is entirely the consuming project's own concern (e.g. Quotinator.Core soft-deletes
    /// its own <c>ImportBatch</c> row inside <paramref name="reverseActions"/> itself) — this
    /// coordinator has no domain-level batch concept to update.
    /// </summary>
    /// <returns><c>null</c> if the whole batch was reversed; otherwise the ids not yet <see cref="ImportActionStatus.Applied"/>.</returns>
    Task<IReadOnlyList<Guid>?> TryReverseBatchAsync(
        string batchId,
        Func<IReadOnlyList<ImportActionEntity>, IDbConnection, IDbTransaction, Task> reverseActions,
        CancellationToken cancellationToken = default);
}
