using System.Collections.Immutable;
using DocView.Application;
using DocView.Domain;

namespace DocView.Infrastructure;

/// <summary>Явная проверка реальной возможности сохранения стенда без доказанной исходной реализации master и файлов.</summary>
/// <remarks>Used instead of trial SQL execution or silently falling back to a simulator. No dependencies, IO,
/// transaction, file mutation, background task or retry. Admission rejects before preparation/staging. Even a
/// miswired direct dispatch proves no effects because this boundary has no side-effect implementation.
/// Readable existing SQL metadata does not make the unavailable native save/probe/finalization contract usable.</remarks>
public sealed class UnavailableNativeDocumentSaveBoundary : IDocumentSaveAdmission, IDocumentSaveServer, IDocumentSaveFinalization
{
    /// <summary>Отклоняет недоступную реальную возможность структурно допустимого зафиксированного действия без обращения к источнику.</summary>
    public Task<DocumentSaveAdmission> CheckAsync(DocumentSaveRequest request, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(request); request.Validate(); token.ThrowIfCancellationRequested();
        return Task.FromResult(new DocumentSaveAdmission(DocumentSaveIssue.CapabilityUnavailable, false, false,
            ImmutableArray<DocumentPropertyIssue>.Empty, DocumentSaveBackend.NativeArchive));
    }

    /// <summary>Отклоняет прямую отправку без угаданных идентификаторов; отсутствие кода изменений доказывает отсутствие последствий.</summary>
    public Task<DocumentSaveDispatchResult> DispatchAsync(DocumentSaveRequest request, DocumentSaveStage stage, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(request); ArgumentNullException.ThrowIfNull(stage); request.Validate(); token.ThrowIfCancellationRequested();
        return Task.FromResult(new DocumentSaveDispatchResult(null, ProvenNoEffects: true));
    }

    /// <summary>Не выдумывает физическую или реальную квитанцию из идентификатора и строки архивных метаданных.</summary>
    public Task<DocumentSaveProbe?> ProbeAsync(DocumentSaveJournalEntry entry, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(entry); token.ThrowIfCancellationRequested();
        return Task.FromException<DocumentSaveProbe?>(new DocumentSaveOperationException(DocumentSaveIssue.CapabilityUnavailable));
    }

    /// <summary>Запрещает завершение, если реальное содержимое не подтверждено; прежний нарушающий контракт SQL-адаптер не используется повторно.</summary>
    public Task<DocumentSaveRequiredSteps> CompleteAsync(DocumentSaveRequest request, DocumentSaveProbe content, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(request); ArgumentNullException.ThrowIfNull(content); token.ThrowIfCancellationRequested();
        return Task.FromException<DocumentSaveRequiredSteps>(new DocumentSaveOperationException(DocumentSaveIssue.CapabilityUnavailable));
    }
}
