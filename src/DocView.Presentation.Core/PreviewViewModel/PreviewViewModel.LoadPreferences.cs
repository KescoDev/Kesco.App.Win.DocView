using DocView.Application;
using DocView.Domain;
using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Core;

public sealed partial class PreviewViewModel
{
    private bool loadMessagesFirst, preferElectronicData;
    private LastImageViewport? savedViewport;
    /// <summary>Passive scroll capture notification; UI render subscriptions do not receive scroll-only changes.</summary>
    public event EventHandler? ViewportPositionCaptured;
    /// <summary>Explicit guarded Web/image toggle, sharing this view's owned command shutdown.</summary>
    public AsyncUiCommand ToggleWebCommand { get; private set; } = null!;
    /// <summary>Successful explicit toggle only, never a default or eform-only automatic selection.</summary>
    public event EventHandler? WebPreferenceConfirmed;
    private DocumentContentKey? WebToggleTarget() => SelectedVariant?.Kind == ContentVariantKind.ElectronicData
        ? (Variants.FirstOrDefault(x => x.IsMain && x.Image is not null) ?? Variants.FirstOrDefault(x => x.Image is not null))?.Key
        : Variants.FirstOrDefault(x => x.Key.Kind == ContentVariantKind.ElectronicData)?.Key;
    private void InitializeLoadCommands(ILogger logger)
    {
        ToggleWebCommand = new(async (_, token) =>
        {
            if (WebToggleTarget() is not { } target) return;
            await SelectVariantAsync(target, token);
            if (!token.IsCancellationRequested && SelectedVariant == target)
            { preferElectronicData = target.Kind == ContentVariantKind.ElectronicData; WebPreferenceConfirmed?.Invoke(this, EventArgs.Empty); }
        }, logger, _ => !IsBusy && CanSelectVariant && WebToggleTarget() is not null);
        commands.Add(ToggleWebCommand);
    }
    /// <summary>Applies presentation defaults only; no request, cache invalidation or navigation is started.</summary>
    public void ApplyLoadPreferences(WorkspaceLayoutPreference value, LastImageViewport? viewport = null)
    { new WorkspaceDisplayPreferences(value, []).Validate(); viewport?.Validate();
        loadMessagesFirst = value.LoadMessagesFirst; preferElectronicData = value.ShowWebPanel; savedViewport = viewport; }
    /// <summary>Source load ordering; a superseded first phase cannot start the old selection's second phase.</summary>
    /// <remarks>The owner supplies current selection/token checks. Each returned task is awaited; no detached operation.</remarks>
    public async Task RunContentSelectionAsync(Func<Task> image, Func<Task> messages, Func<bool> isCurrent)
    {
        if (!isCurrent()) return;
        if (loadMessagesFirst) { await messages(); if (isCurrent()) await image(); }
        else { await image(); if (isCurrent()) await messages(); }
    }
    private VariantViewport InitialViewport(DocumentImageMetadata image) => savedViewport is { } saved && saved.Matches(documentId, image)
        ? new(saved.Page, saved.Rotation, saved.Resolution, new(saved.Horizontal, saved.Vertical)) : new(0, 0, 1600, ViewportScrollPosition.Start);
    /// <summary>Only the displayed successful frame is eligible; pending requests never become persisted defaults.</summary>
    public LastImageViewport? CaptureLastViewport() => Frame is not null && !IsBusy && !IsContentBusy && !IsTransitionBusy &&
        selectedMetadata is { } image && SelectedVariant == image.Key && folder is not null && documentId == image.DocumentId
        ? new(documentId, image.ImageId, image.ModifiedAt.Ticks, image.Bytes, PageIndex, quarterTurns, resolution, scroll.Horizontal, scroll.Vertical)
            { SavedTicks = image.SavedAt.Ticks } : null;
}
