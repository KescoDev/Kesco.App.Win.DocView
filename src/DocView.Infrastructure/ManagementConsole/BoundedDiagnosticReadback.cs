using System.Text;

namespace DocView.Infrastructure;

/// <summary>Конечный ввод сохранённых журналов: ограниченные поиск файлов, объём символов и выделение памяти строк.</summary>
public static class BoundedDiagnosticReadback
{
    /// <summary>Читает существующие защищённые файлы дословно; содержимое консоли повторно не скрывает.</summary>
    public static IReadOnlyList<string> Read(string directory, CancellationToken token = default)
    {
        var lines = new List<string>();
        if (!Directory.Exists(directory)) return lines;
        try
        {
            var files = new List<string>();
            var pending = new Queue<string>(); pending.Enqueue(directory);
            int visited = 0;
            while (pending.Count > 0 && visited++ < 64 && files.Count < 256)
            {
                token.ThrowIfCancellationRequested();
                string current = pending.Dequeue();
                try
                {
                    foreach (var file in Directory.EnumerateFiles(current, "docview*.jsonl").Take(256 - files.Count)) files.Add(file);
                    foreach (var child in Directory.EnumerateDirectories(current).Take(64 - Math.Min(64, pending.Count)))
                        if ((File.GetAttributes(child) & FileAttributes.ReparsePoint) == 0) pending.Enqueue(child);
                }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
            }
            int budget = 8 * 1024 * 1024;
            foreach (var file in files.OrderDescending().Take(24))
            {
                token.ThrowIfCancellationRequested();
                try
                {
                    using var reader = new StreamReader(new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete));
                    var line = new StringBuilder(); bool oversized = false; int next;
                    while (budget-- > 0 && lines.Count < 4096 && (next = reader.Read()) >= 0)
                    {
                        if ((budget & 1023) == 0) token.ThrowIfCancellationRequested();
                        if (next == '\n')
                        { if (!oversized && line.Length > 0) lines.Add(line.ToString().TrimEnd('\r')); line.Clear(); oversized = false; }
                        else if (line.Length < 65536 && !oversized) line.Append((char)next);
                        else oversized = true;
                    }
                    if (budget > 0 && lines.Count < 4096 && !oversized && line.Length > 0) lines.Add(line.ToString().TrimEnd('\r'));
                }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
                if (budget <= 0 || lines.Count >= 4096) break;
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
        return lines;
    }
}
