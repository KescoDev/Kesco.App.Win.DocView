using System.Collections.Immutable;
using DocView.Application;
using DocView.Domain;
using DocView.Imaging.Contracts;

namespace DocView.Presentation.Core;

/// <summary>Владелец отложенно загружаемых FaxIn/FaxOut с зафиксированными свойствами, намерениями пометки спама и прочтения, фильтром несохранённых и повтором позднего файла.</summary>
public sealed class FaxViewModel(FaxWorkspaceService service, FaxPageRequest initial, FaxSendWorkflow? sender = null,
    Func<FaxSummary, CancellationToken, Task<DocumentSaveResult>>? save = null,
    Func<FaxSummary, CancellationToken, Task>? composeMail = null, IIncomingPreviewRenderer? renderer = null,
    FaxRecipientService? recipients = null,
    Func<int, CancellationToken, Task<FaxRecipientSelection?>>? chooseRecipient = null) : OwnedFeatureViewModel
{
    private FaxSendRequest? sendCapture;
    private bool mutationUnknown;
    /// <summary>Видимая выделенная группа, зафиксированная независимо от последующих изменений списка и выделения.</summary>
    public ImmutableArray<FaxSummary> Selection { get; private set; } = [];
    /// <summary>Исходные данные только для чтения в пассивной панели свойств.</summary>
    public IReadOnlyList<FaxPropertyDisplay> Properties => FaxPropertyDisplay.For(Selected);
    /// <summary>Проверку сохранения может начать только одна текущая разрешённая строка; наличия настроенного поставщика недостаточно.</summary>
    public bool CanSaveSelected => !IsBusy && !mutationUnknown && save is not null && SingleSelected is { Saved: false, Rights.Read: true, Rights.Save: true };
    /// <summary>Почта открывается только для одной текущей разрешённой строки с отдельным правом отправки.</summary>
    public bool CanComposeSelected => !IsBusy && composeMail is not null && SingleSelected is { Rights.Read: true, Rights.MailResend: true };
    /// <summary>Исходные действия со свойствами входящих требуют одного зафиксированного разрешённого выделения.</summary>
    public bool CanMutateSelected => !IsBusy && !mutationUnknown && SingleSelected is { Direction: FaxDirection.Incoming, Rights.Read: true, Rights.EditIncoming: true };
    /// <summary>Смешанная группа прочитанных и непрочитанных получает один явный целевой признак; все строки должны принадлежать одной папке.</summary>
    public bool CanSetReadSelection => !IsBusy && !mutationUnknown && Selection.Length is > 0 and <= 100 &&
        Selection.All(row => row.FolderId == Request.FolderId && row.Direction == FaxDirection.Incoming && row.Rights.Read && row.Rights.EditIncoming);
    private FaxSummary? SingleSelected => Selection.Length > 1 ? null : Selected is { } row && row.FolderId == Request.FolderId && row.Direction == Request.Direction ? row : null;
    /// <summary>Результат отправки хранится независимо от обновления папки и подтверждений изменения свойств.</summary>
    public DeliveryReceipt? SendReceipt { get; private set; }
    /// <summary>Известный отказ с завершённой очисткой вновь открывает черновик; неопределённые или принятые действия никогда не набираются повторно.</summary>
    public bool CanSubmitSend => !IsBusy && CanSend && sendCapture is null && SingleSelected?.Rights.Send == true &&
        (recipients is null || DirectoryRecipient?.IsValid() == true);
    /// <summary>Выбор из справочника имеет отдельную доступность; отсутствие телефонии не отключает поиск контактов для чтения.</summary>
    public bool CanChooseRecipient => !IsBusy && sendCapture is null && recipients is not null && chooseRecipient is not null && SingleSelected?.Rights.Read == true;
    /// <summary>Явно подтверждённое назначение; отправка внешним кодом не подставляет произвольно введённый номер.</summary>
    public FaxRecipientSelection? DirectoryRecipient { get; private set; }
    /// <summary>Запрашивает только исходное факсовое действие с неизвестным исходом, даже после обновления или смены выделения.</summary>
    public bool CanReconcileSend => !IsBusy && sender is not null && sendCapture is not null && SendReceipt?.State == DeliveryState.Unknown;
    /// <summary>Зафиксированные папка и фильтр; направление никогда не выводится из подтверждения отправки.</summary>
    public FaxPageRequest Request { get; set; } = initial;
    /// <summary>Текущая ограниченная порция факсов, включая строки, физический файл которых поступает позже.</summary>
    public FaxPage? Page { get; private set; }
    /// <summary>Локальная выделенная строка; каждая команда фиксирует идентификатор и версию до ожидания.</summary>
    public FaxSummary? Selected { get; set; }
    /// <summary>Один ограниченный отложенный просмотр факса, независимый от состояния передачи SQL и внешнего полноразмерного кэша.</summary>
    public PageFrame? Preview { get; private set; }
    /// <summary>Локальный черновик описания входящего факса; после фиксации не заменяется активной строкой.</summary>
    public string Description { get; set; } = "";
    /// <summary>Зафиксированный адрес назначения факс-сервера; имитатор не набирает его.</summary>
    public string FaxNumber { get; set; } = "";
    /// <summary>Наличие фактически настроенной границы отправки само по себе не разрешает выбранный факс.</summary>
    public bool CanSend => sender is not null;
    /// <summary>Проверка и потребитель сохранения передаются композицией, не создавая вторую реализацию.</summary>
    public bool CanSave => save is not null;
    /// <summary>Наличие фабрики составления письма; вызов открывает черновик и не отправляет почту автоматически.</summary>
    public bool CanComposeMail => composeMail is not null;
    /// <summary>Устанавливает пассивное выделение и описание вместе без серверного чтения или записи.</summary>
    public void Select(FaxSummary? row)
    { if (IsBusy) return; SelectMany(row is null ? [] : [row]); }
    /// <summary>Фиксирует пассивное множественное выделение только из показанной зафиксированной папки и порции.</summary>
    public void SelectMany(IReadOnlyCollection<FaxSummary> rows)
    {
        if (IsBusy || rows.Count > 100 || rows.Any(row => row is null || row.FolderId != Request.FolderId || row.Direction != Request.Direction ||
            !row.Rights.Read || Page is not null && !Page.Items.Contains(row)) || rows.Select(row => row.Id).Distinct().Count() != rows.Count) return;
        Selection = [.. rows]; Selected = Selection.Length == 1 ? Selection[0] : null;
        Preview = null; DirectoryRecipient = null; Description = Selected?.Description ?? ""; Changed();
    }
    /// <summary>Загружает зафиксированную порцию входящих, исходящих или несохранённых факсов и сбрасывает устаревшее выделение.</summary>
    public Task RefreshAsync()
    {
        var request = Request;
        return RunAsync(token => LoadAsync(request, token));
    }
    private async Task LoadAsync(FaxPageRequest request, CancellationToken token)
    {
        Selected = null; Selection = []; Preview = null; Page = null; DirectoryRecipient = null;
        var page = await service.ListAsync(request, token); token.ThrowIfCancellationRequested();
        if (Request != request) return;
        Page = page;
        if (!mutationUnknown) { Receipt = null; Status = "Факсы: " + page.Items.Length + "."; }
    }
    /// <summary>Устанавливает зафиксированное свойство входящего факса; не повторяет запись из уведомлений UDP или обновления списка.</summary>
    public Task MutateAsync(FaxMutationKind kind, bool value = false)
    {
        if (!CanMutateSelected || Selected is not { } row) return Task.CompletedTask;
        var request = new FaxMutation(Guid.NewGuid(), Request.ActorId, row.Id, row.Version, kind, Description, value);
        var folder = Request;
        return RunAsync(async token => await ObserveMutationAsync(await service.MutateAsync(request, token), folder, token));
    }
    /// <summary>Одна зафиксированная исходная группа прочитанных или непрочитанных; после ожидания текущее выделение не используется.</summary>
    public Task SetReadSelectionAsync(bool value)
    {
        if (!CanSetReadSelection) return Task.CompletedTask;
        var folder = Request;
        var batch = new FaxReadBatch(Guid.NewGuid(), folder.ActorId, folder.FolderId, [.. Selection.Select(row => new FaxReadTarget(row.Id, row.Version))], value);
        return RunAsync(async token => await ObserveMutationAsync(await service.SetReadBatchAsync(batch, token), folder, token));
    }
    private async Task ObserveMutationAsync(DeliveryReceipt result, FaxPageRequest folder, CancellationToken token)
    {
        mutationUnknown |= result.State == DeliveryState.Unknown || result.Issue == DeliveryIssue.CleanupFailed;
        Display(result, "Изменение факса подтверждено.");
        if (result.State == DeliveryState.Accepted && Request == folder)
        {
            await LoadAsync(folder, token); Receipt = result; Status = "Изменение факса подтверждено.";
        }
    }
    /// <summary>Фиксирует одно действие факс-сервера; неизвестный исход допускает только запрос состояния, без нового вызова.</summary>
    public Task SendAsync()
    {
        if (!CanSubmitSend || sender is null || Selected is not { } row) return Task.CompletedTask;
        var recipient = DirectoryRecipient;
        sendCapture = new(Guid.NewGuid(), Request.ActorId, row.Id, row.Version, recipient?.Contact.Name ?? row.Recipient,
            recipient?.DialNumber ?? FaxNumber, Description) { DirectoryRecipient = recipient };
        var capture = sendCapture;
        return RunAsync(async token =>
        {
            var result = await sender.SubmitAsync(capture, token);
            if (result.State == DeliveryState.NotStarted && result.Issue != DeliveryIssue.CleanupFailed) sendCapture = null;
            ShowSend(result);
        });
    }
    /// <summary>Собственное окно выбора возвращает неизменяемое назначение для зафиксированного факса и оператора; отмена не влияет на отправителя.</summary>
    public Task ChooseRecipientAsync()
    {
        if (!CanChooseRecipient || chooseRecipient is null || Selected is not { } row) return Task.CompletedTask;
        var folder = Request; DirectoryRecipient = null;
        return RunAsync(async token =>
        {
            var choice = await chooseRecipient(folder.ActorId, token);
            token.ThrowIfCancellationRequested();
            if (choice is null || choice.ActorId != folder.ActorId || !choice.IsValid() || Request != folder || Selected != row) return;
            DirectoryRecipient = choice; FaxNumber = choice.DialNumber; Status = "Получатель факса подтверждён.";
        });
    }
    /// <summary>Явная сверка исходного действия факс-сервера без нового вызова.</summary>
    public Task ReconcileSendAsync() => !CanReconcileSend || sender is null || sendCapture is null ? Task.CompletedTask : RunAsync(async token =>
        ShowSend(await sender.ReconcileAsync(sendCapture.IntentId, sendCapture.ActorId, token)));
    private void ShowSend(DeliveryReceipt value)
    { SendReceipt = value; Display(value, "Факсовый сервер принял задание."); }
    /// <summary>Передаёт зафиксированный SaveFax предоставленной цепочке проверки и сценария сохранения; показывает только фактические полные идентификаторы.</summary>
    public Task SaveAsync()
    {
        if (!CanSaveSelected || save is null || Selected is not { } row) return Task.CompletedTask;
        return RunAsync(async token =>
        {
            var result = await save(row, token);
            Status = result.CanCheckpointNativeSource ? "Факс сохранён в архиве." : result.IsComplete ? "Сохранение в симуляторе подтверждено." : "Сохранение не подтверждено. Исходный факс сохранён.";
        });
    }
    /// <summary>Открывает составление письма для зафиксированного факса без прямой отправки и преждевременного MarkResend.</summary>
    public Task ComposeMailAsync()
    {
        if (!CanComposeSelected || composeMail is null || Selected is not { } row) return Task.CompletedTask;
        return RunAsync(token => composeMail(row, token));
    }
    /// <summary>Однократно пробует поздний физический файл; источник освобождается независимо без изменения состояния и связи.</summary>
    public Task LocateAsync()
    {
        if (Selected is not { } row) return Task.CompletedTask;
        return RunAsync(async token =>
        {
            await using var source = await service.OpenAsync(Request.ActorId, row.Id, row.Version, token);
            Preview = null;
            if (source is not null && renderer is not null)
            {
                var frame = await renderer.RenderAsync(source, 0, token); FeaturePreviewRules.Validate(frame); token.ThrowIfCancellationRequested(); Preview = frame;
            }
            Status = source is null ? "Файл факса ещё недоступен. Обновите позднее." : "Файл факса доступен.";
        });
    }
    /// <summary>Дожидается собственных операций и освобождает единственное показанное изображение до закрытия.</summary>
    public override async ValueTask DisposeAsync() { await base.DisposeAsync(); Preview = null; }
}
