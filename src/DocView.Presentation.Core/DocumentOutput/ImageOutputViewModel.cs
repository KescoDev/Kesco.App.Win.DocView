using System.Collections.Immutable;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Globalization;
using DocView.Application;
using DocView.Domain;
using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Core;

/// <summary>Legacy page membership choices, independent of the page currently being previewed.</summary>
public enum ImageOutputPageMode { All, Span, List }

/// <summary>Original image/page scopes and settings captured before the shared Apply dialog opens.</summary>
public sealed record ImageOutputParametersCapture(DocumentEditorViewModel TemplateEditor, EditorOutputOptionsIntent Template,
    ImmutableArray<ImageOutputParametersTarget> Targets);
/// <summary>One exact admitted image and page revision in a cross-image settings action.</summary>
public sealed record ImageOutputParametersTarget(Guid ItemId, EditorOutputOptionsIntent Intent);

/// <summary>One output attachment's persistent choices and private editor; focus does not change inclusion.</summary>
public sealed class ImageOutputRow : INotifyPropertyChanged, IAsyncDisposable
{
    private bool included;
    private string name = "", pages = "";
    private ImageOutputPageMode pageMode;
    private EditingOutputFormat? displayedFormat;
    /// <summary>Creates a row over an admitted workspace item, retaining refused items as explicit rows.</summary>
    public ImageOutputRow(ImageOutputWorkspaceItem source, ILoggerFactory logging)
    {
        Source = source; included = source.Initial.IsSelected;
        if (source.Editor is not null)
        {
            Editor = new(new OutputEditorViewLifetime(source.Editor), logging.CreateLogger<DocumentEditorViewModel>());
            Editor.PropertyChanged += EditorChanged;
        }
    }
    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;
    /// <summary>Original admitted image metadata and owner.</summary>
    public ImageOutputWorkspaceItem Source { get; }
    /// <summary>Output-only page editor; absent for refused images.</summary>
    public DocumentEditorViewModel? Editor { get; }
    /// <summary>Document grouping caption from the original source.</summary>
    public string DocumentCaption => Source.DocumentCaption;
    /// <summary>Stable source membership; changing a display or attachment name never moves an image to another document.</summary>
    public OutputDocumentIdentity DocumentIdentity => Source.DocumentIdentity;
    /// <summary>Image caption; admission refusals are visible beside the source.</summary>
    public string Caption => Source.Initial.CapturedFacts.Source is ArchiveOutputSource archive
        ? $"Изображение {archive.ImageId} — {Source.Initial.Editing?.Pages.Length ?? 0} стр. {Source.Refusal}" : Source.Initial.Name.RawDisplayName;
    /// <summary>Current logical attachment name; format follows this image's private editing choice.</summary>
    public string AttachmentCaption => (string.IsNullOrEmpty(Name) ? Source.Initial.Name.AutomaticBaseName +
        (!Source.Initial.Name.IsMainImage && Source.Initial.Name.ImageIndex > 0 ? "_" + Source.Initial.Name.ImageIndex.ToString(CultureInfo.InvariantCulture) : "") : Name) +
        "." + (Editor?.State?.Graph.Format ?? Source.Initial.Editing?.Format ?? EditingOutputFormat.Tiff).ToString();
    /// <summary>Inclusion checkbox independent of tree selection.</summary>
    public bool Included { get => included; set { included = value && Editor is not null; Changed(); } }
    /// <summary>Optional custom basename, retained while another image is previewed.</summary>
    public string Name { get => name; set { name = value ?? ""; Changed(); } }
    /// <summary>All, inclusive span, or explicit page membership in current graph order.</summary>
    public ImageOutputPageMode PageMode { get => pageMode; set { pageMode = value; Changed(); } }
    /// <summary>One-based page input for this image only.</summary>
    public string Pages { get => pages; set { pages = value ?? ""; Changed(); } }
    /// <summary>Builds this row's detached intent from its actual current graph, preserving the editor's page order.</summary>
    public OutputSelectionItem Capture()
    {
        if (!Included) return Source.Initial with { IsSelected = false };
        if (Editor?.State is not { Availability: DocumentEditingAvailability.Available } state || Editor.IsBusy || !Editor.CanEdit)
            throw new DocumentContentException("Дождитесь загрузки изображения.");
        var graph = state.Graph; var eligible = graph.Pages.Where(x => x.IsIncluded).ToArray();
        ImmutableArray<Guid> selected = [];
        if (PageMode != ImageOutputPageMode.All)
        {
            if (Pages.Length is 0 or > 2048) throw new DocumentContentException("Укажите страницы выбранного изображения.");
            int Parse(string text) => int.TryParse(text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out int number) && number > 0 && number <= eligible.Length
                ? number : throw new DocumentContentException("Номер страницы вне выбранного изображения.");
            int[] indices;
            if (PageMode == ImageOutputPageMode.Span)
            {
                var parts = Pages.Split('-');
                if (parts.Length != 2) throw new DocumentContentException("Укажите диапазон страниц, например 2-4.");
                int first = Parse(parts[0]), last = Parse(parts[1]);
                if (first > last) throw new DocumentContentException("Начало диапазона должно предшествовать концу.");
                indices = Enumerable.Range(first, last - first + 1).ToArray();
            }
            else indices = Pages.Split([',', ';'], StringSplitOptions.TrimEntries).Select(Parse).ToArray();
            if (indices.Length == 0 || indices.Distinct().Count() != indices.Length) throw new DocumentContentException("Выберите страницы без повторений.");
            var membership = indices.ToHashSet(); selected = [.. eligible.Where((_, index) => membership.Contains(index + 1)).Select(x => x.Id)];
        }
        return Source.Initial with
        {
            IsSelected = true,
            CapturedFacts = Source.Initial.CapturedFacts with { EditingRevision = graph.Revision },
            Editing = graph,
            Name = Source.Initial.Name with { RawRequestedName = Name, UseAutomaticName = string.IsNullOrEmpty(Name) },
            PageChoice = PageMode == ImageOutputPageMode.All ? OutputPageChoice.All : OutputPageChoice.Selected,
            SelectedPageIds = selected
        };
    }
    private void EditorChanged(object? sender, PropertyChangedEventArgs args)
    { if (displayedFormat != Editor?.State?.Graph.Format) { displayedFormat = Editor?.State?.Graph.Format; Changed(); } }
    private void Changed() => PropertyChanged?.Invoke(this, new(null));
    /// <inheritdoc />
    public ValueTask DisposeAsync() { if (Editor is not null) Editor.PropertyChanged -= EditorChanged; return Editor?.DisposeAsync() ?? ValueTask.CompletedTask; }
}

/// <summary>One shared selection, output-copy editors and sealed release state for the two transport headers.</summary>
public sealed class ImageOutputViewModel : INotifyPropertyChanged, IAsyncDisposable
{
    private readonly IImageOutputWorkspace? workspace;
    private readonly ILoggerFactory logging;
    private readonly Func<CancellationToken, Task>? initialize;
    private readonly Func<ValueTask>? release;
    private readonly CancellationTokenSource lifetime = new();
    private CancellationTokenSource? operation;
    private Task running = Task.CompletedTask;
    private bool busy, initialized, sealedDraft, closing, manualOrder;
    private string status = "";
    private ImageOutputRow? selected;
    private ImageOutputRenameSession? rename;
    /// <summary>Creates the common passive state; initialization is explicit and owned by the window.</summary>
    public ImageOutputViewModel(OutputTransport mode, IImageOutputWorkspace? workspace, ILoggerFactory logging,
        MailComposeViewModel? mail = null, Func<CancellationToken, Task>? initialize = null, Func<ValueTask>? release = null,
        bool allowLocalFiles = false)
    {
        if (mode is not (OutputTransport.Download or OutputTransport.Email)) throw new ArgumentException("Email or Disk mode required.");
        Mode = mode; this.workspace = workspace; this.logging = logging; Mail = mail; this.initialize = initialize; this.release = release; AllowLocalFiles = allowLocalFiles;
        if (mail is not null) mail.PropertyChanged += MailChanged;
    }
    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;
    /// <summary>Fixed entry mode, not an extra user mode switch.</summary>
    public OutputTransport Mode { get; }
    /// <summary>Explicit local-file entry capability; archive Disk retains its original document-only toolbar.</summary>
    public bool AllowLocalFiles { get; }
    /// <summary>Existing delivery owner with its durable one-send barrier.</summary>
    public MailComposeViewModel? Mail { get; }
    /// <summary>Actual attachment order, independent of focused source.</summary>
    public ObservableCollection<ImageOutputRow> Items { get; } = [];
    /// <summary>Explicit document admission refusals, without invented image metadata.</summary>
    public IReadOnlyList<string> Refusals => workspace?.Refusals ?? [];
    /// <summary>Current image focus; inclusion and every image's edits are retained.</summary>
    public ImageOutputRow? Selected
    {
        get => selected;
        set { if (!ReferenceEquals(selected, value)) rename?.Invalidate(); selected = value; Changed(); }
    }
    /// <summary>User-selected directory; the technical adapter proves destination capability.</summary>
    public string Directory { get; set; } = "";
    /// <summary>Download reason only.</summary>
    public string Reason { get; set; } = "";
    /// <summary>Legacy explicit overwrite choice; the platform separately excludes original archive locations.</summary>
    public bool OverwriteFiles { get; set; }
    /// <summary>Safe observed operation result.</summary>
    public string Status => string.IsNullOrEmpty(status) ? Mail?.Status ?? "" : status;
    /// <summary>Copy editing is disabled after immutable capture or while an owned operation runs.</summary>
    public bool CanEdit => !closing && !busy && !sealedDraft && rename is null && Mail?.IsBusy != true;
    /// <summary>An owned filename interaction is pending; release cannot capture the previous name.</summary>
    public bool IsRenaming => rename is not null;
    /// <summary>Current operation is owned and cancellable.</summary>
    public bool IsBusy => busy || Mail?.IsBusy == true;
    /// <summary>Immutable capture has entered its release owner.</summary>
    public bool IsSealed => sealedDraft;
    /// <summary>Actual metadata preparation refusal before any immutable output capture or release dispatch.</summary>
    public EditorMetadataPreparationStatus? MetadataPreparationFailure { get; private set; }
    /// <summary>Owned UI interaction supplied by the common view only when Email has no checked attachments.</summary>
    public Func<CancellationToken, Task<bool>>? ConfirmWithoutAttachments { get; set; }
    /// <summary>Current published per-file observations, never inferred from destination existence.</summary>
    public ObservableCollection<string> Receipts { get; } = [];
    /// <summary>Starts at most one detached filename edit over the current admitted row.</summary>
    public ImageOutputRenameSession? BeginRename(ImageOutputRow row)
    {
        if (!CanEdit || !ReferenceEquals(Selected, row) || !Items.Contains(row) || row.Editor?.CanEdit != true) return null;
        rename = new(this, row); Changed(); return rename;
    }
    /// <summary>Finite filename ownership; invalidation closes the UI without accepting a stale value.</summary>
    public sealed class ImageOutputRenameSession : IDisposable
    {
        private readonly ImageOutputViewModel owner;
        private readonly ImageOutputRow row;
        private readonly CancellationTokenSource cancellation = new();
        private bool disposed, committed, applying;
        internal ImageOutputRenameSession(ImageOutputViewModel owner, ImageOutputRow row)
        {
            this.owner = owner; this.row = row; OriginalName = row.Name; Cancellation = cancellation.Token;
            row.PropertyChanged += RowChanged; owner.Items.CollectionChanged += ItemsChanged;
        }
        /// <summary>Exact original custom basename; empty retains the automatic name.</summary>
        public string OriginalName { get; }
        /// <summary>Cancelled on scope/name change or owner closure, observed by the actual child window.</summary>
        public CancellationToken Cancellation { get; }
        internal void Invalidate() { if (!disposed && !Cancellation.IsCancellationRequested) cancellation.Cancel(); }
        private void RowChanged(object? sender, PropertyChangedEventArgs args)
        { if (!applying && row.Name != OriginalName) Invalidate(); }
        private void ItemsChanged(object? sender, NotifyCollectionChangedEventArgs args)
        { if (!owner.Items.Contains(row)) Invalidate(); }
        /// <summary>Accepts once only into the original, still selected member with an unchanged name.</summary>
        public bool TryCommit(string value)
        {
            if (disposed || committed || Cancellation.IsCancellationRequested || !ReferenceEquals(owner.rename, this) ||
                owner.closing || owner.busy || owner.sealedDraft || owner.Mail?.IsBusy == true ||
                !ReferenceEquals(owner.Selected, row) || !owner.Items.Contains(row) || row.Editor?.IsClosed != false || row.Name != OriginalName) return false;
            committed = true; applying = true;
            try { row.Name = value; return true; }
            finally { applying = false; }
        }
        /// <inheritdoc />
        public void Dispose()
        {
            if (disposed) return;
            Invalidate(); disposed = true;
            row.PropertyChanged -= RowChanged; owner.Items.CollectionChanged -= ItemsChanged;
            if (ReferenceEquals(owner.rename, this)) { owner.rename = null; owner.Changed(); }
            cancellation.Dispose();
        }
    }
    /// <summary>Loads originals and editors without release, then selects the initial image.</summary>
    public Task InitializeAsync() => Run(async token =>
    {
        if (initialized) return;
        if (initialize is not null) await initialize(token);
        RefreshItems(); initialized = true;
    });
    /// <summary>Reflects newly explicitly admitted documents/files without recreating existing image editors.</summary>
    public void RefreshItems()
    {
        if (workspace is null) return;
        foreach (var item in workspace.Items.Where(item => !Items.Any(row => row.Source.Initial.CapturedFacts.ItemId == item.Initial.CapturedFacts.ItemId))) Items.Add(new(item, logging));
        if (!manualOrder)
        {
            var ordered = Items.OrderBy(x => x.AttachmentCaption, StringComparer.CurrentCulture).ToArray();
            for (int index = 0; index < ordered.Length; index++) { int old = Items.IndexOf(ordered[index]); if (old != index) Items.Move(old, index); }
        }
        Selected ??= Items.FirstOrDefault(x => x.Included) ?? Items.FirstOrDefault(); Changed();
    }
    /// <summary>Adds selected documents using their real lookup origin, without recursive link expansion.</summary>
    public Task AddDocumentsAsync(DocumentReadContext origin, ImmutableArray<int> documents) => Run(async token =>
    { if (workspace is null || sealedDraft) return; await workspace.AddArchiveAsync(origin, documents, null, Mode, token); RefreshItems(); });
    /// <summary>Adds the explicitly picked local registration to the same working area.</summary>
    public Task AddFileAsync(EditingImportSelection registration, string name, OutputLocalProvenance provenance) => Run(async token =>
    { if (workspace is null || sealedDraft) return; await workspace.AddLocalAsync(registration, name, provenance, token); RefreshItems(); });
    /// <summary>Moves the focused attachment while preserving its source, inclusion and editor.</summary>
    public void Move(int direction)
    {
        if (!CanEdit || Selected is null) return;
        int old = Items.IndexOf(Selected), target = old + direction;
        if (target >= 0 && target < Items.Count) { manualOrder = true; Items.Move(old, target); }
    }
    /// <summary>Moves an existing attachment before another source, or to the end, without replacing its editor or membership.</summary>
    public void MoveBefore(ImageOutputRow row, ImageOutputRow? before)
    {
        if (!CanEdit || row == before || !Items.Contains(row) || before is not null && !Items.Contains(before)) return;
        int old = Items.IndexOf(row), target = before is null ? Items.Count : Items.IndexOf(before);
        if (old < target) target--;
        if (old != target) { manualOrder = true; Items.Move(old, target); }
    }
    /// <summary>Applies captured active page settings to checked images or the complete admitted set.</summary>
    public ImageOutputParametersCapture CaptureParameters(bool allImages)
    {
        if (!CanEdit || Selected?.Editor is not { ActivePage: { } page, State: { } state } template)
            throw new DocumentContentException("Дождитесь загрузки выбранного изображения.");
        var options = new EditingOutputOptions(Format: state.Graph.Format, Color: page.Color, Annotations: page.AnnotationOutput, Stamps: page.StampOutput);
        var targets = Items.Where(x => x.Editor is not null && (allImages || x.Included)).ToArray();
        return new(template, template.CaptureOutputOptions(options, true), [.. targets.Select(row =>
            new ImageOutputParametersTarget(row.Source.Initial.CapturedFacts.ItemId, row.Editor!.CaptureOutputOptions(options, true)))]);
    }
    /// <summary>Applies one explicit checked parameter mask to the original immutable image/page scopes.</summary>
    public Task ApplyParametersAsync(ImageOutputParametersCapture capture, EditingOutputOptions options) => Run(async token =>
    {
        options.Validate();
        if (sealedDraft || capture.Targets.IsDefaultOrEmpty) return;
        var targets = capture.Targets.Select(target => (Target: target, Row: Items.SingleOrDefault(x => x.Source.Initial.CapturedFacts.ItemId == target.ItemId))).ToArray();
        if (targets.Any(x => x.Row?.Editor is not { CanEdit: true } editor || !editor.IsRevisionCurrent(x.Target.Intent.Revision)))
            throw new DocumentContentException("Выбранное изображение изменилось. Откройте параметры заново.");
        foreach (var entry in targets)
        {
            token.ThrowIfCancellationRequested();
            await entry.Row!.Editor!.ApplyOutputOptionsCommand.ExecuteAsync(entry.Target.Intent with { Options = options });
        }
        status = "Параметры применены к выбранным изображениям.";
    });
    /// <summary>Immediate checked-all action used by noninteractive callers; UI uses the captured Apply dialog.</summary>
    public Task ApplyParametersAsync(bool allImages)
    {
        var captured = CaptureParameters(allImages); return ApplyParametersAsync(captured, captured.Template.Options);
    }
    /// <summary>Seals the same page/parameter graph for either transport, then awaits the original workflow result.</summary>
    public Task ExecuteAsync() => Run(async token =>
    {
        if (sealedDraft) return;
        bool bodyOnly = Mode == OutputTransport.Email && !(workspace is null ? Mail?.Attachments.Items.Any(x => x.IsSelected) == true : Items.Any(x => x.Included));
        if (bodyOnly && (ConfirmWithoutAttachments is null || !await ConfirmWithoutAttachments(token))) return;
        if (Mail is not null) Mail.ConfirmedWithoutAttachments = bodyOnly;
        if (Mode == OutputTransport.Email && Mail?.ValidateInput() != true) { status = Mail?.Status ?? "Почта недоступна."; return; }
        if (Mode == OutputTransport.Download && (string.IsNullOrWhiteSpace(Directory) || Reason.Trim().Length < 2))
            throw new DocumentContentException("Выберите папку и укажите причину сохранения (не менее двух символов).");
        string capturedDirectory = Directory;
        var collision = OverwriteFiles ? DiskOutputCollisionIntent.Replace : DiskOutputCollisionIntent.CopyName;
        if (workspace is not null)
        {
            var originalRows = Items.ToArray();
            var originalChoice = originalRows.Select(row => (Row: row, row.Editor, row.Included, row.Name, row.PageMode, row.Pages)).ToArray();
            var originalFocus = Selected; string capturedReason = Reason;
            // All original editor guards are captured before the first metadata wait; a later row may not adopt intervening user changes.
            var originalMetadata = originalRows.Where(row => row.Included).Select(row => (Row: row,
                Editor: row.Editor ?? throw new DocumentContentException("Выбранное изображение недоступно."),
                Scope: row.Editor!.CaptureMetadataPreparationScope())).ToArray();
            var prepared = new List<(ImageOutputRow Row, EditorMetadataPreparation Metadata)>();
            MetadataPreparationFailure = null;
            status = "Подготовка изображения…"; Changed();
            foreach (var original in originalMetadata)
            {
                EditorMetadataPreparation metadata;
                try { metadata = await original.Editor.EnsureActiveMetadataReadyAsync(original.Scope, token); }
                catch (OperationCanceledException) { MetadataPreparationFailure = EditorMetadataPreparationStatus.Cancelled; throw; }
                if (!metadata.IsReady)
                {
                    MetadataPreparationFailure = metadata.Status;
                    throw new DocumentContentException(DocumentEditorViewModel.MetadataPreparationMessage(metadata.Status));
                }
                prepared.Add((original.Row, metadata));
            }
            token.ThrowIfCancellationRequested();
            if (!Items.SequenceEqual(originalRows) || !ReferenceEquals(Selected, originalFocus) || Directory != capturedDirectory || Reason != capturedReason ||
                (OverwriteFiles ? DiskOutputCollisionIntent.Replace : DiskOutputCollisionIntent.CopyName) != collision ||
                originalChoice.Any(choice => !ReferenceEquals(choice.Row.Editor, choice.Editor) || choice.Row.Included != choice.Included ||
                    choice.Row.Name != choice.Name || choice.Row.PageMode != choice.PageMode || choice.Row.Pages != choice.Pages) ||
                prepared.Any(item => item.Row.Editor?.IsMetadataPreparationCurrent(item.Metadata) != true))
            {
                MetadataPreparationFailure = EditorMetadataPreparationStatus.Changed;
                throw new DocumentContentException(DocumentEditorViewModel.MetadataPreparationMessage(EditorMetadataPreparationStatus.Changed));
            }
            // Refused rows remain in the tree, without a fabricated graph/artifact. Only
            // admitted image owners participate in immutable output planning.
            var capture = new OutputSelection(Mode, capturedReason, [.. originalRows.Where(x => x.Editor is not null).Select(x => x.Capture())]);
            if (!bodyOnly && !capture.Items.Any(x => x.IsSelected)) throw new DocumentContentException("Выберите хотя бы одно изображение.");
            if (Mode == OutputTransport.Download) await workspace.PrepareDestinationAsync(capturedDirectory, capture, collision, token);
            await workspace.SealAsync(capture, token, bodyOnly); sealedDraft = true; Changed();
            if (Mail is not null) Mail.Attachments = capture;
        }
        else sealedDraft = true;
        if (Mode == OutputTransport.Email)
        {
            if (Mail is null) throw new DocumentContentException("Почтовый transport не подключён.");
            await Mail.SendAsync(); status = Mail.Status;
        }
        else
        {
            var result = await workspace!.SaveAsync(capturedDirectory, collision, token);
            foreach (var item in result.Items)
            {
                var row = Items.Single(x => x.Source.Initial.CapturedFacts.ItemId == item.ItemId);
                string resultText = item.Publication.Status switch
                {
                    DiskOutputStatus.Published => "Сохранён",
                    DiskOutputStatus.Unknown => "Результат не подтверждён; повтор не выполнялся",
                    DiskOutputStatus.Skipped => "Пропущен",
                    DiskOutputStatus.Cancelled => "Отменён",
                    _ => "Не сохранён"
                };
                Receipts.Add($"{row.AttachmentCaption}: {resultText}" + (item.Cleanup == DiskOutputCleanupStatus.Released ? "" : "; освобождение ресурсов не завершено"));
            }
            status = $"Сохранено файлов: {result.PublishedFiles.Count()} из {result.Items.Length}.";
        }
    });
    /// <summary>Checks the same uncertain Email UID without creating another draft, audit or send.</summary>
    public Task CheckSendAsync() => Run(async _ => { if (Mail is not null) { await Mail.ReconcileAsync(); status = Mail.Status; } });
    /// <summary>Cancels the owned operation; never creates another release intent.</summary>
    public void Cancel() { rename?.Invalidate(); operation?.Cancel(); Mail?.Cancel(); }
    private Task Run(Func<CancellationToken, Task> action)
    {
        if (busy || closing || rename is not null) return Task.CompletedTask;
        busy = true; Changed(); return running = RunCore(action);
    }
    private async Task RunCore(Func<CancellationToken, Task> action)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(6));
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token, timeout.Token); operation = linked;
        try { status = ""; await action(linked.Token); }
        catch (OperationCanceledException) { status = "Операция отменена. Проверьте уже полученные результаты."; }
        catch (DocumentContentException error) { status = error.Message; }
        catch (Exception error) { logging.CreateLogger<ImageOutputViewModel>().LogWarning("Image output failed: {ExceptionType}", error.GetType().Name); status = "Действие не завершено. Проверьте результаты; повторная отправка не выполнялась."; }
        finally { operation = null; busy = false; Changed(); }
    }
    private void MailChanged(object? sender, PropertyChangedEventArgs args) => Changed();
    private void Changed() => PropertyChanged?.Invoke(this, new(null));
    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        closing = true; rename?.Dispose(); Cancel(); lifetime.Cancel(); Changed(); await running;
        if (Mail is not null) { Mail.PropertyChanged -= MailChanged; await Mail.DisposeAsync(); }
        if (release is not null) await release();
        foreach (var row in Items) await row.DisposeAsync();
        if (workspace is not null) await workspace.DisposeAsync();
    }
}
