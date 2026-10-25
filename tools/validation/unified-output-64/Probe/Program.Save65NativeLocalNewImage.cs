using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Windows;
using System.Windows.Controls;
using DocView.Application;
using DocView.Domain;
using DocView.Infrastructure;
using DocView.Presentation.Core;

internal sealed record Native65LocalNewImageManifest
{
    public int SchemaVersion { get; init; }
    public Native65Manifest Target { get; init; } = new();
    public string InputPath { get; init; } = "";
    public string InputSha256 { get; init; } = "";
    public Dictionary<int, string> ExistingCanonicalSha256 { get; init; } = [];

    internal static Native65LocalNewImageManifest Read(string path)
    {
        if (!Path.IsPathFullyQualified(path) || new FileInfo(path).Length is <= 0 or > 16384)
            throw new InvalidDataException("Explicit bounded local-editor new-image manifest required.");
        var value = JsonSerializer.Deserialize<Native65LocalNewImageManifest>(File.ReadAllText(path), new JsonSerializerOptions
        { UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow, AllowDuplicateProperties = false })
            ?? throw new InvalidDataException("Missing local-editor fixture manifest.");
        value.Target.Validate();
        static bool Sha(string hash) => hash is { Length: 64 } && hash.All(char.IsAsciiHexDigit);
        if (value.SchemaVersion != 1 || value.Target.Action != "AddLocalEditorNewImage" ||
            value.Target.DocumentId != 37318 || value.Target.ExpectedMainImageId != 429 ||
            !Path.IsPathFullyQualified(value.InputPath) || !File.Exists(value.InputPath) ||
            !Path.GetExtension(value.InputPath).Equals(".pdf", StringComparison.OrdinalIgnoreCase) ||
            Path.GetFullPath(value.InputPath).StartsWith(Native65Runtime.ArchiveRoot + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) ||
            !Sha(value.InputSha256) || Native65Runtime.Hash(value.InputPath) != value.InputSha256 ||
            value.ExistingCanonicalSha256 is null || value.ExistingCanonicalSha256.Count is < 1 or > 32 ||
            !value.ExistingCanonicalSha256.ContainsKey(value.Target.ExpectedMainImageId) ||
            value.ExistingCanonicalSha256.Any(pair => pair.Key <= 0 || !Sha(pair.Value)))
            throw new InvalidDataException("Fixture must bind the original owned PDF and every current canonical image.");
        using var pdf = UglyToad.PdfPig.PdfDocument.Open(value.InputPath);
        if (pdf.NumberOfPages != 3) throw new InvalidDataException("Exactly three original PDF pages required.");
        return value;
    }
}

internal static partial class Program
{
    private static async Task RunSave65NativeLocalNewImageAsync(string manifestPath)
    {
        var manifest = Native65LocalNewImageManifest.Read(manifestPath);
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(3)); var token = deadline.Token;
        await using var runtime = await Native65Runtime.OpenAsync(manifest.Target, worker, root, token);
        var baseline = await runtime.RequireFreshTargetAsync(token);
        void RequireUnchangedOriginals(IEnumerable<DocumentImageMetadata> images)
        {
            foreach (var image in images)
                if (!manifest.ExistingCanonicalSha256.TryGetValue(image.ImageId, out string? expected) ||
                    Hash(ArchiveImagePath.Resolve(Native65Runtime.ArchiveRoot, image.ImageId, image.Format)) != expected)
                    throw new InvalidDataException("An original canonical image changed.");
        }
        if (!baseline.Images.Select(image => image.ImageId).Order().SequenceEqual(manifest.ExistingCanonicalSha256.Keys.Order()))
            throw new InvalidDataException("Full existing image inventory differs from approved manifest.");
        RequireUnchangedOriginals(baseline.Images);
        var owner = new Window { Title = "A65 local editor to existing native document", Width = 500, Height = 200 };
        owner.Show(); Interlocked.Exchange(ref native65UiShown, 1); runtime.ConfigureDesktop(owner);
        await using var editor = await (Task<DocumentEditorViewModel>)runtime.EditingRuntimeObject.GetType()
            .GetMethod("OpenLocalFileAsync", Instance)!.Invoke(runtime.EditingRuntimeObject, [manifest.InputPath, owner, token])!;
        await Wait(() => editor.CanEdit && editor.Pages.Count == 3);
        editor.SetSelection([editor.Pages[1].Id]); await editor.RotateClockwiseCommand.ExecuteAsync();
        await Wait(() => editor.CanEdit && editor.Pages[1].Transform.QuarterTurns == 1);
        var dirty = editor.State!.Graph;
        Check(dirty.IsDirty && editor.Pages[0].Transform.QuarterTurns == 0 && editor.Pages[2].Transform.QuarterTurns == 0,
            "Save65NativeLocalNewImage:OnlyPage2RotatedInThreePageDirtyLocalSource");
        var pending = (Task)runtime.Desktop.GetType().GetMethod("ShowNewAsync", Instance)!.Invoke(runtime.Desktop,
            [owner, new DocumentNodeContext(manifest.Target.DocumentId), token, manifest.Target.DocumentId, editor, false])!;
        try
        {
            var chooser = await WaitNative65WindowAsync("Save.Native.Archive.Window", pending, token);
            var archive = Find<ComboBox>(chooser, "Save.Native.Archive.Selection");
            archive.SelectedItem = archive.Items.Cast<object>().Single(item => item.GetType().GetProperty("Archive", Instance)!
                .GetValue(item) is NativeDocumentSaveArchive { ArchiveId: 1 });
            await Click(chooser, "Save.Native.Archive.Accept");
            var window = await WaitNative65WindowAsync("Save.Rendition.Window", pending, token);
            var model = (DocumentRenditionSaveViewModel)window.GetType().GetField("model", Instance)!.GetValue(window)!;
            Find<CheckBox>(window, "Save.Rendition.Main").IsChecked = false;
            var request = model.Captured;
            Check(request.Intent.Mode == DocumentSaveMode.NewImage && request.Intent.DocumentId == manifest.Target.DocumentId &&
                request.Intent.PrintedFormId is null && request.Intent.ArchiveId == 1 && request.Source is LocalDocumentSaveSource &&
                request.Selection.Format == EditingOutputFormat.Pdf && !request.Selection.RetainPageRemainder &&
                !request.Intent.MakeMain && request.PostSave is null && request.Links.IsEmpty && request.Fax is null,
                "Save65NativeLocalNewImage:ActualExistingDocumentRenditionUsesLocalImmutablePdfCapture");
            var admission = await runtime.Boundary.CheckAsync(request, token);
            if (admission.Issue != DocumentSaveIssue.None || !admission.RequiredConfirmations.IsEmpty)
                throw new InvalidDataException("Unexpected local new-image admission issue or warning.");
            var fresh = await runtime.RequireFreshTargetAsync(token);
            if (fresh.MainImageId != baseline.MainImageId || !fresh.Images.SequenceEqual(baseline.Images))
                throw new InvalidDataException("Existing target changed during review.");
            RequireUnchangedOriginals(fresh.Images);
            File.WriteAllText(Path.Combine(root, "native-local-newimage-reviewed.json"), JsonSerializer.Serialize(new
            { request.OperationId, request.Intent.Mode, request.Intent.DocumentId, SourcePath = manifest.InputPath,
                manifest.InputSha256, AllPriorImageIds = fresh.Images.Select(image => image.ImageId), MainImageId = fresh.MainImageId }, Native65Runtime.Json));
            Capture(window, "native-local-newimage-review");
            await Click(window, "Save.Rendition.Accept"); await Wait(() => model.Result is not null && !model.IsBusy, 125000);
            var result = model.Result!;
            File.WriteAllText(Path.Combine(root, "native-local-newimage-result.json"), JsonSerializer.Serialize(result, Native65Runtime.Json));
            Check(result.IsComplete && result.OperationId == request.OperationId && result.Backend == DocumentSaveBackend.NativeArchive &&
                result.Identities?.DocumentId == manifest.Target.DocumentId && runtime.Telemetry.ImageDispatches == 1,
                "Save65NativeLocalNewImage:OneNativeImageRpcAndRequiredCompletionForOriginalDocument");
            await CloseSave65WindowAsync(window); await pending;
            await runtime.VerifyEnvironmentAsync(token);
            var origin = new DocumentNodeContext(manifest.Target.DocumentId);
            var after = await runtime.ContentReader.ReadAsync(origin, manifest.Target.DocumentId, token) ?? throw new InvalidDataException("Missing ordinary content.");
            var image = after.Images.Single(value => value.ImageId == result.Identities!.ImageId);
            Check(after.MainImageId == baseline.MainImageId && !manifest.ExistingCanonicalSha256.ContainsKey(image.ImageId) &&
                after.Images.Where(value => value.ImageId != image.ImageId).OrderBy(value => value.ImageId)
                    .SequenceEqual(baseline.Images.OrderBy(value => value.ImageId)),
                "Save65NativeLocalNewImage:NewImageIdentityPreservesMainAndAllOriginalMetadata");
            RequireUnchangedOriginals(after.Images.Where(value => value.ImageId != image.ImageId));
            string canonical = ArchiveImagePath.Resolve(Native65Runtime.ArchiveRoot, image.ImageId, image.Format);
            var entry = await runtime.Journal.ReadAsync(result.OperationId, token) ?? throw new InvalidDataException("Missing native journal.");
            var copies = await ((IArchiveLocationProvider)runtime.ContentReader).ReadAsync(origin, image.DocumentId, image.ImageId, token);
            Check(image.Format == "PDF" && image.Pages == 3 && image.PrintedFormId is null &&
                entry.Phase == DocumentSavePhase.Completed && entry.Mode == DocumentSaveMode.NewImage && entry.Artifact is { Pages: 3 } &&
                entry.Artifact.Bytes == image.Bytes && new FileInfo(canonical).Length == image.Bytes && Hash(canonical) == entry.Artifact.Sha256 &&
                copies?.Count(copy => copy.ArchiveId == 1 && Path.TrimEndingDirectorySeparator(Path.GetFullPath(copy.Root))
                    .Equals(Native65Runtime.ArchiveRoot, StringComparison.OrdinalIgnoreCase)) == 1,
                "Save65NativeLocalNewImage:ThreePageCanonicalPdfAndTrustedCompletedJournalArchive1");
            using var display = runtime.Content.RetainDisplayImage(origin, image);
            await runtime.Content.PrepareThumbnailsAsync(origin, image, token);
            int sql = runtime.Telemetry.CommandCount;
            for (int index = 0; index < 3; index++)
            {
                var expected = await Save65RenditionNativePdfAsync(manifest.InputPath, index, index == 1 ? 1 : 0, token);
                var actual = await runtime.Content.RenderAsync(origin, image, index, 800, 800, 0, token);
                Check(actual.Width == expected.Width && actual.Height == expected.Height && actual.Pixels.SequenceEqual(expected.Pixels),
                    $"Save65NativeLocalNewImage:OrdinaryReopenPage{index + 1}ExactNativePixels");
            }
            Check(sql == runtime.Telemetry.CommandCount && editor.State!.Graph == dirty && dirty.IsDirty &&
                Hash(manifest.InputPath) == manifest.InputSha256 && DatabaseActivity.ActiveCount == 0,
                "Save65NativeLocalNewImage:PageSql0OriginalSourceAndDirtyGraphPreservedActive0");
            outputs.Add(new { Case = "Save65NativeLocalNewImage", result.OperationId, result.Identities, MainImageId = after.MainImageId,
                AllImageIds = after.Images.Select(value => value.ImageId), Canonical = canonical, Sha256 = Hash(canonical), image.Pages, image.Bytes,
                SourcePath = manifest.InputPath, SourceSha256 = manifest.InputSha256, SourceDirty = true });
        }
        finally
        {
            if (!pending.IsCompleted) { await deadline.CancelAsync(); try { await pending; } catch { } }
            File.WriteAllText(Path.Combine(root, "native-local-newimage-sql-observations.json"), JsonSerializer.Serialize(runtime.Telemetry.Snapshot(), Native65Runtime.Json));
            using var cleanup = new CancellationTokenSource(TimeSpan.FromSeconds(20));
            var leaving = editor.PrepareLeaveAsync(EditingLeaveReason.WindowClose, cleanup.Token);
            if (editor.State?.Graph.IsDirty == true)
            {
                var prompt = await WaitNative65WindowAsync("Editor.Draft.Window", leaving, cleanup.Token);
                if (prompt.Owner != owner || editor.State.Graph.Revision != dirty.Revision) throw new InvalidDataException("Exact owned draft cleanup required.");
                await Click(prompt, "Editor.Draft.Discard");
            }
            if (!await leaving) throw new InvalidDataException("Explicit local fixture discard refused.");
            await editor.DisposeAsync(); owner.Close();
            Check(Hash(manifest.InputPath) == manifest.InputSha256, "Save65NativeLocalNewImage:ExplicitDraftDiscardBeforeOwnerClosePreservesInput");
        }
    }
}
