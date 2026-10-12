using DocView.Application;
using DocView.Domain;
using DocView.Presentation.Core;
using DocView.Simulation;
using Microsoft.Extensions.Logging.Abstractions;

internal sealed class SignatureFixture : IAsyncDisposable, IDocumentSignatureStore, ISignatureDocumentPreparation, IDocumentSignatureInteraction
{
    private readonly WorkHistoryViewModel history;
    private readonly DocumentSignatureService service;
    private readonly SignaturePostCommitService followups;
    internal int Reads, Writes;
    internal SignatureFixture()
    {
        var stand = new SimulatedArchiveReader();
        var work = new WorkBatchService(stand, NullLogger<WorkBatchService>.Instance);
        var read = new MessageReadService(stand, NullLogger<MessageReadService>.Instance);
        service = new(this, NullLogger<DocumentSignatureService>.Instance);
        followups = new(service, read, work, NullLogger<SignaturePostCommitService>.Instance);
        history = new(new(work, messages: read));
    }
    internal DocumentSignaturesViewModel Create(DocumentSignatureScope scope, int employee) =>
        new(service, followups, this, this, history, scope, employee, NullLogger<DocumentSignaturesViewModel>.Instance);
    public Task<DocumentSignatureSnapshot?> ReadAsync(DocumentSignatureScope scope, CancellationToken token)
    {
        token.ThrowIfCancellationRequested(); Reads++;
        var at = new DateTime(2026, 10, 12, 9, 0, 0, DateTimeKind.Utc);
        var sign = new DocumentPropertySignature(71, scope.ImageId, 2, 1, at, 0, null, null, null, null, null, null);
        var property = new DocumentPropertySnapshot(scope.DocumentId, 1, new(1, "Fixture", "", DateOnly.FromDateTime(at), false, ""), at,
            1, 1, at, at, [], [sign], false, true, 0, DocumentPropertyFields.All);
        DocumentSignatureSnapshot result = new(scope, property, "fixture-content", "fixture-finance", 0,
            [new(-1, 1, 1, at, null, "Создан", "Создатель", "Создатель", false),
             new(0, 1, 1, at, null, "Изменён", "Редактор", "Редактор", false),
             new(71, 2, 1, at, DocumentSignatureKind.Primary, "Подписан", "Фактический подписант", "Представляемый сотрудник с длинным именем", true)],
            [new(1, "Фактический подписант"), new(2, "Представляемый сотрудник")], scope.ImageId is null ? (short)1 : (short)2);
        return Task.FromResult<DocumentSignatureSnapshot?>(result);
    }
    public Task<DocumentSignatureReceipt> AddAsync(DocumentSignatureSnapshot expected, DocumentSignatureIntent intent, CancellationToken token)
    { Writes++; throw new InvalidOperationException("FixtureNativeWriteForbidden"); }
    public Task<DocumentSignatureReceipt> RemoveAsync(DocumentSignatureSnapshot expected, int signatureId, bool removeConfirmationTransactions, CancellationToken token)
    { Writes++; throw new InvalidOperationException("FixtureNativeWriteForbidden"); }
    public Task<string?> ReadMessageTextAsync(DocumentSignatureScope scope, DocumentSignatureKind kind, CancellationToken token) => Task.FromResult<string?>(null);
    public Task<bool> PrepareAsync(DocumentSignatureScope scope, CancellationToken token) => Task.FromResult(false);
    public Task<DocumentSignatureIntent?> ChooseAsync(DocumentSignatureSnapshot snapshot, DocumentSignatureKind kind, CancellationToken token) => Task.FromResult<DocumentSignatureIntent?>(null);
    public Task<DocumentSignatureRemovalChoice> ConfirmRemoveAsync(DocumentSignatureSnapshot snapshot, DocumentSignatureRow row, CancellationToken token) => Task.FromResult(new DocumentSignatureRemovalChoice(false, false));
    public Task OpenMessageAsync(int documentId, string text, CancellationToken token) => throw new InvalidOperationException("FixtureMessageForbidden");
    public ValueTask DisposeAsync() => history.DisposeAsync();
}
