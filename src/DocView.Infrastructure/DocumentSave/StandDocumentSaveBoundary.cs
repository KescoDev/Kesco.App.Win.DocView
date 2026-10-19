using System.Collections.Immutable;
using System.Diagnostics;
using DocView.Application;
using DocView.Domain;
using Microsoft.Extensions.Logging;

namespace DocView.Infrastructure;

/// <summary>Полномочия отдельного сохранения: закрытые идентификаторы каталога, однократная публикация файла, точные проверки и обязательные группы.</summary>
/// <remarks>Explicit simulator composition only. Never calls SQL, native finalization, Work/mail/form integrations
/// or a native dirty checkpoint. One active/sixteen waiting operations, five-minute deadline including queue wait;
/// caller owns awaited tasks. Full private CAS coordinates other owners; failures never retry or delete content.
/// Private requisites remain in the catalog, while common typed logging contains only closed outcomes/timing.</remarks>
public sealed partial class StandDocumentSaveBoundary : IDocumentSaveAdmission, IDocumentSaveServer,
    IDocumentSaveFinalization, IDocumentCreationFactsReader, IDocumentCreationTypeReader, IDocumentContentReader, IArchiveLocationProvider,
    IEditingAnnotationAuthorReader, IDocumentImageDeletionBoundary, IDocumentSaveRemainderPersistence, IDocumentFaxSaveFactsReader,
    IDocumentSaveFaxSourceReader, IDocumentSaveCompletionContinuation, IFaxAcquisitionEditingAuthorityReader
{
    private readonly StandSaveCatalogRepository repository;
    private readonly StandDocumentSaveFiles files;
    private readonly ProcessDocumentSaveArtifactStore artifacts;
    private readonly ILogger logger;
    private readonly int actorId, archiveId;
    private readonly string standRoot;
    private StandSaveDirectory directory;
    private DocumentEditingOwnerRegistry? editingRegistry;
    private DocumentAcquisitionEditingOwners? acquisitionEditingOwners;
    private readonly Func<StandSaveFaultPoint, Guid, CancellationToken, Task>? fault;
    // Serializes this owner's state transitions. Repository CAS protects the same private catalog across processes.
    private readonly SemaphoreSlim gate = new(1, 1);
    private int waiting;

    /// <summary>Адаптер чтения сведений свойств для проверок доступа редактора стенда; реальные записи свойств не подменяются.</summary>
    public IDocumentPropertyStore Properties => new StandDocumentSavePropertyReader(this);
    /// <summary>Явное отдельное происхождение; не подразумевает реальную серверную операцию и разрешение очистки.</summary>
    public DocumentSaveBackend Backend => DocumentSaveBackend.SimulatorArchive;
    /// <summary>Собственное удаление отдельных метаданных с неизменным историческим подтверждением; окончательные файлы сохраняются.</summary>
    public bool CanDeleteImages => true;

    /// <summary>Фиксирует доверенную конфигурацию имитатора; создание не выполняет файловый ввод-вывод и SQL.</summary>
    public StandDocumentSaveBoundary(string workerExecutable, ProcessDocumentSaveArtifactStore artifacts,
        ILoggerFactory logging, int actorId, int archiveId, string standRoot, StandSaveDirectory directory,
        string? catalogRoot = null, Func<StandSaveFaultPoint, Guid, CancellationToken, Task>? fault = null)
    {
        if (actorId <= 0 || archiveId <= 0) throw new ArgumentOutOfRangeException(nameof(actorId));
        ArgumentNullException.ThrowIfNull(logging); ArgumentNullException.ThrowIfNull(directory); directory.Validate();
        this.actorId = actorId; this.archiveId = archiveId;
        this.standRoot = Imaging.Contracts.PrivateArchiveStageProtocol.ValidateStandRoot(standRoot);
        this.directory = directory; this.fault = fault;
        this.artifacts = artifacts ?? throw new ArgumentNullException(nameof(artifacts));
        logger = logging.CreateLogger<StandDocumentSaveBoundary>();
        repository = new(new ProcessStandSaveCatalog(workerExecutable, logger, catalogRoot), actorId, archiveId, this.standRoot);
        files = new(artifacts, workerExecutable, logging.CreateLogger<StandDocumentSaveFiles>(), archiveId, this.standRoot);
    }

    /// <summary>Заменяет явные тестовые сведения без ввода-вывода; последующие вызовы перепроверяют весь неизменный снимок.</summary>
    public void ConfigureDirectory(StandSaveDirectory value)
    { ArgumentNullException.ThrowIfNull(value); value.Validate(); Volatile.Write(ref directory, value); }

    /// <summary>Однократно связывает фактический общий реестр редакторов корня до включения замены существующей формы.</summary>
    /// <remarks>No IO or ownership transfer. Root owns/drains the registry; this boundary only borrows it
    /// to reserve absence of affected editors across one dispatch. A different replacement registry is refused.</remarks>
    public void ConfigureEditingRegistry(DocumentEditingOwnerRegistry value)
    {
        ArgumentNullException.ThrowIfNull(value);
        var prior = Interlocked.CompareExchange(ref editingRegistry, value, null);
        if (prior is not null && !ReferenceEquals(prior, value)) throw new InvalidOperationException("The editing registry is already bound.");
    }

    /// <summary>Однократно связывает фактических владельцев получения корня; локальная занятость служит подсказкой отказа без ожидания очередей на этой границе.</summary>
    public void ConfigureAcquisitionEditingOwners(DocumentAcquisitionEditingOwners value)
    {
        ArgumentNullException.ThrowIfNull(value);
        var parent = Volatile.Read(ref editingRegistry);
        if (parent is null || !value.BelongsTo(parent)) throw new InvalidOperationException("Acquisition owners belong to another root.");
        var prior = Interlocked.CompareExchange(ref acquisitionEditingOwners, value, null);
        if (prior is not null && !ReferenceEquals(prior, value)) throw new InvalidOperationException("Acquisition owners are already bound.");
    }

    /// <summary>Явно создаёт или открывает закрытое пустое пространство; неверные и чужие каталоги не сбрасываются.</summary>
    public Task<SimulatorDocumentContext> InitializeAsync(CancellationToken token) => OwnedAsync("Initialize", Guid.Empty, async ct =>
    {
        var current = await repository.ReadAsync(ct).ConfigureAwait(false);
        if (current is null)
        {
            var empty = new StandSaveCatalog(Guid.NewGuid(), actorId, archiveId, standRoot, 1, 1, 1, 1, 1, [], [], [], [], []);
            current = await repository.WriteObservedAsync(null, empty, ct).ConfigureAwait(false);
        }
        return new SimulatorDocumentContext(current.State.CatalogId, actorId);
    }, token);

    /// <inheritdoc />
    public Task<DocumentSaveAdmission> CheckAsync(DocumentSaveRequest request, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(request); request.Validate();
        return OwnedAsync("Admission", request.OperationId, async ct =>
        {
            var current = await CurrentAsync(ct).ConfigureAwait(false);
            try { return Review(current.State, request, existingOperation: false); }
            catch (DocumentSaveOperationException error) { return Admission(error.Issue, []); }
        }, token);
    }

    /// <inheritdoc />
    public Task<DocumentCreationFacts?> ReadAsync(int actorId, DocumentPropertyDraft input, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(input);
        token.ThrowIfCancellationRequested(); var facts = Volatile.Read(ref directory);
        var type = facts.Types.SingleOrDefault(x => x.TypeId == input.Values.TypeId);
        return Task.FromResult<DocumentCreationFacts?>(actorId != this.actorId || !facts.ActorEnabled || type is null ? null :
            new(type.TypeId, type.HasCustomName, !input.EditablePersonIds.IsDefault && input.EditablePersonIds.Any(facts.VisiblePersonIds.Contains),
                type.CountryConfirmationRequired));
    }

    /// <summary>Читает текущие явные исходные значения типа тестовых данных без SQL, ввода-вывода каталога и предоставления электронных форм.</summary>
    public Task<DocumentCreationTypeOptions?> ReadAsync(int actorId, int typeId, CancellationToken token)
    {
        token.ThrowIfCancellationRequested(); var facts = Volatile.Read(ref directory);
        var type = facts.Types.SingleOrDefault(x => x.TypeId == typeId);
        return Task.FromResult<DocumentCreationTypeOptions?>(actorId != this.actorId || !facts.ActorEnabled || type is null
            ? null : new(type.TypeId, type.HasCustomName, type.DefaultProtection, false));
    }

    /// <summary>Читает только текущее явное тестовое авторство; поиск реального сотрудника и выбранная интерфейсом личность недоступны.</summary>
    public Task<EditingAnnotationAuthor?> ReadCurrentAnnotationAuthorAsync(CancellationToken token)
    {
        token.ThrowIfCancellationRequested(); var facts = Volatile.Read(ref directory);
        return Task.FromResult<EditingAnnotationAuthor?>(facts.ActorEnabled && facts.AnnotationAuthorName is { } label ? new(actorId, label) : null);
    }

    /// <summary>Проверяет текущие тестовые права, полные исходные состояния и чистую проверку без выделения идентификаторов и обращения к файлам.</summary>
    private DocumentSaveAdmission Review(StandSaveCatalog state, DocumentSaveRequest request, bool existingOperation)
    {
        var facts = Volatile.Read(ref directory);
        if (!facts.ActorEnabled || request.ActorId != actorId || request.Intent.ArchiveId != archiveId)
            throw new DocumentSaveOperationException(DocumentSaveIssue.Denied);
        if (!existingOperation && state.Operations.Any(x => x.OperationId == request.OperationId))
            throw new DocumentSaveOperationException(DocumentSaveIssue.ReconciliationRequired);
        if (request.DestinationOrigin is not null) RequireOrigin(state, request.DestinationOrigin);
        if (request.Fax is not null)
        {
            if (request.Source.CapturedAcquisition() is not { } acquisition)
                return Admission(DocumentSaveIssue.CapabilityUnavailable, []);
            _ = RequireFaxSource(state, acquisition);
            if (request.Source is AcquiredFaxDocumentSaveSource && Volatile.Read(ref acquisitionEditingOwners)?.IsSourceOccupied(acquisition.SourceId) == true)
                return Admission(DocumentSaveIssue.Busy, []);
            if (state.Faxes.Any(value => value.FaxId == request.Fax.FaxId) ||
                state.Operations.Any(value => value.Fax?.FaxId == request.Fax.FaxId && value.OperationId != request.OperationId &&
                    value.Phase != StandCatalogSavePhase.Finalized))
                return Admission(DocumentSaveIssue.Conflict, []);
        }
        if (request.Intent.Mode == DocumentSaveMode.CopyImage && request.Source is not EditingDocumentSaveSource)
            return Admission(DocumentSaveIssue.ReviewRequired, []);
        var type = facts.Types.SingleOrDefault(x => x.TypeId == request.Intent.Properties.Values.TypeId);
        if (type is null) return Admission(DocumentSaveIssue.ReviewRequired, []);
        if (request.Intent.PrintedFormId is { } printed && !type.PrintedFormIds.Contains(printed) ||
            request.Intent.OriginalStorageId is { } storage && !facts.OriginalStorageIds.Contains(storage))
            return Admission(DocumentSaveIssue.ReviewRequired, []);
        DocumentPropertySnapshot? target = null;
        if (request.Intent.DocumentId is { } documentId)
        {
            target = RequireDocument(state, documentId);
            if (request.DestinationBaseline is null || !target.HasSameRevision(request.DestinationBaseline))
                throw new DocumentSaveOperationException(DocumentSaveIssue.Conflict);
            if (request.Intent.Properties.Values != target.Values)
                return Admission(DocumentSaveIssue.ReviewRequired, []); // Исходный RPC существующего изображения не является сохранением свойств.
            if (request.Intent.PrintedFormId is { } form && state.Images.Any(x => x.Metadata.DocumentId == documentId && x.Metadata.PrintedFormId == form))
            {
                var issue = ReviewPrintedReplacement(state, request, form);
                if (issue != DocumentSaveIssue.None) return Admission(issue, []);
            }
        }
        if (request.Source.CapturedEditingBaseline() is { } source)
        {
            RequireOrigin(state, source.Origin);
            var properties = RequireDocument(state, source.Properties.DocumentId);
            var image = state.Images.SingleOrDefault(x => x.Metadata.ImageId == source.Image.ImageId)?.Metadata;
            if (image != source.Image || !properties.HasSameRevision(source.Properties))
                throw new DocumentSaveOperationException(DocumentSaveIssue.Conflict);
            if (properties.Signatures.Any(x => x.ImageId == image.ImageId || x.ImageId is null && x.SignedAt > image.ModifiedAt))
                throw new DocumentSaveOperationException(DocumentSaveIssue.Denied);
        }
        if (request.Intent.Mode == DocumentSaveMode.ReplaceImage &&
            (request.Intent.MakeMain || request.Intent.PrintedFormId is not null || request.Intent.OriginalStorageId is not null))
            return Admission(DocumentSaveIssue.ReviewRequired, []);
        foreach (var link in request.Links)
        {
            RequireOrigin(state, link.Target.Origin);
            if (link.FieldId is not null) return Admission(DocumentSaveIssue.CapabilityUnavailable, []);
            var actual = RequireDocument(state, link.Target.DocumentId);
            if (actual.DocumentId == request.Intent.DocumentId || !actual.HasSameRevision(link.Baseline))
                throw new DocumentSaveOperationException(DocumentSaveIssue.Conflict);
        }
        if (request.Intent.Mode == DocumentSaveMode.ReplaceImage) return Admission(DocumentSaveIssue.None, []);
        ImmutableArray<DocumentPropertyIssue> confirmations;
        if (target is null)
        {
            var validation = DocumentCreationRules.Review(request.Intent.Properties,
                new(type.TypeId, type.HasCustomName, request.Intent.Properties.EditablePersonIds.Any(facts.VisiblePersonIds.Contains),
                    type.CountryConfirmationRequired), DateOnly.FromDateTime(DateTime.Now));
            if (!validation.IsValid || !SameDraft(validation.Candidate, request.Intent.Properties)) return Admission(DocumentSaveIssue.ReviewRequired, []);
            confirmations = validation.Confirmations;
        }
        else
        {
            var validation = DocumentPropertyRules.Review(target, request.Intent.Properties,
                new(type.TypeId, type.HasCustomName, type.CountryConfirmationRequired,
                    request.Intent.Properties.EditablePersonIds.All(facts.VisiblePersonIds.Contains)), DateOnly.FromDateTime(DateTime.Now));
            if (!validation.IsValid || validation.Candidate != request.Intent.Properties.Values) return Admission(DocumentSaveIssue.ReviewRequired, []);
            confirmations = validation.Confirmations;
        }
        // MissingNumber запрашивает нового кандидата NoNumber; принятие предупреждения не заменяет этот явный выбор.
        return Admission(confirmations.Contains(DocumentPropertyIssue.MissingNumber) ? DocumentSaveIssue.ReviewRequired : DocumentSaveIssue.None, confirmations);
    }

    private static DocumentSaveAdmission Admission(DocumentSaveIssue issue, ImmutableArray<DocumentPropertyIssue> confirmations) =>
        new(issue, true, true, confirmations, DocumentSaveBackend.SimulatorArchive);

    /// <summary>Проверяет явный закрытый источник до поиска любого совпадающего числового идентификатора.</summary>
    private void RequireOrigin(StandSaveCatalog state, DocumentReadContext origin)
    {
        if (origin is not SimulatorDocumentContext value || value.CatalogId != state.CatalogId || value.ActorId != actorId)
            throw new DocumentSaveOperationException(DocumentSaveIssue.Denied);
    }
    /// <summary>Получает фактические текущие сведения записи имитатора; сохранённое историческое подтверждение не заменяет текущие полномочия.</summary>
    private static DocumentPropertySnapshot RequireDocument(StandSaveCatalog state, int documentId)
    {
        var actual = state.Documents.SingleOrDefault(x => x.Metadata.DocumentId == documentId)?.Metadata;
        if (actual is null || actual.AllowedFields != DocumentPropertyFields.All) throw new DocumentSaveOperationException(DocumentSaveIssue.Denied);
        return actual;
    }
    private static bool SameDraft(DocumentPropertyDraft x, DocumentPropertyDraft y) => x.Values == y.Values &&
        x.UseCustomName == y.UseCustomName && x.NoNumber == y.NoNumber && x.EditablePersonIds.SequenceEqual(y.EditablePersonIds);
    /// <summary>Сравнивает каждое зафиксированное поле маршрута и свойств без ссылочного сравнения неизменных массивов.</summary>
    private static bool SameIntent(DocumentSaveIntent x, DocumentSaveIntent y) => x.Mode == y.Mode && x.ArchiveId == y.ArchiveId &&
        x.DocumentId == y.DocumentId && x.ImageId == y.ImageId && x.PrintedFormId == y.PrintedFormId && x.MakeMain == y.MakeMain &&
        x.OriginalStorageId == y.OriginalStorageId && SameDraft(x.Properties, y.Properties);
    private async Task<StandCatalogRevision> CurrentAsync(CancellationToken token) => await repository.ReadAsync(token).ConfigureAwait(false)
        ?? throw new DocumentSaveOperationException(DocumentSaveIssue.CapabilityUnavailable);
    private Task FaultAsync(StandSaveFaultPoint point, Guid operation, CancellationToken token) => fault?.Invoke(point, operation, token) ?? Task.CompletedTask;

    /// <summary>Ограничивает спрос и управляет завершением, ошибками и временем; без ненаблюдаемых задач и зависимости от Dispatcher.</summary>
    private async Task<T> OwnedAsync<T>(string operation, Guid id, Func<CancellationToken, Task<T>> action, CancellationToken token)
    {
        if (Interlocked.Increment(ref waiting) > 17) { Interlocked.Decrement(ref waiting); throw new DocumentSaveOperationException(DocumentSaveIssue.Busy); }
        bool entered = false; string outcome = "Failed"; var watch = Stopwatch.StartNew();
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(5));
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(token, deadline.Token);
        try { StandSaveDiagnosticEvents.Started(logger, operation, id); } catch { }
        try
        {
            await gate.WaitAsync(linked.Token).ConfigureAwait(false); entered = true;
            var result = await action(linked.Token).ConfigureAwait(false); outcome = "Observed"; return result;
        }
        catch (OperationCanceledException) when (!token.IsCancellationRequested && deadline.IsCancellationRequested)
        { outcome = "TimedOut"; throw new DocumentSaveOperationException(DocumentSaveIssue.TimedOut); }
        catch (DocumentSaveOperationException error) { outcome = error.Issue.ToString(); throw; }
        catch (DocumentSaveFinalizationException error) { outcome = error.Issue.ToString(); throw; }
        catch (DocumentSaveDispatchException) { outcome = "ReconciliationRequired"; throw; }
        catch (OperationCanceledException) { outcome = "Cancelled"; throw; }
        finally
        {
            if (entered) gate.Release(); Interlocked.Decrement(ref waiting);
            if (outcome != "Observed") try { StandSaveDiagnosticEvents.Incomplete(logger, operation, id, outcome); } catch { }
            try { StandSaveDiagnosticEvents.Ended(logger, operation, id, outcome, watch.ElapsedMilliseconds); } catch { }
        }
    }
}

/// <summary>Общая типизированная диагностика имитатора без реквизитов, путей, отпечатков и исходных данных исключений.</summary>
internal static partial class StandSaveDiagnosticEvents
{
    [LoggerMessage(2900, LogLevel.Debug, "Standalone save {Operation} started: {OperationId}")]
    internal static partial void Started(ILogger logger, string operation, Guid operationId);
    [LoggerMessage(2901, LogLevel.Information, "Standalone save {Operation}: {OperationId}; {Outcome}; {ElapsedMs} ms")]
    internal static partial void Ended(ILogger logger, string operation, Guid operationId, string outcome, long elapsedMs);
    [LoggerMessage(2902, LogLevel.Warning, "Standalone save {Operation} incomplete: {OperationId}; {Outcome}")]
    internal static partial void Incomplete(ILogger logger, string operation, Guid operationId, string outcome);
}
