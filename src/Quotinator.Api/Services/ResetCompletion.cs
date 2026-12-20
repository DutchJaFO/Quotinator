using Microsoft.Extensions.Logging;
using Quotinator.Api.Startup;
using Quotinator.Core.Services;
using Quotinator.Data.Database;
using Quotinator.Data.Enums;
using Quotinator.Data.Models;
using Quotinator.Data.Notifications;
using Quotinator.Data.Repositories;

namespace Quotinator.Api.Services;

/// <summary>
/// What follows a successful Reset, whichever route ran it (#472): <c>POST /api/v1/admin/database/reset</c>,
/// a notification's own action, or the degraded page's repair control. Held once so the routes cannot drift
/// apart again: they did, and the action's route stopped recommending a reseed while the endpoint's did not.
/// </summary>
/// <remarks>
/// A singleton, because <see cref="NotificationActionExecutor"/> is one and cannot depend on a shorter-lived
/// service. Run only after <c>ResetAsync</c> has returned a success: a Reset replaces the whole database,
/// <c>System_Notification</c> included (ADR 027), so anything written earlier would not survive it.
/// </remarks>
/// <param name="databaseHealth">Marked healthy, now that the Reset has rebuilt the database.</param>
/// <param name="notificationReader">Supplies the active notifications the recommendation is deduplicated against.</param>
/// <param name="notificationWriter">Dismisses the Reset's own notifications and writes the recommendation.</param>
/// <param name="textSource">Resolves the recommendation's title and body in every language.</param>
/// <param name="appVersionTracker">Re-populates <c>System_AppVersion</c>, which the Reset left empty.</param>
/// <param name="versionService">Supplies the current version for <paramref name="appVersionTracker"/>.</param>
/// <param name="logger">Logs a version that could not be recorded.</param>
internal sealed class ResetCompletion(
    DatabaseHealthState databaseHealth, INotificationReader notificationReader, INotificationWriter notificationWriter,
    INotificationTextSource textSource, IAppVersionTracker appVersionTracker, IVersionService versionService,
    ILogger<ResetCompletion> logger)
{
    /// <summary>
    /// Marks the database healthy, dismisses the notifications a Reset resolves, recommends a reseed, and
    /// records the current app version, in that order. A version that cannot be recorded is logged, never
    /// thrown: it must not turn a Reset that succeeded into a failure.
    /// </summary>
    public async Task CompleteAsync()
    {
        databaseHealth.MarkHealthy();
        // #278: dismiss any ActionRequired notification recommending a Reset, now that one has actually
        // completed. Reset replaces the whole database, System_Notification included (ADR 027), and the only
        // row it writes itself, #482's set-aside notice, carries no dismiss trigger, so in practice this call
        // always affects zero rows immediately after ResetAsync. Kept anyway, matching #278's own explicit
        // wiring instruction: it's the correct call site for the general mechanism (a future action that does
        // *not* wipe the whole database would make it load-bearing), and it's harmless here.
        await notificationWriter.DismissByTriggerAsync(
            NotificationDismissTrigger.DatabaseReset, NotificationResolution.Reset);
        // #304 trigger 2: Reset rebuilds the schema and deliberately does not reimport bundled content (#156,
        // and CLAUDE.md's endpoint side-effect policy), so the database now holds no quotes and nothing else
        // says so. Recommend a reseed rather than performing one: the caller reset in order to decide what goes
        // back in, and choosing for them is the exact bundled-side-effect that policy forbids.
        await NotificationSeeding.SeedWhileUnresolvedAsync(
            notificationReader, notificationWriter, NotificationType.ActionRequired,
            new ReseedRecommendedMetadataDto
            {
                Reason = ReseedReason.AfterReset,
                ReleaseState = NotificationReleaseState.NotApplicable,
            },
            body: NotificationTranslations.Original(textSource, NotificationMessageKeys.ReseedAfterResetBody),
            appVersionId: null,
            title: NotificationTranslations.Original(textSource, NotificationMessageKeys.ReseedAfterResetTitle),
            dismissTrigger: NotificationDismissTrigger.Reseed,
            translations: NotificationTranslations.Build(
                textSource,
                NotificationMessageKeys.ReseedAfterResetTitle,
                NotificationMessageKeys.ReseedAfterResetBody));
        // #81: Reset rebuilds System_AppVersion empty like every other table (no protected set): re-populate it
        // immediately so it stays "always provided with content" rather than only getting a row again on the
        // next full app restart. The version hasn't actually changed (Reset wipes data, not the running build),
        // so this is a same-version overwrite in the common case: harmless, and correct if a Reset ever
        // coincides with a version change. Non-fatal, matching Program.cs's own startup treatment of this same
        // call: a test's stubbed IDatabaseInitializer (e.g. NoOpDatabaseInitializer) never actually creates
        // System_AppVersion.
        try
        {
            await appVersionTracker.RecordCurrentAsync(versionService.Application, versionService.Version);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "[Server] Failed to record the current app version after Reset; non-fatal, the reset itself still succeeded.");
        }
    }
}
