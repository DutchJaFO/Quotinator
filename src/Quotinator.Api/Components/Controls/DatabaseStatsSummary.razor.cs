using Microsoft.AspNetCore.Components;
using Quotinator.Api.Formatting;
using Quotinator.Api.Startup;
using Quotinator.Data.Database;
using Quotinator.Data.Entities;
using Quotinator.Data.Enums;
using Quotinator.Data.Models;
using Quotinator.Data.Repositories;
using I18nTextService = Toolbelt.Blazor.I18nText.I18nText;

namespace Quotinator.Api.Components.Controls;

/// <summary>
/// Database counts and per-file import history (#263): the counts and file table shared by
/// <see cref="StartupErrorModal"/> and <see cref="Pages.Stats"/>. The counts reflect
/// <see cref="IDatabaseInitializer"/>'s current state, which stays meaningful (the
/// last known-good snapshot) even while the database is degraded. The file table reads
/// <see cref="IFileResourceRepository"/>/<see cref="IImportBatchRepository"/> (#251's persisted
/// provenance) rather than <see cref="IDatabaseInitializer.LastSeedReport"/>, which only
/// reflects what happened during the current process's own most recent seed pass, which is empty on
/// every ordinary restart once the database already has data (seeding is skipped entirely), making it
/// look like the file history was lost. The persisted store has no such gap.
/// </summary>
public partial class DatabaseStatsSummary
{
    #region Protected

    /// <inheritdoc/>
    protected override async Task OnInitializedAsync()
    {
        Text = await I18nText.GetTextTableAsync<Quotinator.Api.I18nText.UI>(this);

        // #293: unlike the counts above (a last-known-good in-memory snapshot, safe regardless of
        // schema state), the file-history table is a live query against Import_FileResource/
        // Import_Batch, tables a failed migration may not have created yet. Skipping it while
        // degraded keeps this component's own promise ("stays meaningful even while degraded")
        // honest, instead of crashing the whole page the same way NotificationReader once did.
        //
        // #350: a schema-version overshoot degrades the database too, and the gate holds there for a
        // second reason: the file history would be read from a schema of unknown shape. The counts
        // above are a separate question, and #428 owns it: they are populated on this path rather
        // than zero, and showing a number read from an untrusted schema is what that issue removes.
        if (!DatabaseHealth.IsHealthy)
        {
            FileHistory = [];
            return;
        }

        PagedItems<FileResourceListItem> page = await FileResourceRepository.GetPageAsync(fileName: null, origin: null, page: 1, pageSize: 0);
        IOrderedEnumerable<FileResourceListItem> latestPerFile = page.Items
            .GroupBy(item => item.FileName, StringComparer.OrdinalIgnoreCase)
            .Select(group => group.First())
            .OrderBy(item => item.FileName, StringComparer.OrdinalIgnoreCase);

        List<FileHistoryRow> rows = [];
        foreach (FileResourceListItem? item in latestPerFile)
        {
            IReadOnlyList<Guid> batchIds = await FileResourceRepository.GetBatchIdsAsync(item.Id);
            List<ImportBatchEntity> batches  = [with(batchIds.Count)];
            foreach (Guid batchId in batchIds)
            {
                ImportBatchEntity? batch = await ImportBatchRepository.GetByIdAsync(batchId);
                if (batch is not null) batches.Add(batch);
            }

            // A file resource linked to batches with more than one distinct Url (e.g. manifest.json,
            // which is captured alongside every batch it drives, per each of those batches' own
            // upstream source) has no single meaningful "source batch": showing an arbitrary one's
            // Url/RecordCount against this file would misattribute another file's provenance to it.
            ImportBatchEntity? representative = batches.Select(b => b.Url).Distinct().Count() <= 1
                ? batches.OrderByDescending(b => b.ImportedAt, StringComparer.Ordinal).FirstOrDefault()
                : null;

            rows.Add(new FileHistoryRow(item.FileName, item.Origin.Parsed, representative?.Url, item.LastSeenAtUtc.Parsed, representative?.RecordCount));
        }

        FileHistory = rows;
    }

    #endregion

    #region Private

    [Inject] private I18nTextService I18nText { get; set; } = default!;
    [Inject] private IDatabaseInitializer DatabaseInitializer { get; set; } = default!;
    [Inject] private IFileResourceRepository FileResourceRepository { get; set; } = default!;
    [Inject] private IImportBatchRepository ImportBatchRepository { get; set; } = default!;
    [Inject] private DatabaseHealthState DatabaseHealth { get; set; } = default!;

    private Quotinator.Api.I18nText.UI Text = new();
    private IReadOnlyList<FileHistoryRow> FileHistory = [];

    private string OriginLabel(FileResourceOrigin? origin) => origin switch
    {
        FileResourceOrigin.System => Text.FileOriginSystem,
        FileResourceOrigin.User   => Text.FileOriginUser,
        FileResourceOrigin.Upload => Text.FileOriginUpload,
        _                         => "—",
    };

    /// <summary>One display row of the file import history table.</summary>
    private sealed record FileHistoryRow(string FileName, FileResourceOrigin? Origin, string? SourceUrl, DateTime? LastUpdatedUtc, int? RecordCount);

    #endregion
}
