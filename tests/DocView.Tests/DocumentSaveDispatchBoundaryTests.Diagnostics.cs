using System.Text.Json;
using DocView.Infrastructure;
using DocView.Domain;
using DocView.Application;
using Microsoft.Extensions.Logging;

namespace DocView.Tests;

public sealed partial class DocumentSaveDispatchBoundaryTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task PostCommitFinalizationFailureRetainsConfirmedPrefixAndSafeCauseWithoutTreatingTheSaveAsRolledBack(bool expected)
    {
        using var directory = new LoggingTests.TemporaryLogs();
        await using var sink = new JsonFileLoggerProvider(new DocViewLoggingOptions { Directory = directory.Path, DisableAnonymization = false });
        using var factory = new LoggerFactory([sink]);
        var request = Request() with { Fax = new(101, true) };
        var time = new DateTime(2026, 10, 8, 0, 0, 0, DateTimeKind.Utc);
        var properties = new DocumentPropertySnapshot(41, 1, request.Intent.Properties.Values, time, 1, 1, time, time,
            [], [], false, true, 0, DocumentPropertyFields.All);
        var image = new DocumentImageMetadata(51, 41, time, 1, time, 1, 0, time, 1, "PDF", 2, 100, null, "");
        var probe = new DocumentSaveProbe(new(41, 51), 1, new(Guid.NewGuid(), EditingOutputFormat.Pdf, 2, 100, new string('A', 64)),
            true, DocumentSaveRequiredSteps.None, DocumentSaveBackend.NativeArchive, image, 51, properties);
        var store = new FailingFaxFinalizationStore(expected);
        var finalizer = new DocumentSaveFinalization(store, factory.CreateLogger<DocumentSaveFinalization>());
        var failure = await Assert.ThrowsAsync<DocumentSaveFinalizationException>(() => finalizer.CompleteAsync(request, probe, default));
        Assert.Equal(DocumentSaveRequiredSteps.PropertiesAndPersons, failure.Completed);
        Assert.Equal(expected ? DocumentSaveIssue.Denied : DocumentSaveIssue.DependencyFailed, failure.Issue);
        Assert.Equal(1, store.Persons); Assert.Equal(1, store.Associations);
        Assert.Equal(new(41, 51), probe.Identities); Assert.True(probe.ContentConfirmed);
        await sink.DisposeAsync();
        string all = string.Join('\n', directory.Lines);
        Assert.DoesNotContain("private-server-path", all); Assert.DoesNotContain("private-contact", all);
        var faultEvents = directory.Lines.Where(line => line.Contains("Archive save dependency", StringComparison.Ordinal)).ToArray();
        Assert.Equal(expected ? 0 : 1, faultEvents.Length);
        if (!expected)
        {
            using var entry = JsonDocument.Parse(Assert.Single(faultEvents));
            Assert.Equal(request.OperationId, entry.RootElement.GetProperty("Properties").GetProperty("OperationId").GetGuid());
            Assert.Contains(nameof(FailingFaxFinalizationStore.AssociateFaxAsync), all);
            Assert.Contains(nameof(IOException), all); Assert.Contains(nameof(InvalidOperationException), all);
        }
        Assert.Contains("PropertiesAndPersons", all);
        Assert.Null(sink.LastWriteError); Assert.False(sink.ShutdownTimedOut);
    }

    private sealed class FailingFaxFinalizationStore(bool expected) : IDocumentSaveFinalizationStore
    {
        internal int Persons, Associations;
        public Task<DocumentSaveFinalizationStep> SetPersonsAsync(DocumentSaveRequest request, DocumentSaveIdentities identities,
            DocumentPropertySnapshot snapshot, CancellationToken token)
        { Persons++; return Task.FromResult(new DocumentSaveFinalizationStep(DocumentSaveIssue.None, snapshot)); }
        public Task<DocumentSaveFinalizationStep> EnsureLinkAsync(DocumentSaveRequest request, DocumentSaveIdentities identities,
            DocumentPropertySnapshot snapshot, DocumentSaveLink link, CancellationToken token) => throw new InvalidOperationException();
        public Task<DocumentSaveFinalizationStep> AssociateFaxAsync(DocumentSaveRequest request, DocumentSaveIdentities identities,
            DocumentPropertySnapshot snapshot, CancellationToken token)
        {
            Associations++;
            if (expected) throw new DocumentSaveOperationException(DocumentSaveIssue.Denied);
            throw new IOException("private-server-path", new InvalidOperationException("private-contact"));
        }
    }

    [Fact]
    public async Task SaveAndRecoveryShareOriginalCorrelationWithNestedProvidersWithoutAnotherDispatch()
    {
        using var directory = new LoggingTests.TemporaryLogs();
        await using var sink = new JsonFileLoggerProvider(new DocViewLoggingOptions { Directory = directory.Path, DisableAnonymization = false });
        using var factory = new LoggerFactory([sink]);
        var provider = factory.CreateLogger("Fake.NativeProvider");
        var ports = new Ports { Observe = step => provider.LogInformation(new EventId(3980), "Native test boundary {Step}", step) };
        var request = Request();
        await using (var saves = ports.Coordinator(factory.CreateLogger<DocumentSaveCoordinator>()))
        {
            var result = await saves.SubmitAsync(request, default);
            Assert.Equal(DocumentSaveOutcome.OutcomeUnknown, result.Outcome);
            await saves.RecoverAsync(request.OperationId, default);
            Assert.Equal(1, ports.Dispatches);
        }
        await sink.DisposeAsync();
        var nested = directory.Lines.Where(line => line.Contains("Native test boundary", StringComparison.Ordinal)).ToArray();
        Assert.Equal(2, nested.Length);
        foreach (string line in nested)
        {
            using var entry = JsonDocument.Parse(line);
            Assert.Equal(request.OperationId, entry.RootElement.GetProperty("Properties").GetProperty("OperationId").GetGuid());
        }
        string all = string.Join('\n', directory.Lines);
        Assert.Contains("DispatchIntent", all); Assert.Contains("OutcomeUnknown", all); Assert.Contains("Recover", all);
        Assert.DoesNotContain("Synthetic lost response", all);
        Assert.Null(sink.LastWriteError); Assert.False(sink.ShutdownTimedOut);
    }
}
