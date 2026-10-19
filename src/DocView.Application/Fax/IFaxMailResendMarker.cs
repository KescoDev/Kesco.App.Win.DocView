using DocView.Domain;

namespace DocView.Application;

/// <summary>Исходная связь факса с почтой во владении и сохранении реальной подготовки, независимая от активного выбора.</summary>
public sealed record FaxMailResendCapture(Guid MailIntentId, int ActorId, int FaxId, Guid FaxVersion);

/// <summary>Отдельное завершение исходной условной записи MarkResend; не квитанция доставки почты или факса.</summary>
public enum FaxMailMarkState
{
    /// <summary>Отсутствуют обязательные исходные данные, согласованное поведение, текущие полномочия или подтверждённый результат почты.</summary>
    Unavailable,
    /// <summary>Зафиксированный текущий факс изменился до отметки.</summary>
    SourceChanged,
    /// <summary>Исходная условная запись Spam=1 подтверждена.</summary>
    Marked,
    /// <summary>Повторное чтение уже показывает исходную отметку; дополнительная запись не выполнялась.</summary>
    AlreadyMarked,
    /// <summary>Запись предпринята, но результат не установлен; нельзя повторно отправлять почту для исправления отметки.</summary>
    Unknown
}

/// <summary>Интерфейс реального завершения после почты; вызывается только для сохранённой исходной связи факса и письма.</summary>
public interface IFaxMailResendMarker
{
    /// <summary>Перепроверяет текущий факс и известное принятие EWS, затем условно применяет исходный MarkResend.</summary>
    ValueTask<FaxMailMarkState> MarkAsync(FaxMailResendCapture capture, DeliveryReceipt mailReceipt, CancellationToken token);
}
