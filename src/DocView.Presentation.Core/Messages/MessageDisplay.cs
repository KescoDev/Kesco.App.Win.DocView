using DocView.Domain;
using System.ComponentModel;

namespace DocView.Presentation.Core;

/// <summary>Portable semantic color state of one passive message; it grants no permission and changes no read mark.</summary>
public enum MessageDisplayTone
{
    /// <summary>The selected image/actor/clock facts are absent or do not belong to the current message context.</summary>
    Unavailable,
    /// <summary>The message is not newer than the actual selected image.</summary>
    Older,
    /// <summary>A newer unread message from the current employee.</summary>
    OwnUnread,
    /// <summary>A newer unread message from another identified employee.</summary>
    OtherUnread,
    /// <summary>A newer read message from the current employee.</summary>
    OwnRead,
    /// <summary>A newer read message from another identified employee.</summary>
    OtherRead
}

/// <summary>Exact source InfoStyle color decision from already-loaded facts, independent of WPF brushes and database execution.</summary>
public static class MessageDisplay
{
    /// <summary>Compares message wall time with saved UTC in the existing provider's current whole-hour display basis.</summary>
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

/// <summary>Stable view row borrowing an immutable message; changing only its portable tone preserves selection and scroll.</summary>
/// <remarks>Owned by the message ViewModel on its presentation context; no body strings are copied and no personal value is logged.</remarks>
public sealed class DocumentMessageDisplayRow : INotifyPropertyChanged
{
    /// <summary>Creates one presentation row from an existing bounded read, without external resources.</summary>
    public DocumentMessageDisplayRow(DocumentMessage message, MessageDisplayTone tone)
    {
        ArgumentNullException.ThrowIfNull(message); Message = message; Tone = tone;
    }
    /// <summary>Borrowed immutable actual message; this is display data, never an authorization grant.</summary>
    public DocumentMessage Message { get; }
    /// <summary>Portable current color decision, recomputed only from matching actor/image/clock facts.</summary>
    public MessageDisplayTone Tone { get; private set; }
    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;
    /// <summary>Owner changes a color without replacing this row and losing the selected message.</summary>
    internal void SetTone(MessageDisplayTone tone)
    {
        if (Tone == tone) return;
        Tone = tone; PropertyChanged?.Invoke(this, new(nameof(Tone)));
    }
    /// <summary>Exact existing message identity, used only for selection/accessibility.</summary>
    public int Id => Message.Id;
    /// <summary>Borrowed original body; UI output only.</summary>
    public string Body => Message.Body;
    /// <summary>Existing provider display time, without another timezone conversion.</summary>
    public DateTime SentAt => Message.SentAt;
    /// <summary>Borrowed sender caption; UI output only.</summary>
    public string Sender => Message.Sender;
    /// <summary>Borrowed recipient caption; UI output only.</summary>
    public string Recipients => Message.Recipients;
    /// <summary>Actual observed read mark; formatting never changes it.</summary>
    public bool IsRead => Message.IsRead;
    /// <summary>Prevents incidental diagnostic interpolation from exposing the borrowed message.</summary>
    public override string ToString() => nameof(DocumentMessageDisplayRow);
}
