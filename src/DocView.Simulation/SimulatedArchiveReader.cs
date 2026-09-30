using DocView.Application;
using DocView.Domain;

namespace DocView.Simulation;

/// <summary>Explicit development/test archive; never reads production data or claims to reproduce database authorization.</summary>
/// <remarks>Deterministic synthetic rows exercise paging, empty folders, metadata and cancellation using the real browsing port.</remarks>
public sealed class SimulatedArchiveReader : IArchiveReader
{
    private static readonly DateTime Epoch = new(2026, 9, 30, 12, 0, 0);
    private static readonly WorkFolderKey Root = new(1);
    private static readonly WorkFolderKey Contracts = new(1, 10);
    private static readonly WorkFolderKey Empty = new(1, 11);
    private static readonly IReadOnlyList<WorkDocument> Documents = Enumerable.Range(1, 125).Select(i =>
        new WorkDocument(i, 1000 + i, "Договор", $"Тестовый договор {i:000}", $"Т-{i:000}", Epoch.Date.AddDays(-i),
            "Синтетический документ для проверки интерфейса.", Epoch.AddMinutes(-i), i % 3 != 1, null, i % 5 == 0 ? "Б" : "")).ToArray();

    /// <inheritdoc />
    public async Task<ArchiveWorkspace> GetWorkspaceAsync(CancellationToken cancellationToken)
    {
        await Task.Delay(80, cancellationToken).ConfigureAwait(false);
        return new([new(1, "Тестовый архив")], [new(Contracts, null, "Договоры", 1), new(Empty, null, "Пустая папка", 2)]);
    }

    /// <inheritdoc />
    public async Task<DocumentPage> GetDocumentsAsync(WorkFolderKey folder, PageRequest page, CancellationToken cancellationToken)
    {
        await Task.Delay(120, cancellationToken).ConfigureAwait(false);
        var visible = folder == Root || folder == Contracts ? Documents : [];
        return new(visible.Skip(page.Offset).Take(page.Size).ToArray(), visible.Count > page.Offset + page.Size);
    }

    /// <inheritdoc />
    public async Task<DocumentDetails?> GetDocumentAsync(WorkFolderKey folder, int documentId, CancellationToken cancellationToken)
    {
        await Task.Delay(80, cancellationToken).ConfigureAwait(false);
        var row = (folder == Root || folder == Contracts ? Documents : []).FirstOrDefault(x => x.DocumentId == documentId);
        return row is null ? null : new(row.DocumentId, row.Title, row.TypeName, row.Number, row.DocumentDate,
            row.Description, 0, row.MainImageId, Epoch.AddDays(-1), Epoch);
    }
}
