using Quotinator.Core.Models;
using Quotinator.Data.Enums;
using Quotinator.Data.Import;
using Quotinator.Data.Models;
using Quotinator.Core.Services;

namespace Quotinator.Api.Tests.Fakes;

/// <summary>Test double for <see cref="IImportActionService"/> — returns canned results or throws a configured exception, recording the arguments it was called with.</summary>
internal sealed class FakeImportActionService : IImportActionService
{
    public PagedItems<ImportActionSummaryResponse>? ReturnPage { get; set; }
    public IReadOnlyList<ImportActionFieldRowResponse>? ReturnExportRows { get; set; }
    /// <summary>What <see cref="DecideAsync"/> returns for the action id it is given — <c>Decided</c> unless a test sets otherwise.</summary>
    public Func<Guid, ImportActionDecideResult> DecideResult { get; set; } = ImportActionDecideResult.Decided;
    public Exception? ThrowOnUndo { get; set; }
    public Exception? ThrowOnDiscard { get; set; }
    public Exception? ThrowOnReverse { get; set; }
    /// <summary>What <see cref="ApplyBatchAsync"/> returns for the batch id it is given — <c>Applied</c> unless a test sets otherwise.</summary>
    public Func<string, ImportActionApplyBatchResult> ApplyResult { get; set; } = ImportActionApplyBatchResult.Applied;

    public Guid? LastDecidedActionId { get; private set; }
    public ConflictDecisionRequest? LastDecisionRequest { get; private set; }
    public Guid? LastUndoneActionId { get; private set; }
    public string? LastAppliedBatchId { get; private set; }

    /// <summary>#308: which resolution the caller attached to the apply, if any.</summary>
    public NotificationResolution? LastAppliedResolution { get; private set; }
    public bool? LastApplyPurgeOnSuccess { get; private set; }
    public string? LastDiscardedBatchId { get; private set; }
    public string? LastReversedBatchId { get; private set; }
    public string? LastExportedBatchId { get; private set; }
    public string? LastBulkDecidedBatchId { get; private set; }
    public IReadOnlyList<ImportActionFieldRowDto>? LastBulkDecideRows { get; private set; }
    public BulkDecideResponse? ReturnBulkDecideResponse { get; set; }

    public Task<PagedItems<ImportActionSummaryResponse>> GetPagedAsync(string? batchId, string? status, string? entityType, int page, int pageSize, CancellationToken cancellationToken = default)
        => Task.FromResult(ReturnPage ?? new PagedItems<ImportActionSummaryResponse>([], page, pageSize, 0));

    public Task<IReadOnlyList<ImportActionFieldRowResponse>> ExportBatchAsync(string batchId, CancellationToken cancellationToken = default)
    {
        LastExportedBatchId = batchId;
        return Task.FromResult(ReturnExportRows ?? []);
    }

    /// <summary>Records the batch and choice every <see cref="DecideBatchAsync"/> call was made with (#303).</summary>
    public List<(string BatchId, FieldResolutionChoice Choice)> DecideBatchCalls { get; } = [];

    /// <summary>What <see cref="DecideBatchAsync"/> reports as the number of actions it decided.</summary>
    public int DecideBatchResult { get; set; }

    public Task<int> DecideBatchAsync(string batchId, FieldResolutionChoice choice, CancellationToken cancellationToken = default)
    {
        DecideBatchCalls.Add((batchId, choice));
        return Task.FromResult(DecideBatchResult);
    }

    public Task<BulkDecideResponse> BulkDecideAsync(string batchId, IReadOnlyList<ImportActionFieldRowDto> rows, CancellationToken cancellationToken = default)
    {
        LastBulkDecidedBatchId = batchId;
        LastBulkDecideRows     = rows;
        return Task.FromResult(ReturnBulkDecideResponse ?? new BulkDecideResponse { RowsProcessed = rows.Count, ActionsDecided = 0 });
    }

    public Task<ImportActionDecideResult> DecideAsync(Guid actionId, ConflictDecisionRequest request, CancellationToken cancellationToken = default)
    {
        LastDecidedActionId = actionId;
        LastDecisionRequest = request;
        return Task.FromResult(DecideResult(actionId));
    }

    public Task UndoDecisionAsync(Guid actionId, CancellationToken cancellationToken = default)
    {
        LastUndoneActionId = actionId;
        if (ThrowOnUndo is not null) throw ThrowOnUndo;
        return Task.CompletedTask;
    }

    public Task<ImportActionApplyBatchResult> ApplyBatchAsync(string batchId, InitiatorType initiatedByType = InitiatorType.WriteEndpoint, bool purgeOnSuccess = false, NotificationResolution? resolution = null, CancellationToken cancellationToken = default)
    {
        LastAppliedResolution = resolution;
        LastAppliedBatchId     = batchId;
        LastApplyPurgeOnSuccess = purgeOnSuccess;
        return Task.FromResult(ApplyResult(batchId));
    }

    public Task DiscardBatchAsync(string batchId, CancellationToken cancellationToken = default)
    {
        LastDiscardedBatchId = batchId;
        if (ThrowOnDiscard is not null) throw ThrowOnDiscard;
        return Task.CompletedTask;
    }

    public bool? LastReversePreview { get; private set; }

    public Task ReverseBatchAsync(string batchId, bool preview = false, InitiatorType initiatedByType = InitiatorType.WriteEndpoint, CancellationToken cancellationToken = default)
    {
        LastReversedBatchId = batchId;
        LastReversePreview  = preview;
        if (ThrowOnReverse is not null) throw ThrowOnReverse;
        return Task.CompletedTask;
    }
}
