using DocView.Domain;
using DocView.Imaging.Contracts;

namespace DocView.Application;

/// <summary>Полный ключ представления: источник полномочий, версия изображения, страница, размер отображения и итоговый поворот.</summary>
public sealed record DocumentRenditionKey(DocumentReadContext Context, DocumentImageMetadata Revision, int PageIndex, int Width, int Height, int QuarterTurns,
    DocumentRenderPurpose Purpose = DocumentRenderPurpose.Page);

/// <summary>Ограниченный LRU управляемых пикселей для потребителей видимой области документа, независимый от кодеков и средств интерфейса.</summary>
/// <remarks>Put transfers ownership of the immutable-by-contract frame into this cache; TryGet borrows it.
/// Consumers must never mutate Pixels and must revalidate authority/revision/rotation before a hit.
/// Eviction releases the cache's reference, not a frame still displayed by another owner. View buffers are separate
/// from this byte budget. No hidden timer, I/O, subscription or worker is owned here.</remarks>
public sealed class DocumentRenditionCache(long maximumBytes = 16 * 1024 * 1024, int maximumEntries = 64)
{
    // Protects dictionary/list agreement and exact cached pixel accounting across overlapping viewport consumers.
    private readonly object sync = new();
    private readonly Dictionary<DocumentRenditionKey, LinkedListNode<Entry>> entries = [];
    private readonly LinkedList<Entry> order = new();
    private long bytes;
    /// <summary>Текущий объём кэша в байтах без заимствованных кадров, которые представление удерживает отдельно.</summary>
    public long Bytes { get { lock (sync) return bytes; } }
    /// <summary>Число сохранённых представлений в ограниченном кэше.</summary>
    public int Count { get { lock (sync) return entries.Count; } }
    /// <summary>Заимствует кадр и отмечает недавнее использование; вызывать только после проверки полномочий текущего источника.</summary>
    public bool TryGet(DocumentRenditionKey key, out PageFrame? frame)
    {
        lock (sync)
        {
            if (!entries.TryGetValue(key, out var node)) { frame = null; return false; }
            order.Remove(node); order.AddFirst(node); frame = node.Value.Frame; return true;
        }
    }
    /// <summary>Принимает допустимое представление ограниченного размера; кадр сверх лимита вызывающая сторона показывает без помещения в кэш.</summary>
    public void Put(DocumentRenditionKey key, PageFrame frame)
    {
        if (maximumBytes <= 0 || maximumEntries <= 0) throw new InvalidOperationException("Invalid cache capacity.");
        if (key.Purpose == DocumentRenderPurpose.Thumbnail && frame.Purpose != PageRenderPurpose.Thumbnail)
            throw new InvalidDataException("Layered frame cannot enter a base-only thumbnail cache.");
        if (frame.Width <= 0 || frame.Height <= 0 || frame.Pixels.LongLength != (long)frame.Width * frame.Height * 4
            || (long)frame.Width * frame.Height > PageProtocol.MaxPixels) throw new InvalidDataException("Invalid cached frame.");
        lock (sync)
        {
            if (entries.Remove(key, out var previous)) { order.Remove(previous); bytes -= previous.Value.Frame.Pixels.LongLength; }
            if (frame.Pixels.LongLength > maximumBytes) return;
            var node = order.AddFirst(new Entry(key, frame)); entries.Add(key, node); bytes += frame.Pixels.LongLength;
            while (bytes > maximumBytes || entries.Count > maximumEntries)
            { var last = order.Last!; order.RemoveLast(); entries.Remove(last.Value.Key); bytes -= last.Value.Frame.Pixels.LongLength; }
        }
    }
    /// <summary>Освобождает все пиксели кэша при отзыве доступа или закрытии сеанса; вызывающие стороны отдельно очищают отображаемые кадры.</summary>
    public void Clear() { lock (sync) { entries.Clear(); order.Clear(); bytes = 0; } }
    /// <summary>Вытесняет только отклонённое представление после изменения подтверждения источника.</summary>
    public void Remove(DocumentRenditionKey key)
    { lock (sync) { if (entries.Remove(key, out var node)) { order.Remove(node); bytes -= node.Value.Frame.Pixels.LongLength; } } }
    /// <summary>Освобождает записи одного закрытого источника или документа, не вытесняя пиксели других окон.</summary>
    public void Remove(DocumentReadContext context, int documentId)
    {
        lock (sync)
        {
            foreach (var key in entries.Keys.Where(key => key.Context == context && key.Revision.DocumentId == documentId).ToArray())
                if (entries.Remove(key, out var node)) { order.Remove(node); bytes -= node.Value.Frame.Pixels.LongLength; }
        }
    }
    private sealed record Entry(DocumentRenditionKey Key, PageFrame Frame);
}
