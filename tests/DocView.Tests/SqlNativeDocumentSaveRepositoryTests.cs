using System.Collections.Immutable;
using System.Data;
using System.Text.Json;
using DocView.Application;
using DocView.DataAccess;
using DocView.Domain;
using DocView.Persistence.SqlServer;

namespace DocView.Tests;

/// <summary>Original SQL dispatch semantics with explicit fake driver observations; never a physical-save acceptance.</summary>
public sealed class SqlNativeDocumentSaveRepositoryTests
{
    [Theory]
    [InlineData(false, 12, 1, true)]
    [InlineData(false, null, 1, true)]
    [InlineData(false, 99, 1, false)]
    [InlineData(false, null, -1, false)]
    [InlineData(true, 12, 1, true)]
    [InlineData(true, 13, 1, true)]
    [InlineData(true, null, 1, true)]
    [InlineData(true, 99, 1, false)]
    public async Task InitiallySignedPhysicallyAffectedImagesAreDeniedIncludingKind101(bool printed, int? signatureImage, int signedOffset, bool denied)
    {
        var ports = new Ports { Printed = printed, AdditionalPrinted = printed, HaveSignature = true,
            SignatureImage = signatureImage, SignedOffset = signedOffset };
        var repository = new SqlNativeDocumentSaveRepository(ports, ports, ports, Environment.MachineName);
        var origin = new WorkDocumentContext(new(1));
        var properties = (await new SqlDocumentPropertyStore(ports).ReadAsync(origin, 11, default))!;
        var images = (await new SqlDocumentContentReader(ports, Environment.MachineName).ReadAsync(origin, 11, default))!;
        var request = Request() with { DestinationOrigin = origin, DestinationBaseline = properties,
            Source = printed ? Request().Source : new EditingDocumentSaveSource(Guid.NewGuid(), 1, new(origin, images.Images[0], properties)),
            Intent = Request().Intent with { Mode = printed ? DocumentSaveMode.PrintedForm : DocumentSaveMode.ReplaceImage,
                DocumentId = 11, ImageId = printed ? null : 12, PrintedFormId = printed ? 7 : null, MakeMain = false },
            PrintedReplacementInventory = printed ? new(images.MainImageId, images.Images.ToImmutableArray()) : null };
        var admission = await repository.CheckAsync(request, default);
        Assert.Equal(denied ? DocumentSaveIssue.Denied : DocumentSaveIssue.None, admission.Issue);
        if (denied)
        {
            var stage = Stage(); Assert.True((await repository.DispatchAsync(request, stage, Basename(stage), default)).ProvenNoEffects);
            Assert.Equal(0, ports.Dispatches);
        }
    }

    [Fact]
    public async Task NativeLastRecheckRejectsObservedMainOnlyChangeBeforeExecutingRpc()
    {
        var ports = new Ports(); var repository = new SqlNativeDocumentSaveRepository(ports, ports, ports, Environment.MachineName);
        var origin = new WorkDocumentContext(new(1));
        var properties = (await new SqlDocumentPropertyStore(ports).ReadAsync(origin, 11, default))!;
        var images = (await new SqlDocumentContentReader(ports, Environment.MachineName).ReadAsync(origin, 11, default))!;
        var request = Request() with { DestinationOrigin = origin, DestinationBaseline = properties,
            Source = new EditingDocumentSaveSource(Guid.NewGuid(), 1, new(origin, images.Images[0], properties)),
            Intent = Request().Intent with { Mode = DocumentSaveMode.ReplaceImage, DocumentId = 11, ImageId = 12, MakeMain = false } };
        var reviewed = await repository.CheckAsync(request, default);
        Assert.Equal(new DocumentSaveExpectedMain(12), reviewed.ReplacementMain);
        var stage = Stage();
        var expected = new DocumentSaveJournalEntry(request.OperationId, 3, 1, DocumentSaveMode.ReplaceImage, 1, 11, 12,
            DocumentSavePhase.DispatchIntent, stage.Artifact, stage.Token, null, request.Required, DocumentSaveRequiredSteps.None)
        { Backend = DocumentSaveBackend.NativeArchive, ExpectedImage = new(null, 0, false), ReplacementMain = reviewed.ReplacementMain };
        Assert.Equal(reviewed.ReplacementMain, (await repository.CheckAsync(request, default)).ReplacementMain);
        ports.MainImage = 13; // Changes only after the coordinator's second admission.
        Assert.True((await repository.DispatchAsync(request, stage, Basename(stage), expected, default)).ProvenNoEffects);
        Assert.Equal(0, ports.Dispatches);
        ports.MainImage = 12;
        ports.HaveSignature = true; ports.SignatureImage = null; // Fresh document signature after the captured image modification.
        Assert.Equal(DocumentSaveIssue.Denied, (await repository.CheckAsync(request, default)).Issue);
        Assert.True((await repository.DispatchAsync(request, stage, Basename(stage), expected, default)).ProvenNoEffects);
        Assert.Equal(0, ports.Dispatches);
    }
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task NativeReplacementUsesExplicitLegacyCapabilityAndDistinctOriginalWireMatrix(bool remainder)
    {
        var ports = new Ports(); var repository = new SqlNativeDocumentSaveRepository(ports, ports, ports, Environment.MachineName);
        var origin = new WorkDocumentContext(new(1));
        var baseline = new DocumentEditingAccess(origin, (await new SqlDocumentContentReader(ports, Environment.MachineName).ReadAsync(origin, 11, default))!.Images[0],
            (await new SqlDocumentPropertyStore(ports).ReadAsync(origin, 11, default))!);
        var stage = Stage(); var localDate = new DateTime(2026, 10, 25, 13, 14, 15, DateTimeKind.Local);
        DocumentSaveSource source = remainder
            ? new PreparedRemainderDocumentSaveSource(Guid.NewGuid(), stage.Artifact, baseline) { NativeParameters = new(true, localDate) }
            : new EditingDocumentSaveSource(Guid.NewGuid(), 2, baseline);
        var request = Request() with { Source = source, DestinationOrigin = origin, DestinationBaseline = baseline.Properties,
            Intent = Request().Intent with { Mode = DocumentSaveMode.ReplaceImage, DocumentId = 11, ImageId = 12, MakeMain = false } };
        var admission = await repository.CheckAsync(request, default);
        Assert.Equal(DocumentSaveIssue.None, admission.Check(request)); Assert.False(admission.AtomicReplacementAvailable);
        Assert.True(admission.LegacyNonAtomicReplacementAvailable);
        await repository.DispatchAsync(request, stage, Basename(stage), default);
        Assert.Equal(1, ports.Dispatches);
        Assert.Equal(11, ports.Parameters.Single(p => p.Name == "@КодДокумента").Value);
        Assert.Equal(12, ports.Parameters.Single(p => p.Name == "@КодИзображенияДокумента").Value);
        Assert.Equal(remainder ? 1 : 0, ports.Parameters.Single(p => p.Name == "@ОсновноеИзображение").Value);
        if (remainder)
        {
            Assert.Equal(localDate, ports.Parameters.Single(p => p.Name == "@ДатаДокумента").Value);
            Assert.Equal(0, ports.Parameters.Single(p => p.Name == "@КодТипаДокумента").Value);
            Assert.Equal("", ports.Parameters.Single(p => p.Name == "@НазваниеДокумента").Value);
        }
        else Assert.DoesNotContain(ports.Parameters, p => p.Name is "@ДатаДокумента" or "@НазваниеДокумента" or "@КодТипаДокумента");
        Assert.DoesNotContain(ports.Parameters, p => p.Name is "@КодХранилища" or "@КодПечатнойФормы");
        ports.ChangedSource = true;
        Assert.Equal(DocumentSaveIssue.Conflict, (await repository.CheckAsync(request, default)).Issue);
        Assert.True((await repository.DispatchAsync(request, stage, Basename(stage), default)).ProvenNoEffects);
        Assert.Equal(1, ports.Dispatches);
    }

    [Fact]
    public async Task PrintedReplacementRequiresExplicitEntireFreshPriorSetAndUsesFullInsert()
    {
        var ports = new Ports { Printed = true, AdditionalPrinted = true };
        var repository = new SqlNativeDocumentSaveRepository(ports, ports, ports, Environment.MachineName);
        var origin = new WorkDocumentContext(new(1));
        var properties = (await new SqlDocumentPropertyStore(ports).ReadAsync(origin, 11, default))!;
        var images = (await new SqlDocumentContentReader(ports, Environment.MachineName).ReadAsync(origin, 11, default))!;
        var request = Request() with { DestinationOrigin = origin, DestinationBaseline = properties,
            Intent = Request().Intent with { Mode = DocumentSaveMode.PrintedForm, DocumentId = 11, PrintedFormId = 7, MakeMain = false } };
        Assert.Equal(DocumentSaveIssue.ReviewRequired, (await repository.CheckAsync(request, default)).Issue);
        request = request with { PrintedReplacementInventory = new(images.MainImageId, images.Images.ToImmutableArray()) };
        var admission = await repository.CheckAsync(request, default);
        Assert.Equal(DocumentSaveIssue.None, admission.Check(request)); Assert.False(admission.AtomicReplacementAvailable);
        var stage = Stage(); await repository.DispatchAsync(request, stage, Basename(stage), default);
        Assert.Equal(DBNull.Value, ports.Parameters.Single(p => p.Name == "@КодИзображенияДокумента").Value);
        Assert.Equal(7, ports.Parameters.Single(p => p.Name == "@КодПечатнойФормы").Value);
        Assert.Contains(ports.Parameters, p => p.Name == "@НазваниеДокумента");
        ports.AdditionalPrinted = false;
        Assert.Equal(DocumentSaveIssue.Conflict, (await repository.CheckAsync(request, default)).Issue);
        Assert.True((await repository.DispatchAsync(request, stage, Basename(stage), default)).ProvenNoEffects);
        Assert.Equal(1, ports.Dispatches);
    }
    [Theory]
    [InlineData(11)]
    [InlineData(41)]
    public async Task CapturedEditorCopyUsesNewRenditionMatrixForSameOrDifferentDocument(int destination)
    {
        var ports = new Ports(); var repository = new SqlNativeDocumentSaveRepository(ports, ports, ports, Environment.MachineName);
        var origin = new WorkDocumentContext(new(1));
        var properties = new SqlDocumentPropertyStore(ports); var content = new SqlDocumentContentReader(ports, Environment.MachineName);
        var source = new EditingDocumentSaveSource(Guid.NewGuid(), 2, new(origin, (await content.ReadAsync(origin, 11, default))!.Images[0],
            (await properties.ReadAsync(origin, 11, default))!));
        var request = Request() with { DestinationOrigin = origin, DestinationBaseline = await properties.ReadAsync(origin, destination, default),
            Source = source, Intent = Request().Intent with { Mode = DocumentSaveMode.CopyImage, DocumentId = destination } };
        var stage = Stage(); Assert.Equal(DocumentSaveIssue.None, (await repository.CheckAsync(request, default)).Issue);
        await repository.DispatchAsync(request, stage, Basename(stage), default);
        Assert.Equal(1, ports.Dispatches); Assert.Equal("sp_ИзображенияДокументов_InsUpd", ports.Procedure);
        Assert.Equal(destination, ports.Parameters.Single(p => p.Name == "@КодДокумента").Value);
        Assert.Equal(DBNull.Value, ports.Parameters.Single(p => p.Name == "@КодИзображенияДокумента").Value);
        Assert.DoesNotContain(ports.Parameters, p => p.Name is "@SourceImageID" or "@Изменено" or "@Сохранил");
        ports.ChangedSource = true;
        Assert.Equal(DocumentSaveIssue.Conflict, (await repository.CheckAsync(request, default)).Issue);
        Assert.True((await repository.DispatchAsync(request, stage, Basename(stage), default)).ProvenNoEffects); Assert.Equal(1, ports.Dispatches);
        ports.ChangedSource = false; ports.RevokedSource = true;
        Assert.Equal(DocumentSaveIssue.Denied, (await repository.CheckAsync(request, default)).Issue);
        Assert.True((await repository.DispatchAsync(request, stage, Basename(stage), default)).ProvenNoEffects); Assert.Equal(1, ports.Dispatches);
    }
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task OriginalInsertIsCalledOnceAndFailedActualOutputsRemainUnknown(bool lateFault)
    {
        var ports = new Ports { LateFault = lateFault };
        var repository = new SqlNativeDocumentSaveRepository(ports, ports, ports, Environment.MachineName);
        var request = Request(); var stage = Stage();
        if (lateFault)
        {
            var error = await Assert.ThrowsAsync<DocumentSaveDispatchException>(() => repository.DispatchAsync(request, stage, Basename(stage), default));
            Assert.Equal(new(41, 51), error.Identities);
        }
        else
        {
            var result = await repository.DispatchAsync(request, stage, Basename(stage), default);
            Assert.Equal(new(41, 51), result.Identities); Assert.False(result.ProvenNoEffects);
        }
        Assert.Equal(1, ports.Dispatches);
        Assert.Equal("sp_ИзображенияДокументов_InsUpd", ports.Procedure);
        Assert.Equal(2, ports.Parameters.Count(p => p.Direction == ParameterDirection.InputOutput));
        Assert.DoesNotContain(ports.Parameters, p => p.Name is "@Изменил" or "@Изменено" or "@Сохранил" or "@Сохранено");
        Assert.Equal(Basename(stage), ports.Parameters.Single(p => p.Name == "@FileName").Value);
    }

    [Fact]
    public async Task MissingLocalNetworkRejectsBeforeOriginalRpcWithoutSimulatorFallback()
    {
        var ports = new Ports { Local = false };
        var repository = new SqlNativeDocumentSaveRepository(ports, ports, ports, Environment.MachineName);
        var admission = await repository.CheckAsync(Request(), default);
        Assert.Equal(DocumentSaveBackend.NativeArchive, admission.Backend);
        Assert.Equal(DocumentSaveIssue.CapabilityUnavailable, admission.Issue);
        var stage = Stage(); var result = await repository.DispatchAsync(Request(), stage, Basename(stage), default);
        Assert.True(result.ProvenNoEffects); Assert.Null(result.Identities); Assert.Equal(0, ports.Dispatches);
    }

    [Fact]
    public async Task DiscoveryUsesSeparateOriginalEffectfulRpcAndNeverRetriesUnknown()
    {
        var ports = new Ports { DiscoveryFailure = true };
        var repository = new SqlNativeDocumentSaveRepository(ports, ports, ports, Environment.MachineName);
        var error = await Assert.ThrowsAsync<DatabaseFailureException>(() => repository.DiscoverArchivesAsync(1, default));
        Assert.True(error.CommitOutcomeUnknown); Assert.Equal(1, ports.Discoveries); Assert.Equal(0, ports.Dispatches);
    }

    [Fact]
    public async Task AnotherActorCannotDispatchOriginalArchiveDiscovery()
    {
        var ports = new Ports(); var repository = new SqlNativeDocumentSaveRepository(ports, ports, ports, Environment.MachineName);
        var error = await Assert.ThrowsAsync<DocumentSaveOperationException>(() => repository.DiscoverArchivesAsync(2, default));
        Assert.Equal(DocumentSaveIssue.Denied, error.Issue); Assert.Equal(0, ports.Discoveries);
    }

    [Theory]
    [InlineData("string")]
    [InlineData("null")]
    public async Task MissingOrCoercedOutputCannotFabricateReturnedIdentities(string output)
    {
        var ports = new Ports { LateFault = true, InvalidOutputs = output };
        var repository = new SqlNativeDocumentSaveRepository(ports, ports, ports, Environment.MachineName);
        var stage = Stage();
        var error = await Assert.ThrowsAsync<DocumentSaveOperationException>(() => repository.DispatchAsync(Request(), stage, Basename(stage), default));
        Assert.Equal(DocumentSaveIssue.ReconciliationRequired, error.Issue); Assert.Equal(1, ports.Dispatches);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public async Task FaxDispatchRechecksOriginalAssociationAndSourceNameBeforeAnyArchiveRpc(bool associated, bool renamed)
    {
        var ports = new Ports { FaxAssociated = associated, FaxRenamed = renamed };
        var repository = new SqlNativeDocumentSaveRepository(ports, ports, ports, Environment.MachineName);
        var origin = new FaxAcquisitionContext(1, 101, true);
        var fax = new DocumentSaveFax(101, true);
        var facts = new DocumentFaxSaveFacts(origin, 1, fax, 1, new DateTime(2026, 10, 8), null, "", 0, "", 0, "")
        { SourceFileName = "fax.pdf" };
        var stage = Stage();
        var request = Request() with
        {
            DestinationOrigin = origin,
            Fax = fax,
            Source = new AcquiredFaxDocumentSaveSource(Guid.NewGuid(), new(Guid.NewGuid(), facts), stage.Artifact)
        };
        var admission = await repository.CheckAsync(request, default);
        Assert.Equal(associated || renamed ? DocumentSaveIssue.Conflict : DocumentSaveIssue.None, admission.Issue);
        var result = await repository.DispatchAsync(request, stage, Basename(stage), default);
        Assert.Equal(associated || renamed ? 0 : 1, ports.Dispatches);
        Assert.Equal(associated || renamed, result.ProvenNoEffects);
    }

    private static DocumentSaveRequest Request() => new(Guid.NewGuid(), 1, new WorkDocumentContext(new(1)), null,
        new LocalDocumentSaveSource(new(Guid.NewGuid())),
        new(DocumentSaveMode.NewDocument, 1, null, null, null, true, null,
            new(new(1, "fixture", "", DateOnly.FromDateTime(DateTime.Now), false, ""), true, true, [1])),
        new(EditingOutputFormat.Pdf, [], []), [], null, [DocumentPropertyIssue.SinglePerson]);
    private static DocumentSaveStage Stage() => new(Guid.NewGuid(), 1, new(Guid.NewGuid(), EditingOutputFormat.Pdf, 2, 100, new string('A', 64)));
    private static string Basename(DocumentSaveStage stage) => "~" + stage.Token.ToString("D") + ".PDF";

    private sealed class Ports : INonTransactionalDatabaseExecutor, INonQueryDatabaseExecutor, IOriginalArchiveDiscoveryExecutor
    {
        internal bool Local = true, LateFault, DiscoveryFailure, FaxAssociated, FaxRenamed, ChangedSource, RevokedSource, Printed, AdditionalPrinted, HaveSignature;
        internal int? SignatureImage = 12;
        internal int SignedOffset = 1, MainImage = 12;
        internal string? InvalidOutputs, Procedure;
        internal int Dispatches, Discoveries;
        internal ImmutableArray<DatabaseProcedureParameter> Parameters;
        public Task<IReadOnlyList<T>> QueryAsync<T>(string operationName, string sql, object? parameters, CancellationToken cancellationToken, CommandType commandType = CommandType.Text)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (operationName is "Properties.Read" or "Content.Catalog")
            {
                var id = JsonSerializer.SerializeToElement(parameters).GetProperty("DocumentId").GetInt32();
                if (id == 11 && RevokedSource) return Task.FromResult<IReadOnlyList<T>>([]);
                var time = new DateTime(2026, 10, 9, 0, 0, 0);
                object projection = operationName == "Properties.Read" ? new
                {
                    Outcome = 1, DocumentId = id, ActorId = 1, TypeId = 1, Name = "fixture", Number = "", Description = "",
                    PersistedDate = DateTime.Today, Protected = false, SavedBy = 1, SavedAt = time, ModifiedBy = 1, ModifiedAt = time,
                    HasElectronicData = false, HasCustomName = true, AllowedFields = (int)DocumentPropertyFields.All,
                    PersonsXml = "<Persons />", SignaturesXml = HaveSignature
                        ? $"<Signatures><S Id=\"1\"{(SignatureImage is { } signedImage ? $" ImageId=\"{signedImage}\"" : "")} ActorId=\"1\" EmployeeForId=\"1\" SignedAt=\"{time.AddSeconds(SignedOffset):O}\" Kind=\"101\" /></Signatures>"
                        : "<Signatures />"
                } : (object)new
                {
                    DocumentId = id, MainImageId = MainImage, HasElectronicData = false, ImageId = 12, SavedAt = time, SavedBy = 1,
                    ModifiedAt = id == 11 && ChangedSource ? time.AddSeconds(1) : time, ModifiedBy = 1, OriginalStorageId = 0,
                    StorageModifiedAt = time, StorageModifiedBy = 1, Format = "PDF", Pages = 2, Bytes = 100L, PrintedFormId = Printed ? (int?)7 : null,
                    PrintedFormName = "", Rotation = 0
                };
                string serialized = JsonSerializer.Serialize(projection);
                if (operationName == "Content.Catalog" && AdditionalPrinted)
                    return Task.FromResult<IReadOnlyList<T>>([JsonSerializer.Deserialize<T>(serialized)!,
                        JsonSerializer.Deserialize<T>(serialized.Replace("\"ImageId\":12", "\"ImageId\":13", StringComparison.Ordinal))!]);
                return Task.FromResult<IReadOnlyList<T>>([JsonSerializer.Deserialize<T>(serialized)!]);
            }
            if (operationName == "Save.Fax.Recipient") return Task.FromResult<IReadOnlyList<T>>([]);
            object row = operationName switch
            {
                "Save.Native.DiscoveryActor" or "Save.Creation.Persons" => 1,
                "Save.Native.Archive" => new { ArchiveId = 1, ActorId = 1, Server = Environment.MachineName, LocalRoot = @"C:\native-archive", NetworkRoot = @"C:\native-archive", LocalNetworkMatched = Local },
                "Save.Creation.Type" => new { TypeId = 1, HasCustomName = true },
                "Save.Fax.Facts" => new
                {
                    FaxId = 101,
                    FolderId = 1,
                    Direction = 1,
                    TransferEndedAt = new DateTime(2026, 10, 8),
                    SenderAddress = "",
                    AssociatedImageId = FaxAssociated ? (int?)91 : null,
                    SourceFileName = FaxRenamed ? "other.pdf" : "fax.pdf"
                },
                _ => throw new InvalidOperationException("Unexpected native query.")
            };
            return Task.FromResult<IReadOnlyList<T>>([JsonSerializer.Deserialize<T>(JsonSerializer.Serialize(row))!]);
        }
        public Task<IReadOnlyList<T>> ExecuteNonAtomicAsync<T>(string operationName, string sql, object? parameters, CancellationToken token, CommandType commandType = CommandType.Text)
            => throw new InvalidOperationException("Image save must use original nonquery RPC, not a client write batch.");
        public Task<IReadOnlyList<T>> DiscoverLocalArchivesAsync<T>(int maximumRows, CancellationToken token)
        {
            Discoveries++;
            if (DiscoveryFailure) throw new DatabaseFailureException(DatabaseFailureKind.Timeout, Guid.NewGuid(), true);
            return Task.FromResult<IReadOnlyList<T>>([JsonSerializer.Deserialize<T>("{\"КодАрхиваИзображений\":1}")!]);
        }
        public Task<DatabaseNonQueryResult> ExecuteProcedureAsync(string operationName, string procedureName, ImmutableArray<DatabaseProcedureParameter> parameters, CancellationToken token)
        {
            Dispatches++; Procedure = procedureName; Parameters = parameters;
            ImmutableArray<DatabaseParameterObservation> outputs = [new("@КодДокумента", InvalidOutputs == "string" ? "41" : 41),
                new("@КодИзображенияДокумента", InvalidOutputs == "null" ? DBNull.Value : 51)];
            if (LateFault) throw new DatabaseNonQueryException(new(DatabaseFailureKind.Execution, Guid.NewGuid(), true), outputs);
            return Task.FromResult(new DatabaseNonQueryResult(Guid.NewGuid(), -1, outputs));
        }
    }
}
