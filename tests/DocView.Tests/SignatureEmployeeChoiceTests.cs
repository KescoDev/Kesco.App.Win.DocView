using DocView.Application;
using DocView.Domain;
using DocView.Infrastructure;
using DocView.Presentation.Core;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Tests;

/// <summary>Source MessageOnEndSign persistence ordering, frozen signer options, substitute restrictions and owned cancellation.</summary>
public sealed class SignatureEmployeeChoiceTests
{
    private sealed class Preferences : ISignaturePreferencesStore
    {
        internal int Writes; internal bool Last, Fail;
        internal Func<CancellationToken, Task>? BeforeWrite;
        public Task<bool> ReadMessageOnEndSignAsync(CancellationToken token) { token.ThrowIfCancellationRequested(); return Task.FromResult(Last); }
        public async Task WriteMessageOnEndSignAsync(bool value, CancellationToken token)
        { Writes++; if (BeforeWrite is not null) await BeforeWrite(token); token.ThrowIfCancellationRequested(); if (Fail) throw new IOException("Test unavailable preferences"); Last = value; }
    }
    private static SignaturePreferencesService Service(ISignaturePreferencesStore store) => new(store, NullLogger<SignaturePreferencesService>.Instance);
    private static SignatureEmployeeChoiceViewModel View(Preferences store, DocumentSignatureKind kind) => new(
        DocumentSignatureRulesTests.Review(kind == DocumentSignatureKind.Final ? null : 10, kind == DocumentSignatureKind.Final ? (short)1 : (short)2),
        kind, false, Service(store), NullLogger<SignatureEmployeeChoiceViewModel>.Instance);
    [Theory]
    [InlineData(DocumentSignatureKind.Primary, 0)]
    [InlineData(DocumentSignatureKind.Final, 1)]
    [InlineData(DocumentSignatureKind.Annul, 1)]
    public async Task OnlyFinalAndAnnulPersistExplicitMessageOptionBeforeReturningIntent(DocumentSignatureKind kind, int expectedWrites)
    {
        var preferences = new Preferences(); await using var view = View(preferences, kind); view.SendMessage = true;
        await view.ChooseCommand.ExecuteAsync(new SignatureEmployeeChoice(1, true));
        Assert.NotNull(view.Result); Assert.Equal(kind, view.Result.Kind); Assert.True(view.Result.SendMessage); Assert.True(view.Result.RemoveFromWork);
        Assert.Equal(expectedWrites, preferences.Writes); Assert.Equal(expectedWrites > 0, preferences.Last);
    }
    [Fact]
    public async Task InvalidOrSubstituteRemovalNeverBeginsPreferenceWrite()
    {
        var preferences = new Preferences(); await using var view = View(preferences, DocumentSignatureKind.Final);
        await view.ChooseCommand.ExecuteAsync(new SignatureEmployeeChoice(99)); await view.ChooseCommand.ExecuteAsync(new SignatureEmployeeChoice(2, true));
        Assert.Null(view.Result); Assert.Equal(0, preferences.Writes);
        await view.ChooseCommand.ExecuteAsync(new SignatureEmployeeChoice(2)); Assert.Equal(2, view.Result!.EmployeeForId);
    }
    [Fact]
    public async Task FailedPreferenceWriteCannotProduceSignatureIntent()
    {
        var preferences = new Preferences { Fail = true }; await using var view = View(preferences, DocumentSignatureKind.Final);
        await view.ChooseCommand.ExecuteAsync(new SignatureEmployeeChoice(1)); Assert.Null(view.Result); Assert.NotEmpty(view.Status); Assert.Equal(1, preferences.Writes);
    }
    [Fact]
    public async Task CloseWhilePersistingFreezesOptionsAndDrainsWithoutReturningChoice()
    {
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var preferences = new Preferences { BeforeWrite = async token => { entered.TrySetResult(); await Task.Delay(Timeout.Infinite, token); } };
        var view = View(preferences, DocumentSignatureKind.Final); view.SendMessage = true;
        var pending = view.ChooseCommand.ExecuteAsync(new SignatureEmployeeChoice(1)); await entered.Task.WaitAsync(TimeSpan.FromSeconds(2));
        view.SendMessage = false; Assert.True(view.SendMessage); Assert.Null(view.Result);
        await view.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(2)); await pending; Assert.Null(view.Result);
    }
    [Fact]
    public async Task LocalJsonUsesExplicitVersionBoundedInputAtomicReplacementAndDocumentedDefault()
    {
        string directory = Path.Combine(Path.GetTempPath(), "docview-signature-options-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(directory);
        string path = Path.Combine(directory, "options.json");
        try
        {
            using var store = new JsonSignaturePreferencesStore(path); var service = Service(store);
            Assert.False(await service.ReadAsync(default)); await service.WriteAsync(true, default); Assert.True(await service.ReadAsync(default));
            await service.WriteAsync(false, default); Assert.False(await service.ReadAsync(default)); Assert.Single(Directory.GetFiles(directory));
            await File.WriteAllTextAsync(path, "{\"Version\":99,\"MessageOnEndSign\":true}"); Assert.False(await service.ReadAsync(default));
            await File.WriteAllTextAsync(path, new string('x', 4097)); Assert.False(await service.ReadAsync(default));
        }
        finally { foreach (var file in Directory.GetFiles(directory)) File.Delete(file); Directory.Delete(directory); }
    }
}
