using System.Collections.Immutable;
using System.Diagnostics;
using DocView.Application;
using DocView.Domain;
using Microsoft.Extensions.Logging;

namespace DocView.Infrastructure;

/// <summary>Владеет полной сборкой отдельного сохранения, редактора и просмотра; реальная БД и адаптер рабочего интерфейса не принимаются.</summary>
/// <remarks>Factory opens one private namespace before exposure. Presentation borrows services and first drains
/// its own views on close. Dirty registry refusal preserves all dependencies; a later explicit decision permits
/// another close attempt. Successful shutdown drains queue/renderer/provider in order without deleting durable
/// journal, staging or canonical evidence. Full-page caches stay disabled; heavy work remains isolated.</remarks>
public sealed class StandDocumentSaveRuntime : IAsyncDisposable
{
    private readonly StandDocumentPageRenderer renderer;
    private readonly ILogger logger;
    private readonly DocumentSavePreparation preparation;
    private readonly IDocumentSaveJournal journal;
    private readonly IDocumentSaveStageVerifier staging;
    // One shared shutdown task protects cleanup ordering; a refused dirty close may be explicitly retried.
    private readonly object shutdownSync = new();
    private Task? shutdown;
    private bool disposed, dependenciesStopping;

    private StandDocumentSaveRuntime(SimulatorDocumentContext context, StandDocumentSaveBoundary boundary,
        ProcessEditingArtifactProvider artifacts, DocumentEditingOwnerRegistry owners, DocumentAcquisitionEditingOwners acquisitionOwners, DocumentEditingAccessService access,
        DocumentSaveCoordinator saves, DocumentSaveRemainders remainders, StandDocumentPageRenderer renderer, ILoggerFactory logging,
        DocumentSavePreparation preparation, IDocumentSaveJournal journal, IDocumentSaveStageVerifier staging)
    {
        Context = context; Boundary = boundary; Artifacts = artifacts; EditingOwners = owners; EditingAccess = access;
        AcquisitionEditingOwners = acquisitionOwners;
        Saves = saves; Remainders = remainders; this.renderer = renderer; logger = logging.CreateLogger<StandDocumentSaveRuntime>();
        this.preparation = preparation; this.journal = journal; this.staging = staging;
        CreationReview = new(boundary, logging.CreateLogger<DocumentCreationReviewService>());
        CreationTypes = new(boundary, logging.CreateLogger<DocumentCreationTypeService>());
        FaxCapture = new(boundary, logging.CreateLogger<DocumentFaxSaveCaptureService>());
        Content = new(boundary, boundary, renderer, logging.CreateLogger<DocumentContentCatalog>());
        ImageDeletion = new(boundary, logging.CreateLogger<DocumentImageDeletionService>(), owners);
        RemainderReplacement = new(context, remainders, access, boundary, saves, owners);
        FaxFixtures = new(context, boundary, artifacts, logging.CreateLogger<StandFaxAcquisitionFixtures>());
    }

    /// <summary>Точное происхождение закрытого каталога, обязательное для каждого чтения документа, изображения и цели стенда.</summary>
    public SimulatorDocumentContext Context { get; }
    /// <summary>Признак сохранения доступности зависимостей сохранения и восстановления для явного повтора после раннего отказа закрытия.</summary>
    public bool IsOperational { get { lock (shutdownSync) return !disposed && !dependenciesStopping; } }
    /// <summary>Текущие полномочия стенда для допуска, файлов, обязательного завершения и закрытых справочников, а не реальный поставщик.</summary>
    public StandDocumentSaveBoundary Boundary { get; }
    /// <summary>Заимствованный адаптер закрытого источника, выбора и кодеков во владении этой среды после завершения редактора и просмотра.</summary>
    public ProcessEditingArtifactProvider Artifacts { get; }
    /// <summary>Общие отдельные черновики; сборка зависимостей должна разрешить несохранённые правки до закрытия среды.</summary>
    public DocumentEditingOwnerRegistry EditingOwners { get; }
    /// <summary>Фактические черновики получения по GUID источника с общим родительским допуском закрытия без искусственных архивных ключей.</summary>
    public DocumentAcquisitionEditingOwners AcquisitionEditingOwners { get; }
    /// <summary>Текущие проверки источника, подписей и версии только через границу свойств и содержимого стенда.</summary>
    public DocumentEditingAccessService EditingAccess { get; }
    /// <summary>Однократная очередь полного сохранения и восстановления; вызывающие стороны владеют ожидаемыми задачами и отменой представления.</summary>
    public DocumentSaveCoordinator Saves { get; }
    /// <summary>Отдельно удерживаемые результаты SavePart; до завершения поставщика требуется явное решение.</summary>
    public DocumentSaveRemainders Remainders { get; }
    /// <summary>Свежая проверка, единственное второе сохранение и точное восстановление того же закрытого источника стенда; реальная замена остаётся закрытой проверкой допуска.</summary>
    public DocumentSaveRemainderReplacement RemainderReplacement { get; }
    /// <summary>Текущее удаление отдельного изображения и точное историческое восстановление без физического удаления и реального поставщика.</summary>
    public DocumentImageDeletionService ImageDeletion { get; }
    /// <summary>Текущие явные сведения создания и операции нормализации и подтверждения диалогов стенда.</summary>
    public DocumentCreationReviewService CreationReview { get; }
    /// <summary>Текущие явные исходные значения типа тестовых данных без реальных справочников и поддержки электронных форм.</summary>
    public DocumentCreationTypeService CreationTypes { get; }
    /// <summary>Чтение зарегистрированных исходных данных факса стенда; не даёт заимствования источника и полномочий сохранённого изображения.</summary>
    public DocumentFaxSaveCaptureService FaxCapture { get; }
    /// <summary>Явное предоставление искусственных источников TIF/PDF; среда владеет ограниченной очередью и её завершением.</summary>
    public StandFaxAcquisitionFixtures FaxFixtures { get; }
    /// <summary>Отложенная операция метаданных и видимых страниц по окончательному содержимому с именами операций, без кэша полных страниц.</summary>
    public DocumentContentCatalog Content { get; }

    /// <summary>Собирает и инициализирует одну явную среду стенда в пределах конечного срока запуска.</summary>
    /// <remarks>Caller owns the task; no presentation context is captured. No selected file is read and no save
    /// request is dispatched. Catalog creation is durable and is not rolled back by later startup failure.
    /// Only constructed temporary owners are drained on failure; no recursive root or evidence cleanup occurs.</remarks>
    public static async Task<StandDocumentSaveRuntime> OpenAsync(StandDocumentSaveRuntimeOptions options,
        ILoggerFactory logging, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(options); options.Validate(); ArgumentNullException.ThrowIfNull(logging);
        token.ThrowIfCancellationRequested();
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(1));
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(token, deadline.Token);
        ProcessEditingArtifactProvider? provider = null; DocumentEditingOwnerRegistry? owners = null;
        DocumentAcquisitionEditingOwners? acquisitionOwners = null;
        DocumentSaveCoordinator? saves = null; StandDocumentPageRenderer? renderer = null;
        DocumentSaveRemainders? remainders = null;
        var logger = logging.CreateLogger<StandDocumentSaveRuntime>(); var watch = Stopwatch.StartNew();
        try
        {
            var artifacts = ProcessDocumentSaveArtifactStore.CreateDeferred(
                () => provider ?? throw new InvalidOperationException("Standalone provider is not composed."),
                options.WorkerExecutable, logging.CreateLogger<ProcessDocumentSaveArtifactStore>(), options.ArtifactRoot);
            var boundary = new StandDocumentSaveBoundary(options.WorkerExecutable, artifacts, logging,
                options.ActorId, options.ArchiveId, options.StandRoot, options.Directory, options.CatalogRoot, options.Fault);
            provider = new(options.EditingWorkspaceRoot, options.WorkerExecutable, boundary,
                logging.CreateLogger<ProcessEditingArtifactProvider>(), options.SourceCodePage, boundary);
            var context = await boundary.InitializeAsync(linked.Token).ConfigureAwait(false);
            var properties = new DocumentPropertyService(boundary.Properties, logging.CreateLogger<DocumentPropertyService>());
            var access = new DocumentEditingAccessService(properties, boundary, logging.CreateLogger<DocumentEditingAccessService>());
            var factory = new DocumentEditingSessionFactory(access, provider, provider, provider, boundary,
                logging.CreateLogger<DocumentEditingSessionFactory>(), logging.CreateLogger<DocumentEditingSession>(),
                fullPageCacheOptions: new DocumentFullPageCacheOptions(Enabled: false));
            owners = new(factory, logging.CreateLogger<DocumentEditingOwnerRegistry>());
            boundary.ConfigureEditingRegistry(owners);
            var acquisitionFactory = new DocumentAcquisitionEditingSessionFactory(boundary, boundary, provider, provider, provider, boundary,
                logging.CreateLogger<DocumentAcquisitionEditingSessionFactory>(), logging.CreateLogger<DocumentEditingSession>());
            acquisitionOwners = new(owners, acquisitionFactory, logging.CreateLogger<DocumentAcquisitionEditingOwners>());
            owners.ConfigureAcquisitionOwners(acquisitionOwners);
            boundary.ConfigureAcquisitionEditingOwners(acquisitionOwners);
            var staging = new StandDocumentSaveStaging(artifacts, options.WorkerExecutable,
                logging.CreateLogger<StandDocumentSaveStaging>(), options.ArchiveId, options.StandRoot);
            var journal = new ProcessDocumentSaveJournal(options.WorkerExecutable,
                logging.CreateLogger<ProcessDocumentSaveJournal>(), options.JournalRoot);
            remainders = new DocumentSaveRemainders(journal, logging.CreateLogger<DocumentSaveRemainders>(), provider, provider, boundary);
            await remainders.RestoreAsync(linked.Token).ConfigureAwait(false);
            var preparation = new DocumentSavePreparation(provider, provider, logging.CreateLogger<DocumentSavePreparation>(), owners, remainders, boundary, acquisitionOwners);
            saves = new(boundary, preparation, staging, journal, boundary, boundary, new StandFollowUps(context),
                logging.CreateLogger<DocumentSaveCoordinator>());
            renderer = new(boundary, context, provider, logging.CreateLogger<StandDocumentPageRenderer>());
            linked.Token.ThrowIfCancellationRequested();
            var runtime = new StandDocumentSaveRuntime(context, boundary, provider, owners, acquisitionOwners, access, saves, remainders, renderer, logging,
                preparation, journal, staging);
            try { logger.LogInformation("Standalone save runtime opened in {ElapsedMs} ms", watch.ElapsedMilliseconds); } catch { }
            return runtime;
        }
        catch
        {
            if (saves is not null) await ObserveCleanupAsync(() => saves.DisposeAsync(), logger).ConfigureAwait(false);
            if (remainders is not null) await ObserveCleanupAsync(() => remainders.DisposeAsync(), logger).ConfigureAwait(false);
            if (owners is not null) await ObserveCleanupAsync(() => owners.DisposeAsync(), logger).ConfigureAwait(false);
            if (acquisitionOwners is not null) await ObserveCleanupAsync(() => acquisitionOwners.DisposeAsync(), logger).ConfigureAwait(false);
            if (renderer is not null) await ObserveCleanupAsync(() => renderer.DisposeAsync(), logger).ConfigureAwait(false);
            if (provider is not null) await ObserveCleanupAsync(() => provider.DisposeAsync(), logger).ConfigureAwait(false);
            throw;
        }
    }

    /// <summary>Завершается после закрытия представления; отказ реестра из-за правок сохраняет сохранение, поставщика и отрисовку для явного решения.</summary>
    public ValueTask DisposeAsync()
    {
        lock (shutdownSync)
        {
            if (shutdown is { IsCompleted: true } && !disposed && !dependenciesStopping) shutdown = null;
            return new(shutdown ??= Task.Run(DrainAsync));
        }
    }

    /// <summary>Закрывает чистые и разрешённые черновики до остановки очереди и технических зависимостей; устойчивые файлы не удаляются.</summary>
    private async Task DrainAsync()
    {
        var watch = Stopwatch.StartNew();
        await preparation.TransferStandSubsetsForShutdownAsync(journal, staging, CancellationToken.None).ConfigureAwait(false);
        await Remainders.TransferForShutdownAsync(CancellationToken.None).ConfigureAwait(false);
        await EditingOwners.DisposeAsync().ConfigureAwait(false);
        lock (shutdownSync) dependenciesStopping = true;
        var failures = new List<Exception>();
        try { await AcquisitionEditingOwners.DisposeAsync().ConfigureAwait(false); } catch (Exception error) { failures.Add(error); }
        try { await FaxFixtures.DisposeAsync().ConfigureAwait(false); } catch (Exception error) { failures.Add(error); }
        try { await ImageDeletion.DisposeAsync().ConfigureAwait(false); } catch (Exception error) { failures.Add(error); }
        try { await Saves.DisposeAsync().ConfigureAwait(false); } catch (Exception error) { failures.Add(error); }
        await Remainders.TransferForShutdownAsync(CancellationToken.None).ConfigureAwait(false);
        try { await Remainders.DisposeAsync().ConfigureAwait(false); } catch (Exception error) { failures.Add(error); }
        try { await renderer.DisposeAsync().ConfigureAwait(false); } catch (Exception error) { failures.Add(error); }
        try { await Artifacts.DisposeAsync().ConfigureAwait(false); } catch (Exception error) { failures.Add(error); }
        try
        {
            logger.LogInformation("Standalone save runtime closed with {Outcome} in {ElapsedMs} ms",
            failures.Count == 0 ? "Completed" : "Incomplete", watch.ElapsedMilliseconds);
        }
        catch { }
        if (failures.Count != 0) throw new DocumentContentException("Освобождение рабочих файлов стенда завершено не полностью.");
        lock (shutdownSync) disposed = true;
    }

    /// <summary>Наблюдает ошибку очистки запуска без замены исходной ошибки и раскрытия закрытых сообщений исключений.</summary>
    private static async Task ObserveCleanupAsync(Func<ValueTask> cleanup, ILogger logger)
    {
        try { await cleanup().ConfigureAwait(false); }
        catch (Exception error) { try { logger.LogWarning("Standalone startup cleanup failed with {ExceptionType}", error.GetType().Name); } catch { } }
    }

    /// <summary>Явно недоступное реальное продолжение; завершение стенда не преобразуется в реальные идентификаторы, настройки и действия.</summary>
    private sealed class StandFollowUps(SimulatorDocumentContext origin) : IDocumentSaveFollowUps
    {
        public Task<ImmutableArray<DocumentSaveIssue>> RunAsync(DocumentSaveRequest request, DocumentSaveResult completion, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            if (request.DestinationOrigin != origin || request.ActorId != origin.ActorId ||
                completion.Backend != DocumentSaveBackend.SimulatorArchive || !completion.IsComplete ||
                completion.OperationId != request.OperationId || completion.Required != request.Required)
                return Task.FromResult<ImmutableArray<DocumentSaveIssue>>([DocumentSaveIssue.InvalidReceipt]);
            return Task.FromResult<ImmutableArray<DocumentSaveIssue>>(request.PostSave is null ? [] : [DocumentSaveIssue.CapabilityUnavailable]);
        }
    }
}
