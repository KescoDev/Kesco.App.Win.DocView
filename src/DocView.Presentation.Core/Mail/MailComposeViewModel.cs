using System.Collections.Immutable;
using DocView.Application;
using DocView.Domain;

namespace DocView.Presentation.Core;

/// <summary>Собственный локальный черновик письма с исходными отправителем, получателями, темой, текстом и вложениями, явной отправкой и подтверждением.</summary>
public sealed class MailComposeViewModel : OwnedFeatureViewModel
{
    private readonly MailWorkflow workflow;
    private readonly int actorId;
    private readonly ImmutableArray<MailRecipient> contacts;
    private MailDraft? captured;
    /// <summary>Явный снимок исходного сообщения с проверкой доступа; пересылка включает исходные вложения.</summary>
    public MailResponseContext? ResponseContext { get; }
    /// <summary>Настроенные варианты отправителя; подготовка повторно проверяет фактические полномочия почтового ящика.</summary>
    public ImmutableArray<MailRecipient> Senders { get; }
    /// <summary>Выбранный отправитель; его изменение не меняет внешний основной адрес.</summary>
    public MailRecipient Sender { get; set; }
    /// <summary>Локальный ограниченный ввод адреса; зафиксированные контакты сохраняют исходную связь Person и подчинённого лица.</summary>
    public string To { get; set; }
    /// <summary>Локальный ввод темы; не является диагностическим текстом.</summary>
    public string Subject { get; set; } = "";
    /// <summary>Локальный ввод HTML-текста; подключение форматированного редактора отделено от выполнения страницы браузера.</summary>
    public string HtmlBody { get; set; } = "";
    /// <summary>Неизменяемый снимок отправки почты; выбор другого подмножества заменяет снимок до отправки.</summary>
    public OutputSelection Attachments { get; set; }
    /// <summary>Создаёт владельца составления письма для одного оператора и фактического снимка выбранных вложений.</summary>
    public MailComposeViewModel(MailWorkflow workflow, int actorId, ImmutableArray<MailRecipient> senders,
        ImmutableArray<MailRecipient> contacts, OutputSelection attachments, MailResponseContext? response = null)
    {
        if (actorId <= 0 || senders.IsDefaultOrEmpty || contacts.IsDefault) throw new ArgumentException("Compose context is required.");
        this.workflow = workflow; this.actorId = actorId; Senders = senders; this.contacts = contacts;
        Sender = senders[0]; To = string.Join("; ", contacts.Select(x => x.Address)); Attachments = attachments;
        if (response is not null)
        {
            if (!response.IsValid()) throw new ArgumentException("An authorized response context is required.");
            ResponseContext = response; Subject = (response.Forward ? "FW: " : "RE: ") + response.Selection.Subject;
            if (!response.Forward)
            {
                ImmutableArray<MailRecipient> recipients = response.ReplyTo.IsEmpty && response.Sender is not null ? [response.Sender] : response.ReplyTo;
                To = string.Join("; ", recipients.Select(x => x.Address));
            }
        }
    }
    /// <summary>Закрепляет новый снимок только после явной отправки; правка полей после неизвестного исхода не может неявно повторить отправку.</summary>
    public Task SendAsync()
    {
        if (IsBusy || captured is not null) return Task.CompletedTask;
        if (To is null || To.Length > 40000) { Status = "Проверьте адресатов."; Changed(); return Task.CompletedTask; }
        var recipients = To.Split([';', ','], StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .Select(address => contacts.FirstOrDefault(x => x.Address.Equals(address, StringComparison.OrdinalIgnoreCase)) ?? new MailRecipient(address, ""))
            .ToImmutableArray();
        if (!Senders.Contains(Sender)) { Status = "Выберите разрешённого отправителя."; Changed(); return Task.CompletedTask; }
        var draft = new MailDraft(Guid.NewGuid(), actorId, Sender, recipients, Subject, HtmlBody, Attachments,
            ResponseContext?.Selection.ItemId, ResponseContext?.Forward ?? false, ResponseContext);
        if (!draft.IsValid()) { Status = "Проверьте адресатов, тему и вложения."; Changed(); return Task.CompletedTask; }
        captured = draft;
        return RunAsync(async token => Display(await workflow.SendAsync(draft, token), "Почтовый сервер принял письмо."));
    }
    /// <summary>Запрашивает тот же зафиксированный UID; не отправляет другое письмо.</summary>
    public Task ReconcileAsync() => captured is null ? Task.CompletedTask : RunAsync(async token =>
        Display(await workflow.ReconcileAsync(captured.IntentId, actorId, token), "Почтовый сервер принял письмо."));
    /// <summary>Начинает отдельный черновик только после известного отказа без отправки; Unknown и Accepted не разрешают повторную отправку.</summary>
    public void BeginNewDraft()
    {
        if (IsBusy || Receipt?.State != DeliveryState.NotStarted || Receipt.Issue == DeliveryIssue.CleanupFailed) return;
        captured = null; Receipt = null; Status = ""; Changed();
    }

    /// <summary>Заменяет только флаги выбора; идентификаторы страниц и источника, зафиксированные права остаются неизменными.</summary>
    public void SelectAttachments(IEnumerable<Guid> itemIds)
    {
        if (IsBusy || captured is not null) return;
        var ids = itemIds.Take(101).ToHashSet();
        if (ids.Count > 100 || ids.Any(id => !Attachments.Items.Any(x => x.CapturedFacts.ItemId == id))) return;
        Attachments = Attachments with { Items = [.. Attachments.Items.Select(x => x with { IsSelected = ids.Contains(x.CapturedFacts.ItemId) })] };
        Changed();
    }
}
