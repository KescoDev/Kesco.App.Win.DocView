using System.ComponentModel;
using System.Globalization;
using System.Threading.Channels;
using DocView.Application;
using DocView.Domain;

namespace DocView.Presentation.Core;

/// <summary>MVVM owner of the ID-search editor and paged persisted found results, reusable by any UI framework.</summary>
/// <remarks>One capacity-one queue/consumer, started on the owning presentation context; caller awaits every
/// command. Duplicate actions share the accepted task. Mutation errors require explicit read reconciliation before
/// another search. Close cancels/drains I/O. A confirmed receipt is retained across late cancellation; no auto retry.</remarks>
public sealed partial class FoundSearchViewModel(FoundSearchService service, ISearchXmlAnalyzer? xmlAnalyzer = null, TimeProvider? timeProvider = null, SavedQueryService? savedQueries = null, ISearchCriteriaEditor? criteriaEditor = null) : INotifyPropertyChanged, IAsyncDisposable
{
    private readonly Channel<Func<CancellationToken, Task>> queue = Channel.CreateBounded<Func<CancellationToken, Task>>(1);
    private readonly CancellationTokenSource lifetime = new();
    private CancellationTokenSource? current;
    private Task? consumer, disposal;
    private Task active = Task.CompletedTask;
    private TaskCompletionSource? completion;
    private bool disposed;
    private SearchXmlAnalysis? pendingXml;
    private FoundSearchMode pendingMode;
    private bool pendingReadOnly;
    /// <summary>Completed review-only predicates for a nested document chooser; never materialized into persisted Found.</summary>
    public FoundCriteriaSearch? ReviewedReadQuery { get; private set; }
    private int xmlRevision;
    /// <summary>Whether composition supplies the implemented XML criterion analyzer.</summary>
    public bool SupportsXml => xmlAnalyzer is not null;
    /// <summary>Whether composition supplies found-membership removal.</summary>
    public bool SupportsRemoval => service.SupportsRemoval;
    /// <summary>Removes only a captured row present on the current page, preserving legacy single-selection semantics.</summary>
    public Task RemoveFromFoundAsync(int documentId)
    {
        if (!CanSearch || !SupportsRemoval || !Items.Any(x => x.DocumentId == documentId)) return Task.CompletedTask;
        InvalidateXmlReview();
        return Submit(async token =>
        {
            RequiresReconciliation = true; Receipt = null;
            Receipt = await service.RemoveAsync(documentId, token);
            await ReadPageAsync(0, token); ShowIntegrityError(Receipt);
            Status = Receipt is null ? "Текущий сотрудник не определён. Список не изменён." : "Документ удалён из найденных. Сам документ сохранён.";
        });
    }
    /// <summary>Shared DocGrid removal: rechecks captured Found membership without relying on this dialog's differently ordered page.</summary>
    /// <remarks>Only a typed persisted Found root is accepted. Browser/provider retain SID restrictions;
    /// a saved query never supplies this context. The existing queue owns the write and unknown-outcome quarantine.
    /// Source MainFormDialog.On_DeleteFromFound removes one membership, not the document or its work placements.</remarks>
    public Task RemoveFromFoundAsync(FoundDocumentContext context, int documentId, SearchResultsBrowser browser)
    {
        if (!CanSearch || !SupportsRemoval) return Task.CompletedTask;
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(documentId);
        InvalidateXmlReview();
        return Submit(async token =>
        {
            if (await browser.DetailsAsync(context, documentId, token) is null)
            { Status = "Документ уже отсутствует в найденных или недоступен."; return; }
            RequiresReconciliation = true; Receipt = null;
            Receipt = await service.RemoveAsync(documentId, token);
            await ReadPageAsync(0, token); ShowIntegrityError(Receipt);
            Status = Receipt is null ? "Текущий сотрудник не определён. Список не изменён." : "Документ удалён из найденных. Сам документ сохранён.";
        });
    }
    /// <summary>Review of repairs, retained conditions and proposed omissions. Never log this user-visible text.</summary>
    public string XmlReview { get; private set; } = "";
    /// <summary>Whether a captured XML query is awaiting explicit DIV-008 skip/unrestricted confirmation.</summary>
    public bool CanConfirmXml => pendingXml is not null && CanSearch;
    /// <summary>Lets the View label the confirmation as unrestricted only when no effective predicates remain.</summary>
    public bool IsUnrestrictedXmlConfirmation => pendingXml is { Criteria.Count: 0 };
    /// <summary>Preserves SearchOptionsDialog's warning when the query contains only negative distribution conditions.</summary>
    public bool IsBroadXmlConfirmation => pendingXml is { Criteria.Count: > 0 } review &&
        review.Criteria.All(x => x is ImageDistributionCriterion { Negated: true });
    /// <summary>Only the current page, never the full found set.</summary>
    public IReadOnlyList<FoundDocument> Items { get; private set; } = [];
    /// <summary>Zero-based current page offset.</summary>
    public int Offset { get; private set; }
    /// <summary>Look-ahead indicator for next-page navigation.</summary>
    public bool HasMore { get; private set; }
    /// <summary>Whether an accepted command owns the queue.</summary>
    public bool IsBusy { get; private set; }
    /// <summary>Unknown/failed write requires refresh before another mutation.</summary>
    public bool RequiresReconciliation { get; private set; }
    /// <summary>Last observed confirmed write, preserved when a later page read fails.</summary>
    public FoundSearchReceipt? Receipt { get; private set; }
    /// <summary>Safe visible result/cancellation/error state.</summary>
    public string Status { get; private set; } = "Введите коды документов через запятую.";
    /// <summary>DIV-013 error independent of operation status; damaged rows remain visible and pagination stays available.</summary>
    public string IntegrityError { get; private set; } = "";
    /// <summary>Controller-side availability; disabling a UI control alone is insufficient.</summary>
    public bool CanSearch => !disposed && !IsBusy && !RequiresReconciliation;
    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>Validates explicit ID input, captures one request and atomically changes the persisted set.</summary>
    public Task SearchAsync(string text, FoundSearchMode mode)
    {
        if (IsBusy) return active;
        if (!CanSearch) return Task.CompletedTask;
        InvalidateXmlReview();
        FoundIdSearch request;
        try
        {
            if (text.Length > 110000) throw new ArgumentException("Input exceeds editor capacity.");
            var parts = text.Split(',');
            var ids = parts.Select(part => int.Parse(part.Trim(), NumberStyles.None, CultureInfo.InvariantCulture)).ToArray();
            request = new(ids, mode);
        }
        catch (Exception error) when (error is ArgumentException or FormatException or OverflowException)
        { Status = "Укажите положительные коды через запятую (не более 10000)."; Changed(); return Task.CompletedTask; }
        return Submit(async token =>
        {
            RequiresReconciliation = true; Receipt = null;
            Receipt = await service.SearchAsync(request, token);
            await ReadPageAsync(0, token);
            ShowIntegrityError(Receipt);
            Status = Receipt is null ? "Текущий сотрудник не определён. Поиск не выполнен." : $"Найденные обновлены: {Receipt.Count}.";
        });
    }
    /// <summary>Repairs/analyzes one captured XML query, then executes valid conditions or stages explicit omission confirmation.</summary>
    /// <remarks>Pure bounded parsing runs off the UI thread on the sole owned command task, not an I/O wrapper.
    /// No overlapping analysis or writes. Cancellation/editing invalidates its result before publication.
    /// Today is captured once; confirmation executes that same reviewed calendar snapshot, even after midnight.</remarks>
    public Task SearchXmlAsync(string xml, FoundSearchMode mode)
        => ReviewXmlAsync(xml, mode, readOnly: false);

    /// <summary>Reviews a nested document-picker query using the same warning/confirmation rules without executing any Found mutation.</summary>
    /// <remarks>Caller awaits the existing owned queue, then consumes ReviewedReadQuery. Editing XML invalidates
    /// both the result and pending confirmation. Today is captured once for review, including deferred confirmation.</remarks>
    public Task ReviewXmlForSelectionAsync(string xml) => ReviewXmlAsync(xml, FoundSearchMode.Replace, readOnly: true);

    private Task ReviewXmlAsync(string xml, FoundSearchMode mode, bool readOnly)
    {
        if (IsBusy) return active;
        if (!CanSearch) return Task.CompletedTask;
        if (!Enum.IsDefined(mode)) throw new ArgumentOutOfRangeException(nameof(mode));
        InvalidateXmlReview();
        if (xmlAnalyzer is null) { Status = "XML-поиск не настроен."; Changed(); return Task.CompletedTask; }
        int revision = xmlRevision;
        DateTime today = (timeProvider ?? TimeProvider.System).GetLocalNow().Date;
        return Submit(async token =>
        {
            var analysis = await Task.Run(() => xmlAnalyzer.Analyze(xml, today), token);
            token.ThrowIfCancellationRequested();
            if (revision != xmlRevision) { Status = "XML изменён. Запустите проверку заново."; return; }
            XmlReview = DescribeReview(analysis);
            if (!analysis.CanExecute) { Status = analysis.EnvelopeProblem!; return; }
            bool hasProblems = analysis.Review.Any(x => x.Problem is not null);
            bool onlyNegativeDistribution = analysis.Criteria.Count > 0 && analysis.Criteria.All(x => x is ImageDistributionCriterion { Negated: true });
            if (hasProblems || analysis.Criteria.Count == 0 || onlyNegativeDistribution)
            {
                pendingXml = analysis; pendingMode = mode; pendingReadOnly = readOnly;
                Status = analysis.Criteria.Count == 0
                    ? "Рабочих условий нет. Подтверждение запустит поиск БЕЗ ОГРАНИЧЕНИЙ среди доступных документов."
                    : hasProblems ? "Есть нерабочие условия. Пропуск возможен только после явного подтверждения показанного списка."
                    : "Поиск содержит только условия отсутствия обработки. Он может вернуть очень много документов. Подтвердите выполнение.";
                return;
            }
            if (readOnly) { ReviewedReadQuery = new(analysis.Criteria, FoundSearchMode.Replace); Status = "Условия проверены для выбора документа."; }
            else await ExecuteCriteriaAsync(new(analysis.Criteria, mode), token);
        });
    }

    /// <summary>Executes only the currently reviewed snapshot/mode after a separate explicit user action.</summary>
    public Task ConfirmXmlSearchAsync()
    {
        if (IsBusy) return active;
        if (!CanConfirmXml) return Task.CompletedTask;
        var snapshot = pendingXml!; var mode = pendingMode; bool readOnly = pendingReadOnly; pendingXml = null;
        return Submit(async token =>
        {
            if (readOnly)
            { token.ThrowIfCancellationRequested(); ReviewedReadQuery = new(snapshot.Criteria, FoundSearchMode.Replace, allowUnrestricted: snapshot.Criteria.Count == 0); Status = "Условия подтверждены для выбора документа."; }
            else await ExecuteCriteriaAsync(new(snapshot.Criteria, mode, allowUnrestricted: snapshot.Criteria.Count == 0), token);
            Status += $" Пропущено условий по подтверждению: {snapshot.Review.Count(x => x.Problem is not null)}.";
        });
    }

    /// <summary>Called on XML edits, input-mode changes or review cancellation; no stale confirmation may authorize a write.</summary>
    public void InvalidateXmlReview()
    { xmlRevision++; pendingXml = null; pendingReadOnly = false; ReviewedReadQuery = null; XmlReview = ""; Changed(); }

    /// <summary>Uses the existing mutation quarantine and post-commit authoritative read for all typed XML searches.</summary>
    private async Task ExecuteCriteriaAsync(FoundCriteriaSearch request, CancellationToken token)
    {
        RequiresReconciliation = true; Receipt = null;
        Receipt = await service.SearchCriteriaAsync(request, token);
        await ReadPageAsync(0, token);
        ShowIntegrityError(Receipt);
        Status = Receipt is null ? "Текущий сотрудник не определён. Поиск не выполнен." : $"Найденные обновлены: {Receipt.Count}.";
    }

    /// <summary>Builds a bounded UI review of every condition; values remain exclusively in presentation, never logs.</summary>
    private static string DescribeReview(SearchXmlAnalysis analysis)
    {
        var lines = new List<string> { $"Исправлений старого формата: {analysis.Normalization.Changes.Count}. Рабочих условий: {analysis.Criteria.Count}." };
        int validIndex = 0;
        foreach (var item in analysis.Review)
        {
            string detail = item.Problem ?? (validIndex < analysis.Criteria.Count ? analysis.Criteria[validIndex++] switch
            {
                DocumentIdsCriterion ids => $"коды ({(ids.RequireAll ? "И" : "ИЛИ")}): {string.Join(',', ids.Ids.Take(20))}" + (ids.Ids.Count > 20 ? $" … всего {ids.Ids.Count}" : ""),
                DocumentDateCriterion { Missing: true } => "дата отсутствует",
                DocumentDateCriterion date => $"дата: с {date.From?.ToString("dd.MM.yyyy") ?? "начала"} по {date.Until?.AddDays(-1).ToString("dd.MM.yyyy") ?? "конец"}",
                DocumentWorkCriterion work => work.EmployeeId is { } employeeId ? $"в работе у сотрудника {employeeId}" : "в работе у текущего оператора",
                DocumentCompletionCriterion completion => !completion.Completed ? "невыполнен (правило legacy)" :
                    $"выполнен; сотрудники ({(completion.EveryEmployee ? "все" : "любой")}): {(completion.Employees.Count == 0 ? "без ограничения" : string.Join(',', completion.Employees))}",
                ImageDistributionCriterion distribution => DescribeDistribution(distribution),
                FreeSearchCriterion free => "свободная строка: " + free.Input.Original,
                ImageRangeCriterion range => (range.Measurement == ImageMeasurement.SizeBytes ? "размер изображения, байт: " : "страниц в изображении: ") +
                    $"{range.Minimum?.ToString() ?? "без нижней границы"} — {range.Maximum?.ToString() ?? "без верхней границы"} (включительно)",
                ImageFormatCriterion format => "формат изображения: " + (format.Selection switch
                { StoredImageFormatSelection.Tiff => "TIFF", StoredImageFormatSelection.Pdf => "PDF", _ => "TIFF или PDF (оба допустимых формата БД)" }),
                ImageStorageCriterion storage => (storage.Excluded ? "нет изображений в хранилище: " : "есть изображение в хранилище: ") +
                    (storage.StorageId == 0 ? "любом" : storage.StorageId.ToString()) + (storage.Descendants ? " (включая вложенные)" : ""),
                IncomingFaxCriterion => "получено по факсу (статус передачи не ограничен)",
                DocumentContentCriterion content => (content.Kind == DocumentContentKind.ElectronicForm ? "электронная форма: " : "изображения: ") +
                    (content.Exists ? "есть" : "отсутствуют"),
                PrintedFormCriterion form => form.Names.Count == 0 ? (form.Exists ? "есть печатная форма" : "нет печатных форм") :
                    $"печатные формы {(form.Exists ? "есть" : "отсутствуют")} ({(form.RequireAll ? "И" : "ИЛИ")}): {form.Value}",
                DocumentDescriptionCriterion description => $"описание содержит ({(description.RequireAll ? "И" : "ИЛИ")}): {description.Value}",
                DocumentTypeCriterion types => "типы (ИЛИ): " + string.Join("; ", types.Selections.Take(20).Select(s =>
                    s.TypeId + (s.Similar ? " + похожие" : "") + (s.Descendants ? " + подтипы" : ""))) + (types.Selections.Count > 20 ? $" … всего {types.Selections.Count}" : ""),
                DocumentTextCriterion text => text.Value.Length == 0
                    ? (text.Field == DocumentTextField.Title ? "собственное название заполнено" : "номер отсутствует")
                    : $"{(text.Field == DocumentTextField.Title ? "название" : "номер")} ({text.Position switch { DocumentTextPosition.Contains => "содержит", DocumentTextPosition.Prefix => "начинается с", _ => "начинается или заканчивается" }}): {text.Value}",
                _ => "готово"
            } : "проверка не завершена");
            lines.Add($"{item.Position}. {item.Name}: {(item.Problem is null ? "ОСТАЁТСЯ — " : "БУДЕТ ПРОПУЩЕНО — ")}{detail}");
            if (item.FreeInput is { } input)
                lines.Add("Распознанные слова: " + string.Join(" | ", input.Tokens.Where(t => t.Kind == FreeSearchTokenKind.Term).Select(t => t.Text)));
        }
        return string.Join(Environment.NewLine, lines);
    }

    /// <summary>Shows the complete logical group before execution/confirmation without exposing provider SQL.</summary>
    private static string DescribeDistribution(ImageDistributionCriterion criterion)
    {
        var channels = new[] { (ImageDistributionChannel.Email, "email"), (ImageDistributionChannel.Download, "выгрузка"),
            (ImageDistributionChannel.Print, "печать"), (ImageDistributionChannel.Fax, "факс") };
        return $"{(criterion.Negated ? "нет" : "есть")} событий: {string.Join(", ", channels.Where(x => criterion.Channels.HasFlag(x.Item1)).Select(x => x.Item2))}; " +
            $"сотрудники ({(criterion.EveryEmployee ? "все" : "любой")}): {(criterion.Employees.Count == 0 ? "без ограничения" : string.Join(',', criterion.Employees))}; " +
            $"с {criterion.From?.ToString("dd.MM.yyyy") ?? "начала"} по {criterion.Until?.AddDays(-1).ToString("dd.MM.yyyy") ?? "конец"}; " +
            $"куда ({(criterion.ContainsText ? "содержит" : "начинается с")}): {(criterion.Destination.Length == 0 ? "без ограничения" : criterion.Destination)}";
    }
    /// <summary>Explicit authoritative read, also clears the uncertain-write guard only after successful completion.</summary>
    public Task RefreshAsync() => Submit(token => ReadPageAsync(0, token));
    /// <summary>Reads one additional bounded portion; does not execute search criteria or mutate Found.</summary>
    public Task LoadMoreAsync() => disposed || IsBusy || !HasMore ? Task.CompletedTask : Submit(async token =>
    {
        int next = checked(Offset + 100);
        var page = await service.ReadAsync(new(next), token); token.ThrowIfCancellationRequested();
        Items = Items.Concat(page.Items).DistinctBy(row => row.DocumentId).ToArray();
        Offset = next; HasMore = page.HasMore; ShowIntegrityError(null); Status = $"Найденные: {Items.Count}.";
    });
    /// <summary>Moves through bounded results; does not rerun or change search criteria.</summary>
    public Task ChangePageAsync(int direction)
    {
        if (IsBusy) return active;
        if (direction is not (-1 or 1)) throw new ArgumentOutOfRangeException(nameof(direction));
        if (direction < 0 && Offset == 0 || direction > 0 && !HasMore) return Task.CompletedTask;
        int next = direction < 0 ? Math.Max(0, Offset - 100) : checked(Offset + 100);
        return Submit(token => ReadPageAsync(next, token));
    }
    /// <summary>Cancels the current dependency; it never retries a possibly committed search.</summary>
    public void Cancel() => current?.Cancel();

    /// <summary>Publishes a validated page only after successful read; this is the recovery point for uncertain writes.</summary>
    private async Task ReadPageAsync(int offset, CancellationToken token)
    {
        var page = await service.ReadAsync(new(offset), token); token.ThrowIfCancellationRequested();
        Items = page.Items; Offset = offset; HasMore = page.HasMore; RequiresReconciliation = false;
        ShowIntegrityError(null);
        Status = Items.Count == 0 ? "Найденных документов нет." : $"Найденные: {Offset + 1}–{Offset + Items.Count}.";
    }
    /// <summary>Shows bounded identifiers from the current page, or a whole-set count from the confirmed search receipt.</summary>
    /// <remarks>Refresh/page reads replace stale diagnostics. No modal synchronization or omission of legacy rows.</remarks>
    private void ShowIntegrityError(FoundSearchReceipt? receipt)
    {
        var errors = new List<string>();
        Add("отсутствуют электронная форма и изображение", receipt?.MissingContentCount ?? 0, Items.Where(x => x.ContentMissing));
        Add("завершающая подпись есть, электронная форма отсутствует", receipt?.SignatureWithoutFormCount ?? 0, Items.Where(x => x.SignatureWithoutForm));
        IntegrityError = errors.Count == 0 ? "" : "Ошибка целостности БД: " + string.Join(" ", errors) + " Документы сохранены в списке.";
        void Add(string reason, int total, IEnumerable<FoundDocument> rows)
        {
            var ids = rows.Select(x => x.DocumentId).ToArray();
            if (total == 0 && ids.Length == 0) return;
            errors.Add(reason + ". " + (total > 0 ? $"В результате поиска: {total}. " : "") +
                (ids.Length > 0 ? $"Коды на этой странице: {string.Join(", ", ids.Take(20))}{(ids.Length > 20 ? " …" : "")}." : ""));
        }
    }
    /// <summary>Captures one observed command; repeated invocations share its completion instead of another write.</summary>
    private Task Submit(Func<CancellationToken, Task> action)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        if (IsBusy) return active;
        IsBusy = true; completion = new(TaskCreationOptions.RunContinuationsAsynchronously); active = completion.Task;
        if (!queue.Writer.TryWrite(action)) throw new InvalidOperationException("Found queue invariant violated.");
        consumer ??= ConsumeAsync(); Changed(); return active;
    }
    /// <summary>Single presentation-context consumer; observes errors/cancellation and completes each accepted task.</summary>
    private async Task ConsumeAsync()
    {
        await foreach (var action in queue.Reader.ReadAllAsync())
        {
            var accepted = completion!; current = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
            try { await action(current.Token); }
            catch (FoundSearchDependencyException error) { RequiresReconciliation = false; Status = error.Message; }
            catch (OperationCanceledException)
            {
                Status = "Операция отменена. Обновите результаты перед повтором поиска.";
                if (SavedRequiresReconciliation) SavedStatus = "Операция отменена. Обновите список запросов перед повтором.";
            }
            catch (Exception)
            {
                Status = "Не удалось выполнить операцию. Обновите результаты; повтор автоматически не выполняется.";
                if (SavedRequiresReconciliation) SavedStatus = "Операция с запросом не завершена. Обновите список перед повтором; запись могла сохраниться.";
            }
            finally { current.Dispose(); current = null; IsBusy = false; Changed(); accepted.TrySetResult(); }
        }
    }
    private void Changed() => PropertyChanged?.Invoke(this, new(null));
    /// <summary>Stops new commands, cancels and observes the sole consumer before releasing its lifetime token.</summary>
    public ValueTask DisposeAsync() => new(disposal ??= DisposeCoreAsync());
    private async Task DisposeCoreAsync()
    { disposed = true; lifetime.Cancel(); queue.Writer.TryComplete(); if (consumer is not null) await consumer; lifetime.Dispose(); }
}
