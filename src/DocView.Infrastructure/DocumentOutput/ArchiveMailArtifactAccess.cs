using System.Collections.Immutable;
using DocView.Application;
using DocView.Domain;
using DocView.Imaging.Contracts;

namespace DocView.Infrastructure;

/// <summary>Техническая реальная подготовка Email через существующего поставщика артефактов, не выдающая транспортных прав.</summary>
public interface IArchiveMailArtifactAccess : IEditingArtifactProvider, IEditingArtifactCacheValidator
{
    /// <summary>Подготавливает точные страницы с уже подтверждённой исходной отметкой LogEmail #E; оригинал остаётся только для чтения.</summary>
    Task<IEditingArtifactLease> PrepareMarkedNativeOutputAsync(DocumentEditingSnapshot graph,
        ImmutableArray<IEditingArtifactLease> sources, NativeArchiveReleaseMark mark, CancellationToken token);
    /// <summary>Передаёт существующие готовые дескрипторы чтения; частичное получение также возвращает владельца очистки.</summary>
    ValueTask<IArchiveMailFinishedHold> AcquireMailFinishedAsync(
        ImmutableArray<(Guid Item, DocumentSaveArtifact Artifact)> bindings, CancellationToken token);
}

/// <summary>Существующие готовые потоки удерживаются до завершения передачи; отклонённое частичное удержание тоже требует освобождения.</summary>
public interface IArchiveMailFinishedHold
{
    /// <summary>Замкнутый результат получения; отправка запрещена без None и наличия всех вложений.</summary>
    DeliveryIssue Issue { get; }
    /// <summary>Точные упорядоченные дескрипторы только для чтения; вызывающая сторона не открывает пути заново и не меняет байты потоков.</summary>
    ImmutableArray<FinishedLocalDeliveryArtifact> Artifacts { get; }
    /// <summary>Ожидаемая идемпотентная очистка; неосвобождённые удержания остаются во владении для явной повторной попытки закрытия.</summary>
    ValueTask ReleaseAsync(CancellationToken token);
}

public sealed partial class ProcessEditingArtifactProvider : IArchiveMailArtifactAccess
{
    /// <inheritdoc />
    public async ValueTask<IArchiveMailFinishedHold> AcquireMailFinishedAsync(
        ImmutableArray<(Guid Item, DocumentSaveArtifact Artifact)> bindings, CancellationToken token) =>
        await FinishedLocalDeliveryArtifacts.AcquireAsync(this, bindings, token).ConfigureAwait(false);
}
