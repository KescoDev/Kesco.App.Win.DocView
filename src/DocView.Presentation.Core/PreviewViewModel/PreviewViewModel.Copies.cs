using DocView.Application;
using DocView.Domain;

namespace DocView.Presentation.Core;

/// <summary>Explicit archive-copy action owned by one viewport; selection/close cancellation never retries a queued request.</summary>
public sealed partial class PreviewViewModel
{
    private readonly LatestOperation copyLoading = new();
    private ArchiveCopyWorkflow? copies;
    private int destinationArchiveId;
    // Result text belongs to the exact authorized revision, including after its request has completed.
    private (DocumentReadContext Context, DocumentImageMetadata Image)? copyStatusOwner;
    private string copyStatus = "";
    private bool copyBusy;
    /// <summary>True when composition provided a trusted destination; provider capability may still return Unsupported.</summary>
    public bool CanRequestCopy => copies is not null && destinationArchiveId > 0;
    /// <summary>Current view-owned finite copy request/wait.</summary>
    public bool IsCopyBusy { get => copyBusy; private set => Set(ref copyBusy, value); }
    /// <summary>Safe result tied to the exact authorized image revision; same-revision refresh preserves it, switching/revocation clears it.</summary>
    public string CopyStatus { get => copyStatus; private set => Set(ref copyStatus, value); }
    /// <summary>Composition configures this once before exposing the preview; workflow remains borrowed.</summary>
    public void ConfigureArchiveCopies(ArchiveCopyWorkflow workflow, int destination)
    {
        if (copies is not null) throw new InvalidOperationException("Archive copy workflow already configured."); ArgumentNullException.ThrowIfNull(workflow);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(destination); copies = workflow; destinationArchiveId = destination;
    }
    /// <summary>Requests the selected exact image; caller awaits this task. Completion refreshes only its current viewport and retains its result.</summary>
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
