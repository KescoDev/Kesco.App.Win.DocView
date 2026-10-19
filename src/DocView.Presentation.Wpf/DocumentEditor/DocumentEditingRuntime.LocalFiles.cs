using System.IO;
using System.Windows;
using DocView.Application;
using DocView.Infrastructure;
using DocView.Presentation.Core;
using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Wpf;

internal sealed partial class DocumentEditingRuntime
{
    /// <summary>Подготавливает фактически выбранный файл с существующей изоляцией рабочего процесса; возвращённым локальным представлением владеет вызывающая сторона.</summary>
    internal async Task<DocumentEditorViewModel> OpenLocalFileAsync(string path, Window owner, CancellationToken token)
    {
        VerifyDesktop(); token.ThrowIfCancellationRequested();
        if (disposed || reviewingShutdown) throw new DocumentContentException("Редактор закрывается.");
        var captured = await Task.Run(() => ReadLocalFacts(path), token);
        IEditingArtifactLease? lease = null; LocalDocumentEditingOwner? local = null;
        try
        {
            using var registration = artifacts.RegisterImport(path);
            lease = await artifacts.OpenImportAsync(registration.Selection, token);
            if (lease.Bytes != captured.Bytes) throw new DocumentContentException("Исходный файл изменился при открытии.");
            local = await LocalDocumentEditingOwner.OpenAsync(Guid.NewGuid(), lease, ct => Task.Run(() =>
            {
                try { return ReadLocalFacts(path) == captured ? DocumentEditingAvailability.Available : DocumentEditingAvailability.Conflict; }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException)
                {
                    logging.CreateLogger<DocumentEditingRuntime>().LogWarning(error,
                        "External file revalidation failed {SourcePath} {ExceptionType} {HResult}", path, error.GetType().Name, error.HResult);
                    return DocumentEditingAvailability.Denied;
                }
            }, ct), artifacts, artifacts, artifacts, authors, logging.CreateLogger<DocumentEditingSession>(), token);
            lease = null;
            var view = new LocalEditorViewLifetime(local, new EditingDraftInteraction(owner.Dispatcher, _ => owner));
            var model = new DocumentEditorViewModel(view, logging.CreateLogger<DocumentEditorViewModel>());
            local = null; return model;
        }
        finally
        {
            if (local is not null) await local.DisposeAsync();
            if (lease is not null) await lease.DisposeAsync();
        }
    }
    private static LocalFacts ReadLocalFacts(string path)
    {
        using var file = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        return new(file.Length, File.GetCreationTimeUtc(file.SafeFileHandle), File.GetLastWriteTimeUtc(file.SafeFileHandle));
    }
    private sealed record LocalFacts(long Bytes, DateTime Created, DateTime Written);
}
