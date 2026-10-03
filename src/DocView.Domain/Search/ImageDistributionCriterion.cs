namespace DocView.Domain;

/// <summary>Recorded image-distribution channels; several selections mean any selected channel.</summary>
[Flags]
public enum ImageDistributionChannel
{
    /// <summary>Recorded outgoing email for an image.</summary>
    Email = 1,
    /// <summary>Recorded saving of an image to a file.</summary>
    Download = 2,
    /// <summary>Recorded image printing.</summary>
    Print = 4,
    /// <summary>Successful outgoing fax; excludes email under DIV-010.</summary>
    Fax = 8,
    /// <summary>Match any supported distribution channel.</summary>
    All = Email | Download | Print | Fax
}

/// <summary>Existence, or absence, of an authorized image with matching distribution events.</summary>
/// <remarks>All employee matches, when requested, must occur for the same image and same channel;
/// independent events may satisfy different employees. Negation applies to the whole positive predicate.
/// DIV-010 excludes email from the fax channel and uses identical filters under negation.</remarks>
public sealed class ImageDistributionCriterion : DocumentCriterion
{
    /// <summary>At least one selected channel must satisfy all subfilters.</summary>
    public ImageDistributionChannel Channels { get; }
    /// <summary>Invert the complete positive existence predicate, preserving identical subfilters.</summary>
    public bool Negated { get; }
    /// <summary>Captured actor IDs; empty means no employee restriction.</summary>
    public IReadOnlyList<int> Employees { get; }
    /// <summary>Require matching events for every listed employee within one image/channel.</summary>
    public bool EveryEmployee { get; }
    /// <summary>Inclusive event-date lower bound; absent means unbounded.</summary>
    public DateTime? From { get; }
    /// <summary>Exclusive event-date upper bound; absent means unbounded.</summary>
    public DateTime? Until { get; }
    /// <summary>Unmodified literal destination text (DIV-011); empty means no destination restriction.</summary>
    public string Destination { get; }
    /// <summary>True (new-condition default) means literal substring; false means prefix. XML loading supplies its stored mode explicitly.</summary>
    public bool ContainsText { get; }

    /// <summary>Captures a bounded immutable distribution predicate; no current-employee substitution is implied.</summary>
    public ImageDistributionCriterion(ImageDistributionChannel channels, bool negated, IReadOnlyList<int>? employees = null,
        bool everyEmployee = false, DateTime? from = null, DateTime? until = null, string destination = "", bool containsText = true)
    {
        if (channels == 0 || (channels & ~ImageDistributionChannel.All) != 0) throw new ArgumentOutOfRangeException(nameof(channels));
        ArgumentNullException.ThrowIfNull(destination);
        if (destination.Length > 4000) throw new ArgumentException("Destination criterion exceeds capacity.", nameof(destination));
        employees ??= [];
        Employees = employees.Count == 0 ? [] : new DocumentIdsCriterion(employees).Ids;
        var bounds = new DocumentDateCriterion(from, until);
        Channels = channels; Negated = negated; EveryEmployee = everyEmployee;
        From = bounds.From; Until = bounds.Until; Destination = destination; ContainsText = containsText;
    }
}
