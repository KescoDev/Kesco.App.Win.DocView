using DocView.Application;
using DocView.Domain;

namespace DocView.Presentation.Core;

/// <summary>Явное копирование в архив, принадлежащее одной области просмотра; отмена выбора или закрытия никогда не повторяет запрос очереди.</summary>
public sealed partial class PreviewViewModel
{
    private readonly LatestOperation copyLoading = new();
    private ArchiveCopyWorkflow? copies;
    private int destinationArchiveId;
    // Result text belongs to the exact authorized revision, including after its request has completed.
    private (DocumentReadContext Context, DocumentImageMetadata Image)? copyStatusOwner;
    private string copyStatus = "";
    private bool copyBusy;
    /// <summary>Истина, когда композиция предоставила доверенное назначение; возможности поставщика всё ещё могут вернуть Unsupported.</summary>
    public bool CanRequestCopy => copies is not null && destinationArchiveId > 0;
    /// <summary>Текущий конечный запрос копирования и ожидание, принадлежащие представлению.</summary>
    public bool IsCopyBusy { get => copyBusy; private set => Set(ref copyBusy, value); }
    /// <summary>Безопасный результат, связанный с точной разрешённой версией изображения; обновление той же версии сохраняет его, переключение и отзыв доступа очищают.</summary>
    public string CopyStatus { get => copyStatus; private set => Set(ref copyStatus, value); }
    /// <summary>Композиция настраивает это однократно до предоставления просмотра; процесс остаётся заимствованным.</summary>
    public void ConfigureArchiveCopies(ArchiveCopyWorkflow workflow, int destination)
    {
        if (copies is not null) throw new InvalidOperationException("Archive copy workflow already configured."); ArgumentNullException.ThrowIfNull(workflow);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(destination); copies = workflow; destinationArchiveId = destination;
    }
    /// <summary>Запрашивает выбранное точное изображение; вызывающий код ждёт эту задачу. Завершение обновляет только текущую область просмотра и сохраняет результат.</summary>
    public async Task RequestArchiveCopyAsync(CancellationToken token = default)
    {
        if (copies is null || folder is null || selectedMetadata is null || IsContentBusy || IsCopyBusy) return;
        var context = folder; var image = selectedMetadata; copyStatusOwner = (context, image); CopyStatus = "Ожидание архивной копии…";
        bool ready = false;
        await copyLoading.RunAsync(ct => copies.RequestAsync(context, image, destinationArchiveId, ct), result =>
        {
            ready = result == ArchiveCopyWaitOutcome.Available;
            CopyStatus = result switch
            {
                ArchiveCopyWaitOutcome.Available => "Копия зарегистрирована; файл проверяется при открытии.",
                ArchiveCopyWaitOutcome.Unsupported => "Репликация архивных копий недоступна на этом стенде.",
                ArchiveCopyWaitOutcome.Denied => "Доступ к исходной или целевой архивной копии отсутствует.",
                _ => "Время ожидания копии истекло. Запрос автоматически не повторяется."
            };
        }, _ => CopyStatus = "Не удалось подтвердить архивную копию. Перед повтором обновите документ.", value => IsCopyBusy = value, token);
        if (ready && folder == context && SelectedImage?.ImageId == image.ImageId && !token.IsCancellationRequested)
            await LoadContentAsync(image.Key, token);
    }
    private void CancelCopy() { copyLoading.Cancel(); copyStatusOwner = null; CopyStatus = ""; }
    private void KeepOnlyCurrentCopy(DocumentContentKey? next)
    { if (copyStatusOwner is { } owner && (folder != owner.Context || next != owner.Image.Key || Variants.FirstOrDefault(x => x.Key == next)?.Image != owner.Image)) CancelCopy(); }
}
