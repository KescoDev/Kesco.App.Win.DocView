using DocView.Domain;
using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Core;

/// <summary>Переносимое расширение выбора вариантов; просмотр только основного изображения остаётся доступным без каталога содержимого.</summary>
public sealed partial class PreviewViewModel
{
    private readonly LatestOperation contentLoading = new();
    private readonly LatestOperation variantTransition = new();
    private IContentTransitionGuard transitionGuard = new ReadOnlyContentTransitionGuard();
    private bool guardConfigured, transitionBusy;
    /// <summary>Подготовка только для чтения недоступна после настройки любой защитной проверки постоянного редактирования.</summary>
    internal bool AllowsReadOnlySignaturePreparation => !guardConfigured;
    /// <summary>Истина, пока представление ожидает решение защитной проверки о сохранении, отбрасывании или отмене; прежние пиксели ещё не уничтожены.</summary>
    public bool IsTransitionBusy => transitionBusy;
    /// <summary>Композиция может однократно заменить правила только для чтения переносимой защитной проверкой редактора.</summary>
    public void ConfigureTransitionGuard(IContentTransitionGuard guard)
    { ArgumentNullException.ThrowIfNull(guard); if (guardConfigured) throw new InvalidOperationException("Transition guard already configured."); guardConfigured = true; transitionGuard = guard; }
    private IReadOnlyList<DocumentContentVariant> variants = [];
    private DocumentContentKey? selectedVariant;
    private DocumentContentKey? requestedVariant;
    private long variantRequestGeneration;
    private DocumentImageMetadata? selectedMetadata;
    private DocumentContentSnapshot? contentSnapshot;
    private bool contentBusy;
    private string contentStatus = "";
    private ViewportScrollPosition scroll = ViewportScrollPosition.Start;
    /// <summary>Нормализованная прокрутка текущего окна или варианта; View фиксирует и восстанавливает её после компоновки.</summary>
    public ViewportScrollPosition ScrollPosition => scroll;
    /// <summary>Фиксирует текущую область просмотра изображения без изменения содержимого, базы данных или другого окна.</summary>
    public void CaptureScroll(ViewportScrollPosition position)
    { position.Validate(); if (scroll == position) return; scroll = position; ViewportPositionCaptured?.Invoke(this, EventArgs.Empty); }
    // Window-local bounded state protects independent navigation in different views of the same document.
    private readonly Dictionary<(DocumentReadContext Context, int Document, DocumentContentKey Key), VariantViewport> viewports = [];

    /// <summary>Варианты полосы источника только с метаданными; без байтов файлов и заранее созданных изображений страниц.</summary>
    public IReadOnlyList<DocumentContentVariant> Variants { get => variants; private set => Set(ref variants, value); }
    /// <summary>Типизированный идентификатор выбранного изображения или электронных данных.</summary>
    public DocumentContentKey? SelectedVariant { get => selectedVariant; private set => Set(ref selectedVariant, value); }
    public DocumentContentKey? RequestedVariant { get => requestedVariant ?? selectedVariant; private set => Set(ref requestedVariant,value); }
    /// <summary>Истина, пока представление владеет отменяемым чтением каталога.</summary>
    public bool IsContentBusy { get => contentBusy; private set => Set(ref contentBusy, value); }
    /// <summary>Диагностика отсутствующего основного изображения или целостности, отдельная от ошибок декодирования.</summary>
    public string ContentStatus { get => contentStatus; private set => Set(ref contentStatus, value); }
    /// <summary>Текущая версия изображения для запросов области просмотра; никогда не признак полномочий.</summary>
    public DocumentImageMetadata? SelectedImage => selectedMetadata;
    private bool mainImageContext;
    /// <summary>Фактические метаданные выбранного изображения, включая прежний порт основного просмотра; независимы от пикселей, декодируемых по требованию.</summary>
    /// <remarks>Catalog selection/clear owns this context. Pending rendition of a selected image keeps it;
    /// a cleared/non-image selection cannot use a stale frame as evidence that thumbnails should remain visible.</remarks>
    public bool HasImageContext => selectedMetadata is not null || content is null && sessions is null && mainImageContext;
    /// <summary>Зафиксированный источник чтения для дочерних областей просмотра, которые должны повторно проверить его через свои порты.</summary>
    public DocumentReadContext? ContentContext => folder;
    /// <summary>Идентификатор отображаемого документа; маршрутизация уведомлений служит подсказкой, а не решением о полномочиях.</summary>
    public int ContentDocumentId => documentId;
    /// <summary>Идентификатор Subscribe прежней системы, обновляемый загрузкой содержимого документа и сохраняемый при смене страницы или масштаба.</summary>
    public Guid ElectronicFormSubscription { get; private set; }

    /// <summary>Выбирает существующий вариант и восстанавливает его область просмотра в пределах окна; электронные данные никогда не вызывают декодер изображения.</summary>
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
                // Публикуем принятый идентификатор до освобождения перехода. Потомки с отложенной загрузкой не должны кратко
                // открывать прежний контекст содержимого между завершением защиты и фактической заменой варианта.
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

    /// <summary>Устанавливает один принятый вариант атомарно относительно фазы перехода до обнаружения готовности дочерними владельцами с загрузкой по требованию.</summary>
    /// <remarks>Called on the presentation context; transfers no native resources and starts no rendering or database work.</remarks>
    private void InstallVariant(DocumentContentVariant variant)
    {
        if (SelectedVariant != variant.Key) thumbnails?.Clear();
        KeepOnlyCurrentCopy(variant.Key); RememberVariantViewport(); loading.Cancel(); Frame = null;
        SelectedVariant = variant.Key; selectedMetadata = variant.Image; PropertyChanged?.Invoke(this, new(nameof(SelectedImage))); PropertyChanged?.Invoke(this, new(nameof(HasImageContext)));
    }

    /// <summary>Обновляет метаданные и очищает пиксели с отозванным доступом, сохраняя доступный выбор.</summary>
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

    /// <summary>Хранит только ограниченные сведения навигации без пикселей изображения, SQL или внешних ресурсов.</summary>
    private void RememberVariantViewport()
    {
        if (folder is null || SelectedVariant is not { } key || selectedMetadata is null) return;
        var identity = (folder, documentId, key);
        if (!viewports.ContainsKey(identity) && viewports.Count >= 256) viewports.Remove(viewports.Keys.First());
        viewports[identity] = new(requestedPage, requestedRotation, requestedResolution, scroll, selectedMetadata);
    }
    private void ClearContent()
    { variantRequestGeneration++; ElectronicFormSubscription = Guid.Empty; contentSnapshot = null; Variants = []; SelectedVariant = null; RequestedVariant = null; selectedMetadata = null; ContentStatus = ""; PropertyChanged?.Invoke(this, new(nameof(SelectedImage))); PropertyChanged?.Invoke(this, new(nameof(HasImageContext))); }
    private sealed record VariantViewport(int Page, int Rotation, int Resolution, ViewportScrollPosition Scroll, DocumentImageMetadata? Image = null);
}
