using System.ComponentModel;
using System.Globalization;
using System.Threading.Channels;
using DocView.Application;
using DocView.Domain;

namespace DocView.Presentation.Core;

/// <summary>Независимый от интерфейсной среды владелец MVVM редактора поиска по идентификаторам и страниц сохранённых найденных результатов.</summary>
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
    /// <summary>Проверенные условия вложенного выбора документа только для просмотра; не сохраняются в Found.</summary>
    public FoundCriteriaSearch? ReviewedReadQuery { get; private set; }
    private int xmlRevision;
    /// <summary>Предоставляет ли сборка зависимостей реализованный анализатор условий XML.</summary>
    public bool SupportsXml => xmlAnalyzer is not null;
    /// <summary>Предоставляет ли сборка зависимостей удаление принадлежности к найденным.</summary>
    public bool SupportsRemoval => service.SupportsRemoval;
    /// <summary>Удаляет только зафиксированную строку текущей страницы, сохраняя одиночный выбор исходной системы.</summary>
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
    /// <summary>Удаление из общего DocGrid: повторно проверяет зафиксированную принадлежность к Found без опоры на иначе упорядоченную страницу диалога.</summary>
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
    /// <summary>Обзор исправлений, сохранённых условий и предлагаемых пропусков; этот видимый пользователю текст нельзя журналировать.</summary>
    public string XmlReview { get; private set; } = "";
    /// <summary>Ожидает ли зафиксированный запрос XML явного подтверждения пропуска условий или поиска без ограничений.</summary>
    public bool CanConfirmXml => pendingXml is not null && CanSearch;
    /// <summary>Позволяет представлению обозначить подтверждение как поиск без ограничений только при отсутствии действующих условий.</summary>
    public bool IsUnrestrictedXmlConfirmation => pendingXml is { Criteria.Count: 0 };
    /// <summary>Сохраняет предупреждение SearchOptionsDialog для запроса только с отрицательными условиями распределения.</summary>
    public bool IsBroadXmlConfirmation => pendingXml is { Criteria.Count: > 0 } review &&
        review.Criteria.All(x => x is ImageDistributionCriterion { Negated: true });
    /// <summary>Только текущая страница, а не весь набор найденного.</summary>
    public IReadOnlyList<FoundDocument> Items { get; private set; } = [];
    /// <summary>Смещение текущей страницы с отсчётом от нуля.</summary>
    public int Offset { get; private set; }
    /// <summary>Признак наличия данных для перехода на следующую страницу.</summary>
    public bool HasMore { get; private set; }
    /// <summary>Владеет ли принятая команда очередью.</summary>
    public bool IsBusy { get; private set; }
    /// <summary>Неизвестный исход или ошибка записи требуют обновления перед следующим изменением.</summary>
    public bool RequiresReconciliation { get; private set; }
    /// <summary>Последняя наблюдаемая подтверждённая запись, сохраняемая при ошибке последующего чтения страницы.</summary>
    public FoundSearchReceipt? Receipt { get; private set; }
    /// <summary>Безопасное видимое состояние результата, отмены или ошибки.</summary>
    public string Status { get; private set; } = "Введите коды документов через запятую.";
    /// <summary>Ошибка данных, независимая от состояния операции; повреждённые строки остаются видимыми, перелистывание доступно.</summary>
    public string IntegrityError { get; private set; } = "";
    /// <summary>Доступность на стороне контроллера; одного отключения элемента интерфейса недостаточно.</summary>
    public bool CanSearch => !disposed && !IsBusy && !RequiresReconciliation;
    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>Проверяет явный ввод идентификаторов, фиксирует один запрос и атомарно изменяет сохранённый набор.</summary>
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
    /// <summary>Исправляет и анализирует зафиксированный запрос XML, затем выполняет допустимые условия либо готовит явное подтверждение пропусков.</summary>
    /// <remarks>Pure bounded parsing runs off the UI thread on the sole owned command task, not an I/O wrapper.
    /// No overlapping analysis or writes. Cancellation/editing invalidates its result before publication.
    /// Today is captured once; confirmation executes that same reviewed calendar snapshot, even after midnight.</remarks>
    public Task SearchXmlAsync(string xml, FoundSearchMode mode)
        => ReviewXmlAsync(xml, mode, readOnly: false);

    /// <summary>Проверяет запрос вложенного выбора документа по тем же правилам предупреждения и подтверждения без изменения Found.</summary>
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

    /// <summary>Выполняет только текущие проверенные снимок и режим после отдельного явного действия пользователя.</summary>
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

    /// <summary>Вызывается при правке XML, смене режима ввода и отмене проверки; устаревшее подтверждение не разрешает запись.</summary>
    public void InvalidateXmlReview()
    { xmlRevision++; pendingXml = null; pendingReadOnly = false; ReviewedReadQuery = null; XmlReview = ""; Changed(); }

    /// <summary>Использует существующую блокировку изменений с неизвестным исходом и достоверное чтение после записи для всех типизированных поисков XML.</summary>
    private async Task ExecuteCriteriaAsync(FoundCriteriaSearch request, CancellationToken token)
    {
        RequiresReconciliation = true; Receipt = null;
        Receipt = await service.SearchCriteriaAsync(request, token);
        await ReadPageAsync(0, token);
        ShowIntegrityError(Receipt);
        Status = Receipt is null ? "Текущий сотрудник не определён. Поиск не выполнен." : $"Найденные обновлены: {Receipt.Count}.";
    }

    /// <summary>Строит ограниченное представление каждого условия для проверки; значения остаются только в представлении, не в журналах.</summary>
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

    /// <summary>Показывает полную логическую группу перед выполнением или подтверждением, не раскрывая SQL поставщика.</summary>
    private static string DescribeDistribution(ImageDistributionCriterion criterion)
    {
        var channels = new[] { (ImageDistributionChannel.Email, "email"), (ImageDistributionChannel.Download, "выгрузка"),
            (ImageDistributionChannel.Print, "печать"), (ImageDistributionChannel.Fax, "факс") };
        return $"{(criterion.Negated ? "нет" : "есть")} событий: {string.Join(", ", channels.Where(x => criterion.Channels.HasFlag(x.Item1)).Select(x => x.Item2))}; " +
            $"сотрудники ({(criterion.EveryEmployee ? "все" : "любой")}): {(criterion.Employees.Count == 0 ? "без ограничения" : string.Join(',', criterion.Employees))}; " +
            $"с {criterion.From?.ToString("dd.MM.yyyy") ?? "начала"} по {criterion.Until?.AddDays(-1).ToString("dd.MM.yyyy") ?? "конец"}; " +
            $"куда ({(criterion.ContainsText ? "содержит" : "начинается с")}): {(criterion.Destination.Length == 0 ? "без ограничения" : criterion.Destination)}";
    }
    /// <summary>Явное достоверное чтение; снимает защиту от записи с неизвестным исходом только после успешного завершения.</summary>
    public Task RefreshAsync() => Submit(token => ReadPageAsync(0, token));
    /// <summary>Читает следующую ограниченную порцию; не выполняет условия поиска и не изменяет Found.</summary>
    public Task LoadMoreAsync() => disposed || IsBusy || !HasMore ? Task.CompletedTask : Submit(async token =>
    {
        int next = checked(Offset + 100);
        var page = await service.ReadAsync(new(next), token); token.ThrowIfCancellationRequested();
        Items = Items.Concat(page.Items).DistinctBy(row => row.DocumentId).ToArray();
        Offset = next; HasMore = page.HasMore; ShowIntegrityError(null); Status = $"Найденные: {Items.Count}.";
    });
    /// <summary>Перелистывает ограниченные результаты без повторного выполнения и изменения условий поиска.</summary>
    public Task ChangePageAsync(int direction)
    {
        if (IsBusy) return active;
        if (direction is not (-1 or 1)) throw new ArgumentOutOfRangeException(nameof(direction));
        if (direction < 0 && Offset == 0 || direction > 0 && !HasMore) return Task.CompletedTask;
        int next = direction < 0 ? Math.Max(0, Offset - 100) : checked(Offset + 100);
        return Submit(token => ReadPageAsync(next, token));
    }
    /// <summary>Отменяет текущую зависимую операцию; никогда не повторяет поиск, который мог уже записаться.</summary>
    public void Cancel() => current?.Cancel();

    /// <summary>Публикует проверенную страницу только после успешного чтения; служит точкой восстановления после записи с неизвестным исходом.</summary>
    private async Task ReadPageAsync(int offset, CancellationToken token)
    {
        var page = await service.ReadAsync(new(offset), token); token.ThrowIfCancellationRequested();
        Items = page.Items; Offset = offset; HasMore = page.HasMore; RequiresReconciliation = false;
        ShowIntegrityError(null);
        Status = Items.Count == 0 ? "Найденных документов нет." : $"Найденные: {Offset + 1}–{Offset + Items.Count}.";
    }
    /// <summary>Показывает ограниченный набор идентификаторов текущей страницы либо число всего набора из подтверждения поиска.</summary>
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
    /// <summary>Фиксирует одну наблюдаемую команду; повторные вызовы разделяют её завершение вместо новой записи.</summary>
    private Task Submit(Func<CancellationToken, Task> action)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        if (IsBusy) return active;
        IsBusy = true; completion = new(TaskCreationOptions.RunContinuationsAsynchronously); active = completion.Task;
        if (!queue.Writer.TryWrite(action)) throw new InvalidOperationException("Found queue invariant violated.");
        consumer ??= ConsumeAsync(); Changed(); return active;
    }
    /// <summary>Единственный обработчик контекста представления; наблюдает ошибки и отмену и завершает каждую принятую задачу.</summary>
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
    /// <summary>Прекращает приём команд, отменяет единственный обработчик и наблюдает его завершение до освобождения токена времени жизни.</summary>
    public ValueTask DisposeAsync() => new(disposal ??= DisposeCoreAsync());
    private async Task DisposeCoreAsync()
    { disposed = true; lifetime.Cancel(); queue.Writer.TryComplete(); if (consumer is not null) await consumer; lifetime.Dispose(); }
}
