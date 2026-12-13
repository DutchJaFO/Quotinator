using Quotinator.Core.Enums;
using Quotinator.Data.Enums;
using System.Data;
using System.Text.Json;
using Dapper;
using Microsoft.Data.Sqlite;
using Quotinator.Core.Import;
using Quotinator.Core.Models;
using Quotinator.Data.Connections;
using Quotinator.Data.Entities;
using Quotinator.Data.Helpers;
using Quotinator.Data.Import;
using Quotinator.Data.Models;
using Quotinator.Data.Repositories;
using Quotinator.Core.Database;
using Quotinator.Core.Entities;
using Quotinator.Core.Helpers;
using Quotinator.Core.Queries;

namespace Quotinator.Core.Services;

/// <inheritdoc/>
/// <summary>Initialises the service with the generic Data-layer pieces it wraps.</summary>
/// <param name="actionReader">Reader used to look up staged import actions and their current state.</param>
/// <param name="coordinator">Coordinator used to stage, decide, and apply/discard import actions.</param>
/// <param name="actionWriter">Writer used to persist staged import actions directly, outside the coordinator's own stage/apply flow.</param>
/// <param name="auditWriter">Writer used to record an <see cref="Data.Entities.AuditEntryEntity"/> for each applied action's underlying entity write.</param>
/// <param name="changeLogWriter">Writer used to record a field-level change-log entry for each applied action.</param>
/// <param name="quoteRepository">Repository used to apply a decided action's resolved fields to a Quote entity.</param>
/// <param name="sourceRepository">Repository used to apply a decided action's resolved fields to a Source entity.</param>
/// <param name="characterRepository">Repository used to apply a decided action's resolved fields to a Character entity.</param>
/// <param name="personRepository">Repository used to apply a decided action's resolved fields to a Person entity.</param>
/// <param name="conversationRepository">Repository used to apply a decided action's resolved fields to a Conversation entity.</param>
/// <param name="stageDirectionRepository">Repository used to apply a decided action's resolved fields to a StageDirection entity.</param>
/// <param name="soundCueRepository">Repository used to apply a decided action's resolved fields to a SoundCue entity.</param>
/// <param name="importBatchRepository">Repository used to look up and update the batch an action belongs to.</param>
/// <param name="factory">Factory used to open the connection and transaction each apply/discard operation runs in.</param>
/// <param name="notificationWriter">Dismisses a reseed recommendation once an import has actually populated content (#304).</param>
public sealed class SqliteImportActionService(
    IImportActionReader actionReader,
    IImportActionCoordinator coordinator,
    IImportActionWriter actionWriter,
    IAuditEntryWriter auditWriter,
    IChangeWriter changeLogWriter,
    IRestorableRepository<QuoteEntity> quoteRepository,
    IRestorableRepository<SourceEntity> sourceRepository,
    IRestorableRepository<CharacterEntity> characterRepository,
    IRestorableRepository<PersonEntity> personRepository,
    IRestorableRepository<ConversationEntity> conversationRepository,
    IRestorableRepository<StageDirectionEntity> stageDirectionRepository,
    IRestorableRepository<SoundCueEntity> soundCueRepository,
    IImportBatchRepository importBatchRepository,
    IDbConnectionFactory factory,
    INotificationWriter notificationWriter) : IImportActionService
{
    private readonly IImportActionReader _actionReader = actionReader;
    private readonly IImportActionCoordinator _coordinator = coordinator;
    private readonly IImportActionWriter _actionWriter = actionWriter;
    private readonly IAuditEntryWriter _auditWriter = auditWriter;
    private readonly IChangeWriter _changeLogWriter = changeLogWriter;
    private readonly IRestorableRepository<QuoteEntity> _quoteRepository = quoteRepository;
    private readonly IRestorableRepository<SourceEntity> _sourceRepository = sourceRepository;
    private readonly IRestorableRepository<CharacterEntity> _characterRepository = characterRepository;
    private readonly IRestorableRepository<PersonEntity> _personRepository = personRepository;
    private readonly IRestorableRepository<ConversationEntity> _conversationRepository = conversationRepository;
    private readonly IRestorableRepository<StageDirectionEntity> _stageDirectionRepository = stageDirectionRepository;
    private readonly IRestorableRepository<SoundCueEntity> _soundCueRepository = soundCueRepository;
    private readonly IImportBatchRepository _importBatchRepository = importBatchRepository;
    private readonly IDbConnectionFactory _factory = factory;

    /// <inheritdoc/>
    public async Task<PagedItems<ImportActionSummaryResponse>> GetPagedAsync(string? batchId, string? status, string? entityType, int page, int pageSize, CancellationToken cancellationToken = default)
    {
        PagedItems<ImportActionEntity> result     = await _actionReader.GetPagedAsync(batchId, status, entityType, page, pageSize);
        Dictionary<string, IReadOnlyList<ImportActionEntity>> batchCache = [];

        List<ImportActionSummaryResponse> items = [with(result.Items.Count)];
        foreach (ImportActionEntity action in result.Items)
            items.Add(await ToSummaryAsync(action, batchCache));

        return new PagedItems<ImportActionSummaryResponse>(items, result.Page, result.PageSize, result.TotalCount);
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<ImportActionFieldRowResponse>> ExportBatchAsync(string batchId, CancellationToken cancellationToken = default)
    {
        IReadOnlyList<ImportActionEntity> actions = await _actionReader.GetAllForBatchAsync(batchId);
        List<ImportActionFieldRowResponse> rows    = [];

        foreach (ImportActionEntity action in actions)
        {
            if (action.ActionType.Parsed != ImportActionKind.Modify) continue;
            if (action.Status.Parsed is not (ImportActionStatus.Pending or ImportActionStatus.Decided or ImportActionStatus.Blocked or ImportActionStatus.Stale)) continue;
            if (!ImportActionFieldRowMapper.DecidableFieldsByEntityType.TryGetValue(action.EntityType, out IReadOnlyList<string>? fieldNames)) continue;

            IReadOnlyDictionary<string, object?> existingFields  = BuildFields(action.EntityType, action.ExistingValue) ?? new Dictionary<string, object?>();
            IReadOnlyDictionary<string, object?> incomingFields  = BuildFields(action.EntityType, action.IncomingValue) ?? new Dictionary<string, object?>();
            Dictionary<string, FieldMergeDecision>? originalDecisions = action.OriginalDecision is not null
                ? JsonSerializer.Deserialize<Dictionary<string, FieldMergeDecision>>(action.OriginalDecision)
                : null;

            foreach (string field in fieldNames)
            {
                FieldResolutionChoice? decision = null;
                string? customValue = null;
                if (originalDecisions is not null && originalDecisions.TryGetValue(field, out FieldMergeDecision stored))
                {
                    decision    = stored.Choice;
                    customValue = stored.Choice == FieldResolutionChoice.Custom ? DecodedCustomValueToPlainString(field, stored.CustomValue) : null;
                }

                rows.Add(new ImportActionFieldRowResponse
                {
                    ActionId           = action.Id,
                    EntityId           = action.EntityId,
                    EntityType         = action.EntityType,
                    Field              = field,
                    ExistingValue      = FieldValueToPlainString(field, existingFields.GetValueOrDefault(field)),
                    IncomingValue      = FieldValueToPlainString(field, incomingFields.GetValueOrDefault(field)),
                    Decision           = decision,
                    CustomValue        = customValue,
                    MarkCompletenessAs = action.MarkCompletenessAs.Parsed,
                });
            }
        }

        return rows;
    }

    /// <inheritdoc/>
    public async Task<int> DecideBatchAsync(string batchId, FieldResolutionChoice choice, CancellationToken cancellationToken = default)
    {
        IReadOnlyList<ImportActionEntity> actions = await _actionReader.GetAllForBatchAsync(batchId);

        List<ImportActionFieldRowDto> rows = [.. actions
            .SelectMany(action => ComputeAmbiguousFields(action)
                .Select(field => new ImportActionFieldRowDto
                {
                    ActionId   = action.Id,
                    EntityId   = action.EntityId,
                    EntityType = action.EntityType,
                    Field      = field,
                    Decision   = choice,
                }))];

        // Nothing conflicted means nothing this can settle: a batch of Blocked completeness holds
        // needs #66's per-item route, and reporting it as decided would be a lie the operator acts on.
        if (rows.Count == 0) return 0;

        await BulkDecideAsync(batchId, rows, cancellationToken);

        return rows.Select(row => row.ActionId).Distinct().Count();
    }

    /// <inheritdoc/>
    public async Task<BulkDecideResponse> BulkDecideAsync(string batchId, IReadOnlyList<ImportActionFieldRowDto> rows, CancellationToken cancellationToken = default)
    {
        Dictionary<Guid, ImportActionEntity> batchActions = (await _actionReader.GetAllForBatchAsync(batchId)).ToDictionary(a => a.Id);
        List<BulkDecideRowError> errors  = [];
        int decided = 0;

        foreach (IGrouping<Guid, ImportActionFieldRowDto> group in rows.GroupBy(r => r.ActionId))
        {
            Guid actionId   = group.Key;
            List<ImportActionFieldRowDto> groupRows  = [.. group];

            try
            {
                if (!batchActions.TryGetValue(actionId, out ImportActionEntity? action))
                    throw new InvalidOperationException($"Action '{actionId}' is not part of batch '{batchId}'.");

                ImportActionFieldRowDto? mismatched = groupRows.FirstOrDefault(r => r.EntityType != action.EntityType);
                if (mismatched is not null)
                    throw new InvalidOperationException($"Row EntityType '{mismatched.EntityType}' does not match action '{actionId}''s actual entity type '{action.EntityType}'.");

                ConflictDecisionRequest request = ImportActionFieldRowMapper.BuildRequest(action.EntityType, groupRows);
                ImportActionDecideResult result = await DecideAsync(actionId, request, cancellationToken);
                if (result.Outcome == ImportActionDecideOutcome.Decided)
                    decided++;
                else
                    errors.Add(new BulkDecideRowError { ActionId = actionId, Message = result.Describe() });
            }
            catch (Exception ex) when (ex is ImportActionUnknownEntityTypeException or ImportActionUnknownFieldException
                or InvalidOperationException)
            {
                errors.Add(new BulkDecideRowError { ActionId = actionId, Message = ex.Message });
            }
        }

        return new BulkDecideResponse { RowsProcessed = rows.Count, ActionsDecided = decided, Errors = errors };
    }

    private static string? FieldValueToPlainString(string field, object? value) =>
        field == "genres" && value is List<string> genres ? ImportActionFieldRowMapper.EncodeGenres(genres) : value?.ToString();

    // FieldMergeDecision.CustomValue round-trips through JsonSerializer as `object?`: on the way back
    // out of storage, System.Text.Json has no concrete type to deserialize into, so it boxes a
    // JsonElement rather than the original string/List<string>. Unwrapped here, the same way
    // FieldValueToPlainString unwraps a freshly-built (never-serialized) field value.
    private static string? DecodedCustomValueToPlainString(string field, object? customValue)
    {
        if (customValue is not JsonElement element || element.ValueKind == JsonValueKind.Null) return customValue?.ToString();

        if (field == "genres")
            return ImportActionFieldRowMapper.EncodeGenres([.. element.EnumerateArray().Select(e => e.GetString() ?? string.Empty)]);

        return element.ValueKind == JsonValueKind.String ? element.GetString() : element.GetRawText();
    }

    /// <inheritdoc/>
    public async Task<ImportActionDecideResult> DecideAsync(Guid actionId, ConflictDecisionRequest request, CancellationToken cancellationToken = default)
    {
        ImportActionEntity? action = await _actionReader.GetByIdAsync(actionId);
        if (action is null)
            return ImportActionDecideResult.NotFound(actionId);

        // #410: before any branch reads the payloads: an Add has no existing row to read, and a
        // resolved action of any kind has nothing left to decide.
        if (action.Status.Parsed is ImportActionStatus.Applied or ImportActionStatus.Discarded)
            return ImportActionDecideResult.AlreadyResolved(actionId, action.Status.Raw);

        // An Add held for review is waiting on its incoming content, resolved by correcting the file or
        // adding a rule; one that is not held has nothing to decide.
        if (action.ActionType.Parsed == ImportActionKind.Add)
            return action.Status.Parsed is ImportActionStatus.Pending or ImportActionStatus.Stale or ImportActionStatus.Blocked
                ? ImportActionDecideResult.HeldForReview(actionId, action.Status.Raw)
                : ImportActionDecideResult.NotDecidable(actionId, action.EntityType, action.ActionType.Raw);

        if (action.EntityType == ImportActionEntityTypes.Source && action.ActionType.Parsed == ImportActionKind.Modify)
        {
            SourceActionPayloadDto existingSourcePayload = JsonSerializer.Deserialize<SourceActionPayloadDto>(action.ExistingValue!)!;
            SourceActionPayloadDto incomingSourcePayload = JsonSerializer.Deserialize<SourceActionPayloadDto>(action.IncomingValue!)!;

            Dictionary<string, object?> existingSourceFields = ToFieldMap(existingSourcePayload);
            Dictionary<string, object?> incomingSourceFields = ToFieldMap(incomingSourcePayload);
            Dictionary<string, FieldMergeDecision> sourceDecisions      = ToSourceDecisionMap(request);

            FieldMergeResult sourceResult = FieldMergeResolver.ResolveWithDecisions(existingSourceFields, incomingSourceFields, sourceDecisions);
            if (sourceResult.UnresolvedFields.Count > 0)
                return ImportActionDecideResult.Unresolved(actionId, sourceResult.UnresolvedFields);

            SourceActionPayloadDto resolvedSourcePayload = new(
                (string)sourceResult.MergedFields["title"]!,
                (string)sourceResult.MergedFields["type"]!,
                (string?)sourceResult.MergedFields["date"],
                (string?)sourceResult.MergedFields["seriesId"]);

            return await _coordinator.DecideAsync(actionId, JsonSerializer.Serialize(resolvedSourcePayload), request.MarkCompletenessAs, JsonSerializer.Serialize(sourceDecisions));
        }

        if (action.EntityType == ImportActionEntityTypes.StageDirection && action.ActionType.Parsed == ImportActionKind.Modify)
        {
            StageDirectionActionPayloadDto existingStageDirectionPayload = JsonSerializer.Deserialize<StageDirectionActionPayloadDto>(action.ExistingValue!)!;
            StageDirectionActionPayloadDto incomingStageDirectionPayload = JsonSerializer.Deserialize<StageDirectionActionPayloadDto>(action.IncomingValue!)!;

            Dictionary<string, object?> existingStageDirectionFields = ToFieldMap(existingStageDirectionPayload);
            Dictionary<string, object?> incomingStageDirectionFields = ToFieldMap(incomingStageDirectionPayload);
            Dictionary<string, FieldMergeDecision> stageDirectionDecisions      = ToStageDirectionDecisionMap(request);

            FieldMergeResult stageDirectionResult = FieldMergeResolver.ResolveWithDecisions(existingStageDirectionFields, incomingStageDirectionFields, stageDirectionDecisions);
            if (stageDirectionResult.UnresolvedFields.Count > 0)
                return ImportActionDecideResult.Unresolved(actionId, stageDirectionResult.UnresolvedFields);

            StageDirectionActionPayloadDto resolvedStageDirectionPayload = new(
                (string)stageDirectionResult.MergedFields["text"]!,
                (string?)stageDirectionResult.MergedFields["imageUrl"],
                existingStageDirectionPayload.Translations);

            return await _coordinator.DecideAsync(actionId, JsonSerializer.Serialize(resolvedStageDirectionPayload), request.MarkCompletenessAs, JsonSerializer.Serialize(stageDirectionDecisions));
        }

        if (action.EntityType == ImportActionEntityTypes.SoundCue && action.ActionType.Parsed == ImportActionKind.Modify)
        {
            SoundCueActionPayloadDto existingSoundCuePayload = JsonSerializer.Deserialize<SoundCueActionPayloadDto>(action.ExistingValue!)!;
            SoundCueActionPayloadDto incomingSoundCuePayload = JsonSerializer.Deserialize<SoundCueActionPayloadDto>(action.IncomingValue!)!;

            Dictionary<string, object?> existingSoundCueFields = ToFieldMap(existingSoundCuePayload);
            Dictionary<string, object?> incomingSoundCueFields = ToFieldMap(incomingSoundCuePayload);
            Dictionary<string, FieldMergeDecision> soundCueDecisions      = ToSoundCueDecisionMap(request);

            FieldMergeResult soundCueResult = FieldMergeResolver.ResolveWithDecisions(existingSoundCueFields, incomingSoundCueFields, soundCueDecisions);
            if (soundCueResult.UnresolvedFields.Count > 0)
                return ImportActionDecideResult.Unresolved(actionId, soundCueResult.UnresolvedFields);

            SoundCueActionPayloadDto resolvedSoundCuePayload = new(
                (string)soundCueResult.MergedFields["text"]!,
                (string?)soundCueResult.MergedFields["soundFileUrl"],
                (string?)soundCueResult.MergedFields["imageUrl"],
                existingSoundCuePayload.Translations);

            return await _coordinator.DecideAsync(actionId, JsonSerializer.Serialize(resolvedSoundCuePayload), request.MarkCompletenessAs, JsonSerializer.Serialize(soundCueDecisions));
        }

        if (action.EntityType == ImportActionEntityTypes.Conversation && action.ActionType.Parsed == ImportActionKind.Modify)
        {
            ConversationActionPayloadDto existingConversationPayload = JsonSerializer.Deserialize<ConversationActionPayloadDto>(action.ExistingValue!)!;
            ConversationActionPayloadDto incomingConversationPayload = JsonSerializer.Deserialize<ConversationActionPayloadDto>(action.IncomingValue!)!;

            Dictionary<string, object?> existingConversationFields = new() { ["description"] = existingConversationPayload.Description };
            Dictionary<string, object?> incomingConversationFields = new() { ["description"] = incomingConversationPayload.Description };
            Dictionary<string, FieldMergeDecision> conversationDecisions      = [];
            if (request.ConversationDescription is { } cd)
                conversationDecisions["description"] = new FieldMergeDecision(cd.Choice, cd.Value);

            FieldMergeResult conversationResult = FieldMergeResolver.ResolveWithDecisions(existingConversationFields, incomingConversationFields, conversationDecisions);
            if (conversationResult.UnresolvedFields.Count > 0)
                return ImportActionDecideResult.Unresolved(actionId, conversationResult.UnresolvedFields);

            ConversationActionPayloadDto resolvedConversationPayload = new((string?)conversationResult.MergedFields["description"], []);

            return await _coordinator.DecideAsync(actionId, JsonSerializer.Serialize(resolvedConversationPayload), request.MarkCompletenessAs, JsonSerializer.Serialize(conversationDecisions));
        }

        if (action.EntityType == ImportActionEntityTypes.Person && action.ActionType.Parsed == ImportActionKind.Modify)
        {
            PersonActionPayloadDto existingPersonPayload = JsonSerializer.Deserialize<PersonActionPayloadDto>(action.ExistingValue!)!;
            PersonActionPayloadDto incomingPersonPayload = JsonSerializer.Deserialize<PersonActionPayloadDto>(action.IncomingValue!)!;

            Dictionary<string, object?> existingPersonFields = ToFieldMap(existingPersonPayload);
            Dictionary<string, object?> incomingPersonFields = ToFieldMap(incomingPersonPayload);
            Dictionary<string, FieldMergeDecision> personDecisions      = ToPersonDecisionMap(request);

            FieldMergeResult personResult = FieldMergeResolver.ResolveWithDecisions(existingPersonFields, incomingPersonFields, personDecisions);
            if (personResult.UnresolvedFields.Count > 0)
                return ImportActionDecideResult.Unresolved(actionId, personResult.UnresolvedFields);

            PersonActionPayloadDto resolvedPersonPayload = new(
                (string)personResult.MergedFields["name"]!,
                (string?)personResult.MergedFields["dateOfBirth"],
                (string?)personResult.MergedFields["dateOfDeath"]);

            return await _coordinator.DecideAsync(actionId, JsonSerializer.Serialize(resolvedPersonPayload), request.MarkCompletenessAs, JsonSerializer.Serialize(personDecisions));
        }

        if (action.EntityType == ImportActionEntityTypes.Character && action.ActionType.Parsed == ImportActionKind.Modify)
        {
            CharacterActionPayloadDto existingCharacterPayload = JsonSerializer.Deserialize<CharacterActionPayloadDto>(action.ExistingValue!)!;
            CharacterActionPayloadDto incomingCharacterPayload = JsonSerializer.Deserialize<CharacterActionPayloadDto>(action.IncomingValue!)!;

            Dictionary<string, object?> existingCharacterFields = ToFieldMap(existingCharacterPayload);
            Dictionary<string, object?> incomingCharacterFields = ToFieldMap(incomingCharacterPayload);
            Dictionary<string, FieldMergeDecision> characterDecisions      = ToCharacterDecisionMap(request);

            FieldMergeResult characterResult = FieldMergeResolver.ResolveWithDecisions(existingCharacterFields, incomingCharacterFields, characterDecisions);
            if (characterResult.UnresolvedFields.Count > 0)
                return ImportActionDecideResult.Unresolved(actionId, characterResult.UnresolvedFields);

            // #175: SourceId/SourceTitle/SourceType are never Modify-able (ADR 013 Decision 9): the
            // resolved payload carries the existing row's own values through unchanged, only Name
            // comes from FieldMergeResolver's result.
            CharacterActionPayloadDto resolvedCharacterPayload = new(
                existingCharacterPayload.SourceId,
                (string)characterResult.MergedFields["name"]!,
                existingCharacterPayload.SourceTitle,
                existingCharacterPayload.SourceType);

            return await _coordinator.DecideAsync(actionId, JsonSerializer.Serialize(resolvedCharacterPayload), request.MarkCompletenessAs, JsonSerializer.Serialize(characterDecisions));
        }

        if (action.EntityType == ImportActionEntityTypes.Series && action.ActionType.Parsed == ImportActionKind.Modify)
        {
            SeriesActionPayloadDto existingSeriesPayload = JsonSerializer.Deserialize<SeriesActionPayloadDto>(action.ExistingValue!)!;
            SeriesActionPayloadDto incomingSeriesPayload = JsonSerializer.Deserialize<SeriesActionPayloadDto>(action.IncomingValue!)!;

            Dictionary<string, object?> existingSeriesFields = ToFieldMap(existingSeriesPayload);
            Dictionary<string, object?> incomingSeriesFields = ToFieldMap(incomingSeriesPayload);
            Dictionary<string, FieldMergeDecision> seriesDecisions      = ToSeriesDecisionMap(request);

            FieldMergeResult seriesResult = FieldMergeResolver.ResolveWithDecisions(existingSeriesFields, incomingSeriesFields, seriesDecisions);
            if (seriesResult.UnresolvedFields.Count > 0)
                return ImportActionDecideResult.Unresolved(actionId, seriesResult.UnresolvedFields);

            // UniverseName only carries through when the resolved universeId is the incoming one: see
            // the matching comment in ImportActionPlanner.PlanSeriesAsync's merge branch.
            string? resolvedSeriesUniverseId = (string?)seriesResult.MergedFields["universeId"];
            SeriesActionPayloadDto resolvedSeriesPayload = new(
                (string)seriesResult.MergedFields["name"]!,
                resolvedSeriesUniverseId,
                resolvedSeriesUniverseId == incomingSeriesPayload.UniverseId ? incomingSeriesPayload.UniverseName : null);

            return await _coordinator.DecideAsync(actionId, JsonSerializer.Serialize(resolvedSeriesPayload), request.MarkCompletenessAs, JsonSerializer.Serialize(seriesDecisions));
        }

        if (action.EntityType == ImportActionEntityTypes.Universe && action.ActionType.Parsed == ImportActionKind.Modify)
        {
            UniverseActionPayloadDto existingUniversePayload = JsonSerializer.Deserialize<UniverseActionPayloadDto>(action.ExistingValue!)!;
            UniverseActionPayloadDto incomingUniversePayload = JsonSerializer.Deserialize<UniverseActionPayloadDto>(action.IncomingValue!)!;

            Dictionary<string, object?> existingUniverseFields = ToFieldMap(existingUniversePayload);
            Dictionary<string, object?> incomingUniverseFields = ToFieldMap(incomingUniversePayload);
            Dictionary<string, FieldMergeDecision> universeDecisions      = ToUniverseDecisionMap(request);

            FieldMergeResult universeResult = FieldMergeResolver.ResolveWithDecisions(existingUniverseFields, incomingUniverseFields, universeDecisions);
            if (universeResult.UnresolvedFields.Count > 0)
                return ImportActionDecideResult.Unresolved(actionId, universeResult.UnresolvedFields);

            UniverseActionPayloadDto resolvedUniversePayload = new((string)universeResult.MergedFields["name"]!);

            return await _coordinator.DecideAsync(actionId, JsonSerializer.Serialize(resolvedUniversePayload), request.MarkCompletenessAs, JsonSerializer.Serialize(universeDecisions));
        }

        if (action.EntityType != ImportActionEntityTypes.Quote)
            return ImportActionDecideResult.NotDecidable(actionId, action.EntityType, action.ActionType.Raw);

        QuoteActionPayloadDto existingPayload = JsonSerializer.Deserialize<QuoteActionPayloadDto>(action.ExistingValue!)!;
        QuoteActionPayloadDto incomingPayload = JsonSerializer.Deserialize<QuoteActionPayloadDto>(action.IncomingValue!)!;

        IReadOnlyDictionary<string, object?> existing  = QuoteFieldMerge.ToFieldMap(existingPayload.Fields);
        IReadOnlyDictionary<string, object?> incoming  = QuoteFieldMerge.ToFieldMap(incomingPayload.Fields);
        Dictionary<string, FieldMergeDecision> decisions = ToDecisionMap(request);

        // Validate immediately: an ambiguous field with no decision must fail here, not silently
        // defer the problem to apply time.
        FieldMergeResult result = QuoteFieldMerge.ResolveWithDecisions(existing, incoming, decisions);
        if (result.UnresolvedFields.Count > 0)
            return ImportActionDecideResult.Unresolved(actionId, result.UnresolvedFields);

        // Store the fully resolved payload (not the raw decision request): apply never needs to
        // re-run FieldMergeResolver or know about policies/decisions at all.
        QuoteActionPayloadDto resolvedPayload = new()
        {
            Fields      = QuoteFieldMerge.ToDto(result.MergedFields),
            SourceId    = incomingPayload.SourceId,
            CharacterId = incomingPayload.CharacterId,
            PersonId    = incomingPayload.PersonId,
        };

        return await _coordinator.DecideAsync(actionId, JsonSerializer.Serialize(resolvedPayload), request.MarkCompletenessAs, JsonSerializer.Serialize(decisions));
    }

    /// <inheritdoc/>
    public async Task UndoDecisionAsync(Guid actionId, CancellationToken cancellationToken = default)
        => await _coordinator.UndoDecisionAsync(actionId);

    /// <inheritdoc/>
    public async Task<ImportActionBatchStatusResponse?> ApplyBatchAsync(string batchId, InitiatorType initiatedByType = InitiatorType.WriteEndpoint, bool purgeOnSuccess = false, NotificationResolution? resolution = null, CancellationToken cancellationToken = default)
    {
        await ClearStaleAddTargetsAsync(batchId);

        IReadOnlyList<Guid>? pending = await _coordinator.TryApplyBatchAsync(
            batchId, (action, conn, tx) => ApplyResolvedActionAsync(action, conn, tx, initiatedByType), cancellationToken);

        if (pending is null)
        {
            await MarkImportBatchAppliedAsync(batchId);

            // #304: content has just landed, which resolves a reseed recommendation as surely as a
            // reseed would. Dismissed here rather than at each endpoint because this is the single
            // choke point both /import/ and /import/actions/apply funnel through, and because the
            // recommendation dedupes against active rows, one left undismissed would suppress every
            // later occurrence silently. Inside the success branch on purpose: a batch that left
            // actions pending closed no gap.
            // #308: `Reseeded` names what resolved it, not who asked: content landing is a reseed
            // whether the operator ran it from the notification or from the admin endpoint. Set here
            // rather than by the caller because this dismissal happens *during* the reseed, so a
            // caller's own later call finds the row already inactive and updates nothing.
            // #348: not while seeding. A seed applies one batch per file, so this would resolve the
            // notification while the run it belongs to is still going, before it has a result. A
            // notification is updated after the action that settles it has run, never during it: the
            // seed run's owner resolves it once the whole run has returned.
            if (initiatedByType is not InitiatorType.Seed)
                await notificationWriter.DismissByTriggerAsync(
                    NotificationDismissTrigger.Reseed, NotificationResolution.Reseeded);

            // #303: this batch's own review is over, so the alert reporting it is resolved. Scoped to
            // this batch rather than the trigger alone: several files can each be awaiting review at
            // once, and clearing the trigger wholesale would dismiss alerts for batches nobody touched.
            // #308: resolution is the caller's to state and is usually absent. Only a notification's own
            // action chose a side wholesale; the REST path decides per field, so it has no single answer
            // and passes none.
            await notificationWriter.DismissByTriggerAndBatchAsync(
                NotificationDismissTrigger.ImportReviewResolved, batchId, NotificationDismissReason.Resolved, resolution);

            // #249: the caller opted in to purging this batch's conflict-resolution data the moment
            // it's no longer needed: mirrors QuotinatorDatabaseInitializer's seeding-path auto-purge,
            // including the Audit_Entry trace, but decided per-call here rather than via config.
            if (purgeOnSuccess)
            {
                using IDbConnection conn = _factory.CreateConnection();
                conn.Open();
                await _actionWriter.DeleteForBatchAsync(batchId, conn);
                await _auditWriter.WriteAsync(new AuditEntryEntity
                {
                    TableName   = "Import_Action",
                    RecordId    = batchId,
                    Operation   = AuditOperation.Purge,
                    PerformedAt = DateTime.UtcNow,
                }, conn);
            }
        }

        return pending is null
            ? null
            : new ImportActionBatchStatusResponse { BatchId = batchId, PendingActionIds = pending };
    }

    /// <summary>
    /// #177: every caller of <see cref="ApplyBatchAsync"/> (the direct <c>/actions/apply</c> route and
    /// both call sites in <see cref="SqliteQuoteImportService"/>) must mark the owning
    /// <see cref="ImportBatchEntity"/> <see cref="ImportBatchStatus.Applied"/> once every one of its actions
    /// has genuinely applied, or it can never satisfy <see cref="ReverseBatchAsync"/>'s own
    /// <c>Status == Applied</c> precondition. This is the single shared choke point for that write.
    /// </summary>
    private async Task MarkImportBatchAppliedAsync(string batchId)
    {
        if (!Guid.TryParse(batchId, out Guid batchGuid))
            return;

        ImportBatchEntity? batch = await _importBatchRepository.GetByIdAsync(batchGuid);
        if (batch is null)
            return;

        batch.Status    = new SafeValue<ImportBatchStatus?>(ImportBatchStatus.Applied.ToString(), ImportBatchStatus.Applied);
        batch.AppliedAt = DateTime.UtcNow.ToString(SafeDateValue.TimestampFormat);
        await _importBatchRepository.UpdateAsync(batch);
    }

    /// <summary>
    /// #59: a soft-deleted row must never block a fresh insert at the same id: every existence
    /// check the planner relies on for duplicate detection filters <c>IsDeleted = 0</c>, so
    /// re-importing previously-undone content stages a fresh Add against an id that is still
    /// physically occupied by a soft-deleted row, and <c>INSERT OR IGNORE</c> would otherwise
    /// silently no-op against it. Hard-deletes every Add action's target before the batch applies.
    /// <para/>
    /// Must run in dependency order (Quote first, then Character, then Source/Person), not the
    /// apply-time insert order (Source/Person, then Character, then Quote): a stale Source or
    /// Character can still be physically referenced by a stale Quote/Character row (SQLite enforces
    /// foreign keys against the physical row, not the logical <c>IsDeleted</c> flag), so the
    /// referencing row must be cleared first regardless of which order the batch's own actions
    /// happen to apply in later. This runs once per batch, before <see cref="IImportActionCoordinator.TryApplyBatchAsync"/>
    /// opens its own transaction: not inside it, since hard-deleting an already soft-deleted row is
    /// idempotent and safe to repeat if a retry re-runs this pass.
    /// </summary>
    private async Task ClearStaleAddTargetsAsync(string batchId)
    {
        IReadOnlyList<ImportActionEntity> actions = await _actionReader.GetAllForBatchAsync(batchId);
        List<ImportActionEntity> adds    = [.. actions.Where(a => a.ActionType.Parsed == ImportActionKind.Add)];

        // Like Source below, a Quote Add's id can be file-authored (or QuoteIdentity.StableId-derived)
        // rather than always freshly computed the way Character/Series/Universe's always are: it is
        // canonicalized at ImportActionPlanner's capture point (ADR 012), so action.EntityId here is
        // already reliably canonical, but raw SQL (not the Guid-typed repository path) is still used
        // for consistency with Source/Person/Conversation/StageDirection/SoundCue below, all of which
        // share this same file-authored-id shape.
        using IDbConnection quoteConn = _factory.CreateConnection();
        quoteConn.Open();
        foreach (ImportActionEntity? action in adds.Where(a => a.EntityType == ImportActionEntityTypes.Quote))
        {
            // QuoteGenres/QuoteTranslations both carry a hard FK to Quotes(Id): a stale Quote's
            // genre rows (written by every Add, per QuoteSeedWriter.InsertGenresAsync) still
            // physically exist even though only the Quote row itself was soft-deleted on reversal,
            // and block the hard-delete below with the same FK violation this whole method exists to
            // avoid. Found live (T2), not by the unit suite: the test fixture used had no genres.
            await quoteConn.ExecuteAsync(Sql.QuoteGenres.DeleteForQuote, new { id = action.EntityId });
            await quoteConn.ExecuteAsync(Sql.QuoteTranslations.DeleteForQuote, new { id = action.EntityId });
            await quoteConn.ExecuteAsync(RepositorySql.HardDelete("Quotinator_Quote"), new { id = action.EntityId });
        }

        // Character/Person Add ids are always freshly computed via EntityIdentity (never a
        // natural-key lookup result: a natural-key match means "already exists", which is a Modify,
        // never an Add), and EntityIdentity.StableId always canonicalizes: safe to use the
        // repository's Guid-typed API here.
        foreach (ImportActionEntity? action in adds.Where(a => a.EntityType == ImportActionEntityTypes.Character))
        {
            // #179: CharacterSources carries a real FK to Characters(Id): its link row(s) must be
            // removed first, or the hard-delete below violates the FK (found live via this exact
            // regression: ApplyResolvedActionAsync_ReAddAfterSoftDelete_ResurrectsSoftDeletedRow /
            // ReverseBatchAsync_ThenReImport_QuoteWithGenres_ResurrectsWithoutForeignKeyViolation).
            await quoteConn.ExecuteAsync(Sql.CharacterSources.DeleteForCharacter, new { id = action.EntityId });
            await _characterRepository.HardDeleteAsync(Guid.Parse(action.EntityId));
        }

        // #162: unlike Character/Person, a Source Add's id is no longer always EntityIdentity-derived:
        // an explicit sources[] entry supplies its own file-authored id, which is not guaranteed to
        // be canonically cased the way EntityIdentity.StableId is. Raw SQL, not the Guid-typed
        // repository path, same reasoning as Conversation/StageDirection/SoundCue below.
        foreach (ImportActionEntity? action in adds.Where(a => a.EntityType == ImportActionEntityTypes.Source))
            await quoteConn.ExecuteAsync(RepositorySql.HardDelete("Quotinator_Source"), new { id = action.EntityId });

        // #173: a people[] entry supplies its own file-authored id, not guaranteed to be canonically
        // cased: raw SQL, not the Guid-typed repository path, same fix #162 made for Source above.
        foreach (ImportActionEntity? action in adds.Where(a => a.EntityType == ImportActionEntityTypes.Person))
            await quoteConn.ExecuteAsync(RepositorySql.HardDelete("Quotinator_Person"), new { id = action.EntityId });

        // #180: Series/Universe entries have no explicit-id file section (matched by Name only, like
        // Character/Person implicitly), so their Add id is always EntityIdentity-derived (always
        // canonical): the Guid-typed repository path would be safe here too, but raw SQL is used for
        // consistency with Sql.Series/Sql.Universe's own no-repository query set (#183/#187/#188 are
        // where a real IRestorableRepository<SeriesEntity>/<UniverseEntity> gets introduced).
        foreach (ImportActionEntity? action in adds.Where(a => a.EntityType == ImportActionEntityTypes.Series))
            await quoteConn.ExecuteAsync(RepositorySql.HardDelete("Quotinator_Series"), new { id = action.EntityId });

        foreach (ImportActionEntity? action in adds.Where(a => a.EntityType == ImportActionEntityTypes.Universe))
            await quoteConn.ExecuteAsync(RepositorySql.HardDelete("Quotinator_Universe"), new { id = action.EntityId });

        // #68: Conversation/StageDirection/SoundCue ids are explicit-in-file, like Quote's (not
        // EntityIdentity-derived like Character/Person's), so the same raw-SQL, no-forced-canonical-
        // casing approach applies here too, not the repository's Guid-typed path. Each clears its
        // own detail rows first (ConversationLines/*Translations), same FK-blocking reason as
        // QuoteGenres/QuoteTranslations above.
        foreach (ImportActionEntity? action in adds.Where(a => a.EntityType == ImportActionEntityTypes.Conversation))
        {
            await quoteConn.ExecuteAsync(Sql.ConversationLines.DeleteForConversation, new { id = action.EntityId });
            await quoteConn.ExecuteAsync(RepositorySql.HardDelete("Quotinator_Conversation"), new { id = action.EntityId });
        }

        foreach (ImportActionEntity? action in adds.Where(a => a.EntityType == ImportActionEntityTypes.StageDirection))
        {
            await quoteConn.ExecuteAsync(Sql.ConversationLines.DeleteForStageDirection, new { id = action.EntityId });
            await quoteConn.ExecuteAsync(Sql.StageDirectionTranslations.DeleteForStageDirection, new { id = action.EntityId });
            await quoteConn.ExecuteAsync(RepositorySql.HardDelete("Quotinator_StageDirection"), new { id = action.EntityId });
        }

        foreach (ImportActionEntity? action in adds.Where(a => a.EntityType == ImportActionEntityTypes.SoundCue))
        {
            await quoteConn.ExecuteAsync(Sql.ConversationLines.DeleteForSoundCue, new { id = action.EntityId });
            await quoteConn.ExecuteAsync(Sql.SoundCueTranslations.DeleteForSoundCue, new { id = action.EntityId });
            await quoteConn.ExecuteAsync(RepositorySql.HardDelete("Quotinator_SoundCue"), new { id = action.EntityId });
        }
    }

    /// <inheritdoc/>
    public async Task DiscardBatchAsync(string batchId, CancellationToken cancellationToken = default)
    {
        await _coordinator.DiscardBatchAsync(batchId, cancellationToken);

        // #303: discarding resolves the review as surely as deciding it does: the operator dealt with
        // the batch, choosing to keep none of it. Leaving the alert active would ask them to review
        // actions they have already thrown away.
        await notificationWriter.DismissByTriggerAndBatchAsync(
            NotificationDismissTrigger.ImportReviewResolved, batchId, NotificationDismissReason.Resolved);
    }

    /// <inheritdoc/>
    public async Task ReverseBatchAsync(string batchId, bool preview = false, InitiatorType initiatedByType = InitiatorType.WriteEndpoint, CancellationToken cancellationToken = default)
    {
        if (!Guid.TryParse(batchId, out Guid batchGuid))
            throw new ImportBatchNotFoundException(Guid.Empty);

        ImportBatchEntity batch = await _importBatchRepository.GetByIdAsync(batchGuid) ?? throw new ImportBatchNotFoundException(batchGuid);
        if (batch.IsDeleted)
            throw new ImportBatchNotFoundException(batchGuid); // Already reversed: treated as absent, matching every other soft-deleted row in this codebase.

        if (batch.Status.Parsed != ImportBatchStatus.Applied)
            throw new ImportBatchStateException(batchId, $"is not currently applied (status: {batch.Status.Raw}) and cannot be reversed.");

        // #59 Scope changes decision 7: strict global LIFO stack, not a per-entity overlap check:
        // GetAllAsync is already newest-first, IsDeleted = 0 filtered (Sql.ImportBatches.SelectAll).
        // The first Applied entry in that list is, by definition, the only batch currently reversible.
        IReadOnlyList<ImportBatchEntity> liveBatches = await _importBatchRepository.GetAllAsync();
        ImportBatchEntity? topOfStack  = liveBatches.FirstOrDefault(b => b.Status.Parsed == ImportBatchStatus.Applied);
        if (topOfStack is null || topOfStack.Id != batchGuid)
        {
            string blocker = topOfStack is null ? "no batch" : $"'{topOfStack.Name}' ({topOfStack.Id})";
            throw new ImportBatchStateException(batchId, $"is not the most recently applied batch: {blocker} must be reversed first.");
        }

        IReadOnlyList<ImportActionEntity> actions = await _actionReader.GetAllForBatchAsync(batchId);
        if (actions.Count == 0)
            throw new ImportBatchStateException(batchId, "has no actions and cannot be reversed.");

        // Preview stops here: every blocking condition above has already been checked, so a caller
        // knows whether the real call would succeed, without anything being written.
        if (preview)
            return;

        IReadOnlyList<Guid>? stillApplied = await _coordinator.TryReverseBatchAsync(
            batchId, (actions, conn, tx) => ReverseAppliedActionsAsync(actions, conn, tx, initiatedByType), cancellationToken);

        // Defensive only: batch.Status == Applied already guarantees every one of its actions is
        // Applied too (they transition together in TryApplyBatchAsync), so this should be unreachable.
        if (stillApplied is not null)
            throw new ImportBatchStateException(batchId, "has actions that are not Applied and cannot be reversed.");
    }

    /// <summary>
    /// The domain-specific whole-batch reversal callback passed to <see cref="IImportActionCoordinator.TryReverseBatchAsync"/>.
    /// Sorts Quote → Character → Source/Person (spec item 4's bottom-up ordering: a Source/Character
    /// still referenced by one of this batch's own about-to-be-removed quotes must not be kept just
    /// because it was checked before those quotes were cleared). As the last step, soft-deletes the
    /// batch's own <c>ImportBatch</c> row: see Scope changes decision 6.
    /// </summary>
    private async Task ReverseAppliedActionsAsync(IReadOnlyList<ImportActionEntity> actions, IDbConnection connection, IDbTransaction transaction, InitiatorType initiatedByType)
    {
        SqliteConnection sqliteConnection  = (SqliteConnection)connection;
        SqliteTransaction sqliteTransaction = (SqliteTransaction)transaction;
        SqliteUnitOfWork uow       = new(connection, transaction);
        string now       = DateTime.UtcNow.ToString(SafeDateValue.TimestampFormat);
        Guid batchGuid = Guid.Parse(actions[0].BatchId);
        QuoteSeedWriter.ChangeLogContext changeLog = new(_changeLogWriter, initiatedByType, actions[0].BatchId);

        Dictionary<string, int> order = new()
        {
            [ImportActionEntityTypes.Quote]        = 0,
            [ImportActionEntityTypes.Conversation] = 0,
            [ImportActionEntityTypes.Character]    = 1,
            [ImportActionEntityTypes.Source]       = 2,
            [ImportActionEntityTypes.Person]       = 2,
            // #180: reversed after Source (whose SeriesId may still point at it) and Universe after
            // Series (whose UniverseId may still point at it): same active-reference-respecting
            // ordering reasoning as StageDirection/SoundCue below, one level shallower.
            [ImportActionEntityTypes.Series]         = 3,
            [ImportActionEntityTypes.Universe]       = 4,
            // #68: reversed last: StageDirection/SoundCue's active-reference check (joined through
            // Conversations, see Sql.StageDirections.CountActiveReferences' remark) needs Conversation
            // already reversed in this same pass, or it would still see the about-to-be-removed
            // Conversation's lines as live references and refuse to soft-delete a StageDirection/
            // SoundCue this batch itself introduced alongside that Conversation.
            [ImportActionEntityTypes.StageDirection] = 4,
            [ImportActionEntityTypes.SoundCue]       = 4,
        };
        foreach (ImportActionEntity? action in actions.OrderBy(a => order.GetValueOrDefault(a.EntityType, 3)))
        {
            switch (action.EntityType)
            {
                case ImportActionEntityTypes.Quote:
                    await ReverseQuoteActionAsync(action, sqliteConnection, sqliteTransaction, now, changeLog);
                    break;
                case ImportActionEntityTypes.Character:
                    if (action.ActionType.Parsed == ImportActionKind.Modify)
                    {
                        // #175: a Modify reversal restores the prior Name: it never deletes anything
                        // (SourceId/SourceTitle/SourceType are immutable once a Character exists, ADR
                        // 013 Decision 9, so nothing else needs restoring), so no active-reference
                        // check is needed, mirroring Source's own Modify-reversal branch above.
                        CharacterActionPayloadDto existingCharacterPayload = JsonSerializer.Deserialize<CharacterActionPayloadDto>(action.ExistingValue!)!;
                        await sqliteConnection.ExecuteAsync(Sql.Characters.UpdateFieldsById, new
                        {
                            name = existingCharacterPayload.Name,
                            dateModified = now,
                            id = action.EntityId,
                        }, sqliteTransaction);
                        await QuoteSeedWriter.LogChangeAsync(changeLog, "character", action.EntityId, ChangeAction.Modified, oldValue: null, newValue: existingCharacterPayload, sqliteConnection, sqliteTransaction);
                        break;
                    }
                    bool charRefs = await HasActiveReferencesAsync(sqliteConnection, sqliteTransaction, Sql.Characters.CountActiveReferences, action.EntityId);
                    if (charRefs)
                        break;
                    await _characterRepository.SoftDeleteAsync(Guid.Parse(action.EntityId), uow);
                    await QuoteSeedWriter.LogChangeAsync(changeLog, "character", action.EntityId, ChangeAction.SoftDelete, oldValue: null, newValue: null, sqliteConnection, sqliteTransaction);
                    break;
                case ImportActionEntityTypes.Source:
                    if (action.ActionType.Parsed == ImportActionKind.Modify)
                    {
                        // #162: a Modify reversal restores the prior field values: it never deletes
                        // anything, so no active-reference check is needed (unlike an Add reversal).
                        SourceActionPayloadDto existingSourcePayload = JsonSerializer.Deserialize<SourceActionPayloadDto>(action.ExistingValue!)!;
                        await sqliteConnection.ExecuteAsync(Sql.Sources.UpdateFieldsById, new
                        {
                            title = existingSourcePayload.Title,
                            type  = existingSourcePayload.Type,
                            date  = existingSourcePayload.Date,
                            seriesId = existingSourcePayload.SeriesId,
                            seasonId = existingSourcePayload.SeasonId,
                            dateModified = now,
                            id    = action.EntityId,
                        }, sqliteTransaction);
                        await QuoteSeedWriter.LogChangeAsync(changeLog, "source", action.EntityId, ChangeAction.Modified, oldValue: null, newValue: existingSourcePayload, sqliteConnection, sqliteTransaction);
                        break;
                    }
                    bool sourceRefs = await HasActiveReferencesAsync(sqliteConnection, sqliteTransaction, Sql.Sources.CountActiveReferences, action.EntityId);
                    if (sourceRefs)
                        break;
                    // #162: raw SQL, not the Guid-typed repository path: see ClearStaleAddTargetsAsync's
                    // remark; a Source Add's id may now be an explicit, not-necessarily-canonically-cased
                    // file-authored id, not always an EntityIdentity-derived one.
                    await sqliteConnection.ExecuteAsync(RepositorySql.SoftDelete("Quotinator_Source"), new { now, id = action.EntityId }, sqliteTransaction);
                    await QuoteSeedWriter.LogChangeAsync(changeLog, "source", action.EntityId, ChangeAction.SoftDelete, oldValue: null, newValue: null, sqliteConnection, sqliteTransaction);
                    break;
                case ImportActionEntityTypes.Person:
                    if (action.ActionType.Parsed == ImportActionKind.Modify)
                    {
                        // #173: a Modify reversal restores the prior field values: it never deletes
                        // anything, so no active-reference check is needed (unlike an Add reversal).
                        PersonActionPayloadDto existingPersonPayload = JsonSerializer.Deserialize<PersonActionPayloadDto>(action.ExistingValue!)!;
                        await sqliteConnection.ExecuteAsync(Sql.People.UpdateFieldsById, new
                        {
                            name = existingPersonPayload.Name,
                            dateOfBirth = existingPersonPayload.DateOfBirth,
                            dateOfDeath = existingPersonPayload.DateOfDeath,
                            dateModified = now,
                            id = action.EntityId,
                        }, sqliteTransaction);
                        await QuoteSeedWriter.LogChangeAsync(changeLog, "person", action.EntityId, ChangeAction.Modified, oldValue: null, newValue: existingPersonPayload, sqliteConnection, sqliteTransaction);
                        break;
                    }
                    if (await HasActiveReferencesAsync(sqliteConnection, sqliteTransaction, Sql.People.CountActiveReferences, action.EntityId))
                        break;
                    // #173: raw SQL, not the Guid-typed repository path: a people[] Add's id may now
                    // be an explicit, not-necessarily-canonically-cased file-authored id, same fix #162
                    // made for Source (SqliteImportActionService.cs's Source case above).
                    await sqliteConnection.ExecuteAsync(RepositorySql.SoftDelete("Quotinator_Person"), new { now, id = action.EntityId }, sqliteTransaction);
                    await QuoteSeedWriter.LogChangeAsync(changeLog, "person", action.EntityId, ChangeAction.SoftDelete, oldValue: null, newValue: null, sqliteConnection, sqliteTransaction);
                    break;
                case ImportActionEntityTypes.Series:
                    if (action.ActionType.Parsed == ImportActionKind.Modify)
                    {
                        // #163: a Modify reversal restores the prior field values: it never deletes
                        // anything, so no active-reference check is needed (unlike an Add reversal).
                        SeriesActionPayloadDto existingSeriesPayload = JsonSerializer.Deserialize<SeriesActionPayloadDto>(action.ExistingValue!)!;
                        await sqliteConnection.ExecuteAsync(Sql.Series.UpdateFieldsById, new
                        {
                            name = existingSeriesPayload.Name,
                            universeId = existingSeriesPayload.UniverseId,
                            dateModified = now,
                            id = action.EntityId,
                        }, sqliteTransaction);
                        await QuoteSeedWriter.LogChangeAsync(changeLog, "series", action.EntityId, ChangeAction.Modified, oldValue: null, newValue: existingSeriesPayload, sqliteConnection, sqliteTransaction);
                        break;
                    }
                    // A Series Add is soft-deleted, guarded by the same active-reference check as
                    // Source/Person's own Add branch (a Source this same batch didn't touch may still
                    // point at it).
                    if (await HasActiveReferencesAsync(sqliteConnection, sqliteTransaction, Sql.Series.CountActiveReferences, action.EntityId))
                        break;
                    await sqliteConnection.ExecuteAsync(RepositorySql.SoftDelete("Quotinator_Series"), new { now, id = action.EntityId }, sqliteTransaction);
                    await QuoteSeedWriter.LogChangeAsync(changeLog, "series", action.EntityId, ChangeAction.SoftDelete, oldValue: null, newValue: null, sqliteConnection, sqliteTransaction);
                    break;
                case ImportActionEntityTypes.Universe:
                    if (action.ActionType.Parsed == ImportActionKind.Modify)
                    {
                        // #163: a Modify reversal restores the prior Name: it never deletes anything,
                        // so no active-reference check is needed (unlike an Add reversal).
                        UniverseActionPayloadDto existingUniversePayload = JsonSerializer.Deserialize<UniverseActionPayloadDto>(action.ExistingValue!)!;
                        await sqliteConnection.ExecuteAsync(Sql.Universe.UpdateFieldsById, new
                        {
                            name = existingUniversePayload.Name,
                            dateModified = now,
                            id = action.EntityId,
                        }, sqliteTransaction);
                        await QuoteSeedWriter.LogChangeAsync(changeLog, "universe", action.EntityId, ChangeAction.Modified, oldValue: null, newValue: existingUniversePayload, sqliteConnection, sqliteTransaction);
                        break;
                    }
                    // A Universe Add is soft-deleted: see Series' remark above.
                    if (await HasActiveReferencesAsync(sqliteConnection, sqliteTransaction, Sql.Universe.CountActiveReferences, action.EntityId))
                        break;
                    await sqliteConnection.ExecuteAsync(RepositorySql.SoftDelete("Quotinator_Universe"), new { now, id = action.EntityId }, sqliteTransaction);
                    await QuoteSeedWriter.LogChangeAsync(changeLog, "universe", action.EntityId, ChangeAction.SoftDelete, oldValue: null, newValue: null, sqliteConnection, sqliteTransaction);
                    break;
                case ImportActionEntityTypes.Conversation:
                    if (action.ActionType.Parsed == ImportActionKind.Modify)
                    {
                        // #176: a Modify reversal restores the prior Description only: it never
                        // touches Lines and never deletes anything, so no active-reference check is
                        // needed (unlike an Add reversal).
                        ConversationActionPayloadDto existingConversationPayload = JsonSerializer.Deserialize<ConversationActionPayloadDto>(action.ExistingValue!)!;
                        await sqliteConnection.ExecuteAsync(Sql.Conversations.UpdateDescriptionById, new
                        {
                            description = existingConversationPayload.Description,
                            dateModified = now,
                            id = action.EntityId,
                        }, sqliteTransaction);
                        await QuoteSeedWriter.LogChangeAsync(changeLog, "conversation", action.EntityId, ChangeAction.Modified, oldValue: null, newValue: existingConversationPayload, sqliteConnection, sqliteTransaction);
                        break;
                    }
                    // #68: id-keyed like Quote (explicit id-in-file, not EntityIdentity-derived):
                    // raw SQL, not the Guid-typed repository path, same reasoning as
                    // ReverseQuoteActionAsync's Add branch. No active-reference check: nothing else
                    // carries an FK to a Conversation (see Sql.Conversations' own remark). Its
                    // ConversationLines are left orphaned, same precedent as QuoteGenres/
                    // QuoteTranslations on a reversed Quote Add.
                    await sqliteConnection.ExecuteAsync(RepositorySql.SoftDelete("Quotinator_Conversation"), new { now, id = action.EntityId }, sqliteTransaction);
                    await QuoteSeedWriter.LogChangeAsync(changeLog, "conversation", action.EntityId, ChangeAction.SoftDelete, oldValue: null, newValue: null, sqliteConnection, sqliteTransaction);
                    break;
                case ImportActionEntityTypes.StageDirection:
                    if (action.ActionType.Parsed == ImportActionKind.Modify)
                    {
                        // #171: a Modify reversal restores the prior field values: it never deletes
                        // anything, so no active-reference check is needed (unlike an Add reversal).
                        StageDirectionActionPayloadDto existingStageDirectionPayload = JsonSerializer.Deserialize<StageDirectionActionPayloadDto>(action.ExistingValue!)!;
                        await sqliteConnection.ExecuteAsync(Sql.StageDirections.UpdateFieldsById, new
                        {
                            text = existingStageDirectionPayload.Text,
                            imageUrl = existingStageDirectionPayload.ImageUrl,
                            dateModified = now,
                            id = action.EntityId,
                        }, sqliteTransaction);
                        await QuoteSeedWriter.LogChangeAsync(changeLog, "stageDirection", action.EntityId, ChangeAction.Modified, oldValue: null, newValue: existingStageDirectionPayload, sqliteConnection, sqliteTransaction);
                        break;
                    }
                    if (await HasActiveReferencesAsync(sqliteConnection, sqliteTransaction, Sql.StageDirections.CountActiveReferences, action.EntityId))
                        break;
                    await sqliteConnection.ExecuteAsync(RepositorySql.SoftDelete("Quotinator_StageDirection"), new { now, id = action.EntityId }, sqliteTransaction);
                    await QuoteSeedWriter.LogChangeAsync(changeLog, "stageDirection", action.EntityId, ChangeAction.SoftDelete, oldValue: null, newValue: null, sqliteConnection, sqliteTransaction);
                    break;
                case ImportActionEntityTypes.SoundCue:
                    if (action.ActionType.Parsed == ImportActionKind.Modify)
                    {
                        // #172: a Modify reversal restores the prior field values: it never deletes
                        // anything, so no active-reference check is needed (unlike an Add reversal).
                        SoundCueActionPayloadDto existingSoundCuePayload = JsonSerializer.Deserialize<SoundCueActionPayloadDto>(action.ExistingValue!)!;
                        await sqliteConnection.ExecuteAsync(Sql.SoundCues.UpdateFieldsById, new
                        {
                            text = existingSoundCuePayload.Text,
                            soundFileUrl = existingSoundCuePayload.SoundFileUrl,
                            imageUrl = existingSoundCuePayload.ImageUrl,
                            dateModified = now,
                            id = action.EntityId,
                        }, sqliteTransaction);
                        await QuoteSeedWriter.LogChangeAsync(changeLog, "soundCue", action.EntityId, ChangeAction.Modified, oldValue: null, newValue: existingSoundCuePayload, sqliteConnection, sqliteTransaction);
                        break;
                    }
                    if (await HasActiveReferencesAsync(sqliteConnection, sqliteTransaction, Sql.SoundCues.CountActiveReferences, action.EntityId))
                        break;
                    await sqliteConnection.ExecuteAsync(RepositorySql.SoftDelete("Quotinator_SoundCue"), new { now, id = action.EntityId }, sqliteTransaction);
                    await QuoteSeedWriter.LogChangeAsync(changeLog, "soundCue", action.EntityId, ChangeAction.SoftDelete, oldValue: null, newValue: null, sqliteConnection, sqliteTransaction);
                    break;
                default:
                    throw new InvalidOperationException($"Action '{action.Id}' has an unrecognised EntityType '{action.EntityType}'.");
            }
        }

        await _importBatchRepository.SoftDeleteAsync(batchGuid, uow);
    }

    /// <summary>Reverses one Quote action: soft-delete for an Add, field-restore for a genuine Modify, no-op write for a Skip-policy Modify.</summary>
    private static async Task ReverseQuoteActionAsync(ImportActionEntity action, SqliteConnection connection, SqliteTransaction transaction, string now, QuoteSeedWriter.ChangeLogContext changeLog)
    {
        bool isAdd = action.ActionType.Parsed == ImportActionKind.Add;

        if (isAdd)
        {
            // Raw SQL, not _quoteRepository.SoftDeleteAsync: see ClearStaleAddTargetsAsync's remarks
            // on why Quote uses the same raw-SQL convention as Source/Person/Conversation/
            // StageDirection/SoundCue.
            await connection.ExecuteAsync(RepositorySql.SoftDelete("Quotinator_Quote"),
                new { now = DateTime.UtcNow.ToString(SafeDateValue.TimestampFormat), id = action.EntityId }, transaction);
            await QuoteSeedWriter.LogChangeAsync(changeLog, "quote", action.EntityId, ChangeAction.SoftDelete, oldValue: null, newValue: null, connection, transaction);
            return;
        }

        if (action.AppliedPolicy.Parsed == DuplicateResolutionPolicy.Skip)
            return; // Nothing was ever written for a Skip-policy Modify: its reversal is a no-op write.

        QuoteActionPayloadDto existingPayload = JsonSerializer.Deserialize<QuoteActionPayloadDto>(action.ExistingValue!)!;
        IReadOnlyDictionary<string, object?> existingFields  = QuoteFieldMerge.ToFieldMap(existingPayload.Fields);
        // Only .Id and .Translations are actually taken from this template (see ApplyMergedFields'
        // own remarks): QuoteText/Source are required properties but immediately overwritten below.
        SourceQuoteDto resolved = QuoteFieldMerge.ApplyMergedFields(existingFields, new SourceQuoteDto { Id = action.EntityId, QuoteText = string.Empty, Source = string.Empty });

        // #59 Risk 1: existingPayload.SourceId/CharacterId/PersonId are the *incoming* quote's
        // resolved ids at staging time (see ImportActionPlanner.PlanAsync), not the existing row's
        // actual linkage: invisible when source/character/author text didn't change, wrong the
        // moment it did. Re-resolve from the restored text via the same natural-key lookups the
        // planner itself uses; never trust the stored ids directly.
        Guid sourceId = await connection.ExecuteScalarAsync<Guid?>(Sql.Sources.SelectIdByTitleAndType,
            new { title = resolved.Source, type = resolved.Type.ToString() }, transaction) ?? throw new ImportBatchStateException(action.BatchId, $"cannot be reversed: action '{action.Id}''s original Source '{resolved.Source}' ({resolved.Type}) no longer exists.");
        Guid? characterId = null;
        if (!string.IsNullOrWhiteSpace(resolved.Character))
        {
            // #174/ADR 013: re-resolve via the same Series-scoped candidate lookup ResolveCharacterAsync
            // itself uses: sourceId is already a real, existing row at this point (checked above), so
            // its own SeriesId (if any) is the correct Series-relatedness signal here too.
            string resolvedSourceId = sourceId.ToCanonicalId();
            string? seriesId = await connection.ExecuteScalarAsync<string?>(
                Sql.Sources.SelectSeriesIdById, new { id = resolvedSourceId }, transaction);
            characterId = await connection.ExecuteScalarAsync<Guid?>(Sql.Characters.SelectGlobalCandidateId,
                new { sourceId = resolvedSourceId, name = resolved.Character, sourceType = resolved.Type.ToString(), seriesId }, transaction) ?? throw new ImportBatchStateException(action.BatchId, $"cannot be reversed: action '{action.Id}''s original Character '{resolved.Character}' no longer exists.");
        }

        Guid? personId = null;
        if (!string.IsNullOrWhiteSpace(resolved.Author))
        {
            personId = await connection.ExecuteScalarAsync<Guid?>(Sql.People.SelectIdByName, new { name = resolved.Author }, transaction) ?? throw new ImportBatchStateException(action.BatchId, $"cannot be reversed: action '{action.Id}''s original Person '{resolved.Author}' no longer exists.");
        }

        await connection.ExecuteAsync(Sql.QuoteGenres.DeleteForQuote, new { id = resolved.Id }, transaction);

        // ExistingBatchId, not action.BatchId (the reversing batch), restores provenance to the
        // batch that actually owns the content being brought back (#59 spec item 2 / Risk 2). Null
        // is itself a legitimate, meaningful value here (QuoteEntity.ImportBatchId's own remark:
        // "Null for records predating provenance tracking"): restoring it must preserve that, not
        // crash trying to parse a batch id that never existed.
        await connection.ExecuteAsync(Sql.Quotes.UpdateOnNewestWins, new
        {
            text    = resolved.QuoteText,
            lang    = resolved.OriginalLanguage,
            sid     = sourceId,
            cid     = characterId,
            pid     = personId,
            batchId = action.ExistingBatchId is null ? (Guid?)null : Guid.Parse(action.ExistingBatchId),
            mod     = now,
            id      = resolved.Id,
        }, transaction);

        await QuoteSeedWriter.InsertGenresAsync(connection, resolved, Guid.Parse(resolved.Id), now, transaction);
        await QuoteSeedWriter.LogChangeAsync(changeLog, "quote", resolved.Id, ChangeAction.Modified,
            oldValue: action.MergedFields ?? action.IncomingValue, newValue: existingPayload, connection, transaction);
    }

    /// <summary>Spec item 3: a Source/Character/Person Add is reversible only if no active row still references it.</summary>
    private static async Task<bool> HasActiveReferencesAsync(SqliteConnection connection, SqliteTransaction transaction, string countSql, string id)
        => await connection.ExecuteScalarAsync<int>(countSql, new { id }, transaction) > 0;

    // ── The domain-specific apply dispatch ──────────────────────────────────

    /// <summary>
    /// Given a <c>Decided</c> action, writes it to the entity's own table. Dispatches on
    /// <see cref="ImportActionEntity.EntityType"/>: Source/Character/Person are idempotent
    /// insert-if-not-exists using the precomputed stable id (safe even if a concurrently-applied
    /// batch already created the same row); Quote is a uniform, policy-agnostic write, since the
    /// planner/<see cref="DecideAsync"/> already computed the final resolved field values.
    /// </summary>
    private async Task ApplyResolvedActionAsync(ImportActionEntity action, IDbConnection connection, IDbTransaction transaction, InitiatorType initiatedByType)
    {
        SqliteConnection sqliteConnection  = (SqliteConnection)connection;
        SqliteTransaction sqliteTransaction = (SqliteTransaction)transaction;
        string now       = DateTime.UtcNow.ToString(SafeDateValue.TimestampFormat);
        Guid batchId   = Guid.Parse(action.BatchId);
        QuoteSeedWriter.ChangeLogContext changeLog = new(_changeLogWriter, initiatedByType, action.BatchId);

        switch (action.EntityType)
        {
            case ImportActionEntityTypes.Source:
            {
                    bool isSourceAdd = action.ActionType.Parsed == ImportActionKind.Add;
                if (isSourceAdd)
                {
                        SourceActionPayloadDto payload = JsonSerializer.Deserialize<SourceActionPayloadDto>(action.IncomingValue!)!;
                    await EnsureSourceExistsAsync(sqliteConnection, sqliteTransaction, action.EntityId, payload.Title, payload.Type, batchId, now, changeLog, payload.Date, payload.SeriesId, payload.SeasonId);
                }
                else
                {
                        SourceActionPayloadDto payload = JsonSerializer.Deserialize<SourceActionPayloadDto>(action.MergedFields
                        ?? throw new InvalidOperationException($"Action '{action.Id}' is Decided but has no resolved payload."))!;
                    await sqliteConnection.ExecuteAsync(Sql.Sources.UpdateFieldsById, new
                    {
                        title = payload.Title,
                        type  = payload.Type,
                        date  = payload.Date,
                        seriesId = payload.SeriesId,
                        seasonId = payload.SeasonId,
                        dateModified = now,
                        id    = action.EntityId,
                    }, sqliteTransaction);
                    await QuoteSeedWriter.LogChangeAsync(changeLog, "source", action.EntityId, ChangeAction.Modified,
                        oldValue: action.ExistingValue, newValue: payload, sqliteConnection, sqliteTransaction);
                }

                await ApplyCompletenessAsync(sqliteConnection, sqliteTransaction, Sql.Sources.SelectCompletenessById, Sql.Sources.UpdateCompletenessById, action.EntityId, action.MarkCompletenessAs.Parsed, now);
                break;
            }
            case ImportActionEntityTypes.Character:
            {
                    bool isCharacterAdd = action.ActionType.Parsed == ImportActionKind.Add;
                if (isCharacterAdd)
                {
                        CharacterActionPayloadDto payload = JsonSerializer.Deserialize<CharacterActionPayloadDto>(action.IncomingValue!)!;
                    // Defensive: CharacterSources.SourceId (#179) is a real FK, but System_ImportActions
                    // rows apply in whatever order the coordinator returns them: this action's own
                    // Source may not have applied yet. Idempotent, so re-running it here is safe either way.
                    await EnsureSourceExistsAsync(sqliteConnection, sqliteTransaction, payload.SourceId, payload.SourceTitle, payload.SourceType, batchId, now, changeLog);
                    await EnsureCharacterExistsAsync(sqliteConnection, sqliteTransaction, action.EntityId, payload.SourceId, payload.Name, payload.SourceType, batchId, now, changeLog);
                }
                else
                {
                        // #175: Modify only ever writes Name: SourceType is immutable once a Character
                        // exists (ADR 013 Decision 9), so this never touches CharacterSources.
                        CharacterActionPayloadDto payload = JsonSerializer.Deserialize<CharacterActionPayloadDto>(action.MergedFields
                        ?? throw new InvalidOperationException($"Action '{action.Id}' is Decided but has no resolved payload."))!;
                    await sqliteConnection.ExecuteAsync(Sql.Characters.UpdateFieldsById, new
                    {
                        name = payload.Name,
                        dateModified = now,
                        id = action.EntityId,
                    }, sqliteTransaction);
                    await QuoteSeedWriter.LogChangeAsync(changeLog, "character", action.EntityId, ChangeAction.Modified,
                        oldValue: action.ExistingValue, newValue: payload, sqliteConnection, sqliteTransaction);
                }

                await ApplyCompletenessAsync(sqliteConnection, sqliteTransaction, Sql.Characters.SelectCompletenessById, Sql.Characters.UpdateCompletenessById, action.EntityId, action.MarkCompletenessAs.Parsed, now);
                break;
            }
            case ImportActionEntityTypes.Person:
            {
                    bool isPersonAdd = action.ActionType.Parsed == ImportActionKind.Add;
                if (isPersonAdd)
                {
                        PersonActionPayloadDto payload = JsonSerializer.Deserialize<PersonActionPayloadDto>(action.IncomingValue!)!;
                    await EnsurePersonExistsAsync(sqliteConnection, sqliteTransaction, action.EntityId, payload.Name, batchId, now, changeLog,
                        payload.DateOfBirth, payload.DateOfDeath);
                }
                else
                {
                        PersonActionPayloadDto payload = JsonSerializer.Deserialize<PersonActionPayloadDto>(action.MergedFields
                        ?? throw new InvalidOperationException($"Action '{action.Id}' is Decided but has no resolved payload."))!;
                    await sqliteConnection.ExecuteAsync(Sql.People.UpdateFieldsById, new
                    {
                        name = payload.Name,
                        dateOfBirth = payload.DateOfBirth,
                        dateOfDeath = payload.DateOfDeath,
                        dateModified = now,
                        id = action.EntityId,
                    }, sqliteTransaction);
                    await QuoteSeedWriter.LogChangeAsync(changeLog, "person", action.EntityId, ChangeAction.Modified,
                        oldValue: action.ExistingValue, newValue: payload, sqliteConnection, sqliteTransaction);
                }

                await ApplyCompletenessAsync(sqliteConnection, sqliteTransaction, Sql.People.SelectCompletenessById, Sql.People.UpdateCompletenessById, action.EntityId, action.MarkCompletenessAs.Parsed, now);
                break;
            }
            case ImportActionEntityTypes.Universe:
            {
                    bool isUniverseAdd = action.ActionType.Parsed == ImportActionKind.Add;
                if (isUniverseAdd)
                {
                        UniverseActionPayloadDto payload = JsonSerializer.Deserialize<UniverseActionPayloadDto>(action.IncomingValue!)!;
                    await EnsureUniverseExistsAsync(sqliteConnection, sqliteTransaction, action.EntityId, payload.Name, batchId, now, changeLog);
                }
                else
                {
                        UniverseActionPayloadDto payload = JsonSerializer.Deserialize<UniverseActionPayloadDto>(action.MergedFields
                        ?? throw new InvalidOperationException($"Action '{action.Id}' is Decided but has no resolved payload."))!;
                    await sqliteConnection.ExecuteAsync(Sql.Universe.UpdateFieldsById, new
                    {
                        name = payload.Name,
                        dateModified = now,
                        id = action.EntityId,
                    }, sqliteTransaction);
                    await QuoteSeedWriter.LogChangeAsync(changeLog, "universe", action.EntityId, ChangeAction.Modified,
                        oldValue: action.ExistingValue, newValue: payload, sqliteConnection, sqliteTransaction);
                }

                await ApplyCompletenessAsync(sqliteConnection, sqliteTransaction, Sql.Universe.SelectCompletenessById, Sql.Universe.UpdateCompletenessById, action.EntityId, action.MarkCompletenessAs.Parsed, now);
                break;
            }
            case ImportActionEntityTypes.Series:
            {
                    bool isSeriesAdd = action.ActionType.Parsed == ImportActionKind.Add;
                if (isSeriesAdd)
                {
                        SeriesActionPayloadDto payload = JsonSerializer.Deserialize<SeriesActionPayloadDto>(action.IncomingValue!)!;
                    // Defensive: Series.UniverseId (#179) is a real FK, but System_ImportActions rows
                    // apply in whatever order the coordinator returns them: this action's own Universe
                    // may not have applied yet. Idempotent, so re-running it here is safe either way.
                    // Uses payload.UniverseName (the Universe's own name), not payload.Name (the
                    // Series' own name): passing the wrong one would create the Universe row under
                    // the Series' name if this defensive insert ever genuinely fires.
                    if (payload.UniverseId is not null)
                        await EnsureUniverseExistsAsync(sqliteConnection, sqliteTransaction, payload.UniverseId, payload.UniverseName, batchId, now, changeLog);
                    await EnsureSeriesExistsAsync(sqliteConnection, sqliteTransaction, action.EntityId, payload.Name, payload.UniverseId, batchId, now, changeLog);
                }
                else
                {
                        // #163: Modify writes Name and UniverseId: unlike Character's SourceType, a
                        // Series' UniverseId is not documented as immutable, so both are correctable.
                        SeriesActionPayloadDto payload = JsonSerializer.Deserialize<SeriesActionPayloadDto>(action.MergedFields
                        ?? throw new InvalidOperationException($"Action '{action.Id}' is Decided but has no resolved payload."))!;
                    // Uses payload.UniverseName (the Universe's own name), not payload.Name (the
                    // Series' own name): see the matching comment in the Add branch above.
                    if (payload.UniverseId is not null)
                        await EnsureUniverseExistsAsync(sqliteConnection, sqliteTransaction, payload.UniverseId, payload.UniverseName, batchId, now, changeLog);
                    await sqliteConnection.ExecuteAsync(Sql.Series.UpdateFieldsById, new
                    {
                        name = payload.Name,
                        universeId = payload.UniverseId,
                        dateModified = now,
                        id = action.EntityId,
                    }, sqliteTransaction);
                    await QuoteSeedWriter.LogChangeAsync(changeLog, "series", action.EntityId, ChangeAction.Modified,
                        oldValue: action.ExistingValue, newValue: payload, sqliteConnection, sqliteTransaction);
                }

                await ApplyCompletenessAsync(sqliteConnection, sqliteTransaction, Sql.Series.SelectCompletenessById, Sql.Series.UpdateCompletenessById, action.EntityId, action.MarkCompletenessAs.Parsed, now);
                break;
            }
            case ImportActionEntityTypes.Season:
            {
                if (action.ActionType.Parsed == ImportActionKind.Add)
                {
                    SeasonActionPayloadDto payload = JsonSerializer.Deserialize<SeasonActionPayloadDto>(action.IncomingValue!)!;
                    // Defensive, for the same reason as Series' own Universe insert above: Season.SeriesId
                    // is a real FK and actions apply in whatever order the coordinator returns them, so
                    // this Season's own Series may not have applied yet. Idempotent either way. Uses
                    // payload.SeriesName, the Series' own name, never the Season's title.
                    if (payload.SeriesId is not null)
                        await EnsureSeriesExistsAsync(sqliteConnection, sqliteTransaction, payload.SeriesId, payload.SeriesName ?? string.Empty, null, batchId, now, changeLog);
                    await EnsureSeasonExistsAsync(sqliteConnection, sqliteTransaction, action.EntityId, payload, batchId, now, changeLog);
                }
                else
                {
                    SeasonActionPayloadDto payload = JsonSerializer.Deserialize<SeasonActionPayloadDto>(action.MergedFields
                        ?? throw new InvalidOperationException($"Action '{action.Id}' is Decided but has no resolved payload."))!;
                    if (payload.SeriesId is not null)
                        await EnsureSeriesExistsAsync(sqliteConnection, sqliteTransaction, payload.SeriesId, payload.SeriesName ?? string.Empty, null, batchId, now, changeLog);
                    await sqliteConnection.ExecuteAsync(Sql.Season.UpdateFieldsById, new
                    {
                        number = payload.Number,
                        title = payload.Title,
                        subtitle = payload.Subtitle,
                        seriesId = payload.SeriesId,
                        dateModified = now,
                        id = action.EntityId,
                    }, sqliteTransaction);
                    await QuoteSeedWriter.LogChangeAsync(changeLog, "season", action.EntityId, ChangeAction.Modified,
                        oldValue: action.ExistingValue, newValue: payload, sqliteConnection, sqliteTransaction);
                }

                await ApplyCompletenessAsync(sqliteConnection, sqliteTransaction, Sql.Season.SelectCompletenessById, Sql.Season.UpdateCompletenessById, action.EntityId, action.MarkCompletenessAs.Parsed, now);
                break;
            }
            case ImportActionEntityTypes.Quote:
            {
                    bool isAdd = action.ActionType.Parsed == ImportActionKind.Add;

                // Skip means "existing row wins, untouched": no write, no changelog, matching #64's
                // policy exactly (the only difference from #149's model: the action row itself still
                // exists for audit visibility via GET /import/actions, even though nothing was written).
                // Only applies to a genuine duplicate Modify: a brand-new Add always writes, even
                // when the file's effective policy happens to be Skip (AppliedPolicy is stamped onto
                // every action, Add included, but Skip has no meaning for a row with nothing to
                // conflict against).
                if (!isAdd && action.AppliedPolicy.Parsed == DuplicateResolutionPolicy.Skip)
                    break;

                    string? json  = isAdd ? action.IncomingValue : action.MergedFields;
                    QuoteActionPayloadDto payload = JsonSerializer.Deserialize<QuoteActionPayloadDto>(json!)
                              ?? throw new InvalidOperationException($"Action '{action.Id}' is Decided but has no resolved payload.");
                    SourceQuoteDto resolved = new()
                    {
                    Id               = action.EntityId,
                    QuoteText        = payload.Fields.QuoteText!,
                    OriginalLanguage = payload.Fields.OriginalLanguage!,
                    Source           = payload.Fields.Source!,
                    Date             = payload.Fields.Date,
                    Character        = payload.Fields.Character,
                    Author           = payload.Fields.Author,
                    Type             = payload.Fields.Type ?? QuoteType.Unknown,
                    Genres           = payload.Fields.Genres,
                };

                // Defensive: same ordering caveat as Character above; this Quote's Source/Character/
                // Person actions may not have applied yet. resolved.Date is the quote-level "date
                // associated with the source" field (SourceQuoteDto.Date's own doc comment): the same
                // value a Source's own explicit sources[] entry would carry, for a Source that only
                // this quote ever introduces.
                await EnsureSourceExistsAsync(sqliteConnection, sqliteTransaction, payload.SourceId, resolved.Source, resolved.Type.ToString(), batchId, now, changeLog, resolved.Date);
                if (payload.CharacterId is not null)
                    await EnsureCharacterExistsAsync(sqliteConnection, sqliteTransaction, payload.CharacterId, payload.SourceId, resolved.Character!, resolved.Type.ToString(), batchId, now, changeLog);
                if (payload.PersonId is not null)
                    await EnsurePersonExistsAsync(sqliteConnection, sqliteTransaction, payload.PersonId, resolved.Author!, batchId, now, changeLog);

                if (isAdd)
                {
                    // #59: stale-row hard-delete already happened in ClearStaleAddTargetsAsync,
                    // before this batch's apply transaction opened: see that method's remarks for
                    // why it can't be done per-action, in insert order, here.
                    await sqliteConnection.ExecuteAsync(Sql.Quotes.Insert, new
                    {
                        resolved.Id,
                        resolved.QuoteText,
                        resolved.OriginalLanguage,
                        payload.SourceId,
                        payload.CharacterId,
                        payload.PersonId,
                        ImportBatchId    = batchId,
                        DateCreated      = now
                    }, sqliteTransaction);

                    await QuoteSeedWriter.LogChangeAsync(changeLog, "quote", resolved.Id, ChangeAction.Created,
                        oldValue: null, newValue: QuoteFieldMerge.ToFieldMap(resolved), sqliteConnection, sqliteTransaction);
                }
                else
                {
                    await sqliteConnection.ExecuteAsync(Sql.QuoteGenres.DeleteForQuote, new { id = resolved.Id }, sqliteTransaction);

                    await sqliteConnection.ExecuteAsync(Sql.Quotes.UpdateOnNewestWins, new
                    {
                        text    = resolved.QuoteText,
                        lang    = resolved.OriginalLanguage,
                        sid     = payload.SourceId,
                        cid     = payload.CharacterId,
                        pid     = payload.PersonId,
                        batchId,
                        mod     = now,
                        id      = resolved.Id,
                    }, sqliteTransaction);

                    await QuoteSeedWriter.LogChangeAsync(changeLog, "quote", resolved.Id, ChangeAction.Modified,
                        oldValue: action.ExistingValue, newValue: payload, sqliteConnection, sqliteTransaction);
                }

                await QuoteSeedWriter.InsertGenresAsync(sqliteConnection, resolved, Guid.Parse(resolved.Id), now, sqliteTransaction);
                await ApplyCompletenessAsync(sqliteConnection, sqliteTransaction, Sql.Quotes.SelectCompletenessById, Sql.Quotes.UpdateCompletenessById, resolved.Id, action.MarkCompletenessAs.Parsed, now);
                break;
            }
            case ImportActionEntityTypes.StageDirection:
            {
                    bool isStageDirectionAdd = action.ActionType.Parsed == ImportActionKind.Add;
                if (isStageDirectionAdd)
                {
                        StageDirectionActionPayloadDto payload = JsonSerializer.Deserialize<StageDirectionActionPayloadDto>(action.IncomingValue!)!;
                    await EnsureStageDirectionExistsAsync(sqliteConnection, sqliteTransaction, action.EntityId, payload, batchId, now, changeLog);
                }
                else
                {
                        StageDirectionActionPayloadDto payload = JsonSerializer.Deserialize<StageDirectionActionPayloadDto>(action.MergedFields
                        ?? throw new InvalidOperationException($"Action '{action.Id}' is Decided but has no resolved payload."))!;
                    await sqliteConnection.ExecuteAsync(Sql.StageDirections.UpdateFieldsById, new
                    {
                        text = payload.Text,
                        imageUrl = payload.ImageUrl,
                        dateModified = now,
                        id = action.EntityId,
                    }, sqliteTransaction);
                    await QuoteSeedWriter.LogChangeAsync(changeLog, "stageDirection", action.EntityId, ChangeAction.Modified,
                        oldValue: action.ExistingValue, newValue: payload, sqliteConnection, sqliteTransaction);
                }

                await ApplyCompletenessAsync(sqliteConnection, sqliteTransaction, Sql.StageDirections.SelectCompletenessById, Sql.StageDirections.UpdateCompletenessById, action.EntityId, action.MarkCompletenessAs.Parsed, now);
                break;
            }
            case ImportActionEntityTypes.SoundCue:
            {
                    bool isSoundCueAdd = action.ActionType.Parsed == ImportActionKind.Add;
                if (isSoundCueAdd)
                {
                        SoundCueActionPayloadDto payload = JsonSerializer.Deserialize<SoundCueActionPayloadDto>(action.IncomingValue!)!;
                    await EnsureSoundCueExistsAsync(sqliteConnection, sqliteTransaction, action.EntityId, payload, batchId, now, changeLog);
                }
                else
                {
                        SoundCueActionPayloadDto payload = JsonSerializer.Deserialize<SoundCueActionPayloadDto>(action.MergedFields
                        ?? throw new InvalidOperationException($"Action '{action.Id}' is Decided but has no resolved payload."))!;
                    await sqliteConnection.ExecuteAsync(Sql.SoundCues.UpdateFieldsById, new
                    {
                        text = payload.Text,
                        soundFileUrl = payload.SoundFileUrl,
                        imageUrl = payload.ImageUrl,
                        dateModified = now,
                        id = action.EntityId,
                    }, sqliteTransaction);
                    await QuoteSeedWriter.LogChangeAsync(changeLog, "soundCue", action.EntityId, ChangeAction.Modified,
                        oldValue: action.ExistingValue, newValue: payload, sqliteConnection, sqliteTransaction);
                }

                await ApplyCompletenessAsync(sqliteConnection, sqliteTransaction, Sql.SoundCues.SelectCompletenessById, Sql.SoundCues.UpdateCompletenessById, action.EntityId, action.MarkCompletenessAs.Parsed, now);
                break;
            }
            case ImportActionEntityTypes.Conversation:
            {
                if (action.ActionType.Parsed == ImportActionKind.Modify)
                {
                        ConversationActionPayloadDto modifyPayload = JsonSerializer.Deserialize<ConversationActionPayloadDto>(action.MergedFields
                        ?? throw new InvalidOperationException($"Action '{action.Id}' is Decided but has no resolved payload."))!;
                    await sqliteConnection.ExecuteAsync(Sql.Conversations.UpdateDescriptionById, new
                    {
                        description = modifyPayload.Description,
                        dateModified = now,
                        id = action.EntityId,
                    }, sqliteTransaction);
                    await QuoteSeedWriter.LogChangeAsync(changeLog, "conversation", action.EntityId, ChangeAction.Modified,
                        oldValue: action.ExistingValue, newValue: modifyPayload, sqliteConnection, sqliteTransaction);
                    await ApplyCompletenessAsync(sqliteConnection, sqliteTransaction, Sql.Conversations.SelectCompletenessById, Sql.Conversations.UpdateCompletenessById, action.EntityId, action.MarkCompletenessAs.Parsed, now);
                    break;
                }

                    // Trusts its referenced Quote/StageDirection/SoundCue rows already applied: see
                    // PlanAsync's remark on why that ordering is safe to rely on here, unlike
                    // Character/Quote's defensive re-ensure.
                    ConversationActionPayloadDto payload = JsonSerializer.Deserialize<ConversationActionPayloadDto>(action.IncomingValue!)!;
                    int inserted = await sqliteConnection.ExecuteAsync(Sql.Conversations.InsertIfNotExists,
                    new { Id = action.EntityId, payload.Description, ImportBatchId = batchId, DateCreated = now }, sqliteTransaction);

                if (inserted > 0)
                {
                    foreach (ConversationLinePayloadDto line in payload.Lines)
                    {
                        await sqliteConnection.ExecuteAsync(Sql.ConversationLines.Insert, new
                        {
                            Id               = Guid.NewGuid().ToString(),
                            ConversationId   = action.EntityId,
                            line.Order,
                            LineType         = line.Type.ToString(),
                            line.QuoteId,
                            line.StageDirectionId,
                            line.SoundCueId,
                            DateCreated      = now,
                        }, sqliteTransaction);
                    }

                    await QuoteSeedWriter.LogChangeAsync(changeLog, "conversation", action.EntityId, ChangeAction.Created,
                        oldValue: null, newValue: payload, sqliteConnection, sqliteTransaction);
                    await ApplyCompletenessAsync(sqliteConnection, sqliteTransaction, Sql.Conversations.SelectCompletenessById, Sql.Conversations.UpdateCompletenessById, action.EntityId, action.MarkCompletenessAs.Parsed, now);
                }
                break;
            }
            default:
                throw new InvalidOperationException($"Action '{action.Id}' has an unrecognised EntityType '{action.EntityType}'.");
        }
    }

    // ── Completeness (#165) ──────────────────────────────────────────────────

    /// <summary>
    /// Persists the row's <c>CompletenessStatus</c> after an apply: <paramref name="markCompletenessAs"/>
    /// (the decide-time override, if any) always wins; otherwise falls back to
    /// <see cref="CompletenessGuard.ComputeNextStatus"/> against the row's own current state. Callers
    /// pass their own <c>SelectCompletenessById</c>/<c>UpdateCompletenessById</c> query pair (one per
    /// entity table): this method itself has no table-specific knowledge.
    /// </summary>
    private static async Task ApplyCompletenessAsync(
        SqliteConnection connection, SqliteTransaction transaction,
        string selectCompletenessSql, string updateCompletenessSql,
        string id, CompletenessStatus? markCompletenessAs, string now)
    {
        (SafeValue<CompletenessStatus?> CompletenessStatus, IReadOnlyList<string> NoValueKnown) row = await connection.QuerySingleAsync<(SafeValue<CompletenessStatus?> CompletenessStatus, IReadOnlyList<string> NoValueKnown)>(
            selectCompletenessSql, new { id }, transaction);
        CompletenessStatus current = row.CompletenessStatus.Parsed ?? CompletenessStatus.Incomplete;
        CompletenessStatus next = markCompletenessAs ?? CompletenessGuard.ComputeNextStatus(current, row.NoValueKnown);

        if (next != current)
            await connection.ExecuteAsync(updateCompletenessSql, new { completenessStatus = next.ToString(), dateModified = now, id }, transaction);
    }

    // ── Idempotent ensure-exists helpers ────────────────────────────────────
    // Each is INSERT OR IGNORE keyed by a precomputed stable/real id, so calling any of these more
    // than once (from a dependent entity's own defensive check, or a concurrently-applied batch
    // that staged an Add for the same not-yet-existing row) is always safe.

    private static async Task EnsureSourceExistsAsync(
        SqliteConnection connection, SqliteTransaction transaction, string id, string title, string type,
        Guid batchId, string now, QuoteSeedWriter.ChangeLogContext changeLog, string? date = null, string? seriesId = null, string? seasonId = null)
    {
        // #59: stale-row hard-delete already happened in ClearStaleAddTargetsAsync: see its remarks.
        // #180: seriesId defaults to null: every defensive call site (Character/Quote's own "ensure
        // the referenced Source exists" checks) has no Series context of its own; only a genuine
        // Source Add action (which does) passes one.
        int inserted = await connection.ExecuteAsync(Sql.Sources.InsertIfNotExists,
            new { Id = id, Title = title, Type = type, Date = date, SeriesId = seriesId, SeasonId = seasonId, ImportBatchId = batchId, DateCreated = now }, transaction);
        if (inserted > 0)
            await QuoteSeedWriter.LogChangeAsync(changeLog, "source", id, ChangeAction.Created,
                oldValue: null, newValue: new { title, type, date, seriesId, seasonId }, connection, transaction);
    }

    private static async Task EnsureSeriesExistsAsync(
        SqliteConnection connection, SqliteTransaction transaction, string id, string name, string? universeId,
        Guid batchId, string now, QuoteSeedWriter.ChangeLogContext changeLog)
    {
        int inserted = await connection.ExecuteAsync(Sql.Series.InsertIfNotExists,
            new { Id = id, Name = name, UniverseId = universeId, ImportBatchId = batchId, DateCreated = now }, transaction);
        if (inserted > 0)
            await QuoteSeedWriter.LogChangeAsync(changeLog, "series", id, ChangeAction.Created,
                oldValue: null, newValue: new { name, universeId }, connection, transaction);
    }

    /// <summary>#375: idempotent Season insert, mirroring <see cref="EnsureSeriesExistsAsync"/>.</summary>
    private static async Task EnsureSeasonExistsAsync(
        SqliteConnection connection, SqliteTransaction transaction, string id, SeasonActionPayloadDto payload,
        Guid batchId, string now, QuoteSeedWriter.ChangeLogContext changeLog)
    {
        int inserted = await connection.ExecuteAsync(Sql.Season.InsertIfNotExists,
            new
            {
                Id = id,
                payload.Number,
                payload.Title,
                payload.Subtitle,
                payload.SeriesId,
                ImportBatchId = batchId,
                DateCreated = now,
            }, transaction);
        if (inserted > 0)
            await QuoteSeedWriter.LogChangeAsync(changeLog, "season", id, ChangeAction.Created,
                oldValue: null, newValue: new { payload.Number, payload.Title, payload.Subtitle, payload.SeriesId }, connection, transaction);
    }

    private static async Task EnsureUniverseExistsAsync(
        SqliteConnection connection, SqliteTransaction transaction, string id, string? name,
        Guid batchId, string now, QuoteSeedWriter.ChangeLogContext changeLog)
    {
        int inserted = await connection.ExecuteAsync(Sql.Universe.InsertIfNotExists,
            new { Id = id, Name = name, ImportBatchId = batchId, DateCreated = now }, transaction);
        if (inserted > 0)
            await QuoteSeedWriter.LogChangeAsync(changeLog, "universe", id, ChangeAction.Created,
                oldValue: null, newValue: new { name }, connection, transaction);
    }

    private static async Task EnsureCharacterExistsAsync(
        SqliteConnection connection, SqliteTransaction transaction, string id, string sourceId, string name, string sourceType,
        Guid batchId, string now, QuoteSeedWriter.ChangeLogContext changeLog)
    {
        // #59: stale-row hard-delete already happened in ClearStaleAddTargetsAsync: see its remarks.
        // #174/ADR 013: SourceType is only ever written here, on first insert (INSERT OR IGNORE: a
        // no-op against an already-existing row never touches its SourceType again). A Character's
        // Type anchor never changes after creation; only which Sources it links to can grow.
        int inserted = await connection.ExecuteAsync(Sql.Characters.InsertIfNotExists,
            new { Id = id, Name = name, SourceType = sourceType, ImportBatchId = batchId, DateCreated = now }, transaction);
        if (inserted > 0)
            await QuoteSeedWriter.LogChangeAsync(changeLog, "character", id, ChangeAction.Created,
                oldValue: null, newValue: new { name }, connection, transaction);

        // #179: Character<->Source is many-to-many via CharacterSources: always ensured alongside
        // the Character row itself, whether the Character was just inserted or already existed.
        await connection.ExecuteAsync(Sql.CharacterSources.InsertIfNotExists,
            new { Id = Guid.NewGuid().ToString(), CharacterId = id, SourceId = sourceId, DateCreated = now }, transaction);
    }

    private static async Task EnsurePersonExistsAsync(
        SqliteConnection connection, SqliteTransaction transaction, string id, string name,
        Guid batchId, string now, QuoteSeedWriter.ChangeLogContext changeLog,
        string? dateOfBirth = null, string? dateOfDeath = null)
    {
        // #59: stale-row hard-delete already happened in ClearStaleAddTargetsAsync: see its remarks.
        int inserted = await connection.ExecuteAsync(Sql.People.InsertIfNotExists,
            new { Id = id, Name = name, DateOfBirth = dateOfBirth, DateOfDeath = dateOfDeath, ImportBatchId = batchId, DateCreated = now }, transaction);
        if (inserted > 0)
            await QuoteSeedWriter.LogChangeAsync(changeLog, "person", id, ChangeAction.Created,
                oldValue: null, newValue: new { name, dateOfBirth, dateOfDeath }, connection, transaction);
    }

    /// <summary>#68: id-keyed like Quote (see <see cref="ImportActionEntityTypes.Conversation"/>'s remark), not natural-key-keyed like the three helpers above: <paramref name="id"/> is the file's own explicit id, used as-is.</summary>
    private static async Task EnsureStageDirectionExistsAsync(
        SqliteConnection connection, SqliteTransaction transaction, string id, StageDirectionActionPayloadDto payload,
        Guid batchId, string now, QuoteSeedWriter.ChangeLogContext changeLog)
    {
        // #59: stale-row hard-delete already happened in ClearStaleAddTargetsAsync: see its remarks.
        int inserted = await connection.ExecuteAsync(Sql.StageDirections.InsertIfNotExists,
            new { Id = id, payload.Text, payload.ImageUrl, ImportBatchId = batchId, DateCreated = now }, transaction);
        if (inserted == 0) return;

        foreach ((string? language, SourceStageDirectionTranslation? translation) in payload.Translations)
        {
            await connection.ExecuteAsync(Sql.StageDirectionTranslations.Insert, new
            {
                Id               = Guid.NewGuid().ToString(),
                StageDirectionId = id,
                Language         = language,
                translation.Text,
                DateCreated      = now,
            }, transaction);
        }

        await QuoteSeedWriter.LogChangeAsync(changeLog, "stageDirection", id, ChangeAction.Created,
            oldValue: null, newValue: payload, connection, transaction);
    }

    /// <summary>#68: id-keyed like <see cref="EnsureStageDirectionExistsAsync"/>: see its remark.</summary>
    private static async Task EnsureSoundCueExistsAsync(
        SqliteConnection connection, SqliteTransaction transaction, string id, SoundCueActionPayloadDto payload,
        Guid batchId, string now, QuoteSeedWriter.ChangeLogContext changeLog)
    {
        // #59: stale-row hard-delete already happened in ClearStaleAddTargetsAsync: see its remarks.
        int inserted = await connection.ExecuteAsync(Sql.SoundCues.InsertIfNotExists,
            new { Id = id, payload.Text, payload.SoundFileUrl, payload.ImageUrl, ImportBatchId = batchId, DateCreated = now }, transaction);
        if (inserted == 0) return;

        foreach ((string? language, SourceSoundCueTranslation? translation) in payload.Translations)
        {
            await connection.ExecuteAsync(Sql.SoundCueTranslations.Insert, new
            {
                Id          = Guid.NewGuid().ToString(),
                SoundCueId  = id,
                Language    = language,
                translation.Text,
                DateCreated = now,
            }, transaction);
        }

        await QuoteSeedWriter.LogChangeAsync(changeLog, "soundCue", id, ChangeAction.Created,
            oldValue: null, newValue: payload, connection, transaction);
    }

    // ── GetPagedAsync helpers ────────────────────────────────────────────────

    private async Task<ImportActionSummaryResponse> ToSummaryAsync(ImportActionEntity action, Dictionary<string, IReadOnlyList<ImportActionEntity>> batchCache)
        => new()
        {
            Id               = action.Id,
            BatchId          = action.BatchId,
            ActionType       = action.ActionType.Raw,
            EntityType       = action.EntityType,
            EntityId         = action.EntityId,
            ExistingBatchId  = action.ExistingBatchId,
            Status           = action.Status.Raw,
            AppliedPolicy    = action.AppliedPolicy.Raw,
            DetectedAt       = action.DetectedAt,
            AppliedAt        = action.AppliedAt,
            DiscardedAt      = action.DiscardedAt,
            // #374: an Add's ExistingValue is never a full payload to build fields from: it is either
            // absent, or (Quote only) a `{ conflictingQuoteId }` marker referencing a different row
            // entirely (step 7's quote-uniqueness collision). Only a Modify's ExistingValue is ever the
            // existing row's real fields.
            ExistingFields   = action.ActionType.Parsed == ImportActionKind.Add ? null : BuildFields(action.EntityType, action.ExistingValue),
            IncomingFields   = BuildFields(action.EntityType, action.IncomingValue) ?? new Dictionary<string, object?>(),
            MergedFields     = BuildFields(action.EntityType, action.MergedFields),
            RelatedActionIds = await ComputeRelatedActionIdsAsync(action, batchCache),
            AmbiguousFields  = ComputeAmbiguousFields(action),
        };

    private static IReadOnlyDictionary<string, object?>? BuildFields(string entityType, string? json)
    {
        if (json is null) return null;
        return entityType switch
        {
            "Quote"          => QuoteFieldMerge.ToFieldMap(JsonSerializer.Deserialize<QuoteActionPayloadDto>(json)!.Fields),
            "Source"         => ToFieldMap(JsonSerializer.Deserialize<SourceActionPayloadDto>(json)!),
            "Character"      => ToFieldMap(JsonSerializer.Deserialize<CharacterActionPayloadDto>(json)!),
            "Person"         => ToFieldMap(JsonSerializer.Deserialize<PersonActionPayloadDto>(json)!),
            "StageDirection" => ToFieldMap(JsonSerializer.Deserialize<StageDirectionActionPayloadDto>(json)!),
            "SoundCue"       => ToFieldMap(JsonSerializer.Deserialize<SoundCueActionPayloadDto>(json)!),
            "Conversation"   => ToFieldMap(JsonSerializer.Deserialize<ConversationActionPayloadDto>(json)!),
            "Series"         => ToFieldMap(JsonSerializer.Deserialize<SeriesActionPayloadDto>(json)!),
            "Universe"       => ToFieldMap(JsonSerializer.Deserialize<UniverseActionPayloadDto>(json)!),
            _                => null,
        };
    }

    private static Dictionary<string, object?> ToFieldMap(SourceActionPayloadDto payload) =>
        new()
        { ["title"] = payload.Title, ["type"] = payload.Type, ["date"] = payload.Date, ["seriesId"] = payload.SeriesId };

    private static Dictionary<string, object?> ToFieldMap(CharacterActionPayloadDto payload) =>
        new()
        { ["name"] = payload.Name, ["sourceId"] = payload.SourceId };

    private static Dictionary<string, object?> ToFieldMap(PersonActionPayloadDto payload) =>
        new()
        { ["name"] = payload.Name, ["dateOfBirth"] = payload.DateOfBirth, ["dateOfDeath"] = payload.DateOfDeath };

    private static Dictionary<string, object?> ToFieldMap(StageDirectionActionPayloadDto payload) =>
        new()
        { ["text"] = payload.Text, ["imageUrl"] = payload.ImageUrl };

    private static Dictionary<string, object?> ToFieldMap(SoundCueActionPayloadDto payload) =>
        new()
        { ["text"] = payload.Text, ["soundFileUrl"] = payload.SoundFileUrl, ["imageUrl"] = payload.ImageUrl };

    private static Dictionary<string, object?> ToFieldMap(ConversationActionPayloadDto payload) =>
        new()
        { ["description"] = payload.Description, ["lineCount"] = payload.Lines.Count };

    /// <summary>Same key names as <see cref="Quotinator.Core.Database.ImportActionPlanner"/>'s own private overload: must stay in sync (#163).</summary>
    private static Dictionary<string, object?> ToFieldMap(SeriesActionPayloadDto payload) =>
        new()
        { ["name"] = payload.Name, ["universeId"] = payload.UniverseId };

    /// <summary>Same key name as <see cref="Quotinator.Core.Database.ImportActionPlanner"/>'s own private overload: must stay in sync (#163).</summary>
    private static Dictionary<string, object?> ToFieldMap(UniverseActionPayloadDto payload) =>
        new()
        { ["name"] = payload.Name };

    private static IReadOnlyList<string> ComputeAmbiguousFields(ImportActionEntity action)
    {
        if (action.Status.Parsed != ImportActionStatus.Pending)
            return [];

        // #374: a Pending Add (e.g. a series-capable Source's own date conflict) has no existing row to
        // diff against: the reviewer is deciding where the whole new row belongs, not resolving a
        // per-field disagreement on an existing one. Every other Pending action pairs with Modify and
        // always carries a real ExistingValue, so this is the only case with nothing to compute here.
        if (action.ExistingValue is null)
            return [];

        IReadOnlyDictionary<string, object?> existing;
        IReadOnlyDictionary<string, object?> incoming;

        switch (action.EntityType)
        {
            case ImportActionEntityTypes.Quote:
            {
                QuoteActionPayloadDto existingPayload = JsonSerializer.Deserialize<QuoteActionPayloadDto>(action.ExistingValue!)!;
                QuoteActionPayloadDto incomingPayload = JsonSerializer.Deserialize<QuoteActionPayloadDto>(action.IncomingValue!)!;
                return QuoteFieldMerge.ResolveWithDecisions(
                    QuoteFieldMerge.ToFieldMap(existingPayload.Fields),
                    QuoteFieldMerge.ToFieldMap(incomingPayload.Fields),
                    new Dictionary<string, FieldMergeDecision>()).UnresolvedFields;
            }
            case ImportActionEntityTypes.Source:
            {
                existing = ToFieldMap(JsonSerializer.Deserialize<SourceActionPayloadDto>(action.ExistingValue!)!);
                incoming = ToFieldMap(JsonSerializer.Deserialize<SourceActionPayloadDto>(action.IncomingValue!)!);
                break;
            }
            case ImportActionEntityTypes.Person:
            {
                existing = ToFieldMap(JsonSerializer.Deserialize<PersonActionPayloadDto>(action.ExistingValue!)!);
                incoming = ToFieldMap(JsonSerializer.Deserialize<PersonActionPayloadDto>(action.IncomingValue!)!);
                break;
            }
            case ImportActionEntityTypes.Character:
            {
                existing = ToFieldMap(JsonSerializer.Deserialize<CharacterActionPayloadDto>(action.ExistingValue!)!);
                incoming = ToFieldMap(JsonSerializer.Deserialize<CharacterActionPayloadDto>(action.IncomingValue!)!);
                break;
            }
            case ImportActionEntityTypes.StageDirection:
            {
                existing = ToFieldMap(JsonSerializer.Deserialize<StageDirectionActionPayloadDto>(action.ExistingValue!)!);
                incoming = ToFieldMap(JsonSerializer.Deserialize<StageDirectionActionPayloadDto>(action.IncomingValue!)!);
                break;
            }
            case ImportActionEntityTypes.SoundCue:
            {
                existing = ToFieldMap(JsonSerializer.Deserialize<SoundCueActionPayloadDto>(action.ExistingValue!)!);
                incoming = ToFieldMap(JsonSerializer.Deserialize<SoundCueActionPayloadDto>(action.IncomingValue!)!);
                break;
            }
            case ImportActionEntityTypes.Conversation:
            {
                    ConversationActionPayloadDto existingPayload = JsonSerializer.Deserialize<ConversationActionPayloadDto>(action.ExistingValue!)!;
                    ConversationActionPayloadDto incomingPayload = JsonSerializer.Deserialize<ConversationActionPayloadDto>(action.IncomingValue!)!;
                existing = new Dictionary<string, object?> { ["description"] = existingPayload.Description };
                incoming = new Dictionary<string, object?> { ["description"] = incomingPayload.Description };
                break;
            }
            case ImportActionEntityTypes.Series:
            {
                existing = ToFieldMap(JsonSerializer.Deserialize<SeriesActionPayloadDto>(action.ExistingValue!)!);
                incoming = ToFieldMap(JsonSerializer.Deserialize<SeriesActionPayloadDto>(action.IncomingValue!)!);
                break;
            }
            case ImportActionEntityTypes.Universe:
            {
                existing = ToFieldMap(JsonSerializer.Deserialize<UniverseActionPayloadDto>(action.ExistingValue!)!);
                incoming = ToFieldMap(JsonSerializer.Deserialize<UniverseActionPayloadDto>(action.IncomingValue!)!);
                break;
            }
            default:
                return [];
        }

        return FieldMergeResolver.ResolveWithDecisions(existing, incoming, new Dictionary<string, FieldMergeDecision>()).UnresolvedFields;
    }

    private async Task<IReadOnlyList<Guid>> ComputeRelatedActionIdsAsync(ImportActionEntity action, Dictionary<string, IReadOnlyList<ImportActionEntity>> batchCache)
    {
        if (action.EntityType != ImportActionEntityTypes.Quote) return [];

        string json    = action.ActionType.Parsed == ImportActionKind.Add ? action.IncomingValue : (action.MergedFields ?? action.IncomingValue);
        QuoteActionPayloadDto payload = JsonSerializer.Deserialize<QuoteActionPayloadDto>(json!)!;

        if (!batchCache.TryGetValue(action.BatchId, out IReadOnlyList<ImportActionEntity>? batchActions))
        {
            batchActions = await _actionReader.GetAllForBatchAsync(action.BatchId);
            batchCache[action.BatchId] = batchActions;
        }

        List<Guid> related = [];
        foreach (ImportActionEntity candidate in batchActions)
        {
            if (candidate.Id == action.Id) continue;
            if (candidate.EntityType == ImportActionEntityTypes.Source    && candidate.EntityId == payload.SourceId) related.Add(candidate.Id);
            if (candidate.EntityType == ImportActionEntityTypes.Character && payload.CharacterId is not null && candidate.EntityId == payload.CharacterId) related.Add(candidate.Id);
            if (candidate.EntityType == ImportActionEntityTypes.Person    && payload.PersonId is not null && candidate.EntityId == payload.PersonId) related.Add(candidate.Id);
        }
        return related;
    }

    private static Dictionary<string, FieldMergeDecision> ToDecisionMap(ConflictDecisionRequest request)
    {
        Dictionary<string, FieldMergeDecision> map = [];

        void Add(string field, FieldDecision? decision)
        {
            if (decision is null) return;
            map[field] = new FieldMergeDecision(decision.Choice, decision.Value);
        }

        Add("quoteText", request.QuoteText);
        Add("originalLanguage", request.OriginalLanguage);
        Add("source", request.Source);
        Add("date", request.Date);
        Add("character", request.Character);
        Add("author", request.Author);
        Add("type", request.Type);

        if (request.Genres is not null)
            map["genres"] = new FieldMergeDecision(request.Genres.Choice, request.Genres.Value);

        return map;
    }

    private static Dictionary<string, FieldMergeDecision> ToSourceDecisionMap(ConflictDecisionRequest request)
    {
        Dictionary<string, FieldMergeDecision> map = [];

        void Add(string field, FieldDecision? decision)
        {
            if (decision is null) return;
            map[field] = new FieldMergeDecision(decision.Choice, decision.Value);
        }

        Add("title", request.SourceTitle);
        Add("type", request.SourceType);
        Add("date", request.SourceDate);
        Add("seriesId", request.SourceSeriesId);

        return map;
    }

    private static Dictionary<string, FieldMergeDecision> ToPersonDecisionMap(ConflictDecisionRequest request)
    {
        Dictionary<string, FieldMergeDecision> map = [];

        void Add(string field, FieldDecision? decision)
        {
            if (decision is null) return;
            map[field] = new FieldMergeDecision(decision.Choice, decision.Value);
        }

        Add("name", request.PersonName);
        Add("dateOfBirth", request.PersonDateOfBirth);
        Add("dateOfDeath", request.PersonDateOfDeath);

        return map;
    }

    private static Dictionary<string, FieldMergeDecision> ToCharacterDecisionMap(ConflictDecisionRequest request)
    {
        Dictionary<string, FieldMergeDecision> map = [];

        void Add(string field, FieldDecision? decision)
        {
            if (decision is null) return;
            map[field] = new FieldMergeDecision(decision.Choice, decision.Value);
        }

        Add("name", request.CharacterName);

        return map;
    }

    private static Dictionary<string, FieldMergeDecision> ToSeriesDecisionMap(ConflictDecisionRequest request)
    {
        Dictionary<string, FieldMergeDecision> map = [];

        void Add(string field, FieldDecision? decision)
        {
            if (decision is null) return;
            map[field] = new FieldMergeDecision(decision.Choice, decision.Value);
        }

        Add("name", request.SeriesName);
        Add("universeId", request.SeriesUniverseId);

        return map;
    }

    private static Dictionary<string, FieldMergeDecision> ToUniverseDecisionMap(ConflictDecisionRequest request)
    {
        Dictionary<string, FieldMergeDecision> map = [];

        void Add(string field, FieldDecision? decision)
        {
            if (decision is null) return;
            map[field] = new FieldMergeDecision(decision.Choice, decision.Value);
        }

        Add("name", request.UniverseName);

        return map;
    }

    private static Dictionary<string, FieldMergeDecision> ToStageDirectionDecisionMap(ConflictDecisionRequest request)
    {
        Dictionary<string, FieldMergeDecision> map = [];

        void Add(string field, FieldDecision? decision)
        {
            if (decision is null) return;
            map[field] = new FieldMergeDecision(decision.Choice, decision.Value);
        }

        Add("text", request.StageDirectionText);
        Add("imageUrl", request.StageDirectionImageUrl);

        return map;
    }

    private static Dictionary<string, FieldMergeDecision> ToSoundCueDecisionMap(ConflictDecisionRequest request)
    {
        Dictionary<string, FieldMergeDecision> map = [];

        void Add(string field, FieldDecision? decision)
        {
            if (decision is null) return;
            map[field] = new FieldMergeDecision(decision.Choice, decision.Value);
        }

        Add("text", request.SoundCueText);
        Add("soundFileUrl", request.SoundCueSoundFileUrl);
        Add("imageUrl", request.SoundCueImageUrl);

        return map;
    }
}
