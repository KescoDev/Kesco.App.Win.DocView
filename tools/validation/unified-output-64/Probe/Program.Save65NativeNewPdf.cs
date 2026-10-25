using System.Collections.Immutable;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Windows;
using System.Windows.Controls;
using DocView.Application;
using DocView.DataAccess;
using DocView.Domain;
using DocView.Infrastructure;
using DocView.Persistence.SqlServer;
using DocView.Presentation.Core;
using Microsoft.Extensions.Logging.Abstractions;

internal sealed record Native65NewPdfManifest
{
    public int SchemaVersion { get; init; }
    public bool NativeWritesApproved { get; init; }
    public int ExpectedDocumentCount { get; init; }
    public string ExpectedActorLabel { get; init; } = "";
    public string InputPath { get; init; } = "";
    public string InputSha256 { get; init; } = "";
    public string Marker { get; init; } = "";
    public string Name { get; init; } = "A65 Native PDF";
    public DateOnly DocumentDate { get; init; }
    public bool AddToWork { get; init; }
    public string InputKind { get; init; } = "Pdf";
    public string SourceDirectory { get; init; } = "";
    [JsonIgnore] public bool IsPdf => InputKind == "Pdf";
    [JsonIgnore] public int PageCount => InputKind == "Rgb8Png" ? 1 : 3;
    [JsonIgnore] public int RotatedPage => InputKind == "Rgb8Png" ? 0 : 1;
    [JsonIgnore] public EditingOutputFormat OutputFormat => IsPdf ? EditingOutputFormat.Pdf : EditingOutputFormat.Tiff;
    public static Native65NewPdfManifest Read(string path)
    {
        if (!Path.IsPathFullyQualified(path) || new FileInfo(path).Length is <= 0 or > 16384) throw new InvalidDataException("Bounded absolute creation manifest required.");
        var value = JsonSerializer.Deserialize<Native65NewPdfManifest>(File.ReadAllText(path), new JsonSerializerOptions
        { UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow, AllowDuplicateProperties = false }) ?? throw new InvalidDataException("Missing creation manifest.");
        value.Validate(); return value;
    }
    public void Validate()
    {
        if (SchemaVersion != 1 || !NativeWritesApproved || ExpectedDocumentCount <= 0 || string.IsNullOrWhiteSpace(ExpectedActorLabel) ||
            ExpectedActorLabel.Length > 256 || !Path.IsPathFullyQualified(InputPath) || !File.Exists(InputPath) ||
            InputKind is not ("Pdf" or "Tiff" or "Rgb8Png") || InputSha256 is not { Length: 64 } ||
            InputSha256.Any(value => !char.IsAsciiHexDigit(value)) || !Native65Runtime.Hash(InputPath).Equals(InputSha256, StringComparison.OrdinalIgnoreCase) ||
            Marker.Length is < 48 or > 500 || !Marker.StartsWith(IsPdf ? "DOCVIEW-TEST-v1:A65-NATIVEPDF-" : "DOCVIEW-TEST-v1:A65-NATIVERASTER-", StringComparison.Ordinal) ||
            string.IsNullOrWhiteSpace(Name) || Name.Length > 100 || DocumentDate.Year < 1753 || DocumentDate > DateOnly.FromDateTime(DateTime.Today) || !AddToWork)
            throw new InvalidDataException("Creation manifest must authorize the exact authored PDF, unique marker, date and AddToWork.");
        if (IsPdf)
        {
            if (!Path.GetExtension(InputPath).Equals(".pdf", StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("Expected PDF.");
            using var pdf = UglyToad.PdfPig.PdfDocument.Open(InputPath);
            if (pdf.NumberOfPages != 3 || Enumerable.Range(1, 3).Any(index => !pdf.GetPage(index).Text.Contains($"page {index} of 3", StringComparison.Ordinal)))
                throw new InvalidDataException("Expected the explicitly authored three-page vector PDF.");
        }
        else Native65RasterFixture.ValidateInput(this);
    }
}

internal static class Native65NewPdfGuard
{
    internal sealed class Row
    {
        public string ServerName { get; set; } = "";
        public string DatabaseName { get; set; } = "";
        public string Edition { get; set; } = "";
        public int EngineEdition { get; set; }
        public int ActorCount { get; set; }
        public int ActorId { get; set; }
        public string ActorLabel { get; set; } = "";
        public string ActorMarker { get; set; } = "";
        public int DocumentCount { get; set; }
        public int MarkedDocumentCount { get; set; }
        public int MarkerCount { get; set; }
        public int? DocumentId { get; set; }
        public string ArchiveServer { get; set; } = "";
        public string LocalRoot { get; set; } = "";
        public string NetworkRoot { get; set; } = "";
    }
    internal static async Task<Row> ReadAsync(SqlDatabaseExecutor database, Native65NewPdfManifest manifest, bool requireMarkerAbsent, CancellationToken token)
    {
        var rows = await database.QueryAsync<Row>("Validation.Native65.CreationGuard", """
            SELECT CONVERT(nvarchar(128),@@SERVERNAME) ServerName, DB_NAME() DatabaseName,
                CONVERT(nvarchar(128),SERVERPROPERTY('Edition')) Edition, CONVERT(int,SERVERPROPERTY('EngineEdition')) EngineEdition,
                (SELECT COUNT(*) FROM Инвентаризация.dbo.Сотрудники WHERE SID=SUSER_SID()) ActorCount,
                (SELECT MIN(КодСотрудника) FROM Инвентаризация.dbo.Сотрудники WHERE SID=SUSER_SID()) ActorId,
                (SELECT MIN(ФИО) FROM Инвентаризация.dbo.Сотрудники WHERE SID=SUSER_SID()) ActorLabel,
                (SELECT MIN(CONVERT(nvarchar(512),Примечания)) FROM Инвентаризация.dbo.Сотрудники WHERE SID=SUSER_SID()) ActorMarker,
                (SELECT COUNT(*) FROM Документы) DocumentCount,
                (SELECT COUNT(*) FROM Документы WHERE CONVERT(nvarchar(4000),Описание) LIKE N'DOCVIEW-TEST-v1%' OR НазваниеДокумента LIKE N'DOCVIEW-TEST-v1%') MarkedDocumentCount,
                (SELECT COUNT(*) FROM Документы WHERE CONVERT(nvarchar(500),Описание)=@Marker) MarkerCount,
                (SELECT MIN(КодДокумента) FROM Документы WHERE CONVERT(nvarchar(500),Описание)=@Marker) DocumentId,
                (SELECT Сервер FROM АрхивыИзображений WHERE КодАрхиваИзображений=1) ArchiveServer,
                (SELECT ЛокальныйПуть FROM АрхивыИзображений WHERE КодАрхиваИзображений=1) LocalRoot,
                (SELECT СетевойПуть FROM АрхивыИзображений WHERE КодАрхиваИзображений=1) NetworkRoot;
            """, new { manifest.Marker }, token);
        var row = rows.Single();
        static bool Root(string path) => Path.IsPathFullyQualified(path) && Path.TrimEndingDirectorySeparator(Path.GetFullPath(path)).Equals(Native65Runtime.ArchiveRoot, StringComparison.OrdinalIgnoreCase);
        if (row.ServerName != Native65Runtime.Server || row.DatabaseName != Native65Runtime.Database || row.EngineEdition != 3 || row.Edition != "Developer Edition (64-bit)" ||
            row.ActorCount != 1 || row.ActorId != 4 || row.ActorLabel != manifest.ExpectedActorLabel || row.ActorMarker != "DOCVIEW-TEST-v1" ||
            row.DocumentCount != manifest.ExpectedDocumentCount + (requireMarkerAbsent ? 0 : 1) || row.MarkedDocumentCount != row.DocumentCount ||
            row.MarkerCount != (requireMarkerAbsent ? 0 : 1) || requireMarkerAbsent && row.DocumentId is not null ||
            row.ArchiveServer != Native65Runtime.Server || !Root(row.LocalRoot) || !Root(row.NetworkRoot)) throw new InvalidDataException("Creation environment/count/marker fence failed.");
        Program.RecordNative65TargetVerified(); return row;
    }
}

internal static partial class Program
{
    private static async Task RunSave65NativeNewPdfAsync(string manifestPath)
    {
        var manifest = Native65NewPdfManifest.Read(manifestPath);
        string label = manifest.IsPdf ? "Save65NativeNewPdf" : "Save65NativeNewRaster";
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(3)); var token = deadline.Token;
        await using var runtime = await Native65Runtime.OpenCreationAsync(manifest, worker, root, token);
        await Native65RasterFixture.RequireScannerConfigurationAsync(manifest, runtime.DatabasePort, token);
        var owner = new Window { Title = "A65 native PDF creation", Width = 500, Height = 200,
            Content = new TextBlock { Text = "Actual local editor SaveAs → native new-document UI → original native archive.", Margin = new Thickness(12) } };
        owner.Show(); Interlocked.Exchange(ref native65UiShown, 1);
        runtime.ConfigureDesktop(owner);
        var editing = runtime.EditingRuntimeObject;
        await using var editor = await (Task<DocumentEditorViewModel>)editing.GetType().GetMethod("OpenLocalFileAsync", Instance)!.Invoke(editing, [manifest.InputPath, owner, token])!;
        await Wait(() => editor.CanEdit && editor.Pages.Count == manifest.PageCount);
        editor.SetSelection([editor.Pages[manifest.RotatedPage].Id]); await editor.RotateClockwiseCommand.ExecuteAsync();
        await Wait(() => editor.CanEdit && editor.Pages[manifest.RotatedPage].Transform.QuarterTurns == 1);
        Check(editor.Pages.Where((_, index) => index != manifest.RotatedPage).All(page => page.Transform.QuarterTurns == 0) && editor.State!.Graph.IsDirty,
            $"{label}:OnlyDesignatedPageRotatedAndAllSourcePagesRetainedDirty");
        var dirty = editor.State!.Graph;
        var pending = (Task)runtime.Desktop.GetType().GetMethod("ShowNewAsync", Instance)!.Invoke(runtime.Desktop, [owner, null, token, null, editor, false])!;
        DocumentSaveResult? result = null;
        try
        {
            var chooser = await WaitNative65WindowAsync("Save.Native.Archive.Window", pending, token);
            var archive = Find<ComboBox>(chooser, "Save.Native.Archive.Selection");
            archive.SelectedItem = archive.Items.Cast<object>().Single(item => item.GetType().GetProperty("Archive", Instance)!.GetValue(item) is NativeDocumentSaveArchive { ArchiveId: 1 });
            Capture(chooser, "native-newpdf-archive"); await Click(chooser, "Save.Native.Archive.Accept");
            var window = await WaitNative65WindowAsync("Save.New.Window", pending, token);
            var model = (DocumentSaveViewModel)window.GetType().GetField("model", Instance)!.GetValue(window)!;
            await Wait(() => model.DefaultsLoaded && model.CanEditRequisites && model.HasSource);
            var directory = (PagedSaveDirectoryViewModel)runtime.Desktop.GetType().GetField("directories", Instance)!.GetValue(runtime.Desktop)!;
            var rows = await directory.ResolveSelectedAsync(2, [1, 2], token);
            Check(rows.Types.Any(row => row.Id == 2) && rows.Persons.Select(row => row.Id).Order().SequenceEqual([1, 2]), $"{label}:ActualNativeDirectoryRowsType2Persons1And2");
            var type = Find<ComboBox>(window, "Save.New.Type"); type.ItemsSource = rows.Types; type.SelectedValue = 2;
            await Wait(() => model.Input.Values.TypeId == 2 && model.TypeOptions is not null && !model.IsBusy);
            var people = Find<ListBox>(window, "Save.New.Persons"); people.ItemsSource = rows.Persons; people.SelectAll();
            Find<CheckBox>(window, "Save.New.CustomName").IsChecked = model.TypeOptions!.HasCustomName;
            if (model.TypeOptions.HasCustomName) Find<TextBox>(window, "Save.New.Name").Text = manifest.Name;
            Find<CheckBox>(window, "Save.New.NoNumber").IsChecked = true;
            Find<DatePicker>(window, "Save.New.Date").SelectedDate = manifest.DocumentDate.ToDateTime(TimeOnly.MinValue);
            Check(model.Input.EditablePersonIds.Order().SequenceEqual([1, 2]), $"{label}:RealControlsPublishExactPersons");
            await Click(window, "Save.New.Accept"); await Wait(() => model.RequisitesAccepted && !model.IsBusy);
            Find<TextBox>(window, "Save.New.Description").Text = manifest.Marker;
            Find<RadioButton>(window, manifest.IsPdf ? "Save.New.Pdf" : "Save.New.Tiff").IsChecked = true;
            Find<CheckBox>(window, "Save.New.Work").IsChecked = true;
            foreach (string id in new[] { "Open", "Message", "Template", "Navigate" }) Find<CheckBox>(window, "Save.New." + id).IsChecked = false;
            Check(model.PostSave is { Choices.AddToWork: true, Choices.SendMessage: false, Choices.OpenSaved: false,
                OpenInNewWindow: false, RememberTemplate: false, CreateElectronicForm: false, CreateSlaveElectronicForm: false } &&
                model.Input.Values.Description == manifest.Marker && model.Format == manifest.OutputFormat,
                $"{label}:ExplicitWorkOnlyOptionsAndMarkerBeforeSingleSave");
            await Native65NewPdfGuard.ReadAsync(runtime.DatabasePort, manifest, true, token);
            await Native65RasterFixture.RequireScannerConfigurationAsync(manifest, runtime.DatabasePort, token);
            File.WriteAllText(Path.Combine(root, "native-newpdf-before-save.json"), JsonSerializer.Serialize(new
            { Manifest = manifest, Lane = "ActualPublicLocalEditorShowNewAsync", Pages = manifest.PageCount, RotatedPageIndex = manifest.RotatedPage, SourceSha256 = manifest.InputSha256,
                model.Input, model.PostSave, NoExistingDocument = true }, Native65Runtime.Json));
            Capture(window, "native-newpdf-expanded");
            await Click(window, "Save.New.Accept"); await Wait(() => model.Result is not null && !model.IsBusy, 125000);
            result = model.Result!;
            File.WriteAllText(Path.Combine(root, "native-newpdf-result.json"), JsonSerializer.Serialize(result, Native65Runtime.Json));
            Check(result.IsComplete && result.Backend == DocumentSaveBackend.NativeArchive && result.Identities is not null, $"{label}:ActualNativeRequiredCompletion");
            await CloseSave65WindowAsync(window); await pending;
            var guard = await Native65NewPdfGuard.ReadAsync(runtime.DatabasePort, manifest, false, token);
            Check(guard.DocumentId == result.Identities!.DocumentId && runtime.Telemetry.ImageDispatches == 1, $"{label}:ExactlyOneNewMarkedDocumentAndImageRpc");
            var context = new DocumentNodeContext(result.Identities.DocumentId);
            var actualProperties = await runtime.Properties.ReadAsync(context, result.Identities.DocumentId, token);
            string expectedName = model.TypeOptions!.HasCustomName ? manifest.Name.Trim() : "";
            Check(actualProperties is { ActorId: 4, AllowedFields: DocumentPropertyFields.All } && actualProperties.Signatures.IsEmpty &&
                actualProperties.Values.TypeId == 2 && actualProperties.Values.Date == manifest.DocumentDate &&
                actualProperties.Values.Name == expectedName && string.IsNullOrEmpty(actualProperties.Values.Number) &&
                actualProperties.Values.Description == manifest.Marker && actualProperties.Persons.Where(person => person.Position == 0)
                    .Select(person => person.PersonId).Order().SequenceEqual([1, 2]),
                $"{label}:FreshRequiredTypeDateNameNoNumberPersonsMarkerAndRights");
            var content = await runtime.ContentReader.ReadAsync(context, result.Identities.DocumentId, token) ?? throw new InvalidDataException("No native content.");
            var image = content.Images.Single();
            var entry = await runtime.Journal.ReadAsync(result.OperationId, token) ?? throw new InvalidDataException("No completed journal.");
            string canonical = ArchiveImagePath.Resolve(Native65Runtime.ArchiveRoot, image.ImageId, image.Format);
            var copies = await ((IArchiveLocationProvider)runtime.ContentReader).ReadAsync(context, image.DocumentId, image.ImageId, token);
            Check(copies?.Count(copy => copy.ArchiveId == 1 && Path.TrimEndingDirectorySeparator(Path.GetFullPath(copy.Root)).Equals(Native65Runtime.ArchiveRoot, StringComparison.OrdinalIgnoreCase)) == 1,
                $"{label}:ActualArchive1MembershipAndOwnedRoot");
            Check(content.MainImageId == image.ImageId && image.ImageId == result.Identities.ImageId && image.PrintedFormId is null && image.Pages == manifest.PageCount && image.Format == (manifest.IsPdf ? "PDF" : "TIF") &&
                entry.Phase == DocumentSavePhase.Completed && entry.Artifact is not null && entry.Artifact.Pages == manifest.PageCount && entry.Artifact.Format == manifest.OutputFormat && Hash(canonical) == entry.Artifact.Sha256 &&
                image.Bytes == entry.Artifact.Bytes && new FileInfo(canonical).Length == image.Bytes,
                $"{label}:ExactPhysicalCanonicalPageCountAndOrdinaryMain");
            if (manifest.IsPdf)
            using (var source = UglyToad.PdfPig.PdfDocument.Open(manifest.InputPath))
            using (var saved = UglyToad.PdfPig.PdfDocument.Open(canonical))
                for (int index = 1; index <= 3; index++)
                    Check(saved.GetPage(index).Text == source.GetPage(index).Text &&
                        Math.Abs(saved.GetPage(index).Width - (index == 2 ? source.GetPage(index).Height : source.GetPage(index).Width)) < .1 &&
                        Math.Abs(saved.GetPage(index).Height - (index == 2 ? source.GetPage(index).Width : source.GetPage(index).Height)) < .1,
                        $"{label}:VectorTextPage{index}OrderAndOnlyPage2RotatedGeometry");
            using var display = runtime.Content.RetainDisplayImage(context, image);
            await runtime.Content.PrepareThumbnailsAsync(context, image, token);
            int sqlBeforePages = runtime.Telemetry.CommandCount;
            for (int index = 0; index < manifest.PageCount; index++)
            {
                int bound = manifest.IsPdf ? 800 : 96;
                var expected = await Native65CreationExpectedAsync(manifest, index, index == manifest.RotatedPage ? 1 : 0, token);
                var actual = await runtime.Content.RenderAsync(context, image, index, bound, bound, 0, token);
                Check(actual.Width == expected.Width && actual.Height == expected.Height && actual.Pixels.SequenceEqual(expected.Pixels), $"{label}:OrdinaryNativeReopenPage{index + 1}ExactPixels");
            }
            Check(runtime.Telemetry.CommandCount == sqlBeforePages, $"{label}:PageSql0AfterAdmission");
            var work = await new DocumentWorkService(new SqlDocumentWorkStore(runtime.DatabasePort), NullLogger<DocumentWorkService>.Instance).ReadAsync(image.DocumentId, 4, token);
            Check(work?.Placements.Any(row => row.Folder.EmployeeId == 4 && row.Folder.FolderId is null) == true, $"{label}:ActualActor4WorkRootMembership");
            Check(Hash(manifest.InputPath).Equals(manifest.InputSha256, StringComparison.OrdinalIgnoreCase) && editor.State!.Graph == dirty && editor.State.Graph.IsDirty && DatabaseActivity.ActiveCount == 0,
                $"{label}:SourceBytesAndDirtyGraphPreservedAndActiveCount0");
            outputs.Add(new { Case = label, manifest.InputKind, SourceDirectory = manifest.SourceDirectory, HardwareScan = false, ActualTreeClick = false, ProcessId = Environment.ProcessId, Lane = "ActualPublicLocalEditorShowNewAsync", RealSql = true, NativeArchiveRpc = true,
                DedicatedTestStand = true, ProductionDataAccess = false, result.OperationId, result.Identities, Marker = manifest.Marker, Pages = image.Pages,
                image.Bytes, image.Format, Canonical = canonical, CanonicalSha256 = Hash(canonical), SourcePath = manifest.InputPath, SourceSha256 = manifest.InputSha256,
                AllImageIds = content.Images.Select(value => value.ImageId).ToArray(), MainImageId = content.MainImageId, SourceDirty = true, AddToWork = true });
        }
        finally
        {
            if (!pending.IsCompleted) { await deadline.CancelAsync(); try { await pending; } catch { } }
            File.WriteAllText(Path.Combine(root, "native-newpdf-sql-observations.json"), JsonSerializer.Serialize(runtime.Telemetry.Snapshot(), Native65Runtime.Json));
            using var cleanup = new CancellationTokenSource(TimeSpan.FromSeconds(20));
            var leaving = editor.PrepareLeaveAsync(EditingLeaveReason.WindowClose, cleanup.Token);
            if (editor.State?.Graph.IsDirty == true)
            {
                var prompt = await WaitNative65WindowAsync("Editor.Draft.Window", leaving, cleanup.Token);
                if (prompt.Owner != owner || editor.State.Graph.Revision != dirty.Revision)
                    throw new InvalidDataException("Fixture cleanup must discard only its exact reviewed local draft.");
                await Click(prompt, "Editor.Draft.Discard");
            }
            if (!await leaving) throw new InvalidDataException("Explicit fixture discard was refused.");
            await editor.DisposeAsync();
            Check(Hash(manifest.InputPath).Equals(manifest.InputSha256, StringComparison.OrdinalIgnoreCase), $"{label}:ExplicitOwnDraftDiscardClosesBeforeOwnerAndPreservesSource");
            owner.Close();
        }
    }
}
