using DocView.Domain;
using DocView.Imaging.Contracts;

namespace DocView.Application;

/// <summary>Внутренняя начальная политика ограниченного кэша полных страниц для повторного открытия; настройка интерфейса не требуется.</summary>
public sealed record DocumentFullPageCacheOptions(bool Enabled = false, long MaximumBytes = 128L * 1024 * 1024, int MaximumEntries = 8);
/// <summary>Назначение отрисовки отделяет кэш полных страниц от кэша видимых миниатюр.</summary>
public enum DocumentRenderPurpose
{
    /// <summary>Запрошенный кадр страницы ограниченного размера для большого просмотра.</summary>
    Page,
    /// <summary>Видимая миниатюра; повторное использование принадлежит отдельному кэшу видимой области.</summary>
    Thumbnail
}
/// <summary>Необязательная проверка технических подтверждений; отсутствие или неизвестность требуют нового декодирования, а не имитации попадания в кэш.</summary>
public interface IImagePageCacheValidator
{
    /// <summary>Проверяет ту же физическую копию в пределах срока рабочего процесса без декодирования всей страницы.</summary>
    /// <remarks>Application already rechecks DB authority. This port alone grants no access; caller owns/awaits
    /// the task and adapter owns/drains its worker. Metadata evidence is not a content hash.</remarks>
    Task<bool> IsSourceCurrentAsync(DocumentImage image, PageFrame cached, CancellationToken token);
}

/// <summary>Ограниченный кэш полных страниц на время работы приложения с аннулированием поколений и явным отключением при запуске.</summary>
/// <remarks>Registry owns lifetime. Catalog must validate current DB authority/revision/rotation and physical
/// source evidence before borrowing a frame. One cache for all views, 128 MiB/eight entries by default; no IO,
/// prefetch, timers, user controls or native resources. Frames remain immutable by contract. Invalidation releases
/// only cache references, not the frame still displayed by a View. Disabled mode never looks up or populates.</remarks>
public sealed class DocumentFullPageCache
{
    private readonly DocumentRenditionCache pixels;
    // Protects generation comparison plus LRU mutation, including completion of a decode begun before close.
    private readonly object sync = new();
    private long generation;
    /// <summary>Неизменная внутренняя политика, зафиксированная до запуска приложения; изменение конфигурации требует перезапуска.</summary>
    public bool Enabled { get; }
    /// <summary>Текущий объём байтов в кэше без буферов, удерживаемых отображением.</summary>
    public long Bytes => pixels.Bytes;
    /// <summary>Текущее число сохранённых кадров полных страниц.</summary>
    public int Count => pixels.Count;
    /// <summary>Задаёт явное ограничение памяти; при обычной сборке зависимостей конфигурация определяет только признак включения.</summary>
    public DocumentFullPageCache(DocumentFullPageCacheOptions? options = null)
    {
        options ??= new();
        if (options.MaximumBytes is < 4 or > 256L * 1024 * 1024 || options.MaximumEntries is < 1 or > 64)
            throw new ArgumentOutOfRangeException(nameof(options));
        Enabled = options.Enabled; pixels = new(options.MaximumBytes, options.MaximumEntries);
    }
    /// <summary>Фиксируется до ожидания зависимости; выведенное из обращения поколение не может позднее заполнить кэш.</summary>
    public long Generation { get { lock (sync) return generation; } }
    /// <summary>Заимствует кадр только ещё действующего поколения; последующая проверка текущего источника обязательна.</summary>
    public bool TryGet(DocumentRenditionKey key, long expectedGeneration, out PageFrame? frame)
    {
        lock (sync)
        {
            if (!Enabled || expectedGeneration != generation) { frame = null; return false; }
            return pixels.TryGet(key, out frame);
        }
    }
    /// <summary>Сохраняет только допустимые кадры текущего поколения с подтверждённым источником; без подтверждения кадр не кэшируется.</summary>
    public void Put(DocumentRenditionKey key, PageFrame frame, long expectedGeneration)
    {
        lock (sync)
        {
            if (!Enabled || expectedGeneration != generation || frame.SourceEvidence is not { CopyId: var copy, Stamp: { IsValid: true } } || copy == Guid.Empty) return;
            pixels.Put(key, frame);
        }
    }
    /// <summary>Аннулирует устаревшее подтверждение файла для одного точного представления перед новым декодированием.</summary>
    public void Remove(DocumentRenditionKey key) { lock (sync) pixels.Remove(key); }
    /// <summary>Освобождает записи закрытого источника или документа и отклоняет вставки уже запущенных операций старого поколения.</summary>
    public void Remove(DocumentReadContext context, int documentId)
    { lock (sync) { generation++; pixels.Remove(context, documentId); } }
    /// <summary>Освобождает все ссылки кэша при завершении работы реестра.</summary>
    public void Clear() { lock (sync) { generation++; pixels.Clear(); } }
}
