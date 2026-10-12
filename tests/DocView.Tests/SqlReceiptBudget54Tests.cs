using System.Collections.Immutable;
using System.Data;
using System.Text.Json;
using System.Xml.Linq;
using DocView.Application;
using DocView.DataAccess;
using DocView.Domain;
using DocView.Persistence.SqlServer;

namespace DocView.Tests;

/// <summary>Actual store call/token paths with controlled SQL results, not real-server timeout acceptance.</summary>
public sealed class SqlReceiptBudget54Tests
{
    private static readonly WorkFolderKey Folder = new(1, 10);
    private static readonly FolderRuleDefinition Rule = new("fixture", SenderId: 2);
    private static readonly DocumentReadContext Origin = new WorkDocumentContext(new(1));

    [Fact]
    public async Task RuleSaveConfirms35SecondSqlAfterNormalResponseAndLateCancel()
    {
        using var caller = new CancellationTokenSource();
        var db = new Boundary { AfterWrite = caller.Cancel };
        db.Read = (name, _) => name switch
        {
            "FolderRule.Save.Preflight" => [new { Outcome = FolderRuleOutcome.Completed }],
            "FolderRule.Actor" => [1],
            "FolderRule.Crud.Receipt" => [RuleRow(71)],
            _ => throw new InvalidOperationException(name)
        };
        var result = await new SqlFolderRuleStore(db).SaveAsync(Folder, Rule, null, caller.Token);
        Assert.Equal(FolderRuleOutcome.Completed, result.Outcome); Assert.Equal(71, result.Rule!.Id);
        Assert.True(caller.IsCancellationRequested); Assert.Equal(1, db.Writes); Assert.Equal(1, db.Receipts);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RuleReceiptOrResponseFailureNeverRetriesOrClaimsRollback(bool responseFailure)
    {
        var db = RuleBoundary(); db.FailWrite = responseFailure; db.FailReceipt = !responseFailure;
        var error = await Assert.ThrowsAsync<FolderRuleException>(() => new SqlFolderRuleStore(db).SaveAsync(Folder, Rule, null, default));
        Assert.True(error.MayHaveChangedRules); Assert.Equal(0, error.VerifiedDeleted);
        Assert.Equal(1, db.Writes); Assert.Equal(responseFailure ? 0 : 1, db.Receipts);
    }

    [Fact]
    public async Task CanceledRuleSaveHasNoDispatch()
    {
        using var caller = new CancellationTokenSource(); caller.Cancel(); var db = RuleBoundary();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => new SqlFolderRuleStore(db).SaveAsync(Folder, Rule, null, caller.Token));
        Assert.Equal(0, db.Writes); Assert.Equal(0, db.Receipts);
    }

    [Theory]
    [InlineData("normal", 3, 3)]
    [InlineData("receipt", 2, 1)]
    [InlineData("cancel", 1, 1)]
    [InlineData("final", 3, 3)]
    public async Task SequentialDeletionRetainsConfirmedPrefixAndStopsNextDispatch(string fault, int writes, int confirmed)
    {
        using var caller = new CancellationTokenSource(); var db = new Boundary();
        db.Read = (name, _) => name switch
        {
            "FolderRule.Delete.Preflight" => [new { Outcome = FolderRuleOutcome.Completed }],
            "FolderRule.Crud.Receipt" when fault == "receipt" && db.Writes == 2 => throw new IOException("Receipt unavailable"),
            "FolderRule.Crud.Receipt" => [new { Id = (int?)null }],
            "FolderRule.Delete.Receipt" when fault == "final" => throw new IOException("Series unavailable"),
            "FolderRule.Delete.Receipt" => [new { Deleted = 0 }],
            _ => throw new InvalidOperationException(name)
        };
        if (fault == "cancel") db.AfterWrite = caller.Cancel;
        var originals = Enumerable.Range(1, 3).Select(id => new FolderRuleSnapshot(id, Folder, Rule, 1, DateTime.UnixEpoch)).ToArray();
        if (fault == "normal")
        {
            var result = await new SqlFolderRuleStore(db).DeleteRulesAsync(originals, caller.Token);
            Assert.Equal(FolderRuleOutcome.Completed, result.Outcome); Assert.Equal(confirmed, result.Deleted);
        }
        else
        {
            var error = await Assert.ThrowsAsync<FolderRuleException>(() => new SqlFolderRuleStore(db).DeleteRulesAsync(originals, caller.Token));
            Assert.True(error.MayHaveChangedRules); Assert.Equal(confirmed, error.VerifiedDeleted);
        }
        Assert.Equal(writes, db.Writes);
        Assert.Equal(fault == "normal" || fault == "final" ? 4 : writes, db.Receipts);
    }

    [Fact]
    public async Task SharedGrantIndividualAndFinalReceiptsSurviveLateCancel()
    {
        using var caller = new CancellationTokenSource(); var db = new Boundary { AfterWrite = caller.Cancel };
        var grant = new { Id = 71, RecipientId = 2, Access = (byte)SharedFolderAccess.ReadOnly, ModifiedBy = 1, ModifiedUtc = DateTime.UnixEpoch };
        db.IsReceipt = name => name == "Shared.GrantReceipt" || name == "Shared.Grants" && db.Writes > 0;
        db.Read = (name, _) => name switch
        {
            "Shared.Grants" => db.Writes > 0 ? [grant] : [new { Id = (int?)null }],
            "Shared.GrantCurrent" => [new { Id = (int?)null }],
            "Shared.GrantRecipients" => [2], "Shared.GrantReceipt" => [grant],
            _ => throw new InvalidOperationException(name)
        };
        var result = await new SqlSharedFolderStore(db, db).EditGrantsAsync(Folder, [new(2, SharedFolderAccess.ReadOnly, null)], caller.Token);
        Assert.Equal(SharedGrantOutcome.Completed, result.Outcome); Assert.Single(result.Grants);
        Assert.Equal(1, db.Writes); Assert.Equal(2, db.Receipts);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task OriginalCatalogRpcKeepsIndependentSessionReceipt(bool receiptFailure)
    {
        using var caller = new CancellationTokenSource(); var db = new Boundary { AfterWrite = caller.Cancel, FailReceipt = receiptFailure };
        db.IsReceipt = name => name == "Catalog.Session";
        db.Read = (name, _) => name switch
        {
            "Catalog.OriginalReadContext" => [1],
            "Catalog.Session" => [new { EmployeeId = 1, Grouping = "", Sublevels = true, DocumentFilter = 0, ArchiveFilter = 0 }],
            _ => throw new InvalidOperationException(name)
        };
        db.Outputs = [new("@FullPath", CatalogPath.Root.Value), new("@ValidKod", (byte)1)];
        var work = new SqlCatalogStore(db).ResolveOriginalAsync(1, new(CatalogPath.Root.Value), new(null, default, true, 0, 0), caller.Token);
        if (receiptFailure) Assert.True((await Assert.ThrowsAsync<CatalogAccessException>(() => work)).CommitOutcomeUnknown);
        else Assert.Equal(CatalogPath.Root, (await work).Path);
        Assert.Equal(1, db.Writes); Assert.Equal(1, db.Receipts);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task GeneralLinkRpcKeepsActualIdentityAfterLateCancel(bool receiptFailure)
    {
        using var caller = new CancellationTokenSource(); var db = new Boundary { AfterWrite = caller.Cancel, FailReceipt = receiptFailure };
        var proposal = new DocumentLinkProposal(new(Origin, 1), new(new DocumentNodeContext(2), 2), CatalogLinkDirection.Results, null);
        db.Read = (name, _) => name switch
        {
            "Links.Add.Preflight" => [0],
            "Links.Add.Receipt" => [new DocumentLinkRelation(71, 1, 2, null, 0, 0, 1, DateTime.UnixEpoch)],
            _ => throw new InvalidOperationException(name)
        };
        db.Outputs = [new("@ReturnValue", 71)];
        var baseline = DocumentPropertyRulesTests.Snapshot();
        var work = new SqlDocumentLinkStore(db, db).AddAsync(new(proposal, baseline, baseline with { DocumentId = 2 }, DocumentLinkCheck.Available), caller.Token);
        if (receiptFailure) Assert.True((await Assert.ThrowsAsync<DocumentLinkException>(() => work)).MayHaveCommitted);
        else Assert.Equal(DocumentLinkOutcome.Committed, (await work).Outcome);
        Assert.Equal(1, db.Writes); Assert.Equal(1, db.Receipts);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public async Task MetadataAndPersonsReceiptUseIndependentSqlPolicy(bool persons, bool fail)
    {
        using var caller = new CancellationTokenSource(); var db = new Boundary { AfterWrite = caller.Cancel, FailReceipt = fail };
        var original = DocumentPropertyRulesTests.Snapshot();
        var draft = DocumentPropertyRulesTests.Draft(original);
        if (persons) draft = draft with { EditablePersonIds = [11] };
        else draft = draft with { Values = original.Values with { Description = "changed" } };
        var after = persons ? original with { Persons = [original.Persons[0]] } : original with { Values = draft.Values };
        db.Read = (name, _) => name switch
        {
            "Properties.Read" => [PropertyRow(original)],
            "Properties.Facts" => [new { TypeId = 10, HasCustomName = true, CountryConfirmationRequired = false, PersonsAuthorized = true }],
            "Properties.Metadata.Receipt" or "Properties.Persons.Receipt" => [PropertyRow(after)],
            _ => throw new InvalidOperationException(name)
        };
        var facts = DocumentPropertyRulesTests.Facts();
        var validation = DocumentPropertyRules.Review(original, draft, facts, DateOnly.FromDateTime(DateTime.Today));
        Assert.True(validation.IsValid);
        var work = new SqlDocumentPropertyStore(db).SaveAsync(Origin, new(Origin, original, draft, facts, validation), caller.Token);
        if (fail)
        {
            var error = await Assert.ThrowsAsync<DocumentPropertyException>(() => work);
            Assert.True(error.MayHaveCommitted); Assert.Equal(DocumentPropertyConfirmedSteps.None, error.ConfirmedSteps);
        }
        else Assert.Equal(DocumentPropertyWriteOutcome.Saved, (await work).Outcome);
        Assert.Equal(1, db.Writes); Assert.Equal(1, db.Receipts);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SignatureReceiptRetainsOriginalIdentityAndUncertainFailures(bool fail)
    {
        using var caller = new CancellationTokenSource(); var db = new Boundary { AfterWrite = caller.Cancel, FailReceipt = fail };
        var original = DocumentPropertyRulesTests.Snapshot();
        var signature = new DocumentPropertySignature(71, null, 1, 1, DocumentPropertyRulesTests.Audit, 0, null, null, null, null, null, null);
        db.Read = (name, _) => name switch
        {
            "Signature.Read" => [PropertyRow(original, signatureProjection: true)],
            "Signature.Receipt" => [PropertyRow(original with { Signatures = [signature] }, signatureProjection: true)],
            _ => throw new InvalidOperationException(name)
        };
        var store = new SqlDocumentSignatureStore(db); var scope = new DocumentSignatureScope(Origin, 1, null);
        var expected = (await store.ReadAsync(scope, caller.Token))!;
        var work = store.AddAsync(expected, DocumentSignatureServiceTests.Intent(), caller.Token);
        if (fail) Assert.True((await Assert.ThrowsAsync<DocumentSignatureException>(() => work)).MayHaveCommitted);
        else { var result = await work; Assert.Equal(DocumentSignatureOutcome.Committed, result.Outcome); Assert.Equal(71, result.Signature!.Id); }
        Assert.Equal(1, db.Writes); Assert.Equal(1, db.Receipts);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public async Task NonFaxFinalizationConfirmsSqlAfterLateCancel(bool link, bool fail)
    {
        using var caller = new CancellationTokenSource(); var db = new Boundary { AfterWrite = caller.Cancel, FailReceipt = fail };
        var original = DocumentPropertyRulesTests.Snapshot(); var target = original with { DocumentId = 2 };
        var capture = new DocumentSaveLink(new(new DocumentNodeContext(2), 2), target, CatalogLinkDirection.Results, null);
        var request = new DocumentSaveRequest(Guid.NewGuid(), 1, Origin, null, new LocalDocumentSaveSource(new(Guid.NewGuid())),
            new(DocumentSaveMode.NewDocument, 1, null, null, null, true, null, DocumentPropertyRulesTests.Draft(original)),
            new(EditingOutputFormat.Pdf, [], []), link ? [capture] : [], null, [DocumentPropertyIssue.SinglePerson]);
        db.IsReceipt = name => db.Writes > 0 && name is "Save.Finalize.LinkExists" or "Save.Finalize.Current";
        db.Read = (name, parameters) => name switch
        {
            "Save.Finalize.Current" => [PropertyRow((int)((Dictionary<string, object?>)parameters!)["DocumentId"]! == 2 ? target : original)],
            "Save.Finalize.LinkExists" => db.Writes > 0 ? [71] : [],
            _ => throw new InvalidOperationException(name)
        };
        var store = new SqlDocumentSaveFinalizationStore(db, db);
        var work = link ? store.EnsureLinkAsync(request, new(1, 13), original, capture, caller.Token) :
            store.SetPersonsAsync(request, new(1, 13), original, caller.Token);
        if (fail) await Assert.ThrowsAsync<IOException>(() => work);
        else Assert.Equal(DocumentSaveIssue.None, (await work).Issue);
        Assert.Equal(1, db.Writes); Assert.Equal(link && !fail ? 2 : 1, db.Receipts);
    }

    [Fact]
    public async Task ConfirmedMetadataPrefixSurvivesCancelBeforePersonsDispatch()
    {
        using var caller = new CancellationTokenSource(); var db = new Boundary { AfterWrite = caller.Cancel };
        var original = DocumentPropertyRulesTests.Snapshot();
        var draft = DocumentPropertyRulesTests.Draft(original) with { Values = original.Values with { Description = "changed" }, EditablePersonIds = [11] };
        db.Read = (name, _) => name switch
        {
            "Properties.Read" => [PropertyRow(original)],
            "Properties.Facts" => [new { TypeId = 10, HasCustomName = true, CountryConfirmationRequired = false, PersonsAuthorized = true }],
            "Properties.Metadata.Receipt" => [PropertyRow(original with { Values = draft.Values })],
            _ => throw new InvalidOperationException(name)
        };
        var facts = DocumentPropertyRulesTests.Facts();
        var review = new DocumentPropertyReview(Origin, original, draft, facts, DocumentPropertyRules.Review(original, draft, facts, DateOnly.FromDateTime(DateTime.Today)));
        var error = await Assert.ThrowsAsync<DocumentPropertyException>(() => new SqlDocumentPropertyStore(db).SaveAsync(Origin, review, caller.Token));
        Assert.True(error.MayHaveCommitted); Assert.Equal(DocumentPropertyConfirmedSteps.Metadata, error.ConfirmedSteps);
        Assert.Equal(1, db.Writes); Assert.Equal(1, db.Receipts);
    }

    [Fact]
    public async Task FinancialPrefixReceiptSurvivesCancelWithoutDispatchingSignatureDeletion()
    {
        using var caller = new CancellationTokenSource(); var db = new Boundary { AfterWrite = caller.Cancel };
        var original = DocumentPropertyRulesTests.Snapshot() with
        { Signatures = [new(71, null, 1, 1, DocumentPropertyRulesTests.Audit, 1, null, null, null, null, null, null)] };
        string display = "<Rows><R Id=\"71\" ActorId=\"1\" EmployeeForId=\"1\" At=\"2026-10-01T12:00:00Z\" Kind=\"1\" CanRemove=\"1\"/></Rows>";
        db.Read = (name, _) => name switch
        {
            "Signature.Read" => [PropertyRow(original, true, 1, display)],
            "Signature.FinancialReceipt" => [PropertyRow(original, true, 0, display)],
            _ => throw new InvalidOperationException(name)
        };
        var store = new SqlDocumentSignatureStore(db);
        var expected = (await store.ReadAsync(new(Origin, 1, null), caller.Token))!;
        var error = await Assert.ThrowsAsync<DocumentSignatureException>(() => store.RemoveAsync(expected, 71, true, caller.Token));
        Assert.True(error.MayHaveCommitted); Assert.Equal(1, error.RemovedConfirmationTransactions);
        Assert.Equal(1, db.Writes); Assert.Equal(1, db.Receipts);
    }

    private static object RuleRow(int id) => new { Id = id, Name = Rule.Name, Mode = (byte)Rule.Mode, TypeExpansion = (byte)Rule.TypeExpansion, Rule.SenderId, ModifiedBy = 1, ModifiedUtc = DateTime.UnixEpoch };
    private static Boundary RuleBoundary()
    {
        var db = new Boundary(); db.Read = (name, _) => name switch
        {
            "FolderRule.Save.Preflight" => [new { Outcome = FolderRuleOutcome.Completed }],
            "FolderRule.Actor" => [1], "FolderRule.Crud.Receipt" => [RuleRow(71)],
            _ => throw new InvalidOperationException(name)
        }; return db;
    }

    private static object PropertyRow(DocumentPropertySnapshot snapshot, bool signatureProjection = false, int financialCount = 0, string display = "<Rows/>")
    {
        string people = new XElement("Persons", snapshot.Persons.Select(p => new XElement("P", new XAttribute("Id", p.Id),
            new XAttribute("PersonId", p.PersonId), new XAttribute("Position", p.Position), new XAttribute("ModifiedBy", p.ModifiedBy),
            new XAttribute("ModifiedAt", p.ModifiedAt), new XAttribute("SignatureProtected", p.SignatureProtected ? 1 : 0)))).ToString();
        string signatures = new XElement("Signatures", snapshot.Signatures.Select(s => new XElement("S", new XAttribute("Id", s.Id),
            new XAttribute("ActorId", s.ActorId), new XAttribute("EmployeeForId", s.EmployeeForId), new XAttribute("SignedAt", s.SignedAt),
            new XAttribute("Kind", s.Kind), s.ImageId is { } image ? new XAttribute("ImageId", image) : null))).ToString();
        return new { snapshot.DocumentId, snapshot.ActorId, snapshot.Values.TypeId, snapshot.Values.Name, snapshot.Values.Number,
            snapshot.PersistedDate, snapshot.Values.Protected, snapshot.Values.Description, snapshot.SavedBy, snapshot.SavedAt,
            snapshot.ModifiedBy, snapshot.ModifiedAt, snapshot.HasElectronicData, snapshot.HasCustomName, snapshot.AutoNumberMode,
            AllowedFields = (int)snapshot.AllowedFields, PersonsXml = people, SignaturesXml = signatures,
            ContentRevision = "fixture", FinancialRevision = "fixture", FinancialCount = financialCount, DisplayXml = display,
            EmployeesXml = "<Employees><E Id=\"1\" Caption=\"fixture\"/></Employees>", AddCapability = signatureProjection ? 1 : 0 };
    }

    private sealed class Boundary : ITransactionalDatabaseExecutor, INonTransactionalDatabaseExecutor, INonQueryDatabaseExecutor
    {
        internal readonly SqlBudget53Tests.ManualClock Clock = new();
        internal Func<string, object?, object[]> Read = (_, _) => throw new InvalidOperationException();
        internal Func<string, bool> IsReceipt = name => name.EndsWith("Receipt", StringComparison.Ordinal);
        internal Action? AfterWrite;
        internal int Writes, Receipts;
        internal bool FailWrite, FailReceipt;
        internal ImmutableArray<DatabaseParameterObservation> Outputs = [];
        public Task<IReadOnlyList<T>> QueryAsync<T>(string name, string sql, object? parameters, CancellationToken token, CommandType type = CommandType.Text)
        {
            token.ThrowIfCancellationRequested();
            if (IsReceipt(name))
            {
                Receipts++; Assert.Equal(CancellationToken.None, token);
                using var command = DatabaseAwareDeadline.SuspendForDatabase(); Clock.Advance(TimeSpan.FromSeconds(35));
                token.ThrowIfCancellationRequested(); if (FailReceipt) throw new IOException("Controlled receipt failure");
            }
            return Task.FromResult<IReadOnlyList<T>>(Read(name, parameters).Select(row => JsonSerializer.Deserialize<T>(JsonSerializer.Serialize(row))!).ToArray());
        }
        public Task<IReadOnlyList<T>> WriteAsync<T>(string name, string sql, object? parameters, CancellationToken token, CommandType type = CommandType.Text) =>
            throw new InvalidOperationException("No new outer transaction");
        public Task<IReadOnlyList<T>> ExecuteNonAtomicAsync<T>(string name, string sql, object? parameters, CancellationToken token, CommandType type = CommandType.Text)
        {
            Dispatch(token); return Task.FromResult<IReadOnlyList<T>>([JsonSerializer.Deserialize<T>("{\"Id\":71,\"CandidateId\":71,\"Responded\":1}")!]);
        }
        public Task<DatabaseNonQueryResult> ExecuteProcedureAsync(string name, string procedure, ImmutableArray<DatabaseProcedureParameter> parameters, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            if (name == "Links.Check") return Task.FromResult(new DatabaseNonQueryResult(Guid.NewGuid(), -1, [new("@ReturnValue", 0)]));
            Dispatch(token); return Task.FromResult(new DatabaseNonQueryResult(Guid.NewGuid(), -1, Outputs));
        }
        private void Dispatch(CancellationToken token)
        { token.ThrowIfCancellationRequested(); Writes++; if (FailWrite) throw new IOException("Controlled lost response"); AfterWrite?.Invoke(); }
    }
}

public sealed partial class SharedMembershipBoundaryTests
{
    [Fact]
    public async Task Receipt54NormalMembershipResponseSurvivesLateCancelAnd35SecondSql()
    {
        using var caller = new CancellationTokenSource(); var clock = new SqlBudget53Tests.ManualClock(); int receipts = 0;
        var db = new Boundary { AfterWrite = caller.Cancel, AfterDispatchRead = token =>
        { Assert.Equal(CancellationToken.None, token); using var sql = DatabaseAwareDeadline.SuspendForDatabase(); clock.Advance(TimeSpan.FromSeconds(35)); receipts++; } };
        var result = await new SqlSharedFolderStore(db, db).ChangeMembershipsAsync(Folder, [new(1, Folder.Membership, true)], caller.Token);
        Assert.Equal(1, result!.Added); Assert.Single(db.Dispatches); Assert.Equal(1, receipts);
    }
}

public sealed partial class NativeArchiveMutationTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Receipt54LocalJournalHangIsFiniteAndOwnerDrains(bool abort)
    {
        var ports = new Ports { FailingCheck = abort ? 2 : 0, Refusal = abort ? DocumentSaveIssue.Denied : DocumentSaveIssue.None,
            JournalWait = async (phase, token) =>
            { if (phase == (abort ? "Aborted" : "Confirmed")) { Assert.True(token.CanBeCanceled); await Task.Delay(Timeout.Infinite, token); } } };
        var request = ports.Request(NativeArchiveMutationKind.DocumentDelete); var service = ports.Service();
        try
        {
            var result = await service.ExecuteAsync(request, default).WaitAsync(TimeSpan.FromSeconds(22));
            Assert.Equal(abort ? NativeArchiveMutationOutcome.Rejected : NativeArchiveMutationOutcome.Unknown, result.Outcome);
            Assert.Equal(abort ? "Accepted" : "DispatchIntent", ports.Entry!.Phase);
            Assert.Equal(abort ? 0 : 1, ports.Writes);
            await service.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(3));
        }
        finally { await service.DisposeAsync(); }
    }

    [Theory]
    [InlineData(NativeArchiveMutationKind.DocumentDelete)]
    [InlineData(NativeArchiveMutationKind.ElectronicFormDelete)]
    [InlineData(NativeArchiveMutationKind.Merge)]
    public async Task Receipt54SqlAndLocalJournalHaveSeparateBudgetsAfterLateCancel(NativeArchiveMutationKind kind)
    {
        using var caller = new CancellationTokenSource(); var clock = new SqlBudget53Tests.ManualClock(); int reads = 0, journals = 0;
        var ports = new Ports { AfterWrite = caller.Cancel, AfterDispatchRead = token =>
        { Assert.Equal(CancellationToken.None, token); reads++; return SqlBudget53Tests.Sql(clock, token, default); }, JournalWrite = (phase, token) =>
        { if (phase == "Confirmed") { Assert.True(reads > 0); Assert.True(token.CanBeCanceled); Assert.False(token.IsCancellationRequested); journals++; } } };
        await using var service = ports.Service(); var result = await service.ExecuteAsync(ports.Request(kind), caller.Token);
        Assert.Equal(NativeArchiveMutationOutcome.ServerConfirmed, result.Outcome); Assert.Equal(1, ports.Writes);
        Assert.Equal(kind == NativeArchiveMutationKind.Merge ? 2 : 1, reads); Assert.Equal(1, journals);
    }

    [Fact]
    public async Task Receipt54OwnerCloseDrainsIndependentPendingConfirmation()
    {
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var ports = new Ports { AfterDispatchRead = async token =>
        { Assert.Equal(CancellationToken.None, token); entered.SetResult(); await release.Task.WaitAsync(TimeSpan.FromSeconds(3)); } };
        var service = ports.Service(); var work = service.ExecuteAsync(ports.Request(NativeArchiveMutationKind.DocumentDelete), default);
        try
        {
            await entered.Task.WaitAsync(TimeSpan.FromSeconds(3)); var closing = service.DisposeAsync().AsTask();
            Assert.False(closing.IsCompleted); release.SetResult();
            Assert.Equal(NativeArchiveMutationOutcome.ServerConfirmed, (await work).Outcome);
            await closing.WaitAsync(TimeSpan.FromSeconds(3)); Assert.Equal(1, ports.Writes);
        }
        finally { release.TrySetResult(); await service.DisposeAsync(); }
    }

    [Fact]
    public async Task Receipt54SqlFailureKeepsDispatchFenceAndDoesNotReplay()
    {
        var ports = new Ports { AfterDispatchRead = _ => throw new IOException("Controlled SQL receipt failure") };
        var request = ports.Request(NativeArchiveMutationKind.DocumentDelete); await using var service = ports.Service();
        Assert.Equal(NativeArchiveMutationOutcome.Unknown, (await service.ExecuteAsync(request, default)).Outcome);
        Assert.Equal("DispatchIntent", ports.Entry!.Phase);
        Assert.Equal(NativeArchiveMutationOutcome.Unknown, (await service.ExecuteAsync(request, default)).Outcome); Assert.Equal(1, ports.Writes);
    }
}

public sealed partial class NativeImageDeletionTests
{
    [Fact]
    public async Task Receipt54ImageAbortLocalJournalHangIsFiniteAndGateIsReleased()
    {
        var ports = new Ports { FailingCheck = 2, Refusal = DocumentSaveIssue.Denied,
            JournalWait = async (phase, token) => { if (phase == "Aborted") { Assert.True(token.CanBeCanceled); await Task.Delay(Timeout.Infinite, token); } } };
        var service = ports.Boundary(); var request = ports.Request();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => service.DeleteImageOnceAsync(request, default).WaitAsync(TimeSpan.FromSeconds(18)));
        Assert.Equal("Accepted", ports.Entry!.Phase); Assert.Equal(0, ports.Writes);
        // A historical accepted entry is uncertain, but the owning gate must no longer be held.
        Assert.False((await service.DeleteImageOnceAsync(request, default).WaitAsync(TimeSpan.FromSeconds(3))).IsComplete);
        Assert.Equal(0, ports.Writes);
    }

    [Fact]
    public async Task Receipt54ImageSqlConfirmationSurvivesLateCancelBeforeBoundedJournal()
    {
        using var caller = new CancellationTokenSource(); var clock = new SqlBudget53Tests.ManualClock(); int reads = 0, journals = 0;
        var ports = new Ports { AfterWrite = caller.Cancel, AfterDispatchRead = token =>
        { Assert.Equal(CancellationToken.None, token); using var sql = DatabaseAwareDeadline.SuspendForDatabase(); clock.Advance(TimeSpan.FromSeconds(35)); reads++; },
            JournalWrite = (phase, token) => { if (phase == "Confirmed") { Assert.Equal(1, reads); Assert.True(token.CanBeCanceled); journals++; } } };
        var result = await ports.Boundary().DeleteImageOnceAsync(ports.Request(), caller.Token);
        Assert.True(result.IsComplete); Assert.Equal(1, ports.Writes); Assert.Equal(1, journals);
    }

    [Fact]
    public async Task Receipt54ImageSqlFailureRetainsFenceAndReleasesOwnedGate()
    {
        var ports = new Ports { AfterDispatchRead = _ => throw new IOException("Controlled SQL receipt failure") };
        var request = ports.Request(); var service = ports.Boundary();
        Assert.False((await service.DeleteImageOnceAsync(request, default)).IsComplete);
        Assert.Equal("DispatchIntent", ports.Entry!.Phase);
        Assert.False((await service.DeleteImageOnceAsync(request, default).WaitAsync(TimeSpan.FromSeconds(3))).IsComplete);
        Assert.Equal(1, ports.Writes);
    }
}
