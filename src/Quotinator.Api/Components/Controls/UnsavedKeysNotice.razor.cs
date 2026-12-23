using Microsoft.AspNetCore.Components;
using Quotinator.Api.KeyRing;
using I18nTextService = Toolbelt.Blazor.I18nText.I18nText;

namespace Quotinator.Api.Components.Controls;

/// <summary>
/// The line every page carries while the keys that protect it exist only in memory (#454).
/// <para>
/// It reads the key ring rather than <see cref="Startup.DatabaseHealthState"/>: a successful Reset clears that state
/// while the keys are still only in memory (#455). It also stays silent while every key in use came from the
/// configured folder, since a restart would then lose nothing.
/// </para>
/// </summary>
public partial class UnsavedKeysNotice
{
    #region Protected

    /// <inheritdoc/>
    protected override async Task OnInitializedAsync() =>
        Text = await I18nText.GetTextTableAsync<Quotinator.Api.I18nText.UI>(this);

    #endregion

    #region Private

    // The provider rather than the repository: the repository is registered only when the configured folder cannot be
    // used, and an injected property that nothing is registered for throws.
    [Inject] private IServiceProvider Services { get; set; } = default!;

    [Inject] private I18nTextService I18nText { get; set; } = default!;

    private Quotinator.Api.I18nText.UI Text { get; set; } = new();

    private bool HasUnsavedKeys => Services.GetService<InMemoryKeyRepository>()?.HasUnsavedKeys ?? false;

    #endregion
}
