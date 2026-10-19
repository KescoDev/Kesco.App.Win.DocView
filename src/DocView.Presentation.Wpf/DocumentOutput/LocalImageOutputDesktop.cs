using System.IO;
using System.Windows;
using DocView.Application;
using DocView.Domain;
using DocView.Infrastructure;
using DocView.Presentation.Core;
using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Wpf;

/// <summary>Техническое подключение явного выбора изображений, ограниченной подготовки средствами формата и регистраций локальных назначений.</summary>
/// <remarks>One window owns this adapter. It releases the output workflow before registrations/provider/publisher,
/// retaining the same instances after any failed close. Archive location service is borrowed but never used by this route.</remarks>
internal sealed class LocalImageOutputDesktop : ILocalImageDiskOutputInteraction
{
    private readonly Func<Window> owner;
    private readonly ProcessEditingArtifactProvider artifacts;
    private readonly LocalDiskOutputPublisher publisher;
    private LocalDiskOutputRegistration? destination;
    private string? destinationPath;
    private bool disposed;
    internal LocalImageDiskOutput Output { get; }
    internal LocalImageOutputDesktop(Func<Window> owner, IArchiveLocationProvider locations, ILoggerFactory logging)
    {
        this.owner = owner;
        publisher = new(logger: logging.CreateLogger<LocalDiskOutputPublisher>());
        artifacts = new(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DocView", "Editing", "DiskOutput"),
            Path.Combine(AppContext.BaseDirectory, "ImagingWorker", "DocView.Imaging.Worker.exe"), locations,
            logging.CreateLogger<ProcessEditingArtifactProvider>());
        Output = new(artifacts, publisher, logging.CreateLogger<DiskOutputWorkflow>());
    }
    public Task<LocalImageDiskOutputImport?> PickSourceAsync(CancellationToken token)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        var path = CancellableEditorFilePicker.Select(owner(), token, "Выбрать изображение с диска");
        return Task.FromResult(path is null ? null : new LocalImageDiskOutputImport(artifacts.RegisterImport(path), Path.GetFileName(path)));
    }
    public async Task<DiskOutputDestination?> PickDestinationAsync(string path, bool confirmedUnsyncedLocal, CancellationToken token)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        if (!confirmedUnsyncedLocal) throw new DiskOutputFilesystemException(DiskOutputIssue.UnsupportedCapability);
        if (destination is not null && string.Equals(path, destinationPath, StringComparison.Ordinal)) return destination.Destination;
        if (destination is not null) { await destination.DisposeAsync(); destination = null; destinationPath = null; }
        destination = await publisher.RegisterDestinationAsync(path, confirmedUnsyncedLocal, token);
        destinationPath = path; return destination.Destination;
    }
    public async ValueTask DisposeAsync()
    {
        if (disposed) return;
        await Output.DisposeAsync();
        if (destination is not null) { await destination.DisposeAsync(); destination = null; }
        await artifacts.DisposeAsync();
        await publisher.DisposeAsync();
        disposed = true;
    }
}
