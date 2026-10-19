using DocView.Domain;

namespace DocView.Application;

/// <summary>Владеет одним неизменным результатом текущего редактора; не даёт прав Download и не меняет контрольную точку черновика.</summary>
/// <remarks>The existing editing queue creates an independent artifact. Ownership transfers before validation,
/// so failure/cancellation retains cleanup here. Dispose only after all downstream finished borrows have drained.</remarks>
public sealed class EditingDownloadPreparation(EditingDocumentSaveSource source, DocumentSaveSelection selection) : IAsyncDisposable
{
    private readonly SemaphoreSlim gate = new(1, 1);
    private IEditingArtifactLease? artifact;
    private bool attempted, disposed;
    /// <summary>Точные черновик, версия и архивное исходное состояние, зафиксированные редактором.</summary>
    public EditingDocumentSaveSource Source { get; } = source ?? throw new ArgumentNullException(nameof(source));
    /// <summary>Зафиксированные включённые или выбранные страницы и необязательный фрагмент; изменение остатка запрещено.</summary>
    public DocumentSaveSelection Selection { get; } = selection ?? throw new ArgumentNullException(nameof(selection));

    /// <summary>Однократно подготавливает через существующий реестр; возвращённый источник заимствуется до освобождения владельца.</summary>
    public async Task<IEditingArtifactLease> PrepareAsync(DocumentEditingOwnerRegistry owners, CancellationToken token)
    {
        await gate.WaitAsync(token).ConfigureAwait(false);
        try
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            if (attempted || Selection.RetainPageRemainder) throw new InvalidOperationException("Output capture already attempted or invalid.");
            attempted = true;
            return await owners.PrepareDownloadAsync(this, token).ConfigureAwait(false);
        }
        finally { gate.Release(); }
    }

    internal void Retain(IEditingArtifactLease candidate)
    {
        if (artifact is not null) throw new InvalidOperationException("Output already transferred.");
        artifact = candidate;
    }

    /// <summary>Дожидается подготовки и повторяет сохранённую очистку результата без повторения подготовки и аудита.</summary>
    public async ValueTask DisposeAsync()
    {
        await gate.WaitAsync().ConfigureAwait(false);
        try
        {
            if (disposed) return;
            if (artifact is not null) { await artifact.DisposeAsync().ConfigureAwait(false); artifact = null; }
            disposed = true;
        }
        finally { gate.Release(); }
    }
}
