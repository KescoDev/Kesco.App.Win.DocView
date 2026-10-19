using System.Collections.Immutable;
using DocView.Domain;

namespace DocView.Application;

/// <summary>Полный каталог групп по исходным правилам в одной последовательной позиции очереди владельца.</summary>
public sealed partial class DocumentEditingSession
{
    /// <summary>Объединяет действующие загруженные отметки и чтение метаданных незагруженных артефактов, включая восстанавливаемые удалённые страницы.</summary>
    /// <remarks>Legacy ImageModel.GetTiffAnnotationOiGroups visits pagesAll, including excluded pages. Current
    /// local additions/removals replace source marks only on hydrated pages. One finite accepted request owns all
    /// scans; no history, dirty/revision changes or pixels. Access is rechecked after reads before returning labels.</remarks>
    private async Task<ImmutableHashSet<string>> ReadAnnotationGroupsAsync(CancellationToken token)
    {
        var current = Capture().Graph; var groups = ImmutableHashSet.CreateBuilder<string>(StringComparer.Ordinal); long characters = 0;
        void Add(string? group)
        {
            if (string.IsNullOrEmpty(group)) return;
            if (group.Length > DocumentEditingState.MaximumAnnotationLabelCharacters || group.Contains('\0'))
                throw new DocumentContentException("Список групп заметок содержит неподдерживаемые данные.");
            if (!groups.Add(group)) return;
            characters += group.Length;
            if (groups.Count > DocumentEditingState.MaximumAnnotationsPerPage || characters > 8 * 1024 * 1024)
                throw new DocumentContentException("Список групп заметок превышает допустимый размер.");
        }
        foreach (var page in current.Pages)
        {
            token.ThrowIfCancellationRequested();
            if (current.Annotations?.GetValueOrDefault(page.Id) is { } hydrated)
                foreach (var mark in hydrated.Marks) if (!mark.IsRemoved) Add(mark.Group);
        }
        var hydratedIds = current.Annotations?.Keys.ToImmutableHashSet() ?? ImmutableHashSet<Guid>.Empty;
        foreach (var batch in current.Pages.GroupBy(page => page.ArtifactId))
        {
            token.ThrowIfCancellationRequested();
            if (annotations is not IEditingArtifactAnnotationGroupReader reader || !artifacts.TryGetValue(batch.Key, out var artifact))
                throw new DocumentContentException("Полный список групп заметок недоступен у текущего адаптера.");
            var labels = await reader.ReadAnnotationGroupsAsync(artifact, batch.ToImmutableArray(), hydratedIds, token).ConfigureAwait(false);
            foreach (string label in labels) { token.ThrowIfCancellationRequested(); Add(label); }
        }
        await ConfirmAnnotationAccessAsync(token).ConfigureAwait(false); token.ThrowIfCancellationRequested();
        return groups.ToImmutable();
    }
}
