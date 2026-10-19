namespace DocView.Presentation.Core;

/// <summary>Ограниченные различия строк терминала; неизменённые образцы не вызывают записи на экран.</summary>
public sealed class ManagementScreenBuffer
{
    private string[] previous = [];
    /// <summary>Забывает прежнее представление после изменения экрана интерактивным запросом.</summary>
    public void Invalidate() => previous = [];
    /// <summary>Возвращает только изменённые строки с дополнением пробелами, включая очистку строк при уменьшении экрана.</summary>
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

/// <summary>Одна строка терминала с отсчётом от нуля и ограниченный текст замены.</summary>
public sealed record ManagementScreenRow(int Row, string Text);
