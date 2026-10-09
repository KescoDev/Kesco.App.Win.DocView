using System.Collections.Concurrent;
using DocView.Infrastructure;
using Microsoft.Extensions.Logging;
using Serilog.Core;
using Serilog.Events;

namespace DocView.Tests.RuntimeSettings;

public sealed class ConsoleSwitchTests
{
    [Fact]
    public async Task RuntimeSwitchUsesCommonProtectedSinkAndNeverWidensDiskLevelOrReopensAfterShutdown()
    {
        using var directory=new LoggingTests.TemporaryLogs();var console=new Capture();
        await using var provider=new JsonFileLoggerProvider(new(){Directory=directory.Path,Levels=new Dictionary<string,LogLevel>{{"Default",LogLevel.Warning}},DisableAnonymization=false},null,testConsoleSink:console);
        var logger=provider.CreateLogger("ControlledConsole");Assert.False(provider.ConsoleAvailable);Assert.False(logger.IsEnabled(LogLevel.Debug));
        Assert.True(await provider.SetConsoleEnabledAsync(true));Assert.True(logger.IsEnabled(LogLevel.Debug));
        logger.LogDebug("Explicit terminal detail {Password}","controlled-secret");
        await console.Seen.Task.WaitAsync(TimeSpan.FromSeconds(3));
        Assert.True(await provider.SetConsoleEnabledAsync(false));Assert.False(logger.IsEnabled(LogLevel.Debug));
        logger.LogWarning("Disk policy retained");await provider.DisposeAsync();
        Assert.False(await provider.SetConsoleEnabledAsync(true));Assert.DoesNotContain(directory.Lines,x=>x.Contains("terminal detail",StringComparison.Ordinal));
        Assert.Contains(directory.Lines,x=>x.Contains("Disk policy retained",StringComparison.Ordinal));
        Assert.DoesNotContain("controlled-secret",string.Join('\n',console.Events.Select(x=>x.RenderMessage())));
    }
    private sealed class Capture:ILogEventSink
    {
        internal ConcurrentBag<LogEvent> Events=[];internal TaskCompletionSource Seen=new(TaskCreationOptions.RunContinuationsAsynchronously);
        public void Emit(LogEvent value){Events.Add(value);Seen.TrySetResult();}
    }
}
