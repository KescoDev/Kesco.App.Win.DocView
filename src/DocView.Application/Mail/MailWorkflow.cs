using System.Collections.Immutable;
using System.Security.Cryptography;
using System.Text.Json;
using DocView.Domain;

namespace DocView.Application;

/// <summary>Точные исходные данные и проверенный план почты, переданные исполнителю; без разрешения Download.</summary>
public sealed record MailPreparationRequest(MailDraft Draft, OutputPlan Plan)
{
    /// <summary>Исключает имена источников и закрытое содержимое черновика из случайной диагностики.</summary>
    public override string ToString() => nameof(MailPreparationRequest);
}

/// <summary>Одно уже открытое готовое вложение и независимое удержание его исполнителем.</summary>
/// <remarks>Stream is read-only at position zero; the prepared owner closes it after transport consumption.
/// Length and ItemId must match the exact plan. Paths are not part of this consumer contract.</remarks>
public sealed record MailAttachmentRead(Guid ItemId, Stream Content, long Length, string ContentType);

/// <summary>Все подготовленные вложения и допуск прежнего аудита и отметки почты, удерживаемые до завершения отправки.</summary>
public interface IPreparedMail : IPreparedDelivery
{
    /// <summary>Точная связь запроса, включая проверенный план и входные данные получателей и аудита.</summary>
    MailPreparationRequest Preparation { get; }
    /// <summary>Готовые вложения в точном выбранном порядке; неполная отправка запрещена.</summary>
    ImmutableArray<MailAttachmentRead> Attachments { get; }
}

/// <summary>Подготовка потребителя и текущие сведения Email; реальная реализация предоставляется слоем интеграции.</summary>
public interface IMailPreparation
{
    /// <summary>Читает текущие источник, версию и независимые права Email без подстановки ранее зафиксированных прав.</summary>
    ValueTask<OutputFactsReadResult> ReadFactsAsync(MailDraft draft, CancellationToken token);
    /// <summary>Передаёт все подготовленные вложения и предпосылки исходного реального аудита и отметки почты либо ничего.</summary>
    /// <remarks>Caller owns a successful lease; producer cleans a throwing attempt. Mail business audit preserves
    /// LogEmail image/recipient writes and UID correlation; it is never replaced with Download or diagnostic logging.</remarks>
    ValueTask<IPreparedMail> PrepareAsync(MailPreparationRequest request, CancellationToken token);
}

/// <summary>Существующие правила отправки с сохранением копии EWS 2010/2013; имитатор является отдельной реализацией.</summary>
/// <remarks>One dispatch only; no automatic retry of CreateItem/SendItem after response loss. Reads all owned
/// streams during this awaited call and releases transport access before completion, even on exceptions.
/// Production must use an established mailbox/allowed send-as contract, not mutate primary addresses.</remarks>
public interface IMailTransport
{
    /// <summary>Однократно отправляет точный подготовленный запрос; Accepted означает принятие сервером, а не доставку получателю.</summary>
    ValueTask<DeliveryReceipt> SendAsync(IPreparedMail preparation, CancellationToken token);
    /// <summary>Находит точное намерение по UID и возвращает подтверждение принятого ItemId либо Unknown; не отправляет.</summary>
    ValueTask<DeliveryReceipt> ReconcileAsync(Guid intentId, int actorId, CancellationToken token);
}

/// <summary>Почтовая операция с полной подготовкой, завершающей проверкой Email и намерением единственной отправки.</summary>
public sealed class MailWorkflow(DeliveryCoordinator delivery, IMailPreparation preparation, IMailTransport transport)
{
    /// <summary>Проверяет исходные данные и передаёт одно ограниченное управляемое действие; изменения черновика интерфейса не меняют адресата.</summary>
    public Task<DeliveryReceipt> SendAsync(MailDraft draft, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(draft);
        if (!draft.IsValid()) return Task.FromResult(new DeliveryReceipt(draft.IntentId, DeliveryState.NotStarted, DeliveryIssue.Invalid));
        var fingerprint = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(draft)));
        MailPreparationRequest? expected = null;
        return delivery.SendAsync(draft.IntentId, fingerprint, PrepareAsync, SubmitAsync, token);

        async ValueTask<IPreparedDelivery> PrepareAsync(CancellationToken cancellation)
        {
            var plan = OutputPlanReview.Review(draft.Attachments, await preparation.ReadFactsAsync(draft, cancellation).ConfigureAwait(false), cancellation);
            if (plan.Plan is null) throw new DeliveryRefusalException(Map(plan.Issue));
            expected = new(draft, plan.Plan);
            return await preparation.PrepareAsync(expected, cancellation).ConfigureAwait(false);
        }

        async ValueTask<DeliveryReceipt> SubmitAsync(IPreparedDelivery owner, CancellationToken cancellation)
        {
            var lease = (IPreparedMail)owner;
            if (expected is null || lease.Preparation != expected || lease.Attachments.IsDefault || lease.Attachments.Length != expected.Plan.Items.Length)
                return new(draft.IntentId, DeliveryState.NotStarted, DeliveryIssue.PreparationFailed);
            for (int i = 0; i < lease.Attachments.Length; i++)
            {
                var item = lease.Attachments[i];
                if (item is null || item.ItemId != expected.Plan.Items[i].ReviewedFacts.ItemId || item.Length <= 0 ||
                    item.Content is null || !item.Content.CanRead || item.Content.CanWrite ||
                    item.Content.CanSeek && item.Content.Position != 0 || item.ContentType is not { Length: > 0 and <= 128 })
                    return new(draft.IntentId, DeliveryState.NotStarted, DeliveryIssue.PreparationFailed);
            }
            var review = OutputPlanReview.Review(draft.Attachments, await preparation.ReadFactsAsync(draft, cancellation).ConfigureAwait(false), cancellation);
            if (review.Plan is null) return new(draft.IntentId, DeliveryState.NotStarted, Map(review.Issue));
            cancellation.ThrowIfCancellationRequested();
            return await transport.SendAsync(lease, cancellation).ConfigureAwait(false);
        }
    }

    /// <summary>Явный поиск статуса по UID; не создаёт другое письмо, не меняет адреса и не повторяет архивный аудит.</summary>
    public Task<DeliveryReceipt> ReconcileAsync(Guid intentId, int actorId, CancellationToken token) => actorId <= 0
        ? Task.FromResult(new DeliveryReceipt(intentId, DeliveryState.NotStarted, DeliveryIssue.Invalid))
        : delivery.ReconcileAsync(intentId, cancellation => transport.ReconcileAsync(intentId, actorId, cancellation), token);

    private static DeliveryIssue Map(OutputPlanIssue issue) => issue switch
    {
        OutputPlanIssue.TransportDenied or OutputPlanIssue.MixedRights => DeliveryIssue.Denied,
        OutputPlanIssue.SourceChanged => DeliveryIssue.SourceChanged,
        OutputPlanIssue.FactsUnavailable or OutputPlanIssue.TransportUnsupported => DeliveryIssue.Unavailable,
        _ => DeliveryIssue.Invalid
    };
}
