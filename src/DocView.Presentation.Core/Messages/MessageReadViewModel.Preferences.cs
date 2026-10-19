using DocView.Domain;

namespace DocView.Presentation.Core;

public sealed partial class MessageReadViewModel
{
    private long optionsRevision;
    /// <summary>Применяет подтверждённую задержку оператора, отменяя только устаревшее ожидание, а не принятую запись.</summary>
    /// <remarks>Owner UI context; does not rearm an unchanged selection or cancel image/navigation work.
    /// A late startup settings read cannot overwrite this newer confirmed preference.</remarks>
    public void ApplyPreferences(MessageReadOptions confirmed)
    {
        ArgumentNullException.ThrowIfNull(confirmed);
        if (disposed) return;
        optionsRevision++; options = confirmed; CancelAutomatic();
    }
}
