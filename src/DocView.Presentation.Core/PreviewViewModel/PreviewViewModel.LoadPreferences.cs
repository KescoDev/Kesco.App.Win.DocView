using DocView.Application;
using DocView.Domain;
using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Core;

public sealed partial class PreviewViewModel
{
    private bool loadMessagesFirst, preferElectronicData;
    private LastImageViewport? savedViewport;
    /// <summary>Пассивное уведомление фиксации прокрутки; подписки отрисовки интерфейса не получают изменения только прокрутки.</summary>
    public event EventHandler? ViewportPositionCaptured;
    /// <summary>Явное защищённое переключение Web и изображения с общим завершением собственных команд представления.</summary>
    public AsyncUiCommand ToggleWebCommand { get; private set; } = null!;
    /// <summary>Только успешное явное переключение, не значение по умолчанию и не автоматический выбор для одной электронной формы.</summary>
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
    /// <summary>Применяет только настройки отображения по умолчанию без запуска запроса, сброса кэша и навигации.</summary>
    public void ApplyLoadPreferences(WorkspaceLayoutPreference value, LastImageViewport? viewport = null)
    { new WorkspaceDisplayPreferences(value, []).Validate(); viewport?.Validate();
        loadMessagesFirst = value.LoadMessagesFirst; preferElectronicData = value.ShowWebPanel; savedViewport = viewport; }
    /// <summary>Порядок загрузки источника; вытесненная первая фаза не может запустить вторую фазу старого выделения.</summary>
    /// <remarks>The owner supplies current selection/token checks. Each returned task is awaited; no detached operation.</remarks>
    public async Task RunContentSelectionAsync(Func<Task> image, Func<Task> messages, Func<bool> isCurrent)
    {
        if (!isCurrent()) return;
        if (loadMessagesFirst) { await messages(); if (isCurrent()) await image(); }
        else { await image(); if (isCurrent()) await messages(); }
    }
    private VariantViewport InitialViewport(DocumentImageMetadata image) => savedViewport is { } saved && saved.Matches(documentId, image)
        ? new(saved.Page, saved.Rotation, saved.Resolution, new(saved.Horizontal, saved.Vertical)) : new(0, 0, 1600, ViewportScrollPosition.Start);
    /// <summary>Допустимо только показанное успешное изображение; ожидающие запросы не становятся сохранёнными значениями по умолчанию.</summary>
    public LastImageViewport? CaptureLastViewport() => Frame is not null && !IsBusy && !IsContentBusy && !IsTransitionBusy &&
        selectedMetadata is { } image && SelectedVariant == image.Key && folder is not null && documentId == image.DocumentId
        ? new(documentId, image.ImageId, image.ModifiedAt.Ticks, image.Bytes, PageIndex, quarterTurns, resolution, scroll.Horizontal, scroll.Vertical)
            { SavedTicks = image.SavedAt.Ticks } : null;
}
