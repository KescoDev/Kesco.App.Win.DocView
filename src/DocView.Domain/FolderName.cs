namespace DocView.Domain;

/// <summary>Work-folder naming rules shared by folder editors and Application create/rename use cases.</summary>
/// <remarks>
/// Preserves EnterStringDialog/Replacer normalization and WorkNode's 50-character rename limit.
/// Duplicate sibling names are permitted by legacy. Database character-set conversion belongs to the provider.
/// </remarks>
public static class FolderName
{
    /// <summary>Removes controls and outer whitespace, then applies the legacy rename truncation.</summary>
    /// <exception cref="ArgumentException">The normalized name is empty.</exception>
    public static string ForRename(string input)
    {
        string name = Normalize(input);
        return name.Length > 50 ? name[..50] : name;
    }

    /// <summary>Validates a new folder without truncating its name; legacy creation submits the full name to varchar(50).</summary>
    /// <remarks>Unlike rename, creation has no legacy truncation step. Reject oversize input before SQL rather than silently changing it.</remarks>
    /// <exception cref="ArgumentException">The normalized name is empty or exceeds the legacy column length.</exception>
    public static string ForCreation(string input)
    {
        string name = Normalize(input);
        if (name.Length > 50) throw new ArgumentException("Название новой папки не должно превышать 50 символов.");
        return name;
    }

    private static string Normalize(string input)
    {
        ArgumentNullException.ThrowIfNull(input);
        string name = new(input.Trim().Where(c => !char.IsControl(c)).ToArray());
        name = name.Trim();
        if (name.Length == 0) throw new ArgumentException("Введите название папки.");
        return name;
    }
}
