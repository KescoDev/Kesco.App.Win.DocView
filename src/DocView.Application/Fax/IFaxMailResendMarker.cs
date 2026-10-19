using DocView.Domain;

namespace DocView.Application;

/// <summary>Original fax-to-mail binding owned and persisted by native preparation, independent of active selection.</summary>
public sealed record FaxMailResendCapture(Guid MailIntentId, int ActorId, int FaxId, Guid FaxVersion);

/// <summary>Separate completion of the original conditional MarkResend write; never a mail/fax delivery receipt.</summary>
public enum FaxMailMarkState
{
    /// <summary>The required capture, DIV, current authority or confirmed mail outcome is absent.</summary>
    Unavailable,
    /// <summary>The captured current fax changed before marking.</summary>
    SourceChanged,
    /// <summary>The original conditional Spam=1 write was acknowledged.</summary>
    Marked,
    /// <summary>Readback already shows the original mark; no additional write was issued.</summary>
    AlreadyMarked,
    /// <summary>The write was attempted but its outcome could not be established; never resend mail to repair it.</summary>
    Unknown
}

/// <summary>Native post-mail completion port; composition calls only for a persisted original fax/mail binding.</summary>
public interface IFaxMailResendMarker
{
    /// <summary>Rechecks the current fax and known EWS acceptance, then conditionally applies original MarkResend.</summary>
    ValueTask<FaxMailMarkState> MarkAsync(FaxMailResendCapture capture, DeliveryReceipt mailReceipt, CancellationToken token);
}
