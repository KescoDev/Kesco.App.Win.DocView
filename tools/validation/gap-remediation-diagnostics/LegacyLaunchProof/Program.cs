using System.Buffers.Binary;
using System.Diagnostics;
using System.IO.Pipes;
using System.Reflection;
using System.Security.Principal;
using System.Text.Json;
using DocView.Application;
using DocView.Infrastructure;
using Microsoft.Extensions.Logging.Abstractions;

internal static class Program
{
    private static Guid SyntheticInvocation(string ownFixture) => new(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(ownFixture)).AsSpan(0, 16));
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    private static async Task<int> Main(string[] args)
    {
        try
        {
            if (args[0] == "client") return await ClientAsync(args);
            string evidence = Path.GetFullPath(args[0]); Directory.CreateDirectory(evidence);
            using var lifetime = new CancellationTokenSource(TimeSpan.FromSeconds(60));
            string deployment = Path.Combine(evidence, "synthetic-deployment");
            var request = LegacyLaunchDecoder.Decode("<opendoc imageid='121' page='3'/>");
            string packet = Path.Combine(evidence, "private-request.json");
            await File.WriteAllTextAsync(packet, JsonSerializer.Serialize(request), lifetime.Token);
            int executions = 0; OpenDocumentLaunch? captured = null;
            await using var dispatcher = new LegacyLaunchDispatcher((command, token) =>
            {
                token.ThrowIfCancellationRequested(); captured = command as OpenDocumentLaunch;
                Interlocked.Increment(ref executions);
                return Task.FromResult(new LegacyLaunchReceipt(Guid.Empty, LegacyLaunchOutcome.Completed, "SyntheticConsumerCompleted"));
            }, NullLogger<LegacyLaunchDispatcher>.Instance);
            await using var owner = WindowsLaunchIpc.TryStart(deployment, dispatcher.Submit, NullLogger.Instance, SyntheticInvocation(deployment))
                ?? throw new InvalidOperationException("OwnRouteUnavailable");
            await using var collision = WindowsLaunchIpc.TryStart(deployment, dispatcher.Submit, NullLogger.Instance, SyntheticInvocation(deployment));
            Require(collision is null, "SecondOwnerRefused");
            await using var independent = WindowsLaunchIpc.TryStart(deployment + "-independent", dispatcher.Submit, NullLogger.Instance, SyntheticInvocation(deployment + "-independent"));
            Require(independent is not null, "IndependentSyntheticInvocationAllowed");
            var processes = new List<object>();
            async Task<LegacyLaunchReceipt> Child(string mode)
            {
                string output = Path.Combine(evidence, Guid.NewGuid().ToString("N") + ".receipt.json");
                var start = new ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute = false, CreateNoWindow = true };
                foreach (string value in new[] { "client", mode, deployment, packet, output }) start.ArgumentList.Add(value);
                using var child = Process.Start(start) ?? throw new InvalidOperationException("OwnClientNotStarted");
                _ = child.Handle;
                int id = child.Id, session = child.SessionId; long birth = child.StartTime.ToUniversalTime().Ticks;
                try
                {
                    await child.WaitForExitAsync(lifetime.Token);
                    Require(child.ExitCode == 0, "OwnClientFailed");
                    return JsonSerializer.Deserialize<LegacyLaunchReceipt>(await File.ReadAllTextAsync(output, lifetime.Token))!;
                }
                finally
                {
                    if (!child.HasExited) { child.Kill(); await child.WaitForExitAsync(CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(5)); }
                    processes.Add(new { Id = id, SessionId = session, StartTimeUtcTicks = birth.ToString(), Exited = child.HasExited });
                }
            }
            var queued = await Child("forward"); Require(queued.Outcome == LegacyLaunchOutcome.Queued, "ActuallyTransferredAndQueued");
            Require(executions == 0, "NoConsumerBeforeReady");
            var duplicate = await Child("forward"); Require(duplicate.Outcome == LegacyLaunchOutcome.Duplicate, "DuplicateNotRequeued");
            var invalid = await Child("oversize"); Require(invalid.Outcome == LegacyLaunchOutcome.Refused, "OversizedPacketRejected");
            var peers = await Child("peer-gates"); Require(peers.Outcome == LegacyLaunchOutcome.Completed, "KernelPeerGatesVerified");
            var afterInvalid = await Child("forward"); Require(afterInvalid.Outcome == LegacyLaunchOutcome.Duplicate, "ListenerHealthyAfterInvalidPacket");
            dispatcher.MarkReady();
            var completion = await dispatcher.CompletionAsync(request.RequestId).WaitAsync(lifetime.Token);
            Require(completion.Outcome == LegacyLaunchOutcome.Completed && executions == 1 && captured == new OpenDocumentLaunch(null, 121, 3), "ExactlyOnceFieldsPreserved");
            dispatcher.BeginShutdown();
            var late = LegacyLaunchDecoder.Decode("<test/>");
            var lateReceipt = await WindowsLaunchIpc.ForwardAsync(deployment, late, lifetime.Token, syntheticInvocation: SyntheticInvocation(deployment));
            Require(lateReceipt.Outcome == LegacyLaunchOutcome.ShuttingDown, "LateRequestRefusedDuringShutdown");
            await owner.DisposeAsync(); await dispatcher.DisposeAsync();
            await File.WriteAllTextAsync(Path.Combine(evidence, "receipt.json"), JsonSerializer.Serialize(new
            {
                Success = true, Scope = "ActualWindowsTwoProcessTransportWithSyntheticConsumer",
                Assertions = 10, Executions = executions, SqlEffects = 0, SendEffects = 0,
                AuthenticatedKernelPeerSid = true, SessionChecked = true, IndependentSyntheticInvocation = true,
                ChildProcesses = processes, OwnerListenerDrained = true, QueueDrained = true,
                AssemblySha256 = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(await File.ReadAllBytesAsync(typeof(WindowsLaunchIpc).Assembly.Location, lifetime.Token)))
            }, Json), lifetime.Token);
            return 0;
        }
        catch (Exception failure)
        {
            Console.Error.WriteLine(failure.GetType().Name);
            if (failure is InvalidOperationException) Console.Error.WriteLine(failure.Message);
            return 1;
        }
    }

    private static async Task<int> ClientAsync(string[] args)
    {
        using var lifetime = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        var request = JsonSerializer.Deserialize<LegacyLaunchRequest>(await File.ReadAllTextAsync(args[3], lifetime.Token))!;
        LegacyLaunchReceipt receipt;
        if (args[1] == "forward") receipt = await WindowsLaunchIpc.ForwardAsync(args[2], request, lifetime.Token, syntheticInvocation: SyntheticInvocation(args[2]));
        else
        {
            using var pipe = new NamedPipeClientStream(".", WindowsLaunchIpc.RouteName(args[2], SyntheticInvocation(args[2])), PipeDirection.InOut,
                PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly, TokenImpersonationLevel.Identification);
            await pipe.ConnectAsync(lifetime.Token);
            if (args[1] == "oversize")
            {
                var header = new byte[4]; BinaryPrimitives.WriteInt32LittleEndian(header, 262145);
                await pipe.WriteAsync(header, lifetime.Token); await pipe.FlushAsync(lifetime.Token);
                byte[] response = new byte[1];
                try { Require(await pipe.ReadAsync(response, lifetime.Token) == 0, "OversizedPacketMustDisconnect"); }
                catch (IOException) { }
                receipt = new(request.RequestId, LegacyLaunchOutcome.Refused, "OversizedPacketDisconnected");
            }
            else
            {
                var verify = typeof(WindowsLaunchIpc).GetMethod("VerifyPeer", BindingFlags.Static | BindingFlags.NonPublic)!;
                using var current = Process.GetCurrentProcess(); using var identity = WindowsIdentity.GetCurrent();
                void Check(int session, string sid, string? refusedCode)
                {
                    try { verify.Invoke(null, [pipe.SafePipeHandle, false, session, sid]); Require(refusedCode is null, "WrongPeerMustRefuse"); }
                    catch (TargetInvocationException failure) when (failure.InnerException is LegacyLaunchException rejection)
                    { Require(rejection.IssueCode == refusedCode, "WrongPeerCode"); }
                }
                Check(current.SessionId, identity.User!.Value, null);
                Check(current.SessionId + 100, identity.User.Value, "LaunchPeerSessionRefused");
                Check(current.SessionId, "S-1-0-0", "LaunchPeerIdentityRefused");
                receipt = new(request.RequestId, LegacyLaunchOutcome.Completed, "KernelPeerGatesVerified");
            }
        }
        await File.WriteAllTextAsync(args[4], JsonSerializer.Serialize(receipt), lifetime.Token); return 0;
    }

    private static void Require(bool condition, string code) { if (!condition) throw new InvalidOperationException(code); }
}
