using System.IO;
using System.Security.Cryptography;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DocView.Application;
using DocView.Domain;
using DocView.Infrastructure;
using DocView.Simulation;

namespace DocView.B15B18.GuiProof;

internal static partial class Program
{
    private static async Task CompletionNetworkAsync()
    {
        phase = "Completion.NetworkFixture";
        const string share = @"\\localhost\DocViewMigration_SaveSim";
        Require(await File.ReadAllTextAsync(Path.Combine(share, ".docview-smb-stand")) == "DOCVIEW-SMB-SAVE-SIM-v1", "AuthorizedSmbMarker");
        string scope = Path.Combine(share, "agent-a-incoming-" + Guid.NewGuid().ToString("N"));
        Require(!Directory.Exists(scope), "FreshSmbScope");
        Directory.CreateDirectory(scope);
        var owned = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        string Own(string name) { string path = Path.Combine(scope, name); owned.Add(path); return path; }
        byte[] pixels = [20, 70, 200, 255, 80, 200, 40, 255, 180, 40, 30, 255, 255, 255, 255, 255];
        var bitmap = BitmapSource.Create(2, 2, 96, 96, PixelFormats.Bgra32, null, pixels, 8);
        bitmap.Freeze();
        foreach (var item in new (string Name, BitmapEncoder Encoder)[]
            { ("valid.png", new PngBitmapEncoder()), ("valid.jpg", new JpegBitmapEncoder()), ("valid.tif", new TiffBitmapEncoder()) })
        {
            item.Encoder.Frames.Add(BitmapFrame.Create(bitmap));
            using var output = File.Create(Own(item.Name)); item.Encoder.Save(output);
        }
        // Existing synthetic PDF emitter; no business or downloaded content.
        var pdfRequest = new PrintRequest(Guid.NewGuid(), 7, "NO-SPOOL", 1,
            PrintOrientation.Portrait, PrintScale.Fit, new(0, 0, 0, 0), false, [], Selection(OutputTransport.Print, true));
        var pdfAdapter = new SyntheticPrintPdfAdapter(new SimulatedDeliveryEndpoint(), root);
        await pdfAdapter.SubmitAsync(new RasterPreparation(pdfRequest), default);
        var pdf = await File.ReadAllBytesAsync(pdfAdapter.ResolveOutput(pdfRequest.IntentId));
        await File.WriteAllBytesAsync(Own("valid.pdf"), pdf);
        byte[] png = await File.ReadAllBytesAsync(Path.Combine(scope, "valid.png"));
        for (int index = 0; index < 101; index++) await File.WriteAllBytesAsync(Own($"page-{index:D3}.png"), png);
        await File.WriteAllBytesAsync(Own("corrupted.tif"), [73, 73, 42, 0, 255, 255, 255, 127]);
        var hashes = new Dictionary<string, byte[]>();
        foreach (string path in owned) hashes.Add(path, SHA256.HashData(await File.ReadAllBytesAsync(path)));
        DirectoryInfo? repository = new(AppContext.BaseDirectory);
        while (repository is not null && !File.Exists(Path.Combine(repository.FullName, "AGENTS.md"))) repository = repository.Parent;
        Require(repository is not null, "WorkerRepositoryLocated");
        string worker = Path.Combine(repository!.FullName, "tools", "validation", "completion-a-2026-10-08", "IncomingHost", "bin", "Release", "net10.0", "win-x64", "DocView.Completion.IncomingHost.exe");
        Require(File.Exists(worker), "FreshIncomingWorkerExists");
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(40));
        try
        {
            await using (var source = new IsolatedNetworkIncomingFileSource(worker, scope, IncomingFolderKind.SystemFolder, Guid.NewGuid()))
            {
                phase = "Completion.NetworkPaging";
                var first = await source.ListAsync(null, deadline.Token);
                var second = await source.ListAsync(first.Continuation, deadline.Token);
                Require(first.Items.Length == 100 && second.Items.Length == 6 && second.Continuation is null
                    && first.Items.Select(x => x.RelativeName).Intersect(second.Items.Select(x => x.RelativeName)).Count() == 0, "NetworkKeysetPaging");
                phase = "Completion.NetworkHeldBytes";
                foreach (string name in new[] { "valid.png", "valid.jpg", "valid.tif", "valid.pdf" })
                {
                    var file = await source.FindAsync(name, deadline.Token) ?? throw new ProofAssertion("NetworkFileMissing");
                    await using var read = await ReadyAsync(source, file, deadline.Token);
                    using var copied = new MemoryStream(); await read.Content.CopyToAsync(copied, deadline.Token);
                    Require(SHA256.HashData(copied.ToArray()).SequenceEqual(hashes[Path.Combine(scope, name)]), "NetworkCopiedBytesMatchOriginal");
                    bool writeBlocked = false;
                    try { using var writer = new FileStream(Path.Combine(scope, name), FileMode.Open, FileAccess.Write, FileShare.ReadWrite); }
                    catch (IOException) { writeBlocked = true; }
                    Require(writeBlocked, "RemoteOriginalHeldAgainstWrites");
                }
                phase = "Completion.NetworkReplacement";
                var locked = await source.FindAsync("page-001.png", deadline.Token) ?? throw new ProofAssertion("NetworkFileMissing");
                using (var writer = new FileStream(Path.Combine(scope, locked.RelativeName), FileMode.Open, FileAccess.Write, FileShare.Read))
                {
                    try { await using var ignored = await source.OpenReadyAsync(locked, deadline.Token); throw new ProofAssertion("LockedNetworkCaptureAccepted"); }
                    catch (DeliveryRefusalException error) when (error.Issue == DeliveryIssue.Busy) { }
                }
                await using (var ready = await ReadyAsync(source, locked, deadline.Token))
                    Require(ready.Content.Length == locked.Length, "NetworkReadyAfterWriterClose");
                var stale = await source.FindAsync("page-000.png", deadline.Token) ?? throw new ProofAssertion("NetworkFileMissing");
                await File.WriteAllBytesAsync(Path.Combine(scope, stale.RelativeName), [1, 2, 3]);
                try { await using var ignored = await source.OpenReadyAsync(stale, deadline.Token); throw new ProofAssertion("StaleNetworkCaptureAccepted"); }
                catch (DeliveryRefusalException error) when (error.Issue == DeliveryIssue.SourceChanged) { }
                // The protocol refusal must not poison ordinary subsequent operations.
                Require((await source.FindAsync("valid.png", deadline.Token)) is not null, "NetworkSourceReusableAfterRefusal");
                await File.WriteAllBytesAsync(Path.Combine(scope, stale.RelativeName), png);
                phase = "Completion.NetworkWatcher";
                using var watchLifetime = CancellationTokenSource.CreateLinkedTokenSource(deadline.Token);
                await using var changes = source.ChangesAsync(watchLifetime.Token).GetAsyncEnumerator();
                Task<bool> changed = changes.MoveNextAsync().AsTask();
                await File.WriteAllBytesAsync(Own("watch.png"), png);
                Require(await changed.WaitAsync(TimeSpan.FromSeconds(5)), "NetworkWatcherInvalidation");
                watchLifetime.Cancel();
                phase = "Completion.NetworkClose";
            }
            foreach (var item in hashes)
                Require(SHA256.HashData(await File.ReadAllBytesAsync(item.Key)).SequenceEqual(item.Value), "OriginalHashPreserved");
            passed.Add("Actual UNC worker: 106-file paging, PNG/JPEG/TIFF/PDF exact held bytes, source write exclusion, writer-lock refusal/reuse, stale refusal, watcher, graceful close and original hashes");
        }
        finally
        {
            // Never recurse or clean any pre-existing/shared files. Unique scope and explicit owned names only.
            foreach (string path in owned)
            {
                Require(Path.GetDirectoryName(path) == scope, "OwnedNetworkCleanupScope");
                File.Delete(path);
            }
            Directory.Delete(scope, false);
        }
    }

    private static async Task<IIncomingFileRead> ReadyAsync(IIncomingFileSource source, IncomingFile file, CancellationToken token)
    {
        for (int attempt = 0; attempt < 15; attempt++)
        {
            try { return await source.OpenReadyAsync(file, token); }
            catch (DeliveryRefusalException error) when (error.Issue == DeliveryIssue.Busy) { await Task.Delay(100, token); }
        }
        throw new ProofAssertion("NetworkReadinessDeadline");
    }
}
