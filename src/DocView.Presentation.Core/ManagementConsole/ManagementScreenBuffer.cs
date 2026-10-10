namespace DocView.Presentation.Core;

/// <summary>Bounded terminal row differences; unchanged samples produce no screen writes.</summary>
public sealed class ManagementScreenBuffer
{
    private string[] previous = [];
    /// <summary>Forgets the previous presentation after an interactive prompt changes the screen.</summary>
    public void Invalidate() => previous = [];
    /// <summary>Returns only changed padded rows, including rows cleared when a screen becomes shorter.</summary>
    public IReadOnlyList<ManagementScreenRow> Update(IReadOnlyList<string> lines, int width, int height)
    {
        if (width is < 1 or > 10000 || height is < 1 or > 1000) throw new ArgumentOutOfRangeException(nameof(width));
        var next = new string[height]; var changes = new List<ManagementScreenRow>();
        for (int row = 0; row < height; row++)
        {
            string text = row < lines.Count ? lines[row] : "";
            next[row] = (text.Length > width ? text[..width] : text).PadRight(width);
            if (row >= previous.Length || next[row] != previous[row]) changes.Add(new(row, next[row]));
        }
        previous = next; return changes;
    }
}

/// <summary>One zero-based terminal row and its bounded replacement text.</summary>
public sealed record ManagementScreenRow(int Row, string Text);
