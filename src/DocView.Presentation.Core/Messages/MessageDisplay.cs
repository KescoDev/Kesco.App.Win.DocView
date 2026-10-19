using DocView.Domain;
using System.ComponentModel;

namespace DocView.Presentation.Core;

/// <summary>Независимое от среды смысловое цветовое состояние пассивного сообщения; не даёт прав и не меняет отметку прочтения.</summary>
public enum MessageDisplayTone
{
    /// <summary>Сведения о выбранном изображении, сотруднике или времени отсутствуют либо не относятся к текущему контексту сообщения.</summary>
    Unavailable,
    /// <summary>Сообщение не новее фактически выбранного изображения.</summary>
    Older,
    /// <summary>Новое непрочитанное сообщение от текущего сотрудника.</summary>
    OwnUnread,
    /// <summary>Новое непрочитанное сообщение от другого установленного сотрудника.</summary>
    OtherUnread,
    /// <summary>Новое прочитанное сообщение от текущего сотрудника.</summary>
    OwnRead,
    /// <summary>Новое прочитанное сообщение от другого установленного сотрудника.</summary>
    OtherRead
}

/// <summary>Точный выбор цвета InfoStyle исходной системы по уже загруженным данным, независимый от кистей WPF и выполнения базы данных.</summary>
public static class MessageDisplay
{
    /// <summary>Сравнивает местное время сообщения с сохранённым UTC на существующей целочасовой основе отображения поставщика.</summary>
    /// <remarks>SqlMessageReader already applies this offset; no new SQL or timestamp rewrite occurs here.
    /// Missing/sentinel actor/image/sender/clock facts are neutral per DIV-139, never inferred from a folder or document date.</remarks>
    public static MessageDisplayTone Tone(DocumentMessage message, int? actorId, DateTime? savedUtc, int? offsetHours)
    {
        if (actorId is not > 0 || message.SenderId <= 0 || savedUtc is not { } saved || saved == default ||
            offsetHours is not { } offset || offset is < -14 or > 14) return MessageDisplayTone.Unavailable;
        DateTime displayImage;
        try { displayImage = saved.AddHours(offset); }
        catch (ArgumentOutOfRangeException) { return MessageDisplayTone.Unavailable; }
        if (message.SentAt <= displayImage) return MessageDisplayTone.Older;
        return (message.SenderId == actorId, message.IsRead) switch
        {
            (true, false) => MessageDisplayTone.OwnUnread,
            (false, false) => MessageDisplayTone.OtherUnread,
            (true, true) => MessageDisplayTone.OwnRead,
            _ => MessageDisplayTone.OtherRead
        };
    }
}

/// <summary>Постоянная строка представления с заимствованным неизменяемым сообщением; смена одного цветового состояния сохраняет выбор и прокрутку.</summary>
/// <remarks>Owned by the message ViewModel on its presentation context; no body strings are copied and no personal value is logged.</remarks>
public sealed class DocumentMessageDisplayRow : INotifyPropertyChanged
{
    /// <summary>Создаёт строку представления по существующему ограниченному чтению без внешних ресурсов.</summary>
    public DocumentMessageDisplayRow(DocumentMessage message, MessageDisplayTone tone)
    {
        ArgumentNullException.ThrowIfNull(message); Message = message; Tone = tone;
    }
    /// <summary>Заимствованное неизменяемое фактическое сообщение; данные отображения, не разрешение доступа.</summary>
    public DocumentMessage Message { get; }
    /// <summary>Независимое от среды текущее цветовое решение, пересчитываемое только по соответствующим сведениям о сотруднике, изображении и времени.</summary>
    public MessageDisplayTone Tone { get; private set; }
    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;
    /// <summary>Владелец меняет цвет без замены строки и потери выбранного сообщения.</summary>
    internal void SetTone(MessageDisplayTone tone)
    {
        if (Tone == tone) return;
        Tone = tone; PropertyChanged?.Invoke(this, new(nameof(Tone)));
    }
    /// <summary>Точный существующий идентификатор сообщения только для выбора и специальных возможностей.</summary>
    public int Id => Message.Id;
    /// <summary>Заимствованный исходный текст только для вывода в интерфейсе.</summary>
    public string Body => Message.Body;
    /// <summary>Существующее время отображения поставщика без повторного преобразования часового пояса.</summary>
    public DateTime SentAt => Message.SentAt;
    /// <summary>Заимствованная подпись отправителя только для вывода в интерфейсе.</summary>
    public string Sender => Message.Sender;
    /// <summary>Заимствованная подпись получателя только для вывода в интерфейсе.</summary>
    public string Recipients => Message.Recipients;
    /// <summary>Фактическая наблюдаемая отметка прочтения; оформление её не меняет.</summary>
    public bool IsRead => Message.IsRead;
    /// <summary>Предотвращает раскрытие заимствованного сообщения при случайной подстановке в диагностику.</summary>
    public override string ToString() => nameof(DocumentMessageDisplayRow);
}
