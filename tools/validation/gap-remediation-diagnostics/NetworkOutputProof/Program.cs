using System.Collections.Immutable;
using System.Security.Cryptography;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text.Json;
using DocView.Application;
using DocView.Domain;
using DocView.Infrastructure;

internal static class Program
{
    private static readonly List<string> checks = [];
    private static string evidence = "", directory = "", local = "", worker = "";
    private static async Task<int> Main(string[] args)
    {
        if (args.Length == 2 && args[0] == "--native-network-output-worker") return await NetworkDiskOutputWorker.RunAsync(args[1]);
        evidence = args[0]; string own = "agent-b-output-" + Guid.NewGuid().ToString("N");
        worker = args.Length > 1 ? args[1] : Environment.ProcessPath!;
        local = Path.Combine(@"C:\docView_migration\TestArchive\SmbSaveSimulator", own); Directory.CreateDirectory(local);
        directory = @"\\localhost\DocViewMigration_SaveSim\" + own; int exit = 1; string? failure = null;
        try { await RunAsync(); exit = 0; }
        catch (Exception error) { failure = error.GetType().Name; Console.Error.WriteLine(error is InvalidOperationException ? error.Message : failure); }
        finally
        {
            File.WriteAllText(Path.Combine(evidence, "network-output.json"), JsonSerializer.Serialize(new
            { Success = exit == 0, Checks = checks, FailureType = failure, OwnFixture = own, SharedAclChanged = false,
              InfrastructureSha256 = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(typeof(NetworkDiskOutputPublisher).Assembly.Location))) }, new JsonSerializerOptions { WriteIndented = true }));
        }
        return exit;
    }
    private static async Task RunAsync()
    {
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException();
        await using var publisher = new NetworkDiskOutputPublisher(worker);
        await using var destination = await publisher.RegisterDestinationAsync(directory, true);
        byte[] bytes = Enumerable.Range(0, 65536).Select(index => (byte)(index % 251)).ToArray();
        string source = Path.Combine(evidence, "source.bin"); await File.WriteAllBytesAsync(source, bytes);
        var first = await PublishAsync(publisher, destination.Destination, source, "copy", DiskOutputCollisionIntent.CopyName);
        Require(first.Status == DiskOutputStatus.Published && await SameBytes(Path.Combine(local, first.File!.LogicalFileName), bytes), "PhysicalSmbBytesMatchPinnedFinishedSource");
        var collision = await PublishAsync(publisher, destination.Destination, source, "copy", DiskOutputCollisionIntent.CopyName);
        Require(collision.Status == DiskOutputStatus.Published && collision.File!.LogicalFileName == "copy_copy_1.bin", "ExistingTargetGetsExplicitCopyName");
        var skipped = await PublishAsync(publisher, destination.Destination, source, "copy", DiskOutputCollisionIntent.Skip);
        Require(skipped.Status == DiskOutputStatus.Skipped && await SameBytes(Path.Combine(local, "copy.bin"), bytes), "SkipNeverChangesExistingTarget");
        var cancelled = await PublishAsync(publisher, destination.Destination, source, "copy", DiskOutputCollisionIntent.Cancel);
        Require(cancelled.Status == DiskOutputStatus.Cancelled, "CollisionCancelNeverPublishes");
        await using (var locked = new FileStream(Path.Combine(local, "copy.bin"), FileMode.Open, FileAccess.Read, FileShare.None))
        {
            var blocked = await PublishAsync(publisher, destination.Destination, source, "copy", DiskOutputCollisionIntent.Replace);
            Require(blocked.Issue == DiskOutputIssue.Locked, "ActualSmbSharingViolation32ClassifiedSeparatelyFromAcl");
        }
        await File.WriteAllBytesAsync(source, [4, 5, 6]);
        var replaced = await PublishAsync(publisher, destination.Destination, source, "copy", DiskOutputCollisionIntent.Replace);
        Require(replaced.Status == DiskOutputStatus.Published && await SameBytes(Path.Combine(local, "copy.bin"), [4, 5, 6]), "ExplicitReplacePublishesOnlyApprovedTarget");
        var target = new FileInfo(Path.Combine(local, "copy.bin")); var originalAcl = target.GetAccessControl(AccessControlSections.Access);
        var temporaryAcl = new FileSecurity(); temporaryAcl.SetSecurityDescriptorBinaryForm(originalAcl.GetSecurityDescriptorBinaryForm(), AccessControlSections.Access);
        var restoreAcl = new FileSecurity(); restoreAcl.SetSecurityDescriptorBinaryForm(originalAcl.GetSecurityDescriptorBinaryForm(), AccessControlSections.Access);
        temporaryAcl.AddAccessRule(new FileSystemAccessRule(WindowsIdentity.GetCurrent().User!, FileSystemRights.Delete, AccessControlType.Deny));
        try
        {
            target.SetAccessControl(temporaryAcl);
            var aclDenied = await PublishAsync(publisher, destination.Destination, source, "copy", DiskOutputCollisionIntent.Replace);
            Require(aclDenied.Issue == DiskOutputIssue.AccessDenied && await SameBytes(target.FullName, [4, 5, 6]), "ActualOwnedFileAcl5IsDistinctFromSharing32");
        }
        finally { target.SetAccessControl(restoreAcl); }
        var identityPreparation = Prepare(destination.Destination, "identity", DiskOutputCollisionIntent.CopyName);
        var identityOutput = (await publisher.PrepareAsync(identityPreparation, default)).Lease!; var identityArtifact = Artifact(identityPreparation, source);
        try
        {
            File.Move(source, Path.Combine(evidence, "source-renamed.bin")); await File.WriteAllBytesAsync(source, [9, 8, 7]);
            var pinned = await identityOutput.PublishAsync(identityArtifact, new Guard(), default);
            Require(pinned.Status == DiskOutputStatus.Published && await SameBytes(Path.Combine(local, "identity.bin"), [4, 5, 6]), "SourceRenameCannotRedirectPinnedFinishedBytes");
        }
        finally { await identityArtifact.ReleaseAsync(default); await identityOutput.ReleaseAsync(default); }
        await File.WriteAllBytesAsync(source, [4, 5, 6]);
        var denied = await PublishAsync(publisher, destination.Destination, source, "revoked", DiskOutputCollisionIntent.CopyName, new Guard(DiskOutputIssue.AccessDenied));
        Require(denied.Issue == DiskOutputIssue.AccessDenied && !File.Exists(Path.Combine(local, "revoked.bin")), "FinalRightsRevocationPreventsRename");
        using (var cancellation = new CancellationTokenSource())
        {
            var stopped = await PublishAsync(publisher, destination.Destination, source, "cancelled", DiskOutputCollisionIntent.CopyName, new Guard(cancel: cancellation), cancellation.Token);
            Require(stopped.Status == DiskOutputStatus.Cancelled && !File.Exists(Path.Combine(local, "cancelled.bin")), "CancellationBeforeCommitDrainsOwnWorkerAndStaging");
        }
        await using (var exhausted = new NetworkDiskOutputPublisher(worker, new(CollisionProbes: 1)))
        {
            await using var registered = await exhausted.RegisterDestinationAsync(directory, true);
            var result = await PublishAsync(exhausted, registered.Destination, source, "copy", DiskOutputCollisionIntent.CopyName);
            Require(result.Issue == DiskOutputIssue.CollisionExhausted, "CollisionBudgetEndsWithoutProtocolHang");
        }
        await using (var lost = new NetworkDiskOutputPublisher(worker, loseCommitReplyForTest: true))
        {
            await using var registered = await lost.RegisterDestinationAsync(directory, true);
            var preparation = Prepare(registered.Destination, "unconfirmed", DiskOutputCollisionIntent.CopyName);
            var output = (await lost.PrepareAsync(preparation, default)).Lease!;
            var artifact = Artifact(preparation, source);
            try
            {
                var unknown = await output.PublishAsync(artifact, new Guard(), default);
                Require(unknown.Status == DiskOutputStatus.Unknown && File.Exists(Path.Combine(local, "unconfirmed.bin")), "CommitBeforeAckRemainsUnknown");
                var duplicate = await output.PublishAsync(artifact, new Guard(), default);
                Require(duplicate.Issue == DiskOutputIssue.ProtocolViolation, "UnknownAttemptCannotPublishAgain");
                await RequireCleanupRefusal(output);
                var verified = await lost.ReconcileAsync(preparation.Request.OperationId, preparation.Item.ReviewedFacts.ItemId);
                Require(verified.Status == DiskOutputStatus.Published && await SameBytes(Path.Combine(local, verified.File!.LogicalFileName), [4, 5, 6]), "ExplicitReadOnlyReconcileUsesHeldRemoteFileIdAndHash");
            }
            finally { await artifact.ReleaseAsync(default); await output.ReleaseAsync(default); }
        }
        Require(!Directory.EnumerateFiles(local, ".docview-output-*.tmp").Any() && publisher.Counters.ActiveLeases == 0 && publisher.Counters.ReservedStagingBytes == 0, "OwnRemoteStagingAndReservationsReleased");
    }
    private static async Task RequireCleanupRefusal(IDiskOutputDestinationLease output)
    {
        try { await output.ReleaseAsync(default); throw new InvalidOperationException("UnknownCleanupWasAllowed"); }
        catch (DiskOutputFilesystemException error) when (error.Issue == DiskOutputIssue.CleanupRequired) { checks.Add("UnknownKeepsCleanupDebtUntilReconcile"); }
    }
    private static async Task<DiskPublicationOutcome> PublishAsync(NetworkDiskOutputPublisher publisher, DiskOutputDestination destination,
        string source, string name, DiskOutputCollisionIntent collision, Guard? guard = null, CancellationToken token = default)
    {
        var preparation = Prepare(destination, name, collision); var output = (await publisher.PrepareAsync(preparation, token)).Lease!;
        var artifact = Artifact(preparation, source);
        try { return await output.PublishAsync(artifact, guard ?? new(), token); }
        finally { await artifact.ReleaseAsync(default); await output.ReleaseAsync(default); }
    }
    private static FinishedDiskOutputArtifact Artifact(DiskOutputPreparationRequest preparation, string source)
    {
        var file = new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete, 65536, FileOptions.Asynchronous | FileOptions.SequentialScan);
        return FinishedDiskOutputArtifact.BorrowLocal(preparation, file, file.Length, _ => ValueTask.CompletedTask);
    }
    private static DiskOutputPreparationRequest Prepare(DiskOutputDestination destination, string name, DiskOutputCollisionIntent collision)
    {
        var rights = new OutputRights(true, true, true);
        var facts = new OutputItemFacts(Guid.NewGuid(), new LocalOutputSource(Guid.NewGuid(), OutputLocalProvenance.FreeFile), Guid.NewGuid(), 0, true, rights, rights);
        var item = new OutputSelectionItem(facts, true, new(name, null, true, name, true, 0, "bin"), OutputContentKind.OriginalFile, null, [], OutputPageChoice.All, []);
        var built = OutputPlanBuilder.Build(new(OutputTransport.Download, "Synthetic proof", [item]), [facts]);
        var plan = built.Plan ?? throw new InvalidOperationException("PlanInvalid"); var request = new DiskOutputRequest(Guid.NewGuid(), plan, destination, collision);
        return new(request, plan.Items.Single());
    }
    private static async Task<bool> SameBytes(string path, byte[] expected) => (await File.ReadAllBytesAsync(path)).SequenceEqual(expected);
    private static void Require(bool passed, string name) { if (!passed) throw new InvalidOperationException(name); checks.Add(name); }
    private sealed class Guard(DiskOutputIssue issue = DiskOutputIssue.None, CancellationTokenSource? cancel = null) : IDiskOutputReleaseGuard
    { public ValueTask<DiskOutputIssue> ReviewAsync(CancellationToken token) { cancel?.Cancel(); return ValueTask.FromResult(issue); } }
}
