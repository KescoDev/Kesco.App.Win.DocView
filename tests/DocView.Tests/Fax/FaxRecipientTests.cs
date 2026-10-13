using System.Data;
using System.Collections.Immutable;
using DocView.Application;
using DocView.DataAccess;
using DocView.Domain;
using DocView.Persistence.SqlServer;
using DocView.Presentation.Core;
using DocView.Simulation;
using DocView.Tests.Mail;
using System.Security.Cryptography;
using System.Text.Json;

namespace DocView.Tests.Fax;

/// <summary>Directory SQL recording, real chooser state and existing delivery workflow on controlled ports only.</summary>
public sealed class FaxRecipientTests
{
    internal static FaxRecipient Contact(int id = 21) => new(id, 91, null, "Синтетический адресат", "+3725550123", "Тест", 30, 3);

    [Fact]
    public async Task PersonRolePrefixPagingIsBoundedParameterizedAndUnicodeWithNoWrites()
    {
        var database = new Database(); var provider = new SqlFaxRecipientReader(database);
        database.Rows = Enumerable.Range(1, 51).Select(id => new SqlFaxRecipientReader.Row(id, 91, null, "Имя", "+3725550123", null, 30, 3)).Cast<object>().ToArray();
        var result = await provider.SearchAsync(new(7, null, "И%_[~", 50), default);
        Assert.Equal(50, result.Items.Length); Assert.True(result.HasMore);
        var call = Assert.Single(database.Calls); SqlTokenAssert.Contains("dbo.vwКонтактыЛица", call.Sql);
        SqlTokenAssert.Contains("ROW_NUMBER() OVER", call.Sql); SqlTokenAssert.Contains("TOP(51)", call.Sql); SqlTokenAssert.Contains("Категория=3", call.Sql);
        SqlTokenAssert.DoesNotContain("OFFSET", call.Sql); SqlTokenAssert.DoesNotContain("UPDATE", call.Sql); SqlTokenAssert.DoesNotContain("DS_doc", call.Sql);
        Assert.Equal("И~%~_~[~~%", SqlBusinessAuditTests.Parameter(call.Parameters, "Prefix"));
        Assert.Equal(101, SqlBusinessAuditTests.Parameter(call.Parameters, "End"));
    }

    [Fact]
    public async Task EmptyDirectoryQueryAndWrongActorCannotStartAnUnboundedRead()
    {
        var database = new Database(); var provider = new SqlFaxRecipientReader(database);
        await Assert.ThrowsAsync<DeliveryRefusalException>(() => provider.SearchAsync(new(7, null, ""), default));
        await Assert.ThrowsAsync<DeliveryRefusalException>(() => provider.ReadAsync(0, 1, default)); Assert.Empty(database.Calls);
    }

    [Fact]
    public async Task OptionalLabelsAndEmptyFaxNumbersDoNotBreakPagingOrAdmitAnUndialableContact()
    {
        var database = new Database { Rows = [new SqlFaxRecipientReader.Row(1, 91, null, null, null, null, 30, 3),
            new SqlFaxRecipientReader.Row(2, 91, null, null, "+3725550123", null, 30, 3)] };
        var provider = new SqlFaxRecipientReader(database); var page = await provider.SearchAsync(new(7, 91, ""), default);
        Assert.Equal("#91", Assert.Single(page.Items).Name);
        database.Rows = [new SqlFaxRecipientReader.Row(1, 91, null, null, null, null, 30, 3)];
        Assert.Null(await provider.ReadAsync(7, 1, default));
        SqlTokenAssert.DoesNotContain("CategoryFROM", database.Calls.Last().Sql);
    }

    [Fact]
    public async Task DuplicateNumbersPreserveContactIdentitiesButDuplicateIdentityAndMalformedNumberRefuse()
    {
        var reader = new Reader { Page = new([Contact(), Contact(22)], false) }; var service = new FaxRecipientService(reader);
        Assert.Equal(2, (await service.SearchAsync(new(7, null, "Си"), default)).Items.Length);
        reader.Page = new([Contact(), Contact()], false);
        await Assert.ThrowsAsync<DeliveryRefusalException>(() => service.SearchAsync(new(7, null, "Си"), default));
        reader.Current = Contact() with { Number = "+372;CALL" };
        await Assert.ThrowsAsync<DeliveryRefusalException>(() => service.ConfirmAsync(7, reader.Current, default));
    }
    [Fact]
    public async Task LinkedContactSharedByTwoPeopleUsesCompositeIdentityAndExactPersonRevalidation()
    {
        var linked = Contact() with { PersonId = 92, PersonLinkId = 51 }; var reader = new Reader { Page = new([Contact(), linked], false) };
        var service = new FaxRecipientService(reader); Assert.Equal(2, (await service.SearchAsync(new(7, null, "Си"), default)).Items.Length);
        await Assert.ThrowsAsync<DeliveryRefusalException>(() => service.ConfirmAsync(7, linked, default));
        reader.Current = linked; Assert.Equal(92, (await service.ConfirmAsync(7, linked, default)).Contact.PersonId);
        var database = new Database { Rows = [new SqlFaxRecipientReader.Row(21, 92, 51, "Лицо", "+3725550123", null, 30, 3)] };
        Assert.NotNull(await new SqlFaxRecipientReader(database).ReadAsync(7, 21, default, 92));
        var call = Assert.Single(database.Calls); SqlTokenAssert.Contains("K.КодЛица=@PersonId", call.Sql);
        SqlTokenAssert.Contains("Л.Кличка AS Name", call.Sql); SqlTokenAssert.DoesNotContain("K.Кличка", call.Sql);
        Assert.Equal(92, SqlBusinessAuditTests.Parameter(call.Parameters, "PersonId"));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ChangedOrDeletedContactCannotConfirmOrAuthorize(bool deleted)
    {
        var reader = new Reader(); var service = new FaxRecipientService(reader); var selection = await service.ConfirmAsync(7, Contact(), default);
        reader.Current = deleted ? null : Contact() with { Number = "+3725550199" };
        Assert.False(await service.AuthorizeAsync(selection, default));
        var error = await Assert.ThrowsAsync<DeliveryRefusalException>(() => service.ConfirmAsync(7, Contact(), default));
        Assert.Equal(DeliveryIssue.SourceChanged, error.Issue);
    }

    [Fact]
    public async Task LocalOfficeNumberRequiresOriginalResolverAndCapturesResolvedDestination()
    {
        var reader = new Reader { Current = Contact() with { Number = "50123" } };
        await Assert.ThrowsAsync<DeliveryRefusalException>(() => new FaxRecipientService(reader).ConfirmAsync(7, reader.Current, default));
        var resolver = new Numbers(); var service = new FaxRecipientService(reader, resolver);
        var capture = await service.ConfirmAsync(7, reader.Current, default); Assert.Equal("+3725550123", capture.DialNumber);
        resolver.Value = "+3725550199"; Assert.False(await service.AuthorizeAsync(capture, default));
    }

    [Fact]
    public async Task OfficeConversionUsesOnlySeparatelyInjectedUserRoleAndCapturedWorkstation()
    {
        var database = new Database { Rows = ["3725550123"] }; var resolver = new SqlFaxDialNumberResolver(database, 7, "fixture-workstation");
        Assert.Null(await resolver.ResolveAsync(8, "50123", default)); Assert.Empty(database.Calls);
        Assert.Equal("+3725550123", await resolver.ResolveAsync(7, "50123", default));
        var call = Assert.Single(database.Calls); SqlTokenAssert.Contains("fn_НомерНабора2НомерМеждународный(@НомерНабора, null, @СетевоеИмя)", call.Sql);
        var workstation = Assert.IsType<Dapper.DbString>(SqlBusinessAuditTests.Parameter(call.Parameters, "СетевоеИмя"));
        Assert.True(workstation.IsAnsi); Assert.Equal("fixture-workstation", workstation.Value);
    }

    [Fact]
    public async Task ChooserHighlightDoesNotConfirmAndChangedContactClearsChoice()
    {
        var reader = new Reader(); await using var vm = new FaxRecipientViewModel(new(reader), 7);
        vm.Prefix = "Си"; await vm.SearchAsync(); vm.Select(Contact()); Assert.True(vm.CanConfirm); Assert.Null(vm.Result);
        reader.Current = null; await vm.ConfirmAsync(); Assert.Null(vm.Result); Assert.Null(vm.Selected);
        reader.Current = Contact(); await vm.SearchAsync(); vm.Select(Contact()); await vm.ConfirmAsync(); Assert.NotNull(vm.Result);
    }

    [Fact]
    public async Task NewSearchSuppressesLateReplyAndCloseDrainsProvider()
    {
        var first = new TaskCompletionSource<FaxRecipientPage>(TaskCreationOptions.RunContinuationsAsynchronously);
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var reader = new Reader { Search = query => { if (query.Prefix == "old") { entered.TrySetResult(); return first.Task; } return Task.FromResult(new FaxRecipientPage([Contact(22)], false)); } };
        var vm = new FaxRecipientViewModel(new(reader), 7); vm.Prefix = "old"; var old = vm.SearchAsync(); await entered.Task;
        vm.Prefix = "new"; var latest = vm.SearchAsync(); first.SetResult(new([Contact()], false)); await Task.WhenAll(old, latest);
        Assert.Equal(22, Assert.Single(vm.Page!.Items).ContactId);
        await vm.DisposeAsync(); Assert.Null(vm.Page); Assert.Null(vm.Result);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ExistingFaxWorkflowRechecksRecipientAndDoesNotRedialAfterLoss(bool changeAtFinalAuthorization)
    {
        var reader = new Reader(); var recipients = new FaxRecipientService(reader);
        var capture = await recipients.ConfirmAsync(7, Contact(), default);
        var row = FaxWorkflowTests.Row(); var endpoint = new SimulatedDeliveryEndpoint { Behavior = SimulatedDeliveryBehavior.AcceptThenLoseReply };
        var source = new SimulatedFaxWorkspace(7, [row], endpoint) { FileAvailable = true };
        var preparation = new Preparation(source, () => { if (changeAtFinalAuthorization) reader.Current = null; });
        await using var delivery = new DeliveryCoordinator(new SimulatedDeliveryAttemptStore()); var flow = new FaxSendWorkflow(delivery, preparation, source, recipients);
        var request = new FaxSendRequest(Guid.NewGuid(), 7, row.Id, row.Version, capture.Contact.Name, capture.DialNumber, "Fixture") { DirectoryRecipient = capture };
        var result = await flow.SubmitAsync(request, default);
        Assert.Equal(changeAtFinalAuthorization ? DeliveryState.NotStarted : DeliveryState.Unknown, result.State);
        await flow.SubmitAsync(request, default); Assert.Equal(changeAtFinalAuthorization ? 0 : 1, endpoint.Effects); Assert.Equal(0, source.Held);
    }
    [Fact]
    public async Task PreDirectoryJournalFingerprintRetainsOriginalUnknownIntentWithoutPreparationOrRedial()
    {
        var row = FaxWorkflowTests.Row(); var endpoint = new SimulatedDeliveryEndpoint(); var source = new SimulatedFaxWorkspace(7, [row], endpoint);
        var request = new FaxSendRequest(Guid.NewGuid(), 7, row.Id, row.Version, "Legacy fixture", "SIMULATOR", "Fixture");
        var originalJson = JsonSerializer.SerializeToUtf8Bytes(new { request.IntentId, request.ActorId, request.FaxId, request.Version, request.Recipient, request.Number, request.Subject });
        var originalFingerprint = Convert.ToHexString(SHA256.HashData(originalJson)); var store = new SimulatedDeliveryAttemptStore();
        Assert.True(await store.CreateAsync(new(request.IntentId, originalFingerprint, true, new(request.IntentId, DeliveryState.Unknown, DeliveryIssue.Unconfirmed)), default));
        await using var delivery = new DeliveryCoordinator(store); var flow = new FaxSendWorkflow(delivery, source, source);
        Assert.Equal(DeliveryState.Unknown, (await flow.SubmitAsync(request, default)).State); Assert.Equal(0, endpoint.Effects); Assert.Equal(0, source.Held);
    }

    [Fact]
    public async Task NativeChoiceCancelHasNoEffectAndMissingPersonRoleLeavesSaveMailAvailable()
    {
        var row = FaxWorkflowTests.Row(); var source = new SimulatedFaxWorkspace(7, [row], new());
        await using var delivery = new DeliveryCoordinator(new SimulatedDeliveryAttemptStore());
        await using var vm = new FaxViewModel(new(source, source, delivery), new(7, 1, FaxDirection.Incoming, false),
            save: (_, _) => Task.FromResult<DocumentSaveResult>(null!), composeMail: (_, _) => Task.CompletedTask);
        await vm.RefreshAsync(); vm.Select(row); Assert.False(vm.CanChooseRecipient); Assert.True(vm.CanSaveSelected); Assert.True(vm.CanComposeSelected);
        await using var choice = new FaxViewModel(new(source, source, delivery), vm.Request, recipients: new(new Reader()), chooseRecipient: (_, _) => Task.FromResult<FaxRecipientSelection?>(null));
        await choice.RefreshAsync(); choice.Select(row); await choice.ChooseRecipientAsync(); Assert.Null(choice.DirectoryRecipient); Assert.False(choice.CanSubmitSend); Assert.Equal(0, source.Mutations);
    }

    private sealed class Database : IDatabaseExecutor
    {
        internal object[] Rows = []; internal List<(string Sql, object? Parameters)> Calls = [];
        public Task<IReadOnlyList<T>> QueryAsync<T>(string name, string sql, object? parameters, CancellationToken token, CommandType type = CommandType.Text)
        { token.ThrowIfCancellationRequested(); Calls.Add((sql, parameters)); return Task.FromResult<IReadOnlyList<T>>(Rows.Cast<T>().ToArray()); }
    }
    private sealed class Reader : IFaxRecipientReader
    {
        internal FaxRecipient? Current = Contact(); internal FaxRecipientPage Page = new([Contact()], false);
        internal Func<FaxRecipientQuery, Task<FaxRecipientPage>>? Search;
        public Task<FaxRecipientPage> SearchAsync(FaxRecipientQuery query, CancellationToken token) => Search?.Invoke(query) ?? Task.FromResult(Page);
        public Task<FaxRecipient?> ReadAsync(int actorId, int contactId, CancellationToken token, int? personId = null) =>
            Task.FromResult(actorId == 7 && (!personId.HasValue || Current?.PersonId == personId) ? Current : null);
    }
    private sealed class Numbers : IFaxDialNumberResolver
    {
        internal string Value = "+3725550123";
        public Task<string?> ResolveAsync(int actorId, string number, CancellationToken token) => Task.FromResult<string?>(Value);
    }
    private sealed class Preparation(IFaxSendPreparation source, Action authorize) : IFaxSendPreparation
    {
        public ValueTask<IPreparedFax> PrepareAsync(FaxSendRequest request, CancellationToken token) => source.PrepareAsync(request, token);
        public ValueTask<bool> AuthorizeAsync(FaxSendRequest request, CancellationToken token) { authorize(); return source.AuthorizeAsync(request, token); }
    }
}
