namespace DocView.Domain;

/// <summary>Work-folder naming rules shared by rename presentation and the application use case.</summary>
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
        ArgumentNullException.ThrowIfNull(input);
        string name = new(input.Trim().Where(c => !char.IsControl(c)).ToArray());
        name = name.Trim();
        if (name.Length == 0) throw new ArgumentException("Введите название папки.", nameof(input));
        return name.Length > 50 ? name[..50] : name;
    }
}
