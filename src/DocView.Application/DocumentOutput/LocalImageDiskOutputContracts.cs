using System.Collections.Immutable;
using DocView.Domain;

namespace DocView.Application;

/// <summary>Проверка и фактическая публикация — отдельные результаты; отсутствие квитанции не подтверждает откат.</summary>
/// <remarks>CleanupRequired retains the existing owner even when some files were published. UI must show
/// individual batch outcomes and must not turn a partial/unknown result into a new automatic submission.</remarks>
public sealed record LocalImageDiskOutputResult(OutputPlanResult Review, DiskOutputBatchResult? Batch,
    DiskOutputIssue Issue, bool CleanupRequired);

/// <summary>Явные последующие наблюдения, отдельные от неизменной исходной квитанции набора.</summary>
public sealed record LocalImageDiskOutputRecovery(bool CleanupCompleted, ImmutableArray<DiskOutputItemResult> Observations);

/// <summary>Вывод локальной папки изображений под управлением окна, независимый от архивных идентификаторов, SQL-аудита и других способов передачи.</summary>
/// <remarks>Only explicit image-folder picker registrations enter this route. Implementations retain inspected
/// immutable sources, prepare with the existing codec owner and keep quarantined cleanup until explicit recovery.
/// Caller owns each awaited operation and must successfully dispose this owner before its artifact provider.</remarks>
public interface ILocalImageDiskOutput : IAsyncDisposable
{
    /// <summary>Принимает явный непрозрачный выбор и возвращает только метаданные; выходной файл не публикуется.</summary>
    Task<OutputSelectionItem> ImportAsync(EditingImportSelection selection, string displayName, CancellationToken token);
    /// <summary>Проверяет свежие сведения источника без создания результата, аудита и записи настроек.</summary>
    Task<OutputPlanResult> ReviewAsync(OutputSelection selection, CancellationToken token);
    /// <summary>Подготавливает точные проверенные страницы и параметры, затем публикует в уже зарегистрированное локальное назначение.</summary>
    Task<LocalImageDiskOutputResult> ExecuteAsync(OutputSelection selection, DiskOutputDestination destination, CancellationToken token);
    /// <summary>Явно сверяет неопределённые локальные последствия и повторяет только собственную очистку, но не публикацию.</summary>
    Task<LocalImageDiskOutputRecovery> RecoverCleanupAsync(CancellationToken token);
}
