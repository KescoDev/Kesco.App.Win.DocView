using System.Security.Cryptography;
using System.Text.Json;
using DocView.Application;
using DocView.Domain;
using DocView.Infrastructure;

internal static class Program
{
    private static readonly List<string> checks = [];
    private static async Task<int> Main(string[] args)
    {
        if (args.Length == 3 && args[0] == "--native-incoming-worker") return await IncomingFileWorker.RunAsync(args[1], args[2]);
        string evidence = Path.GetFullPath(args[0]); string name = "agent-b-scan-" + Guid.NewGuid().ToString("N");
        string local = Path.Combine(@"C:\docView_migration\TestArchive\SmbSaveSimulator", name);
        string remote = @"\\localhost\DocViewMigration_SaveSim\" + name;
        Directory.CreateDirectory(local); bool success = false; string? failure = null;
        try
        {
            using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(90)); var token = deadline.Token;
            foreach (string file in new[] { "scan_20261007153045.pdf", "malformed.pdf", "synthetic.tif", "excluded.jpg", "excluded.tiff" })
                await File.WriteAllBytesAsync(Path.Combine(local, file), [1, 2, 3], token);
            await using var scanner = new DirectoryIncomingFileSource(local, IncomingFolderKind.Scanner, Guid.NewGuid());
            var localPage = await scanner.ListAsync(null, token);
            Require(localPage.Items.Length == 3, "LocalScannerOriginalPdfTifFormats");
            var parsed = localPage.Items.Single(file => file.RelativeName.StartsWith("scan_", StringComparison.Ordinal));
            Require(parsed.DisplayDate == new DateTime(2026, 10, 7, 15, 30, 45) && parsed.Description == "scan", "LocalOriginalScanMetadata");
            var fallback = localPage.Items.Single(file => file.RelativeName == "malformed.pdf");
            Require(fallback.DisplayDate == File.GetCreationTime(Path.Combine(local, "malformed.pdf")) && fallback.Description == "malformed", "LocalMalformedNameUsesOriginalLocalCreationFallback");
            await using var network = new IsolatedNetworkIncomingFileSource(Environment.ProcessPath!, remote, IncomingFolderKind.Scanner, Guid.NewGuid());
            var remotePage = await network.ListAsync(null, token);
            Require(remotePage.Items.Select(file => file.RelativeName).Order().SequenceEqual(localPage.Items.Select(file => file.RelativeName).Order()), "ActualSmbScannerFormatsMatchLocal");
            var remoteParsed = remotePage.Items.Single(file => file.RelativeName == parsed.RelativeName);
            Require(remoteParsed.DisplayDate == parsed.DisplayDate && remoteParsed.Description == parsed.Description, "ActualSmbScanMetadataMatchesLocal");
            var remoteFallback = remotePage.Items.Single(file => file.RelativeName == fallback.RelativeName);
            Require(remoteFallback.DisplayDate == fallback.DisplayDate && remoteFallback.Description == fallback.Description, "ActualSmbFallbackMatchesLocal");
            await using var changes = network.ChangesAsync(token).GetAsyncEnumerator(token);
            var changed = changes.MoveNextAsync().AsTask();
            // Starting MoveNext owns the real watch request. Existing file change is a hint only; this does not import it.
            await File.WriteAllBytesAsync(Path.Combine(local, "arrival_20261009120000.pdf"), [4, 5, 6], token);
            Require(await changed.WaitAsync(TimeSpan.FromSeconds(10)) && changes.Current.Kind == IncomingChangeKind.RescanRequired, "ActualSmbOwnedWatcherInvalidatesOnly");
            var after = await network.ListAsync(null, token);
            Require(after.Items.Length == 4 && after.Items.Any(file => file.Description == "arrival"), "ActualSmbAuthoritativeReconcileSeesArrival");
            await network.DisposeAsync(); await scanner.DisposeAsync();
            Require(true, "SourceAndOwnedNetworkWorkerDrain"); success = true;
        }
        catch (Exception error) { failure = error.GetType().Name; if (error is InvalidOperationException) Console.Error.WriteLine(error.Message); }
        finally
        {
            // Retain only this invocation's synthetic files/evidence. No shared fixture cleanup is performed.
            await File.WriteAllTextAsync(Path.Combine(evidence, "scanner.json"), JsonSerializer.Serialize(new
            {
                Success = success, Scope = "ActualLocalAndExistingAuthorizedSmbScannerSourcesNoImportOrSql",
                Checks = checks, FailureType = failure, OwnedFixtureDirectory = name,
                InfrastructureSha256 = Convert.ToHexString(SHA256.HashData(await File.ReadAllBytesAsync(typeof(IsolatedNetworkIncomingFileSource).Assembly.Location)))
            }, new JsonSerializerOptions { WriteIndented = true }));
        }
        return success ? 0 : 1;
    }
    private static void Require(bool condition, string code) { if (!condition) throw new InvalidOperationException(code); checks.Add(code); }
}
