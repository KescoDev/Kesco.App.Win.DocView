using System.Collections.Immutable;
using DocView.Domain;

namespace DocView.Application;

/// <summary>Точный выбор реального архивного изображения, зафиксированный через исходное чтение видимости и свойств.</summary>
/// <remarks>No write or release authority. Full metadata is reread before original acquisition and publication;
/// captions, numeric IDs and editing permission never replace independent Download rights.</remarks>
public sealed record ArchiveDiskOutputChoice(Guid Id, DocumentReadContext Origin, DocumentImageMetadata Image,
    int? MainImageId, DocumentPropertySnapshot Properties)
{
    /// <summary>Исключает реквизиты документа из случайной диагностики.</summary>
    public override string ToString() => nameof(ArchiveDiskOutputChoice);
}

/// <summary>Одни неизменные входные данные дискового вывода; текст каталога разрешает только технический владелец регистрации.</summary>
public sealed record ArchiveDiskOutputInput(ImmutableArray<Guid> Selected, string Directory, bool ConfirmedLocal,
    string Reason, EditingOutputFormat? Format, ImmutableArray<int> Pages)
{
    /// <summary>Независимое явное согласие на существующее UNC-назначение; не ослабляет локальные проверки возможностей NTFS.</summary>
    public bool ConfirmedNetwork { get; init; }
    /// <summary>Необязательные точные имена выбранных файлов без расширений. Пустые значения сохраняют автоматические имена. Имена проверяет существующий планировщик вывода; пути не принимаются как имена файлов.</summary>
    public ImmutableDictionary<Guid, string> Names { get; init; } = ImmutableDictionary<Guid, string>.Empty;
    /// <summary>Явный выбор при совпадении имён назначения; по умолчанию сохраняются исходные правила имени копии.</summary>
    public DiskOutputCollisionIntent Collision { get; init; } = DiskOutputCollisionIntent.CopyName;

    /// <summary>Исключает пользовательские пути и причину из случайной диагностики.</summary>
    public override string ToString() => nameof(ArchiveDiskOutputInput);
}

/// <summary>Управляемая граница выбора и вывода реального архива; один экземпляр выполняет одну отправку и исходные наблюдения аудита.</summary>
public interface IArchiveImageDiskOutput : IAsyncDisposable
{
    /// <summary>Загружает ограниченный явный перечень изображений без получения файлов, аудита и скрытого исключения запрещённых вариантов.</summary>
    Task<ImmutableArray<ArchiveDiskOutputChoice>> ReadChoicesAsync(DocumentReadContext origin, ImmutableArray<int> documentIds, CancellationToken token);
    /// <summary>Явно раскрывает прямые связи уже зафиксированных документов, сохраняя источник чтения каждой связи. Возвращает только новые варианты без выбора, аудита и получения содержимого.</summary>
    Task<ImmutableArray<ArchiveDiskOutputChoice>> ReadRelatedChoicesAsync(ImmutableArray<int> documentIds, CancellationToken token)
        => Task.FromException<ImmutableArray<ArchiveDiskOutputChoice>>(new NotSupportedException("Related selection is unavailable."));
    /// <summary>Фиксирует страницы, порядок и формат; исходный аудит и физическая отметка предшествуют независимой публикации с проверками.</summary>
    Task<DiskOutputBatchResult> ExecuteAsync(ArchiveDiskOutputInput input, CancellationToken token);
    /// <summary>Повторяет только очистку через исходную операцию, но не аудит, подготовку и публикацию.</summary>
    Task<bool> RecoverCleanupAsync(CancellationToken token);
}
