using DocView.Application;
using DocView.Domain;

namespace DocView.Infrastructure;

/// <summary>Явные технические пределы локального адаптера; резервирование завершается отказом вместо роста неограниченной очереди и буфера.</summary>
public sealed record LocalDiskOutputLimits(int Registrations = 32, int ActiveLeases = 2, int CollisionProbes = 4096,
    long ArtifactBytes = 2L * 1024 * 1024 * 1024, long StagingBytes = 4L * 1024 * 1024 * 1024, int BufferBytes = 64 * 1024)
{
    internal void Validate()
    {
        if (Registrations is < 1 or > 32 || ActiveLeases is < 1 or > 2 || CollisionProbes is < 1 or > 4096 ||
            ArtifactBytes is < 1 or > 2L * 1024 * 1024 * 1024 || StagingBytes < ArtifactBytes ||
            StagingBytes > 4L * 1024 * 1024 * 1024 || BufferBytes is < 4096 or > 64 * 1024)
            throw new ArgumentException("Invalid local disk output budgets.");
    }
}

/// <summary>Явно включаемые средства технических проверок исправлений; не меняют двухминутный срок рабочего задания по умолчанию.</summary>
/// <remarks>Only a shorter finite deadline is accepted, on the same executor linked-token path. Observer is
/// instance-owned, receives no paths/content, and must be nonblocking without I/O. Observer exceptions are isolated
/// from worker lifetime; neither mutable global counters nor an alternative test executor are introduced.</remarks>
public sealed record LocalDiskOutputTestOptions(TimeSpan? JobTimeout = null,
    Action<LocalDiskOutputWorkerObservation>? WorkerObserver = null)
{
    internal static TimeSpan DefaultJobTimeout => TimeSpan.FromMinutes(2);
    internal TimeSpan EffectiveJobTimeout => JobTimeout ?? DefaultJobTimeout;
    internal void Validate()
    {
        if (EffectiveJobTimeout < TimeSpan.FromMilliseconds(1) || EffectiveJobTimeout > DefaultJobTimeout)
            throw new ArgumentException("Invalid local disk output test deadline.");
    }
}

/// <summary>Фактический жизненный цикл собственной задачи исполнителя для воспроизводимой проверки создания и освобождения.</summary>
public enum LocalDiskOutputWorkerState
{
    /// <summary>Task.Run вернул собственную задачу цикла, синхронно наблюдаемую владельцем создания.</summary>
    Created,
    /// <summary>Цикл вошёл в свой срок жизни канала.</summary>
    Started,
    /// <summary>Срок жизни канала цикла завершился до окончания его задачи.</summary>
    Drained
}

/// <summary>Технические идентичность и состояние рабочего процесса отдельного экземпляра без данных документа и путей файлов.</summary>
public sealed record LocalDiskOutputWorkerObservation(LocalDiskOutputWorkerState State, int WorkerId);

/// <summary>Безопасная локальная ошибка либо явно включённое внесение неисправности; не содержит путей и исходных сообщений исключений.</summary>
public sealed class DiskOutputFilesystemException : Exception
{
    /// <summary>Создаёт диагностику из замкнутого набора без исключения поставщика и чувствительного пути.</summary>
    public DiskOutputFilesystemException(DiskOutputIssue issue) : base("Local disk output operation failed.")
    {
        if (!Enum.IsDefined(issue) || issue == DiskOutputIssue.None) throw new ArgumentException("Invalid filesystem issue.");
        Issue = issue;
    }
    /// <summary>Безопасная диагностика адаптера и операции; не утверждение об успехе и аудите.</summary>
    public DiskOutputIssue Issue { get; }
    /// <summary>Необязательный замкнутый код допуска ОС без пути и исходного сообщения операционной системы.</summary>
    public int NativeErrorCode { get; init; }
}

/// <summary>Явно включаемое внесение воспроизводимых ошибок и гонок файловой системы; рабочее подключение по умолчанию не задаёт обработчик.</summary>
public enum LocalDiskOutputStep
{
    /// <summary>Исключительный собственный промежуточный файл открыт; окончательная цель ещё не записана.</summary>
    StagingCreated,
    /// <summary>Записан один ограниченный блок для воспроизводимой отмены и ошибок чтения и записи.</summary>
    CopyChunk,
    /// <summary>Окончательная проверка успешна; гонка может занять кандидата до переименования без перезаписи.</summary>
    BeforeCommit,
    /// <summary>Переименование завершено; поздняя отмена не стирает квитанцию.</summary>
    Committed,
    /// <summary>Собственные промежуточный файл и дескрипторы готовятся к освобождению; ошибки проверяют изоляцию и восстановление.</summary>
    BeforeCleanup
}

/// <summary>Закрытые технические данные обработчика только инфраструктуры и тестов; эти пути не сериализуются и не журналируются.</summary>
public sealed record LocalDiskOutputHookContext(DiskOutputPreparationRequest Preparation, string? StagingPath,
    string? CandidatePath, long BytesCopied, int Probe);

/// <summary>Счётчики измерений из замкнутого набора без путей, имён, причин и байтов документа.</summary>
public sealed record LocalDiskOutputCounters(int Registrations, int ActiveLeases, long ReservedStagingBytes,
    int AdmittedJobs, int StagingFiles, int UncertainCommits);

/// <summary>Срок явного разрешения одного несинхронизируемого локального назначения; активная публикация удерживает его.</summary>
public sealed class LocalDiskOutputRegistration : IAsyncDisposable
{
    private readonly LocalDiskOutputPublisher owner;
    internal LocalDiskOutputRegistration(LocalDiskOutputPublisher owner, DiskOutputDestination destination)
    { this.owner = owner; Destination = destination; }
    /// <summary>Непрозрачное назначение слоя приложения без технического пути каталога.</summary>
    public DiskOutputDestination Destination { get; }
    /// <summary>Запрещает новые резервирования и ожидает текущие удержания; цели и источники не удаляет.</summary>
    public ValueTask DisposeAsync() => new(owner.CloseRegistrationAsync(Destination));
}
