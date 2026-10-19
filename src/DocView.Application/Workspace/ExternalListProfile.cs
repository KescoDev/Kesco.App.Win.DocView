namespace DocView.Application;

/// <summary>Local external-grid preference; property keys never become SQL identifiers or filesystem paths.</summary>
public sealed record ExternalListColumn(string Key, int Position, double Width, bool Visible);
/// <summary>Independent source profile preserving scanner, ordinary, incoming and outgoing column choices.</summary>
public sealed record ExternalListProfile(LegacyWorkspaceContext Context, IReadOnlyList<ExternalListColumn> Columns)
{
    /// <summary>Validates untrusted local preferences before presentation applies them.</summary>
    public void Validate()
    {
        if (Context is not (LegacyWorkspaceContext.FaxIn or LegacyWorkspaceContext.FaxOut or LegacyWorkspaceContext.Scaner or LegacyWorkspaceContext.SystemFolder) ||
            Columns is null || Columns.Count is < 1 or > 32 || Columns.Any(column => column is null || string.IsNullOrEmpty(column.Key) || column.Key.Length > 64 ||
                column.Key.Any(character => !char.IsAsciiLetterOrDigit(character) && character != '_') || column.Position < 0 || column.Position >= Columns.Count ||
                !double.IsFinite(column.Width) || column.Width is < 35 or > 2000) || Columns.Select(column => column.Key).Distinct().Count() != Columns.Count ||
            Columns.Select(column => column.Position).Distinct().Count() != Columns.Count || !Columns.Any(column => column.Visible))
            throw new InvalidDataException("Invalid external list profile.");
    }
}
/// <summary>OS-user local settings, separate from original server settings and document authorization.</summary>
public interface IExternalListProfileStore
{
    /// <summary>Missing profile returns null; corruption/access errors are observable.</summary>
    Task<ExternalListProfile?> ReadAsync(LegacyWorkspaceContext context, CancellationToken token);
    /// <summary>Atomically replaces one source profile; never overwrites another source's settings.</summary>
    Task WriteAsync(ExternalListProfile profile, CancellationToken token);
}
