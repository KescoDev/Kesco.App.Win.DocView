using System.Security.Cryptography;
using System.Collections.Immutable;
using DocView.Application;
using DocView.Domain;
using DocView.ImagingFixtures;
using DocView.Infrastructure;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Logging;
using System.Text.Json;

namespace DocView.Tests;

/// <summary>Original A Return owner into real native TIFF preparation/private B13, with explicit simulated target authority.</summary>
[Collection("Decoder processes")]
public sealed class DocumentSaveUdcCompositionTests
{
    [Fact]
    public async Task MissingUdcDriverReportsProfilePhaseAndOriginalIntentBeforeReadingOrSavingCallback()
    {
        await using var scope = new Scope(); await scope.InitializeAsync();
        using var logs = new LoggingTests.TemporaryLogs();
        await using var sink = new JsonFileLoggerProvider(new DocViewLoggingOptions { Directory = logs.Path });
        using var logging = DocViewLoggingComposition.CreateFactory(sink);
        var callback = scope.Callback(0);
        var pending = new UdcPrintCapture(callback.IntentId, callback.DocumentId, 1, 0, DateTime.UtcNow,
            Path.Combine(Path.GetTempPath(), "DocView.exe")).ObserveJob(1, "private-udc-printer", 123);
        string missing = Path.Combine(scope.InputRoot, "missing-worker.exe");
        var inspector = new UdcCallbackInspector(new NativePrintProcess(missing), scope.Runtime.Artifacts,
            Path.Combine(Path.GetTempPath(), "DocView.exe"), logging.CreateLogger<UdcCallbackInspector>());
        await Assert.ThrowsAsync<DocumentSaveOperationException>(async () => await inspector.InspectAsync(pending,
            Path.Combine(Path.GetTempPath(), "Documents", pending.FileName), scope.Token));
        Assert.Equal(1, scope.Publications); Assert.Equal(scope.Hash, Hash(scope.Input)); await sink.DisposeAsync();
        string line = Assert.Single(logs.Lines, value => value.Contains("UdcCallbackInspectionFailed", StringComparison.Ordinal));
        using var record = JsonDocument.Parse(line); var fields = record.RootElement.GetProperty("Properties");
        Assert.Equal(callback.IntentId.ToString(), fields.GetProperty("OperationId").GetString());
        Assert.Equal("ReadProfile", fields.GetProperty("Step").GetString());
        Assert.Equal("Unavailable", fields.GetProperty("IssueCode").GetString());
        Assert.Equal("Warning", record.RootElement.GetProperty("Level").GetString());
        Assert.DoesNotContain(pending.FileName, line); Assert.DoesNotContain(pending.Printer, line);
        Assert.DoesNotContain(scope.InputRoot, line, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DurableReturnBarrierPrecedesOriginalSaveAndSurvivesRestartWithoutAnotherReview(bool cancelReview)
    {
        await using var scope = new Scope(); await scope.InitializeAsync();
        var callback = scope.Callback(0);
        callback = callback with { FileName = UdcPendingJob.CreateFileName(callback.IntentId, callback.DocumentId, 0) };
        var initialPrint = Printing.PrintWorkflowTests.Request(); var item = initialPrint.Selection.Items.Single();
        var print = initialPrint with
        {
            IntentId = callback.IntentId,
            ActorId = callback.ActorId,
            Selection = initialPrint.Selection with { Items = [item with { CapturedFacts = item.CapturedFacts with { Source = new ArchiveOutputSource(callback.DocumentId, 1) } }] }
        };
        string root = Path.Combine(scope.InputRoot, "udc-journal"); Directory.CreateDirectory(root);
        var store = new FileUdcJobStore(root);
        var capture = await store.PrepareAsync(print, new(print.IntentId, callback.DocumentId, 1, 0, DateTime.UtcNow,
            Path.Combine(Path.GetTempPath(), "DocView.exe")), scope.Token);
        await store.MarkDispatchedAsync(capture, scope.Token); await store.ObserveJobAsync(print.IntentId, callback.ActorId, 123, scope.Token);
        using var original = new FileStream(scope.Input, FileMode.Open, FileAccess.Read, FileShare.Read);
        await using var factory = new HeldUdcSaveRequestFactory(scope.Runtime.Artifacts, callback, original,
            DocumentSaveBackend.SimulatorArchive, (request, source, token) => cancelReview ? Task.FromResult<DocumentSaveRequest?>(null) : scope.ReviewAsync(request, source, token));
        await using (var lease = await store.AcquireReturnAsync(print.IntentId, callback.ActorId, scope.Token))
        {
            await using var workflow = new UdcReturnWorkflow(new UdcReturnAdmissionFactory(factory, lease), scope.Runtime.Saves);
            if (cancelReview)
            {
                await Assert.ThrowsAsync<DocumentSaveOperationException>(() => workflow.ReturnAsync(callback, scope.Token));
                Assert.False(lease.Capture.ReturnStarted); Assert.Equal(1, scope.Publications);
            }
            else
            {
                var task = workflow.ReturnAsync(callback, scope.Token); var receipt = await task;
                Assert.True(receipt.IsComplete); Assert.True(lease.Capture.ReturnStarted);
                Assert.Same(task, workflow.ReturnAsync(callback, scope.Token));
                Assert.Equal(2, scope.Publications); Assert.Equal(1, scope.Reviews);
            }
        }
        await factory.DisposeAsync(); Assert.True(original.CanRead);
        await using var recovered = await new FileUdcJobStore(root).AcquireReturnAsync(print.IntentId, callback.ActorId, scope.Token);
        Assert.Equal(!cancelReview, recovered.Capture.ReturnStarted);
        if (!cancelReview)
        {
            var receipt = await scope.Runtime.Saves.RecoverAsync(print.IntentId, scope.Token);
            Assert.True(receipt.IsComplete); Assert.Equal(callback.DocumentId, receipt.Identities!.DocumentId);
            Assert.Equal(2, scope.Publications); Assert.Equal(1, scope.Reviews);
        }
        Assert.Equal(scope.Hash, Hash(scope.Input));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task UdcReviewFailureRetainsOriginalOperationAndSafeCauseWithoutCallbackPayload(bool knownRefusal)
    {
        await using var scope = new Scope(); await scope.InitializeAsync();
        using var logs = new LoggingTests.TemporaryLogs();
        // This case verifies explicit redaction; the current default deliberately preserves readable diagnostics.
        await using var sink = new JsonFileLoggerProvider(new DocViewLoggingOptions { Directory = logs.Path, DisableAnonymization = false });
        using var logging = DocViewLoggingComposition.CreateFactory(sink);
        var capture = scope.Callback(0);
        using var original = new FileStream(scope.Input, FileMode.Open, FileAccess.Read, FileShare.Read);
        await using var factory = new HeldUdcSaveRequestFactory(scope.Runtime.Artifacts, capture, original,
            DocumentSaveBackend.SimulatorArchive, (_, _, _) => Task.FromException<DocumentSaveRequest?>(knownRefusal
                ? new DocumentSaveOperationException(DocumentSaveIssue.Denied)
                : new IOException("private-callback-payload", new InvalidOperationException("private-device-secret"))),
            logging.CreateLogger<HeldUdcSaveRequestFactory>());
        await Assert.ThrowsAnyAsync<Exception>(() => factory.CreateAsync(capture, scope.Token).AsTask());
        Assert.Null(factory.CapturedRequest); Assert.Equal(1, scope.Publications);
        await factory.DisposeAsync(); Assert.True(original.CanRead);
        await sink.DisposeAsync();
        string line = Assert.Single(logs.Lines, value => value.Contains("UdcSaveSourceFailure", StringComparison.Ordinal));
        using var record = JsonDocument.Parse(line);
        var fields = record.RootElement.GetProperty("Properties");
        Assert.Equal(capture.IntentId.ToString(), fields.GetProperty("OperationId").GetString());
        Assert.Equal("Create", fields.GetProperty("Step").GetString());
        Assert.Equal(knownRefusal ? "Denied" : "DependencyFailed", fields.GetProperty("IssueCode").GetString());
        Assert.Equal(knownRefusal ? "Warning" : "Error", record.RootElement.GetProperty("Level").GetString());
        if (!knownRefusal) { Assert.Contains("IOException", line); Assert.Contains("InvalidOperationException", line); }
        Assert.DoesNotContain(logs.Lines, value => value.Contains("private-callback-payload", StringComparison.Ordinal) ||
            value.Contains("private-device-secret", StringComparison.Ordinal) || value.Contains(scope.InputRoot, StringComparison.OrdinalIgnoreCase) ||
            value.Contains(capture.FileName, StringComparison.Ordinal));
        Assert.Contains(logs.Lines, value => value.Contains("ReleaseCapture", StringComparison.Ordinal) && value.Contains("Released", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(77)]
    public async Task InspectedReturnUsesOriginalTargetAndPrintedFormMappingWithoutReopeningSource(int printedForm)
    {
        await using var scope = new Scope(); await scope.InitializeAsync();
        var capture = scope.Callback(printedForm);
        using var original = new FileStream(scope.Input, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
        string retained = Path.Combine(scope.InputRoot, "retained.tif"); File.Move(scope.Input, retained); File.WriteAllText(scope.Input, "foreign replacement");
        await using var factory = new HeldUdcSaveRequestFactory(scope.Runtime.Artifacts, capture, original, DocumentSaveBackend.SimulatorArchive,
            async (callback, source, token) => await scope.ReviewAsync(callback, source, token));
        await using var workflow = new UdcReturnWorkflow(factory, scope.Runtime.Saves);
        var firstTask = workflow.ReturnAsync(capture, scope.Token); var first = await firstTask;
        Assert.True(first.IsComplete, $"{first.Outcome}/{first.Issue}"); Assert.False(first.CleanupRequired); Assert.False(first.CanCheckpointNativeSource);
        Assert.Same(firstTask, workflow.ReturnAsync(capture, scope.Token)); Assert.Equal(scope.DocumentId, first.Identities!.DocumentId);
        Assert.Equal(2, scope.Publications); Assert.Equal(1, scope.Reviews);
        Assert.Equal(1, factory.CapturedRequest!.Intent.Properties.Values.TypeId);
        Assert.Equal(printedForm == 0 ? null : (int?)printedForm, factory.CapturedRequest.Intent.PrintedFormId);
        Assert.Equal(first.Identities, (await scope.Runtime.Saves.RecoverAsync(capture.IntentId, scope.Token)).Identities);
        var current = await ((IDocumentContentReader)scope.Runtime.Boundary).ReadAsync(scope.Runtime.Context, scope.DocumentId, scope.Token);
        Assert.Equal(2, current!.Images.Count); Assert.Equal(2, current.Images.Single(i => i.ImageId == first.Identities.ImageId).Pages);
        Assert.Equal(scope.Hash, Hash(retained)); Assert.Equal("foreign replacement", File.ReadAllText(scope.Input));
        await Assert.ThrowsAsync<DocumentSaveOperationException>(() => workflow.ReturnAsync(capture with { FileVersion = Guid.NewGuid() }, scope.Token));
        await workflow.DisposeAsync(); await factory.DisposeAsync(); Assert.True(original.CanRead);
    }

    [Theory]
    [InlineData("wrong-pages")]
    [InlineData("wrong-form")]
    [InlineData("wrong-target")]
    public async Task IncompleteOrMismatchedUdcCaptureCannotPublish(string mismatch)
    {
        await using var scope = new Scope(); await scope.InitializeAsync(); var captured = scope.Callback(77);
        if (mismatch == "wrong-pages") captured = captured with { Pages = 3 };
        using var original = new FileStream(scope.Input, FileMode.Open, FileAccess.Read, FileShare.Read);
        await using var factory = new HeldUdcSaveRequestFactory(scope.Runtime.Artifacts, captured, original, DocumentSaveBackend.SimulatorArchive,
            async (callback, source, token) =>
            {
                var request = (await scope.ReviewAsync(callback, source, token))!;
                if (mismatch == "wrong-form") request = request with { Intent = request.Intent with { PrintedFormId = 88 } };
                if (mismatch == "wrong-target") request = request with { Intent = request.Intent with { DocumentId = request.Intent.DocumentId + 1 } };
                return request;
            });
        await using var workflow = new UdcReturnWorkflow(factory, scope.Runtime.Saves);
        await Assert.ThrowsAsync<DocumentSaveOperationException>(() => workflow.ReturnAsync(captured, scope.Token));
        Assert.Equal(1, scope.Publications); Assert.Equal(scope.Hash, Hash(scope.Input)); Assert.Null(factory.CapturedRequest);
        await workflow.DisposeAsync(); await factory.DisposeAsync(); Assert.True(original.CanRead);
    }

    private static string Hash(string path) { using var input = File.OpenRead(path); return Convert.ToHexString(SHA256.HashData(input)); }
    private sealed class Scope : IAsyncDisposable
    {
        private readonly string scope = Guid.NewGuid().ToString("N");
        private readonly CancellationTokenSource deadline = new(TimeSpan.FromMinutes(3));
        internal string InputRoot => Path.Combine(Path.GetTempPath(), "docview-udc-fixture-" + scope);
        internal string Input => Path.Combine(InputRoot, "source.tif");
        internal string Hash { get; private set; } = "";
        internal int DocumentId { get; private set; }
        internal int Publications, Reviews;
        internal CancellationToken Token => deadline.Token;
        internal StandDocumentSaveRuntime Runtime { get; private set; } = null!;
        internal async Task InitializeAsync()
        {
            Directory.CreateDirectory(InputRoot); FixtureCorpus.WriteTiff(Input, 64, 96, 2); Hash = DocumentSaveUdcCompositionTests.Hash(Input);
            string temporary = Path.GetTempPath();
            var options = new StandDocumentSaveRuntimeOptions(Path.Combine(AppContext.BaseDirectory, "Worker", "DocView.Imaging.Worker.exe"),
                Path.Combine(temporary, "docview-editing-" + scope), Path.Combine(temporary, "docview-save-archive-" + scope), 1, 1,
                new(true, [new(1, true, false, [77, 88])], [1], [1]), Path.Combine(temporary, "docview-save-simulator-" + scope),
                Path.Combine(temporary, "docview-save-journal-" + scope), Path.Combine(temporary, "docview-save-artifacts-" + scope))
            { Fault = (point, _, _) => { if (point == StandSaveFaultPoint.CatalogPublished) Publications++; return Task.CompletedTask; } };
            Runtime = await StandDocumentSaveRuntime.OpenAsync(options, NullLoggerFactory.Instance, Token);
            using var selection = Runtime.Artifacts.RegisterImport(Input);
            var properties = new DocumentPropertyDraft(new(1, "fixture", "", new(2026, 10, 5), false, ""), false, true, [1]);
            var reviewed = await Runtime.CreationReview.ReviewAsync(Guid.NewGuid(), 1, properties, Token);
            Assert.NotNull(reviewed); Assert.True(reviewed.Validation.IsValid);
            var request = new DocumentSaveRequest(Guid.NewGuid(), 1, Runtime.Context, null, new LocalDocumentSaveSource(selection.Selection),
                new(DocumentSaveMode.NewDocument, 1, null, null, null, true, null, reviewed.Validation.Candidate), new(EditingOutputFormat.Tiff, [], []), [], null, reviewed.Validation.Confirmations);
            var result = await Runtime.Saves.SubmitAsync(request, Token); Assert.True(result.IsComplete, $"{result.Outcome}/{result.Issue}");
            DocumentId = result.Identities!.DocumentId;
        }
        internal UdcReturnRequest Callback(int form) => new(Guid.NewGuid(), 1, Guid.NewGuid(), $"#{DocumentId}" + (form == 0 ? "" : $"#{form}") + ".tif", DocumentId, form, 2);
        internal async Task<DocumentSaveRequest?> ReviewAsync(UdcReturnRequest callback, LocalDocumentSaveSource source, CancellationToken token)
        {
            Reviews++; var current = (await Runtime.Boundary.ReadPropertiesAsync(Runtime.Context, DocumentId, token))!;
            var properties = new DocumentPropertyDraft(current.Values, current.Values.Name.Length > 0, current.Values.Number.Length == 0,
                current.Persons.Where(p => p.Position == 0 && !p.SignatureProtected).Select(p => p.PersonId).Distinct().ToImmutableArray());
            var review = DocumentPropertyRules.Review(current, properties, new(1, true, false, true), DateOnly.FromDateTime(DateTime.Now));
            Assert.True(review.IsValid); Assert.Equal(current.Values, review.Candidate);
            return new(callback.IntentId, 1, Runtime.Context, current, source,
                new(callback.TypeId == 0 ? DocumentSaveMode.NewImage : DocumentSaveMode.PrintedForm, 1, DocumentId, null,
                    callback.TypeId == 0 ? null : callback.TypeId, false, null, properties), new(EditingOutputFormat.Tiff, [], []), [], null, review.Confirmations);
        }
        public async ValueTask DisposeAsync()
        {
            if (Runtime is not null) await Runtime.DisposeAsync(); deadline.Dispose();
            string path = Path.GetFullPath(InputRoot);
            if (!string.Equals(Path.GetDirectoryName(path), Path.TrimEndingDirectorySeparator(Path.GetFullPath(Path.GetTempPath())), StringComparison.OrdinalIgnoreCase) ||
                !Path.GetFileName(path).StartsWith("docview-udc-fixture-", StringComparison.Ordinal)) throw new InvalidOperationException("Invalid fixture cleanup root.");
            Directory.Delete(path, true);
        }
    }
}
