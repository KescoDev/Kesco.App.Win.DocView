using System.Data;
using System.Diagnostics;
using System.IO;
using System.Text;
using DocView.Application;
using DocView.DataAccess;
using DocView.Domain;
using DocView.Infrastructure;
using DocView.Persistence.SqlServer;
using DocView.Presentation.Core;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

internal static partial class Program
{
    private static async Task SqlSamples()
    {
        var configuration = LegacyDatabaseConnections.Resolve()[LegacyDatabaseRole.Documents];
        var executor = new ReadOnlyExecutor(configuration.CreateExecutor(Logs.CreateLogger<SqlDatabaseExecutor>(), readOnlyMetadataProbe: true));
        var reader = new SqlDocumentContentReader(executor, Environment.MachineName);
        var signatures = new DocumentSignatureService(new SqlDocumentSignatureStore(executor), NullLogger<DocumentSignatureService>.Instance);
        foreach (int id in new[] { 119, 121, 122 })
        {
            for (int repeat = 0; repeat < 5; repeat++)
            {
                var context = new DocumentNodeContext(id);
                await using var renderer = new ProcessPageRenderer(Worker, NullLogger<ProcessPageRenderer>.Instance);
                var counted = new CountedViewer(renderer);
                await using var artworkWorker = new ProcessEditingArtifactProvider(Path.Combine(Root, $"sql-stamps-{id}-{repeat}"), Worker, reader, NullLogger<ProcessEditingArtifactProvider>.Instance);
                var overlays = new DocumentStampOverlayService(new SqlDocumentStampOverlayReader(executor), signatures,
                    NullLogger<DocumentStampOverlayService>.Instance, artworkWorker, new EmbeddedInternalMarkArtwork());
                var stampPages = new DocumentStampPageComposer(reader, signatures, overlays, NullLogger<DocumentStampPageComposer>.Instance);
                var catalog = new DocumentContentCatalog(reader, reader, counted, NullLogger<DocumentContentCatalog>.Instance, overlays: stampPages);
                await using var preview = new PreviewViewModel(catalog);
                async Task Measure(string phase, Func<Task> action, Func<bool> ready)
                {
                    long commands = Logs.CommandCount, decodes = counted.Decodes, opens = counted.PdfOpens; double sqlMs = Logs.SqlMs; var pdf = counted.PdfCosts;
                    var watch = Stopwatch.StartNew(); string? error = null;
                    try { await action(); } catch (Exception failure) { error = failure.GetType().Name; }
                    bool available = error is null && ready();
                    Samples.Add(new("SqlViewer" + id, preview.SelectedImage?.Format ?? "Unknown", phase, repeat, watch.Elapsed.TotalMilliseconds,
                        counted.Decodes - decodes, counted.PdfOpens - opens, 0, Logs.CommandCount - commands, 0, available, preview.Thumbnails?.CachedBytes ?? 0, Logs.SqlMs - sqlMs,
                        counted.PdfCosts.DocumentMs - pdf.DocumentMs, counted.PdfCosts.PageMs - pdf.PageMs, counted.PdfCosts.RasterMs - pdf.RasterMs));
                    if (!available) Results.Add(new { Name = "SqlReadOnlyGate", DocumentId = id, Phase = phase, Repeat = repeat, ExceptionType = error, Ready = false });
                }
                await Measure("ImageLoad", () => preview.SelectContextAsync(context, new(id, "stand", "", "", null, "", 0, null, default, default), Token), () => preview.Frame is not null);
                if (preview.SelectedImage is not { } image || preview.Frame is null) continue;
                int[] first = Enumerable.Range(0, Math.Min(4, image.Pages)).ToArray();
                bool Ready() => preview.Thumbnails?.Visible.Count == first.Length && preview.Thumbnails.Visible.All(p => p.Frame is not null);
                await Measure("ColdVisible", () => preview.LoadThumbnailsAsync(first, token: Token), Ready);
                if (image.Pages > 4) await Measure("Away", () => preview.LoadThumbnailsAsync(Enumerable.Range(4, Math.Min(4, image.Pages - 4)).ToArray(), token: Token), () => preview.Thumbnails!.Visible.All(p => p.Frame is not null));
                else await preview.LoadThumbnailsAsync([], token: Token);
                await Measure("WarmReturn", () => preview.LoadThumbnailsAsync(first, token: Token), Ready);
                await Measure("SameGroupResize", () => preview.LoadThumbnailsAsync(first, token: Token), Ready);
                if (image.Pages > 1) await Measure("NextPage", () => preview.ChangePageAsync(1), () => preview.PageIndex == 1 && preview.Frame is not null);
                await Measure("SignatureRead", async () => { await signatures.ReadAsync(new(context, id, image.ImageId), Token); }, () => true);
            }
            Console.WriteLine($"Read-only SQL document {id} measured");
        }
        Results.Add(new { Name = "ActualSqlCommandBudgets", Counts = Logs.Snapshot(), CountSemantics = "central executor event2415 on bound real SQL command; no connection failures counted; successful queries dispatched once, no retry" });
        var inventory = new StringBuilder("Operation,Role,CommandType,SqlSha256,Admissions,Classification\n");
        foreach (var entry in executor.Inventory.OrderBy(p => p.Key))
            inventory.AppendLine($"{entry.Value.Operation},DS_doc,{entry.Value.Type},{entry.Value.Hash},{entry.Value.Count},ReadOnly");
        File.WriteAllText(Path.Combine(Root, "query-inventory.csv"), inventory.ToString());
    }
    private sealed class ReadOnlyExecutor(INonTransactionalDatabaseExecutor inner) : INonTransactionalDatabaseExecutor
    {
        internal readonly Dictionary<string, (string Operation, string Hash, CommandType Type, long Count)> Inventory = [];
        public Task<IReadOnlyList<T>> QueryAsync<T>(string operation, string sql, object? values, CancellationToken ct, CommandType type = CommandType.Text)
        {
            // Only invoked provider reads are admitted; this probe exposes no write port.
            string hash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(sql)));
            string key = operation + ':' + hash;
            Inventory[key] = (operation, hash, type, Inventory.GetValueOrDefault(key).Count + 1);
            return inner.QueryAsync<T>(operation, sql, values, ct, type);
        }
        public Task<IReadOnlyList<T>> ExecuteNonAtomicAsync<T>(string operation, string sql, object? values, CancellationToken ct, CommandType type = CommandType.Text)
            => throw new NotSupportedException("Read-only B57 probe prohibits writes.");
    }
}
