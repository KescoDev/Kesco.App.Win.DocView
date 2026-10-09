using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Threading;
using DocView.Application;
using DocView.DataAccess;
using DocView.Infrastructure;
using DocView.Presentation.Wpf;
using Microsoft.Extensions.Logging;

internal static partial class Program
{
    private static int ProducerRun(string[] args,bool native)
    {
        var app=new System.Windows.Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
        var checks=new List<string>();string? failure=null;int admitted=0;
        var owner=new Window{Width=600,Height=250,Title="Owned runtime SQL producer proof",Content=new TextBlock{Text="Controlled read-only diagnostic check"}};
        var options=new DocViewLoggingOptions{Directory=Path.Combine(args[1],"Logs")};
        var logs=new JsonFileLoggerProvider(options);using var factory=DocViewLoggingComposition.CreateFactory(logs);
        var clock=new ProducerClock();using var session=SqlDiagnosticLogging.CreateSession(factory.CreateLogger("Runtime07.Producer"),options,clock);
        var diagnostics=new List<AdmittedSqlDiagnostic>();session.Notification+=value=>{admitted++;diagnostics.Add(value);};
        using var presenter=new SqlErrorNotificationPresenter(owner,session,()=>"en");
        app.Startup+=async(_,_)=>
        {
            try
            {
                using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(85));var token=timeout.Token;
                while(!File.Exists(args[0]))await Task.Delay(20,token);
                await using var endpoint=new RejectionEndpoint();
                var executors=new Dictionary<string,SqlDatabaseExecutor>();
                foreach(var role in new[]{LegacyDatabaseRole.Documents,LegacyDatabaseRole.Users,LegacyDatabaseRole.Persons})
                {
                    string key=LegacyDatabaseConnections.KeyFor(role);
                    var executor=native?LegacyDatabaseConnections.Resolve(role).CreateExecutor(factory.CreateLogger<SqlDatabaseExecutor>(),readOnlyMetadataProbe:true,diagnostics:session)
                        :new SqlDatabaseExecutor(endpoint.ConnectionString,factory.CreateLogger<SqlDatabaseExecutor>(),diagnostics:session,databaseKey:key);
                    executors.Add(key,executor);
                    if(native){var result=await executor.QueryAsync<int>("Runtime07.MetadataSelectOne","SELECT 1",null,token);Assert(result.Single()==1,key+".ReadOnlySelectOne");}
                }
                Task Fault(string key)=>FaultReadAsync(executors[key],native?"SELECT CONVERT(int, @Invalid)":"SELECT 1",new{Invalid="DocViewRuntimeControlledInvalid"},token);
                await Task.Run(()=>Fault("DS_doc"),token);
                await owner.Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ContextIdle);
                Assert(admitted==1&&!owner.IsVisible&&owner.OwnedWindows.Count==0,"RealProducerHiddenPendingRetained");
                owner.Show();await Wait(()=>owner.OwnedWindows.Count==1,token);
                Assert(owner.OwnedWindows.Cast<Window>().Single().Title== (native?"Database command failed":"Could not connect to the database"),"PendingResumedLowercaseLocale");
                owner.OwnedWindows.Cast<Window>().Single().Close();
                clock.Seconds=29;await Fault("DS_doc");await owner.Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ContextIdle);
                if(native)Assert(admitted==1&&owner.OwnedWindows.Count==0,"DismissDoesNotReset29SecondAdmission");
                else Assert(admitted==1 || diagnostics[0].Fingerprint!=diagnostics[^1].Fingerprint,"DistinctConnectionCausesStaySeparate");
                int at29=admitted;
                clock.Seconds=30;await Fault("DS_doc");await Wait(()=>owner.OwnedWindows.Count==1,token);
                if(native)Assert(admitted==2,"RealProducer30SecondReadmitted");
                else Assert(admitted>=at29,"ConnectionPhaseOwnedNotificationStillResponsive");
                int beforeRoles=admitted;
                await Task.WhenAll(Fault("DS_user"),Fault("DS_person"));
                Assert(admitted==beforeRoles+2,"IndependentSourceRolesAdmitted");
                if(native)
                {
                    int before=admitted;
                    await FaultReadAsync(executors["DS_doc"],"WAITFOR DELAY '00:00:06'; SELECT 1",null,token,"Runtime07.ControlledTimeout");
                    Assert(admitted==before+1&&diagnostics[^1].Diagnostic.Kind==SqlDiagnosticKind.Timeout,"RealSqlCommandTimeout");
                    before=admitted;using var voluntary=new CancellationTokenSource();
                    var cancelled=executors["DS_doc"].QueryAsync<int>("Runtime07.VoluntaryCancel","WAITFOR DELAY '00:00:06'; SELECT 1",null,voluntary.Token);
                    voluntary.Cancel();try{await cancelled;throw new InvalidOperationException("VoluntaryCancelNotObserved");}catch(OperationCanceledException){}
                    Assert(admitted==before,"VoluntaryCancellationNotDiagnosed");
                }
                owner.Hide();clock.Seconds=60;await Fault("DS_doc");await owner.Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ContextIdle);
                presenter.Dispose();owner.Show();await owner.Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ContextIdle);
                Assert(owner.OwnedWindows.Count==0,"CloseStopsPendingResume");
                using(var disabled=new SqlDiagnosticSession(value=>factory.CreateLogger("Runtime07.Disabled").LogError("Disabled UI diagnostic {DatabaseKey} {Kind}",value.Diagnostic.DatabaseKey,value.Diagnostic.Kind),x=>x,showNotifications:false))
                {
                    int shows=0;disabled.Notification+=_=>shows++;
                    var executor=new SqlDatabaseExecutor(endpoint.ConnectionString,factory.CreateLogger<SqlDatabaseExecutor>(),diagnostics:disabled);
                    await FaultReadAsync(executor,"SELECT 1",null,token);
                    Assert(shows==0,"DisabledUIStillLogsActualProducer");
                }
                await logs.DisposeAsync();Assert(!logs.ShutdownTimedOut&&logs.WriteFailureCount==0,"SingleLoggingPipelineDrained");
                Assert(Directory.GetFiles(options.Directory,"*.jsonl",SearchOption.AllDirectories).SelectMany(File.ReadLines).Any(x=>x.Contains("Disabled UI diagnostic")),"DisabledDiagnosticPersisted");
            }
            catch(Exception error){failure=error is InvalidOperationException?error.Message:error.GetType().Name;}
            finally{presenter.Dispose();session.Dispose();await logs.DisposeAsync();owner.Close();app.Shutdown();}
        };
        app.Run();File.WriteAllText(Path.Combine(args[1],"producer.json"),JsonSerializer.Serialize(new{Success=failure is null,Failure=failure,Checks=checks,Admitted=admitted,NativeMetadataProbe=native,DatabaseWrites=false,WorkstationDiscovery=false,Diagnostics=diagnostics.Select(x=>new{x.Diagnostic.DatabaseKey,x.Diagnostic.Kind,x.Diagnostic.Operation,x.Suppressed})}));return failure is null?0:1;
        void Assert(bool value,string label){if(!value)throw new InvalidOperationException(label);checks.Add(label);}
    }
    private static async Task FaultReadAsync(SqlDatabaseExecutor executor,string sql,object? parameters,CancellationToken token,string operation="Runtime07.ControlledRead")
    {
        try{await executor.QueryAsync<int>(operation,sql,parameters,token);throw new InvalidOperationException("ExpectedSqlProviderErrorMissing");}
        catch(DatabaseFailureException error){if(error.CommitOutcomeUnknown)throw new InvalidOperationException("ReadChangedOriginalFailureOutcome");}
    }
    private sealed class ProducerClock:TimeProvider
    {internal int Seconds;public override long TimestampFrequency=>1;public override long GetTimestamp()=>Seconds;}
    private sealed class RejectionEndpoint:IAsyncDisposable
    {
        private readonly TcpListener listener=new(IPAddress.Loopback,0);private readonly CancellationTokenSource lifetime=new();private readonly Task pump;
        internal string ConnectionString{get;}
        internal RejectionEndpoint(){listener.Start();ConnectionString=$"Server=tcp:127.0.0.1,{((IPEndPoint)listener.LocalEndpoint).Port};Database=fixture;Integrated Security=true;Encrypt=false;Connect Timeout=1;ConnectRetryCount=0;Pooling=false";pump=PumpAsync();}
        private async Task PumpAsync(){try{while(!lifetime.IsCancellationRequested){using var peer=await listener.AcceptTcpClientAsync(lifetime.Token);}}catch(OperationCanceledException)when(lifetime.IsCancellationRequested){}catch(SocketException)when(lifetime.IsCancellationRequested){}}
        public async ValueTask DisposeAsync(){lifetime.Cancel();listener.Stop();await pump;lifetime.Dispose();}
    }
}
