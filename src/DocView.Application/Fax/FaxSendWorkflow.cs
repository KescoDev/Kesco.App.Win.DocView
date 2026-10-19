using System.Security.Cryptography;
using System.Text.Json;
using DocView.Domain;

namespace DocView.Application;

/// <summary>Подготовленный источник сервера факсов, отдельный от почты и разрешений Print и Download.</summary>
public interface IPreparedFax : IPreparedDelivery
{
    /// <summary>Точные зафиксированные данные, удерживаемые до завершения ожидаемой серверной передачи.</summary>
    FaxSendRequest Request { get; }
}
/// <summary>Подготовка источника факса; перед рабочим включением сборка зависимостей должна предоставить подтверждённые фактические полномочия и аудит.</summary>
public interface IFaxSendPreparation
{
    /// <summary>Проверяет текущие права Send и версию, подготавливает удержание источника и исходный допуск аудита факса.</summary>
    ValueTask<IPreparedFax> PrepareAsync(FaxSendRequest request, CancellationToken token);
    /// <summary>Завершающее текущее разрешение Send факса; не подменяется правами Email, Print и Download.</summary>
    ValueTask<bool> AuthorizeAsync(FaxSendRequest request, CancellationToken token);
}
/// <summary>Изолированная граница сервера факсов; этот компонент не пробует процедуру отправителя из master.</summary>
public interface IFaxSender
{
    /// <summary>Только одна серверная отправка; потеря ответа означает Unknown и не вызывает автоматический набор.</summary>
    ValueTask<DeliveryReceipt> SubmitAsync(IPreparedFax preparation, CancellationToken token);
    /// <summary>Запрашивает точное отправленное намерение, не начинает звонок.</summary>
    ValueTask<DeliveryReceipt> ReconcileAsync(Guid id, int actorId, CancellationToken token);
    /// <summary>Ограничение отмены явно задано; false не доказывает отсутствие последствий звонка.</summary>
    ValueTask<bool> CancelAsync(string remoteId, CancellationToken token);
}
/// <summary>Одно намерение отправки факса с завершающей проверкой отдельных прав и сохранённым владением источником.</summary>
public sealed class FaxSendWorkflow(DeliveryCoordinator delivery, IFaxSendPreparation preparation, IFaxSender sender,
    FaxRecipientService? recipients = null)
{
    /// <summary>Фиксирует и отправляет одно разрешённое действие; поздние изменения интерфейса не меняют адресата.</summary>
    public Task<DeliveryReceipt> SubmitAsync(FaxSendRequest request, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!request.IsValid()) return Task.FromResult(new DeliveryReceipt(request.IntentId, DeliveryState.NotStarted, DeliveryIssue.Invalid));
        var fingerprint = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(request)));
        return delivery.SendAsync(request.IntentId, fingerprint, PrepareAsync, SubmitAsync, token);
        async ValueTask<IPreparedDelivery> PrepareAsync(CancellationToken cancellation)
        {
            if (!await RecipientAuthorizedAsync(cancellation).ConfigureAwait(false))
                throw new DeliveryRefusalException(DeliveryIssue.SourceChanged);
            return await preparation.PrepareAsync(request, cancellation).ConfigureAwait(false);
        }
        async Task<bool> RecipientAuthorizedAsync(CancellationToken cancellation) =>
            recipients is null ? request.DirectoryRecipient is null : request.DirectoryRecipient is { } contact &&
                await recipients.AuthorizeAsync(contact, cancellation).ConfigureAwait(false);
        async ValueTask<DeliveryReceipt> SubmitAsync(IPreparedDelivery owner, CancellationToken cancellation)
        {
            if (owner is not IPreparedFax fax || fax.Request != request) return new(request.IntentId, DeliveryState.NotStarted, DeliveryIssue.PreparationFailed);
            if (!await preparation.AuthorizeAsync(request, cancellation).ConfigureAwait(false)) return new(request.IntentId, DeliveryState.NotStarted, DeliveryIssue.Denied);
            if (!await RecipientAuthorizedAsync(cancellation).ConfigureAwait(false)) return new(request.IntentId, DeliveryState.NotStarted, DeliveryIssue.SourceChanged);
            cancellation.ThrowIfCancellationRequested(); return await sender.SubmitAsync(fax, cancellation).ConfigureAwait(false);
        }
    }
    /// <summary>Явный запрос статуса без автоматического повторения звонка и подготовки источника.</summary>
    public Task<DeliveryReceipt> ReconcileAsync(Guid id, int actorId, CancellationToken token) => actorId <= 0
        ? Task.FromResult(new DeliveryReceipt(id, DeliveryState.NotStarted, DeliveryIssue.Invalid))
        : delivery.ReconcileAsync(id, cancellation => sender.ReconcileAsync(id, actorId, cancellation), token);
}
