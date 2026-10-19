using System.Collections.Immutable;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using DocView.Application;
using DocView.Domain;
using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Core;

/// <summary>Portable native archive image selection, immutable output capture and exact partial receipt presentation.</summary>
/// <remarks>One owned command freezes inputs; no SQL/files/worker logic. Unknown or failed output cannot resubmit
/// through this model. Recovery only releases original resources and preserves the actual publication observations.</remarks>
public sealed class ArchiveImageDiskOutputViewModel : INotifyPropertyChanged, IAsyncDisposable
{
    private readonly IArchiveImageDiskOutput output;
    private readonly DocumentReadContext origin;
    private readonly ImmutableArray<int> documents;
    private readonly int? selectedImage;
    private CancellationTokenSource? active;
    private bool busy, loaded, submitted, closing;
    private string directory = "", reason = "", pages = "", status = "Загрузка выбранных документов…";
    private bool confirmed, confirmedNetwork, keepFormat = true, pdf;
    private DiskOutputCollisionIntent collision;

    /// <summary>Captures actual origin/selection without starting a read; the owner initializes through Load.</summary>
    public ArchiveImageDiskOutputViewModel(IArchiveImageDiskOutput output, DocumentReadContext origin,
        ImmutableArray<int> documents, int? selectedImage, ILogger logger, bool allowRelated = true)
    {
        this.output = output; this.origin = origin; this.documents = documents; this.selectedImage = selectedImage;
        Load = Command(LoadAsync, () => !loaded);
        Related = Command(RelatedAsync, () => allowRelated && loaded && !submitted);
        Save = Command(SaveAsync, () => loaded && !submitted && (directory.StartsWith("\\\\", StringComparison.Ordinal) ? confirmedNetwork : confirmed) && !string.IsNullOrWhiteSpace(directory));
        Recover = Command(RecoverAsync, () => submitted);
        Cancel = new((_, _) => { active?.Cancel(); return Task.CompletedTask; }, logger, _ => busy);
        AsyncUiCommand Command(Func<CancellationToken, Task> action, Func<bool> allowed) => new((_, token) => RunAsync(action, token), logger,
            _ => !closing && !busy && allowed(), () => { status = "Действие не завершено. Проверьте результаты; повторная отправка не выполнялась."; Changed(); });
    }
    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;
    /// <summary>Bounded explicit inventory; denied entries are never silently discarded.</summary>
    public ObservableCollection<ArchiveDiskOutputRow> Items { get; } = [];
    /// <summary>Confirmed file results and independent cleanup observations.</summary>
    public ObservableCollection<string> Receipts { get; } = [];
    /// <summary>Raw existing destination for technical registration.</summary>
    public string Directory { get => directory; set { if (!CanEdit) return; if (directory != value) { confirmed = false; confirmedNetwork = false; } directory = value; Changed(); } }
    /// <summary>Raw required Download reason.</summary>
    public string Reason { get => reason; set { if (!CanEdit) return; reason = value; Changed(); } }
    /// <summary>Optional one-image page order, using comma-separated positive one-based indices.</summary>
    public string Pages { get => pages; set { if (!CanEdit) return; pages = value; Changed(); } }
    /// <summary>Explicit local destination capability required by the existing publisher.</summary>
    public bool ConfirmedLocal { get => confirmed; set { if (!CanEdit) return; confirmed = value; Changed(); } }
    /// <summary>UNC approval is independent of the local NTFS declaration and resets on destination changes.</summary>
    public bool ConfirmedNetwork { get => confirmedNetwork; set { if (!CanEdit) return; confirmedNetwork = value; Changed(); } }
    /// <summary>Retains each source's native format; clearing requires an explicit output choice.</summary>
    public bool KeepFormat { get => keepFormat; set { if (!CanEdit) return; keepFormat = value; Changed(); } }
    /// <summary>PDF output when source format preservation is off; otherwise TIFF.</summary>
    public bool Pdf { get => pdf; set { if (!CanEdit) return; pdf = value; Changed(); } }
    /// <summary>Explicit collision policy captured before dispatch; cannot change a running batch.</summary>
    public DiskOutputCollisionIntent Collision { get => collision; set { if (!CanEdit || !Enum.IsDefined(value)) return; collision = value; Changed(); } }
    /// <summary>Input availability independent of selected row captions.</summary>
    public bool CanEdit => !closing && !busy && !submitted;
    /// <summary>Closed user-facing state.</summary>
    public string Status => status;
    /// <summary>Loads actual current metadata without audit or file output.</summary>
    public AsyncUiCommand Load { get; }
    /// <summary>Expands direct links of checked documents without automatically including them in output.</summary>
    public AsyncUiCommand Related { get; }
    /// <summary>Captures and submits one immutable selection.</summary>
    public AsyncUiCommand Save { get; }
    /// <summary>Original cleanup recovery only.</summary>
    public AsyncUiCommand Recover { get; }
    /// <summary>Cancels the observed command without abandoning owned resources.</summary>
    public AsyncUiCommand Cancel { get; }

    private async Task LoadAsync(CancellationToken token)
    {
        var choices = await output.ReadChoicesAsync(origin, documents, token);
        foreach (var choice in choices) Items.Add(new(choice, selectedImage is { } image ? choice.Image.ImageId == image : choice.Image.ImageId == choice.MainImageId));
        loaded = true; status = "Выберите изображения, папку, причину и действие при совпадении имён.";
    }
    private async Task SaveAsync(CancellationToken token)
    {
        if (directory.Length > DocumentReleaseAuditRequest.MaximumDirectoryLength)
        {
            status = "Путь к папке превышает допустимую длину для журнала выгрузки.";
            return;
        }
        if (reason.Trim().Length < 2)
        {
            status = "Укажите причину сохранения: не менее двух символов.";
            return;
        }
        ImmutableArray<int> order = [];
        if (!string.IsNullOrWhiteSpace(pages))
        {
            if (pages.Length > 2048) throw new ArgumentException("Page selection exceeds capacity.");
            order = pages.Split(',').Select(value => int.TryParse(value.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out int page) && page > 0 ? page :
                throw new ArgumentException("Invalid selected page.")).ToImmutableArray();
        }
        var selected = Items.Where(row => row.Selected).Select(row => row.Choice.Id).ToImmutableArray();
        if (selected.IsEmpty || !order.IsEmpty && selected.Length != 1) throw new ArgumentException("Select exactly one image for page ordering.");
        if (Items.Any(row => row.Selected && !OutputPlanBuilder.IsRequestedBaseNameValid(row.RequestedName)))
        {
            status = "Укажите имя файла без пути; пустое имя выбирается автоматически.";
            return;
        }
        if (!order.IsEmpty && (order.Distinct().Count() != order.Length ||
            order.Any(page => page > Items.Single(row => row.Selected).Choice.Image.Pages)))
        {
            status = "Укажите существующие страницы без повторений.";
            return;
        }
        submitted = true;
        var result = await output.ExecuteAsync(new(selected, directory, confirmed, reason, keepFormat ? null : pdf ? EditingOutputFormat.Pdf : EditingOutputFormat.Tiff, order)
        {
            Names = Items.Where(row => row.Selected).ToImmutableDictionary(row => row.Choice.Id, row => row.RequestedName),
            Collision = collision, ConfirmedNetwork = confirmedNetwork
        }, token);
        if (result.OperationId == Guid.Empty || result.Items.IsDefault || result.Items.Length != selected.Length ||
            !result.Items.Select(item => item.ItemId).SequenceEqual(selected) || result.Items.Any(item => item.Publication is null))
            throw new InvalidDataException("Output receipt differs from captured selection.");
        foreach (var item in result.Items) Receipts.Add($"{item.Publication.Status}; {item.WorkflowIssue}; освобождение: {item.Cleanup}");
        status = $"Сохранено файлов: {result.PublishedFiles.Count()} из {result.Items.Length}. Проверьте результаты каждого изображения.";
    }
    private async Task RelatedAsync(CancellationToken token)
    {
        var roots = Items.Where(row => row.Selected).Select(row => row.Choice.Image.DocumentId).Distinct().ToImmutableArray();
        if (roots.IsEmpty) { status = "Выберите документ для поиска связанных изображений."; return; }
        var added = await output.ReadRelatedChoicesAsync(roots, token);
        if (added.IsDefault || Items.Count + added.Length > 16 || added.Any(choice => Items.Any(row => row.Choice.Id == choice.Id)))
            throw new InvalidDataException("Invalid related choice inventory.");
        foreach (var choice in added) Items.Add(new(choice, false));
        status = added.IsEmpty ? "Новых связанных изображений нет." : "Связанные изображения добавлены. Отметьте нужные для сохранения.";
    }
    private async Task RecoverAsync(CancellationToken token)
    {
        bool released = await output.RecoverCleanupAsync(token);
        Receipts.Add(released ? "Ресурсы освобождены; аудит и публикация не повторялись." : "Часть ресурсов ещё удерживается.");
    }
    private async Task RunAsync(Func<CancellationToken, Task> action, CancellationToken token)
    {
        busy = true; active = CancellationTokenSource.CreateLinkedTokenSource(token); Changed();
        try { await action(active.Token); }
        finally { active.Dispose(); active = null; busy = false; Changed(); }
    }
    private void Changed()
    {
        PropertyChanged?.Invoke(this, new(null)); Load.NotifyCanExecuteChanged(); Related.NotifyCanExecuteChanged(); Save.NotifyCanExecuteChanged(); Recover.NotifyCanExecuteChanged(); Cancel.NotifyCanExecuteChanged();
    }
    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        closing = true; active?.Cancel(); Changed();
        foreach (var command in new[] { Load, Related, Save, Recover, Cancel }) await command.DisposeAsync();
        await output.DisposeAsync();
    }
}

/// <summary>One explicit checkbox over captured private metadata, without file or permission logic.</summary>
public sealed class ArchiveDiskOutputRow(ArchiveDiskOutputChoice choice, bool selected) : INotifyPropertyChanged
{
    private bool included = selected;
    private string requestedName = "";
    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;
    /// <summary>Exact producer choice; never an authorization token.</summary>
    public ArchiveDiskOutputChoice Choice { get; } = choice;
    /// <summary>Private display caption derived only from captured native metadata.</summary>
    public string Caption => $"{Choice.Properties.Values.Name} — {Choice.Image.Format}, {Choice.Image.Pages} стр., изображение {Choice.Image.ImageId}";
    /// <summary>Detached selection for the next immutable capture.</summary>
    public bool Selected { get => included; set { included = value; PropertyChanged?.Invoke(this, new(nameof(Selected))); } }
    /// <summary>Optional exact base name; the immutable submission captures this value before asynchronous work.</summary>
    public string RequestedName { get => requestedName; set { requestedName = value ?? ""; PropertyChanged?.Invoke(this, new(nameof(RequestedName))); } }
    /// <summary>Prevents captions from incidental diagnostics.</summary>
    public override string ToString() => nameof(ArchiveDiskOutputRow);
}
