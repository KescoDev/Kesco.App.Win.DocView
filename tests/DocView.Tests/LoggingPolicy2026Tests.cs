using System.Text.Json;
using DocView.Infrastructure;
using DocView.Application;
using Microsoft.Extensions.Logging;
using Serilog.Events;
using Serilog.Formatting.Json;
using Serilog.Parsing;
using Serilog.Core;
using System.Collections.Concurrent;

namespace DocView.Tests;

public sealed partial class LoggingPolicy2026Tests
{
    [Theory]
    [InlineData(true)] [InlineData(false)]
    public async Task SelectedModeReachesActualFileAndMailRemainsProtected(bool readable)
    {
        using var directory = new LoggingTests.TemporaryLogs();
        var terminal = new CaptureSink(); var mail = new CaptureMail();
        await using var provider = new JsonFileLoggerProvider(new DocViewLoggingOptions() { Directory=directory.Path,DisableAnonymization=readable,DebugConsole=true }, mail, testConsoleSink:terminal);
        using var factory = DocViewLoggingComposition.CreateFactory(provider);
        var logger = factory.CreateLogger("Mode");
        ClassifiedValue(logger,"Synthetic Classified Operator");
        logger.LogError(new IOException("SyntheticTable at C:/synthetic/operator; pwd=synthetic-secret"),
            "Failure {FilePath} {UserName} {Password} {ConnectionString}","C:/synthetic/operator","Synthetic Operator","synthetic-secret","Server=x;Database=y;Password=synthetic-secret");
        await provider.DisposeAsync(); string line=Assert.Single(directory.Lines,x=>x.Contains("Failure {FilePath}"));
        Assert.Equal(readable,line.Contains("synthetic-secret",StringComparison.Ordinal)); Assert.Equal(readable,line.Contains("Synthetic Operator",StringComparison.Ordinal));
        Assert.Equal(readable,line.Contains("SyntheticTable",StringComparison.Ordinal));
        using var record=JsonDocument.Parse(line); Assert.Equal(provider.ApplicationInstanceId,record.RootElement.GetProperty("Properties").GetProperty("ApplicationInstanceId").GetGuid());
        Assert.Contains(provider.ApplicationInstanceId.ToString("N"),provider.FilePath);
        if (readable)
        {
            using var classified = JsonDocument.Parse(Assert.Single(directory.Lines,value=>value.Contains("Classified mode",StringComparison.Ordinal)));
            Assert.Equal("Synthetic Classified Operator",classified.RootElement.GetProperty("Properties").GetProperty("Value").GetString());
        }
        else Assert.DoesNotContain("Synthetic Classified Operator",string.Join("\n",directory.Lines));
        string console = string.Join("\n",terminal.Events.Select(value=>value.RenderMessage()+string.Join(" ",value.Properties.Values)));
        string html = string.Join("\n",mail.Reports.Select(value=>value.ToHtml()));
        Assert.Equal(readable,console.Contains("Synthetic Operator",StringComparison.Ordinal));
        Assert.DoesNotContain("Synthetic Operator",html);
        Assert.Equal(readable,console.Contains("synthetic-secret",StringComparison.Ordinal)); Assert.DoesNotContain("synthetic-secret",html); Assert.NotEmpty(mail.Reports);
    }
    [Theory]
    [InlineData(1)] [InlineData(3)]
    public void RetentionIsBoundedAndOwnedUnknownAndLockedFilesRemainHonest(int days)
    {
        using var directory=new LoggingTests.TemporaryLogs(); var options=new DocViewLoggingOptions { Directory=directory.Path,RetentionDays=days };
        var clock=new Clock(); var day=DateOnly.FromDateTime(clock.GetLocalNow().DateTime);
        string run=DailyDirectoryFileSink.PrepareDay(options,day.AddDays(-days));
        string old=Path.Combine(run,"docview.jsonl"); File.WriteAllText(old,"synthetic");
        File.WriteAllText(Path.Combine(run,"operator.txt"),"keep");
        string unowned=Path.Combine(directory.Path,day.AddDays(-days-1).ToString("yyyy-MM-dd")); Directory.CreateDirectory(unowned);
        File.WriteAllText(Path.Combine(unowned,"docview.jsonl"),"unowned");
        var failures=new List<string>();
        using (var held=new FileStream(old,FileMode.Open,FileAccess.ReadWrite,FileShare.None))
        using (var sink=new DailyDirectoryFileSink(options,new JsonFormatter(),failures.Add,clock))
        { Assert.True(File.Exists(old)); Assert.Contains(failures,x=>x.StartsWith("LogRetentionFailure_",StringComparison.Ordinal)); }
        using(var sink=new DailyDirectoryFileSink(options,new JsonFormatter(),failures.Add,clock)) sink.CleanExpired();
        Assert.False(File.Exists(old)); Assert.True(File.Exists(Path.Combine(run,"operator.txt"))); Assert.True(File.Exists(Path.Combine(unowned,"docview.jsonl")));
    }
    [Fact]
    public void ClockChangesDoNotPreserveRecognizedOwnedFilesOlderThanSeventyTwoHours()
    {
        using var directory=new LoggingTests.TemporaryLogs(); var clock=new Clock();
        var options=new DocViewLoggingOptions { Directory=directory.Path }; var day=DateOnly.FromDateTime(clock.GetLocalNow().DateTime);
        string run=DailyDirectoryFileSink.PrepareDay(options,day);
        string file=Path.Combine(run,"docview.jsonl"); File.WriteAllText(file,"fixture"); File.SetLastWriteTimeUtc(file,clock.GetUtcNow().AddHours(-73).UtcDateTime);
        using var sink=new DailyDirectoryFileSink(options,new JsonFormatter(),_=>Assert.Fail("cleanup failed"),clock);
        Assert.False(File.Exists(file));
    }
    [Fact]
    public void LongRunningConsumerRotatesByOriginalEventDateAndCleansWithoutRestart()
    {
        using var directory=new LoggingTests.TemporaryLogs(); var clock=new Clock();
        var options=new DocViewLoggingOptions { Directory=directory.Path,RetentionDays=1 };
        var failures=new List<string>(); using var sink=new DailyDirectoryFileSink(options,new JsonFormatter(),failures.Add,clock);
        var template=new MessageTemplateParser().Parse("Synthetic date");
        var first=DateOnly.FromDateTime(clock.GetLocalNow().DateTime);
        sink.Emit(new(clock.GetUtcNow(),LogEventLevel.Information,null,template,[]));
        clock.Now=clock.Now.AddDays(1); sink.Emit(new(clock.GetUtcNow(),LogEventLevel.Information,null,template,[])); sink.Dispose();
        Assert.False(File.Exists(DailyDirectoryFileSink.FirstPath(options,first)));
        Assert.True(File.Exists(DailyDirectoryFileSink.FirstPath(options,first.AddDays(1)))); Assert.Empty(failures);
    }
    [Theory]
    [InlineData(4)] [InlineData(14)] [InlineData(0)]
    public void InvalidRetentionCannotIncreaseEffectiveDays(int value)
    {
        Assert.Throws<ArgumentException>(()=>new DocViewLoggingOptions { RetentionDays=value }.Validate());
        using var directory=new LoggingTests.TemporaryLogs(); string file=Path.Combine(directory.Path,"config.json");
        File.WriteAllText(file,$"{{\"Logging\":{{\"RetentionDays\":{value}}}}}");
        var options=DocViewLoggingOptions.Load(file,_=>null); Assert.Equal(3,options.RetentionDays); Assert.Contains("LoggingConfigurationInvalid",options.Issues);
        options=DocViewLoggingOptions.Load("absent",name=>name=="DOCVIEW_LOG_RETENTION_DAYS" ? value.ToString() : null);
        Assert.Equal(3,options.RetentionDays); Assert.Contains("LoggingRetentionOverrideInvalid",options.Issues);
    }
    [Fact]
    public void DefaultsAndExplicitIndependentFlagsUseSingleMapping()
    {
        var defaults=DocViewLoggingOptions.Load("absent",_=>null); Assert.True(defaults.DisableAnonymization); Assert.True(defaults.ShowSqlNotifications); Assert.Equal(3,defaults.RetentionDays);
        using var directory=new LoggingTests.TemporaryLogs(); string file=Path.Combine(directory.Path,"config.json");
        File.WriteAllText(file,"""{"Logging":{"DisableAnonymization":false,"RetentionDays":1},"SqlErrors":{"ShowNotifications":false}}""");
        var options=DocViewLoggingOptions.Load(file,_=>null); Assert.False(options.DisableAnonymization); Assert.False(options.ShowSqlNotifications); Assert.Equal(1,options.RetentionDays);
        options=DocViewLoggingOptions.Load(file,name=>name switch { "DOCVIEW_LOG_DISABLE_ANONYMIZATION"=>"true", "DOCVIEW_SQL_SHOW_NOTIFICATIONS"=>"true", "DOCVIEW_LOG_RETENTION_DAYS"=>"3",_=>null });
        Assert.True(options.DisableAnonymization); Assert.True(options.ShowSqlNotifications); Assert.Equal(3,options.RetentionDays);
    }
    [Theory]
    [InlineData("Pwd")] [InlineData("Cookie")] [InlineData("AccessToken")] [InlineData("Passphrase")] [InlineData("PrivateKey")]
    public async Task ExplicitProtectedModeNeverAdmitsAuthenticationFieldValues(string key)
    {
        using var directory=new LoggingTests.TemporaryLogs(); await using var provider=new JsonFileLoggerProvider(new DocViewLoggingOptions { Directory=directory.Path,DisableAnonymization=false });
        using var scope=provider.CreateLogger("Authentication").BeginScope(new Dictionary<string,object?> { [key]="synthetic-auth-secret" });
        provider.CreateLogger("Authentication").LogError("Synthetic authentication failure"); await provider.DisposeAsync();
        Assert.DoesNotContain("synthetic-auth-secret",string.Join("\n",directory.Lines));
        Assert.Contains("synthetic-server",DiagnosticText.Protect("Could not reach server=synthetic-server"));
    }
    [Fact]
    public async Task JournalRootBelowJunctionCannotDeleteOrWriteItsTarget()
    {
        using var directory=new LoggingTests.TemporaryLogs();
        string target=Path.Combine(directory.Path,"owned-target"), link=Path.Combine(directory.Path,"owned-junction");
        Directory.CreateDirectory(target);
        using var process=new System.Diagnostics.Process();
        process.StartInfo.FileName="powershell.exe"; process.StartInfo.UseShellExecute=false; process.StartInfo.CreateNoWindow=true;
        foreach(string argument in new[] { "-NoProfile","-NonInteractive","-Command",
            "New-Item -ItemType Junction -Path '"+link.Replace("'","''")+"' -Target '"+target.Replace("'","''")+"' -ErrorAction Stop | Out-Null" }) process.StartInfo.ArgumentList.Add(argument);
        process.Start(); using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(10)); await process.WaitForExitAsync(timeout.Token);
        Assert.Equal(0,process.ExitCode);
        try
        {
            var clock=new Clock(); var actual=new DocViewLoggingOptions { Directory=Path.Combine(target,"logs") };
            string run=DailyDirectoryFileSink.PrepareDay(actual,DateOnly.FromDateTime(clock.GetLocalNow().DateTime).AddDays(-10));
            string file=Path.Combine(run,"docview.jsonl"); File.WriteAllText(file,"owned-target-fixture");
            var linked=actual with { Directory=Path.Combine(link,"logs") }; var failures=new List<string>();
            using var sink=new DailyDirectoryFileSink(linked,new JsonFormatter(),failures.Add,clock);
            Assert.Contains("LogRetentionLinkedRoot",failures); Assert.True(File.Exists(file));
            Assert.Throws<IOException>(()=>DailyDirectoryFileSink.PrepareDay(linked,DateOnly.FromDateTime(clock.GetLocalNow().DateTime)));
            Assert.Equal("owned-target-fixture",File.ReadAllText(file));
        }
        finally
        {
            Assert.StartsWith(Path.GetFullPath(directory.Path)+Path.DirectorySeparatorChar,Path.GetFullPath(link),StringComparison.OrdinalIgnoreCase);
            Directory.Delete(link,recursive:false);
        }
    }
    private sealed class Clock : TimeProvider
    { internal DateTimeOffset Now=new(2026,10,9,12,0,0,TimeSpan.Zero); public override DateTimeOffset GetUtcNow()=>Now; }
    [LoggerMessage(1992, LogLevel.Error, "Classified mode {Value}")]
    private static partial void ClassifiedValue(ILogger logger, [PersonalLogData] string value);
    private sealed class CaptureSink : ILogEventSink
    { internal readonly ConcurrentQueue<LogEvent> Events=new(); public void Emit(LogEvent value)=>Events.Enqueue(value); }
    private sealed class CaptureMail : IErrorEmailTransport
    { internal readonly ConcurrentQueue<ErrorEmailReport> Reports=new(); public Task SendAsync(ErrorEmailReport report,CancellationToken token) { Reports.Enqueue(report); return Task.CompletedTask; } }
}
