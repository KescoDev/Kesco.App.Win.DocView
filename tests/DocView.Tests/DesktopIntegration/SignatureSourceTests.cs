using DocView.Application;
using DocView.Presentation.Core;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Tests.DesktopIntegration;

public sealed class SignatureSourceTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ConfirmedSourceValueIsReturnedWithoutWriting(bool source)
    {
        var store = new Store { Value = source };
        var service = new SignaturePreferencesService(store, NullLogger<SignaturePreferencesService>.Instance, requireConfirmedRead: true);
        Assert.Equal(source, await service.ReadAsync(default)); Assert.Equal(0, store.Writes);
    }

    [Fact]
    public async Task ProductionReadFailureCannotBecomeFalseChoiceAndDoesNotWrite()
    {
        var store = new Store { Fail = true };
        var strict = new SignaturePreferencesService(store, NullLogger<SignaturePreferencesService>.Instance, requireConfirmedRead: true);
        await Assert.ThrowsAsync<IOException>(() => strict.ReadAsync(default));
        var optionalLocal = new SignaturePreferencesService(store, NullLogger<SignaturePreferencesService>.Instance);
        Assert.False(await optionalLocal.ReadAsync(default)); Assert.Equal(0, store.Writes);
    }

    [Fact]
    public async Task AlreadyPublishedSqlFailureRemainsVisibleWithoutAnotherPreferenceWarning()
    {
        var log = new CountingLog(); await using var model = new MessageSettingsViewModel(new FailedMessageSource(), log);
        await model.ReloadAsync(); Assert.True(model.RequiresReload); Assert.True(model.SqlDiagnosticPublished);
        Assert.Equal("Preferences.ReadFailed", model.Issue); Assert.Equal(0, log.Warnings);
    }

    private sealed class FailedMessageSource : IMessagePreferenceStore
    {
        public Task<MessagePreferences> ReadAsync(CancellationToken token) => Task.FromException<MessagePreferences>(new PublishedFailure());
        public Task<bool> SaveAsync(MessagePreferences original, MessagePreferences next, CancellationToken token) => throw new InvalidOperationException();
    }
    private sealed class PublishedFailure : Exception, ISqlDiagnosticFailure { public bool SqlDiagnosticPublished => true; }
    private sealed class CountingLog : ILogger
    {
        internal int Warnings;
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel level) => true;
        public void Log<TState>(LogLevel level, EventId id, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        { if (level >= LogLevel.Warning) Warnings++; }
    }

    private sealed class Store : ISignaturePreferencesStore
    {
        internal bool Value, Fail; internal int Writes;
        public Task<bool> ReadMessageOnEndSignAsync(CancellationToken token) => Fail ? Task.FromException<bool>(new IOException()) : Task.FromResult(Value);
        public Task WriteMessageOnEndSignAsync(bool value, CancellationToken token) { Writes++; Value = value; return Task.CompletedTask; }
    }
}
