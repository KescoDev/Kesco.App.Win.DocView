using DocView.Domain;

namespace DocView.Presentation.Core;

public sealed partial class MessageReadViewModel
{
    private long optionsRevision;
    /// <summary>Applies a confirmed per-operator delay, invalidating only obsolete waiting, never an accepted write.</summary>
    /// <remarks>Owner UI context; does not rearm an unchanged selection or cancel image/navigation work.
    /// A late startup settings read cannot overwrite this newer confirmed preference.</remarks>
    public void ApplyPreferences(MessageReadOptions confirmed)
    {
        ArgumentNullException.ThrowIfNull(confirmed);
        if (disposed) return;
        optionsRevision++; options = confirmed; CancelAutomatic();
    }
}
