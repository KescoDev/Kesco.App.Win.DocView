using System.IO;
using DocView.Application;
using DocView.DataAccess;
using DocView.Infrastructure;
using DocView.Persistence.SqlServer;
using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Wpf;

/// <summary>Отложенные подключение и срок общего редактора и защищённых операций штампов в приложении.</summary>
/// <remarks>Contains no view/business logic. Program supplies borrowed DB/read/author/logging services; main-window
/// async shutdown owns disposal after all history/visual tasks. Provider construction opens no files/workers.
/// The desktop host resolves dirty owners before shutdown; a refusal preserves resources for a later retry.</remarks>
internal sealed partial class DocumentEditingRuntime : IAsyncDisposable
{
    private readonly ILoggerFactory logging;
    private readonly IEditingAnnotationAuthorReader authors;
    private readonly DocumentSignatureService signatures;
    private readonly ProcessEditingArtifactProvider artifacts;
    private readonly IPhysicalDisplayReader physicalDisplay;
    // Serializes ownership of the one asynchronous drain; no provider work occurs while the lock is held.
    private readonly object shutdownSync = new();
    private Task? shutdown;
    private bool disposed;

    /// <summary>Единственный общий реестр редакторов; каждое редактируемое представление и операция штампа используют этот экземпляр.</summary>
    internal DocumentEditingOwnerRegistry Owners { get; }
    /// <summary>Заимствованный исходный поставщик артефактов; реальное сохранение завершается до его освобождения средой.</summary>
    internal ProcessEditingArtifactProvider Artifacts => artifacts;
    /// <summary>Общая служба чтения метаданных и выбранного оформления переносимого выбора.</summary>
    internal DocumentStampCatalogService Catalog { get; }
    /// <summary>Отложенное подключение чтения существующих слоёв БД, независимое от разрешения физического редактирования.</summary>
    internal DocumentStampOverlayService Overlays { get; }
    /// <summary>Композиция видимой страницы после повторного использования кэша только основы файла.</summary>
    internal DocumentStampPageComposer PageOverlays { get; }
    /// <summary>Изолированное декодирование только выбранного оформления и подготовка просмотра.</summary>
    internal DocumentStampPlacementService Placement { get; }
    /// <summary>Начальное размещение и восстановление истории используют общий путь резервирования и записи чистого источника.</summary>
    internal DocumentStampCommitService Stamps { get; }

    internal DocumentEditingRuntime(INonTransactionalDatabaseExecutor database, DocumentPropertyService properties,
        DocumentSignatureService signatures, IDocumentContentReader content, IArchiveLocationProvider locations,
        IEditingAnnotationAuthorReader authors, ILoggerFactory logging, DocumentFullPageCacheOptions cacheOptions, int? sourceCodePage = null)
    {
        this.logging = logging;
        this.authors = authors;
        this.signatures = signatures;
        physicalDisplay = new WindowsPhysicalDisplayReader(logging.CreateLogger<WindowsPhysicalDisplayReader>());
        artifacts = new(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DocView", "Editing"),
            Path.Combine(AppContext.BaseDirectory, "ImagingWorker", "DocView.Imaging.Worker.exe"), locations,
            logging.CreateLogger<ProcessEditingArtifactProvider>(), sourceCodePage);
        var access = new DocumentEditingAccessService(properties, content, logging.CreateLogger<DocumentEditingAccessService>());
        stampMaintenanceAccess = access;
        if (database is IOriginalStampSqlExecutor original && database is IDatabaseExecutor reads) stampMaintenance = new SqlDocumentStampMaintenanceStore(original, reads);
        var factory = new DocumentEditingSessionFactory(access, artifacts, artifacts, artifacts, authors,
            logging.CreateLogger<DocumentEditingSessionFactory>(), logging.CreateLogger<DocumentEditingSession>(), fullPageCacheOptions: cacheOptions);
        Owners = new(factory, logging.CreateLogger<DocumentEditingOwnerRegistry>());
        var artwork = new EmbeddedInternalMarkArtwork();
        Catalog = new(signatures, new SqlDocumentStampCatalogReader(database), logging.CreateLogger<DocumentStampCatalogService>());
        Overlays = new(new SqlDocumentStampOverlayReader(database), signatures, logging.CreateLogger<DocumentStampOverlayService>(), artifacts, artwork);
        PageOverlays = new(content, signatures, Overlays, logging.CreateLogger<DocumentStampPageComposer>());
        Placement = new(Catalog, signatures, artifacts, artwork, logging.CreateLogger<DocumentStampPlacementService>());
        Stamps = new(Owners, Overlays, signatures, new SqlDocumentSignatureStore(database), logging.CreateLogger<DocumentStampCommitService>(), Catalog);
    }

    /// <summary>Завершает резервирования и владельцев редактирования до остановки рабочих процессов; отказ из-за правок не освобождает поставщика артефактов.</summary>
    public ValueTask DisposeAsync()
    {
        lock (shutdownSync)
        {
            if (shutdown is { IsCompleted: true } && !disposed) shutdown = null;
            return new(shutdown ??= Task.Run(DrainAsync));
        }
    }

    private async Task DrainAsync()
    {
        await CloseStampMaintenanceAsync().ConfigureAwait(false);
        if (host is not null) await host.DisposeAsync().ConfigureAwait(false);
        await Owners.DisposeAsync().ConfigureAwait(false);
        await artifacts.DisposeAsync().ConfigureAwait(false);
        foreach (var pane in panes) pane.PropertyChanged -= PaneChanged;
        panes.Clear();
        disposed = true;
    }
}
