using DocView.Domain;
using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Core;

/// <summary>Portable B10 variant selection extension; main-only browsing remains available without a content catalog.</summary>
public sealed partial class PreviewViewModel
{
    private readonly LatestOperation contentLoading = new();
    private readonly LatestOperation variantTransition = new();
    private IContentTransitionGuard transitionGuard = new ReadOnlyContentTransitionGuard();
    private bool guardConfigured, transitionBusy;
    /// <summary>Readonly B10 preparation is unavailable once any future persistent edit guard has been configured.</summary>
    internal bool AllowsReadOnlySignaturePreparation => !guardConfigured;
    /// <summary>True while this view is awaiting a save/discard/cancel guard; no old pixels are destroyed yet.</summary>
    public bool IsTransitionBusy => transitionBusy;
    /// <summary>Composition may replace the read-only policy once with the future B12 editor's portable guard.</summary>
    public void ConfigureTransitionGuard(IContentTransitionGuard guard)
    { ArgumentNullException.ThrowIfNull(guard); if (guardConfigured) throw new InvalidOperationException("Transition guard already configured."); guardConfigured = true; transitionGuard = guard; }
    private IReadOnlyList<DocumentContentVariant> variants = [];
    private DocumentContentKey? selectedVariant;
    private DocumentContentKey? requestedVariant;
    private long variantRequestGeneration;
    private DocumentImageMetadata? selectedMetadata;
    private IDisposable? selectedImageConsumer;
    private DocumentContentSnapshot? contentSnapshot;
    private bool contentBusy;
    private string contentStatus = "";
    private ViewportScrollPosition scroll = ViewportScrollPosition.Start;
    /// <summary>Normalized scroll for the current window/variant; the View captures and restores it after layout.</summary>
    public ViewportScrollPosition ScrollPosition => scroll;
    /// <summary>Captures the current image viewport without changing content, database state or another window.</summary>
    public void CaptureScroll(ViewportScrollPosition position)
    { position.Validate(); if (scroll == position) return; scroll = position; ViewportPositionCaptured?.Invoke(this, EventArgs.Empty); }
    // Window-local bounded state protects independent navigation in different views of the same document.
    private readonly Dictionary<(DocumentReadContext Context, int Document, DocumentContentKey Key), VariantViewport> viewports = [];

    /// <summary>Metadata-only variants for the source strip; no file bytes or eagerly created page visuals.</summary>
    public IReadOnlyList<DocumentContentVariant> Variants { get => variants; private set => Set(ref variants, value); }
    /// <summary>Typed currently selected image or electronic-data identity.</summary>
    public DocumentContentKey? SelectedVariant { get => selectedVariant; private set => Set(ref selectedVariant, value); }
    public DocumentContentKey? RequestedVariant { get => requestedVariant ?? selectedVariant; private set => Set(ref requestedVariant,value); }
    /// <summary>True while this view owns a cancellable catalog read.</summary>
    public bool IsContentBusy { get => contentBusy; private set => Set(ref contentBusy, value); }
    /// <summary>Missing-main/integrity diagnostics, separate from decoding errors.</summary>
    public string ContentStatus { get => contentStatus; private set => Set(ref contentStatus, value); }
    /// <summary>Current image revision for viewport requests; this is never an authorization token.</summary>
    public DocumentImageMetadata? SelectedImage => selectedMetadata;
    private bool mainImageContext;
    /// <summary>Actual selected image metadata, including the earlier main-preview port; independent of lazy decoded pixels.</summary>
    /// <remarks>Catalog selection/clear owns this context. Pending rendition of a selected image keeps it;
    /// a cleared/non-image selection cannot use a stale frame as evidence that thumbnails should remain visible.</remarks>
    public bool HasImageContext => selectedMetadata is not null || content is null && sessions is null && mainImageContext;
    /// <summary>Captured read origin for viewport children, which must revalidate it through their ports.</summary>
    public DocumentReadContext? ContentContext => folder;
    /// <summary>Current displayed document ID; notification routing is a hint and never an authorization decision.</summary>
    public int ContentDocumentId => documentId;
    /// <summary>Legacy Subscribe identity renewed by a document content load, retained across page/zoom changes.</summary>
    public Guid ElectronicFormSubscription { get; private set; }

    /// <summary>Selects an existing variant and restores its window-local viewport; electronic data never invokes an image decoder.</summary>
    /// <remarks>View calls and awaits on its context. Switching cancels old rendering. Every subsequent image page
    /// uses the loaded display snapshot; no file/save/database write occurs.</remarks>
    public async Task SelectVariantAsync(DocumentContentKey key, CancellationToken token = default)
    {
        if (content is null || contentSnapshot is null || IsContentBusy || folder is null) return;
        var variant = Variants.FirstOrDefault(x => x.Key == key);
        if (variant is null) throw new ArgumentException("Variant is not in the current catalog.", nameof(key));
        long generation = ++variantRequestGeneration;
        RequestedVariant = key;
        navigationLogger.LogDebug("Variant requested: generation {RequestGeneration}, requested {RequestedVariant}, committed {CommittedVariant}",generation,key,SelectedVariant);
        if (SelectedVariant is { } previous && previous != key)
        {
            var request = new ContentVariantTransition(folder, documentId, previous, key, selectedMetadata); bool switched = false;
            await variantTransition.RunAsync(ct => transitionGuard.CanLeaveAsync(request, ct), value =>
            {
                if (!value || generation != variantRequestGeneration || token.IsCancellationRequested || folder != request.Context || documentId != request.DocumentId ||
                    SelectedVariant != request.Current || selectedMetadata != request.CurrentRevision || !Variants.Any(x => x == variant)) return;
                // Publish the accepted identity before releasing the transition. Lazy children must not briefly
                // reopen the old content scope between the guard completion and the actual variant replacement.
                InstallVariant(variant); switched = true;
            },
                _ => Status = "Не удалось завершить редактирование текущего варианта.", value => { transitionBusy = value; PropertyChanged?.Invoke(this, new(nameof(IsTransitionBusy))); }, token);
            if (!switched) {
                if(generation == variantRequestGeneration) RequestedVariant = SelectedVariant;
                navigationLogger.LogDebug("Variant request rejected: generation {RequestGeneration}, latest {LatestRequestGeneration}, requested {RequestedVariant}, reason {RejectionReason}",generation,variantRequestGeneration,key,generation != variantRequestGeneration ? "Superseded" : "GuardOrCancellation");
                return;
            }
        }
        else InstallVariant(variant);
        if(generation != variantRequestGeneration || SelectedVariant != key) return;
        if (variant.Image is null) { PageIndex = 0; Status = "Электронная форма: требуется браузерный адаптер."; return; }
        var viewport = viewports.GetValueOrDefault((folder, documentId, key), InitialViewport(variant.Image));
        if(viewport.Image is not null && viewport.Image != variant.Image) viewport = viewport with { Rotation = 0, Image = variant.Image };
        scroll = viewport.Scroll;
        int page = variant.Image.Pages > 0 ? Math.Clamp(viewport.Page, 0, variant.Image.Pages - 1) : Math.Max(0, viewport.Page);
        int rotation = pageRotations.TryGetValue((folder, documentId, variant.Image, page), out var remembered) ? remembered : viewport.Rotation;
        await LoadAsync(page, rotation, viewport.Resolution, token, preserveScroll: true, prepareImage: true);
    }

    /// <summary>Installs one accepted variant atomically with respect to its transition phase, before lazy child owners observe readiness.</summary>
    /// <remarks>Called on the presentation context; transfers no native resources and starts no rendering or database work.</remarks>
    private void InstallVariant(DocumentContentVariant variant)
    {
        var nextConsumer = variant.Image is { } retained && folder is { } origin && content is { } catalog
            ? catalog.RetainDisplayImage(origin, retained) : null;
        selectedImageConsumer?.Dispose(); selectedImageConsumer = nextConsumer;
        if (SelectedVariant != variant.Key) thumbnails?.Clear();
        KeepOnlyCurrentCopy(variant.Key); RememberVariantViewport(); loading.Cancel(); Frame = null;
        SelectedVariant = variant.Key; selectedMetadata = variant.Image; PropertyChanged?.Invoke(this, new(nameof(SelectedImage))); PropertyChanged?.Invoke(this, new(nameof(HasImageContext)));
    }

    /// <summary>Refreshes metadata and clears revoked pixels while retaining accessible selection according to DIV-062.</summary>
    private async Task LoadContentAsync(DocumentContentKey? previous, CancellationToken token)
    {
        if (content is null && sessions is null || folder is null) return;
        RememberVariantViewport(); loading.Cancel(); thumbnails?.Clear(); Frame = null;
        ElectronicFormSubscription = Guid.NewGuid();
        var context = folder; int id = documentId; DocumentContentKey? next = null;
        ContentLoad? completed = null; bool adopted = false;
        try
        {
            await contentLoading.RunAsync(async ct => completed = await ReadContentAsync(context, id, ct), loaded =>
            {
                adopted = true; AdoptContent(loaded); var snapshot = loaded.Snapshot;
                selectedImageConsumer?.Dispose(); selectedImageConsumer = null;
                contentSnapshot = snapshot; Variants = snapshot?.Variants() ?? []; next = previous is null && preferElectronicData && snapshot?.HasElectronicData == true
                    ? new(ContentVariantKind.ElectronicData, id) : snapshot?.Select(previous);
                KeepOnlyCurrentCopy(next);
                ContentStatus = snapshot is null ? "Содержимое больше недоступно в выбранном контексте." :
                    snapshot.Images.Count == 0 && !snapshot.HasElectronicData ? "Нарушение целостности: документ не содержит данных или изображений." :
                    snapshot.MainImageId is { } main && !snapshot.Images.Any(x => x.ImageId == main) ? "Основное изображение не найдено среди доступных вариантов." : "";
                SelectedVariant = null; selectedMetadata = null; PropertyChanged?.Invoke(this, new(nameof(SelectedImage))); PropertyChanged?.Invoke(this, new(nameof(HasImageContext)));
                if (next is null) Status = ContentStatus.Length > 0 ? ContentStatus : "Документ не содержит доступного изображения.";
            }, error => { CancelCopy(); RetireCurrent(); ClearContent(); Status = "Не удалось загрузить варианты документа. Обновите документ."; }, value => IsContentBusy = value, token);
        }
        finally { if (!adopted && completed is { NewlyAcquired: true, Resources: { } abandoned }) await abandoned.DisposeAsync(); }
        if (folder == context && documentId == id && !token.IsCancellationRequested && next is { } key) await SelectVariantAsync(key, token);
    }

    /// <summary>Stores bounded navigation facts only; no image pixels, SQL or external resources.</summary>
    private void RememberVariantViewport()
    {
        if (folder is null || SelectedVariant is not { } key || selectedMetadata is null) return;
        var identity = (folder, documentId, key);
        if (!viewports.ContainsKey(identity) && viewports.Count >= 256) viewports.Remove(viewports.Keys.First());
        viewports[identity] = new(requestedPage, requestedRotation, requestedResolution, scroll, selectedMetadata);
    }
    private void ClearContent()
    { selectedImageConsumer?.Dispose(); selectedImageConsumer = null; variantRequestGeneration++; ElectronicFormSubscription = Guid.Empty; contentSnapshot = null; Variants = []; SelectedVariant = null; RequestedVariant = null; selectedMetadata = null; ContentStatus = ""; PropertyChanged?.Invoke(this, new(nameof(SelectedImage))); PropertyChanged?.Invoke(this, new(nameof(HasImageContext))); }
    private sealed record VariantViewport(int Page, int Rotation, int Resolution, ViewportScrollPosition Scroll, DocumentImageMetadata? Image = null);
}
