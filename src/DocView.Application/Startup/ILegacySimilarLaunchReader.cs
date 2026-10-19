using System.Collections.Immutable;
using DocView.Domain;

namespace DocView.Application;

/// <summary>Исходное чтение запуска CheckSimilar, независимое от сохранения документа и выдуманных полномочий редактора.</summary>
public interface ILegacySimilarLaunchReader
{
    /// <summary>Только исходный ограниченный RPC и видимые строки; ответ не предоставляет права сохранения и объединения.</summary>
    Task<ImmutableArray<SimilarDocument>> ReadAsync(CheckSimilarLaunch request,SimilarDocumentMode mode,bool russian,CancellationToken token);
}
