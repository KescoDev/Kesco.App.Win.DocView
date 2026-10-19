using DocView.Application;
using DocView.Domain;
using DocView.Imaging.Contracts;

namespace DocView.Presentation.Core;

/// <summary>Владелец зафиксированных настроек печати и предпросмотра; Submitted отображается отдельно от физической печати.</summary>
public sealed class PrintViewModel(PrintWorkflow workflow, PrintRequest initial,
    Func<DeliveryReceipt, CancellationToken, Task<DocumentSaveResult>>? returnToDocument = null,
    IPrinterCatalog? printers = null) : OwnedFeatureViewModel
{
    private PrintRequest? captured;
    /// <summary>Фактическое отложенное перечисление очередей; при отсутствии собственной конфигурации принтер не выдумывается.</summary>
    public System.Collections.Immutable.ImmutableArray<string> PrinterChoices { get; private set; } = [];
    /// <summary>Истина только при предоставлении изолированного собственного каталога сборкой зависимостей.</summary>
    public bool CanListPrinters => printers is not null && CanSubmit;
    /// <summary>Явное чтение драйвера; каталог обеспечивает ограниченное владение процессом.</summary>
    public Task LoadPrintersAsync() => printers is null ? Task.CompletedTask : RunAsync(async token =>
    { PrinterChoices = await printers.ListAsync(token); Status = "Список принтеров загружен."; });
    /// <summary>Черновик допускает отправку после известного отказа с завершённой очисткой; задания с неизвестным исходом сохраняют снимок.</summary>
    public bool CanSubmit => !IsBusy && captured is null;
    /// <summary>Сверять можно только зафиксированное задание с неизвестным исходом.</summary>
    public bool CanReconcile => !IsBusy && captured is not null && Receipt?.State == DeliveryState.Unknown;
    /// <summary>Подтверждённая отправка и завершённая очистка допускают явное действие повторной печати.</summary>
    public bool CanReprint => !IsBusy && Receipt is { State: DeliveryState.Accepted } receipt && receipt.Issue != DeliveryIssue.CleanupFailed;
    private PrintRequest draft = initial;
    /// <summary>Неизменяемый черновик настроек, заменяемый представлением перед отправкой; любое изменение сбрасывает прежний предпросмотр.</summary>
    public PrintRequest Draft
    {
        get => draft;
        set { if (draft == value) return; draft = value; Preview = null; Changed(); }
    }
    /// <summary>Локальный выбор принтера; фактическая проверка доступных устройств выполняется при подготовке.</summary>
    public string Printer { get => Draft.Printer; set => Draft = Draft with { Printer = value }; }
    /// <summary>Локальный черновик числа копий, проверяемый запросом печати до любого вызова драйвера.</summary>
    public short Copies { get => Draft.Copies; set => Draft = Draft with { Copies = value }; }
    /// <summary>Локальный выбор физического масштаба, точно сохраняемый в зафиксированной отправке.</summary>
    public PrintScale Scale { get => Draft.Scale; set => Draft = Draft with { Scale = value }; }
    /// <summary>Локальный выбор ориентации, независимый от автоматических значений драйвера.</summary>
    public PrintOrientation Orientation { get => Draft.Orientation; set => Draft = Draft with { Orientation = value }; }
    /// <summary>Явная видимость аннотаций; зафиксированный отбор групп остаётся в неизменяемом запросе.</summary>
    public bool ShowAnnotations { get => Draft.ShowAnnotations; set => Draft = Draft with { ShowAnnotations = value }; }
    /// <summary>Явное левое поле в миллиметрах; проверяется при отправке.</summary>
    public double LeftMargin { get => Draft.Margins.Left; set => Draft = Draft with { Margins = Draft.Margins with { Left = value } }; }
    /// <summary>Явное верхнее поле в миллиметрах.</summary>
    public double TopMargin { get => Draft.Margins.Top; set => Draft = Draft with { Margins = Draft.Margins with { Top = value } }; }
    /// <summary>Явное правое поле в миллиметрах.</summary>
    public double RightMargin { get => Draft.Margins.Right; set => Draft = Draft with { Margins = Draft.Margins with { Right = value } }; }
    /// <summary>Явное нижнее поле в миллиметрах.</summary>
    public double BottomMargin { get => Draft.Margins.Bottom; set => Draft = Draft with { Margins = Draft.Margins with { Bottom = value } }; }
    /// <summary>Владеет ровно одним ограниченным кадром отложенного предпросмотра до замены или закрытия окна.</summary>
    public PageFrame? Preview { get; private set; }
    /// <summary>Возврат разрешает только явно настроенный проверенный переход из UDC в сохранение документа.</summary>
    public bool CanReturn => returnToDocument is not null;
    /// <summary>Фактическое подтверждение сохранения; неподтверждённые идентификаторы изображений не разрешают обновление документа.</summary>
    public DocumentSaveResult? ReturnResult { get; private set; }
    /// <summary>Использует зафиксированное принятое задание и проверенный переход обратного вызова, а не только активный документ или имя файла.</summary>
    public Task ReturnAsync()
    {
        var receipt = Receipt;
        if (returnToDocument is null || receipt?.State != DeliveryState.Accepted) return Task.CompletedTask;
        return RunAsync(async token =>
        {
            ReturnResult = await returnToDocument(receipt, token);
            Status = ReturnResult.CanCheckpointNativeSource ? "Результат сохранён в архиве." :
                ReturnResult.IsComplete && ReturnResult.Backend == DocumentSaveBackend.SimulatorArchive ? "Результат сохранён в симуляторе." : "Сохранение возврата не подтверждено.";
        });
    }
    /// <summary>Загружает только одну выбранную страницу, заменяя прежний ограниченный кадр после успешной отрисовки.</summary>
    public Task PreviewAsync(Guid pageId)
    {
        var request = Draft;
        return RunAsync(async token =>
        {
            var next = await workflow.PreviewAsync(request, pageId, token);
            token.ThrowIfCancellationRequested();
            if (Draft != request) return;
            Preview = next; Status = "Предпросмотр подготовлен.";
        });
    }
    /// <summary>Создаёт одно явное намерение печати; повторные нажатия не отправляют второе задание диспетчеру печати.</summary>
    public Task SubmitAsync()
    {
        if (!CanSubmit) return Task.CompletedTask;
        captured = Draft with { IntentId = Guid.NewGuid() };
        var request = captured;
        return RunAsync(async token =>
        {
            var result = await workflow.SubmitAsync(request, token);
            if (result.State == DeliveryState.NotStarted && result.Issue != DeliveryIssue.CleanupFailed) captured = null;
            Display(result, "Задание передано принтеру. Физическая печать не подтверждена.");
        });
    }
    /// <summary>Запрашивает только существующее намерение или задание после отправки с неизвестным исходом.</summary>
    public Task ReconcileAsync() => !CanReconcile || captured is null ? Task.CompletedTask : RunAsync(async token =>
        Display(await workflow.ReconcileAsync(captured.IntentId, captured.ActorId, token), "Задание передано принтеру. Физическая печать не подтверждена."));
    /// <summary>Явная отмена наблюдаемого задания диспетчера печати; подтверждение не доказывает, что ни один лист не напечатан.</summary>
    public Task CancelJobAsync()
    {
        var receipt = Receipt;
        if (receipt?.State != DeliveryState.Accepted) return Task.CompletedTask;
        return RunAsync(async token => Status = await workflow.CancelJobAsync(receipt, token)
            ? "Запрос отмены передан принтеру. Часть страниц могла быть напечатана."
            : "Отмена задания не подтверждена.");
    }
    /// <summary>Явное восстановление только ресурсов сохраняет фактическое подтверждение задания и никогда не вызывает отправку.</summary>
    public Task RetryCleanupAsync()
    {
        var receipt = Receipt;
        if (receipt?.Issue != DeliveryIssue.CleanupFailed) return Task.CompletedTask;
        return RunAsync(async token =>
        {
            if (!await workflow.RetryCleanupAsync(token)) return;
            Receipt = receipt with
            {
                Issue = receipt.State == DeliveryState.Accepted ? DeliveryIssue.None :
                receipt.State == DeliveryState.Unknown ? DeliveryIssue.Unconfirmed : DeliveryIssue.Unavailable
            };
            if (receipt.State == DeliveryState.NotStarted) captured = null;
            Status = "Ресурсы освобождены. Исход задания не изменён.";
        });
    }
    /// <summary>Явная повторная печать создаёт новое действие только после подтверждённой прежней отправки, а не после неизвестного исхода.</summary>
    public void BeginReprint()
    { if (!CanReprint) return; captured = null; Receipt = null; ReturnResult = null; Status = "Новое задание повторной печати."; Changed(); }
    /// <summary>Ожидает завершения действий и освобождает ссылку на кадр перед закрытием окна владельца.</summary>
    public override async ValueTask DisposeAsync()
    { await base.DisposeAsync(); Preview = null; }
}
