using System.Collections;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using DocView.DataAccess;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Logging.Abstractions;

// QA only: root controls every menu, chooser, acceptance, remainder choice and confirmation.
// This observer never calls an editor command, save/review/recovery method or private product host.
internal sealed class SavePartFieldDriver(HookManifest manifest)
{
    private const BindingFlags Instance = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    private const int SourceDocument = 37321, SourceImage = 442;
    private const string SourceSha = "C105406A8D38A50A998EC4630F7F71D8D12C34E4089171740032F509118D024C";
    private const string SourceCanonical = @"C:\docView_migration\TestArchive\v1\0000\00000442.tif";
    private readonly CancellationTokenSource lifetime = new(TimeSpan.FromMinutes(12));
    private int guardObservations;
    private object? editor;
    private string? graphPin;
    private long revision;
    private Guid draft, selectedPage;

    private void Record(string stage, object? facts = null) => File.WriteAllText(Path.Combine(manifest.ReceiptDirectory, stage + ".json"),
        JsonSerializer.Serialize(new { Stage = stage, manifest.EntryRoute, ProcessId = Environment.ProcessId, Facts = facts,
            AutoSave = false, SaveInvokedByHook = false, RootCUANavigation = true, FieldFillInProcess = true,
            EditorCommandsInvokedByHook = false, RemainderChoiceByHook = false, RecoveryInvokedByHook = false }, HookManifest.Json));

    internal async Task RunAsync()
    {
        using (lifetime)
        {
            if (manifest.EntryRoute != "SavePart" || manifest.ExpectedFormat != "Tiff" || manifest.InputSha256 != SourceSha ||
                Hash(manifest.InputPath) != SourceSha || manifest.ExpectedDocumentCount < 159 || manifest.ExpectedImageCount < 170 || manifest.ExpectedVisibleImageCount < 168)
                throw new InvalidDataException("Exact own C65 source442 SavePart route and fresh count baseline required.");
            await Wait(() => Windows().Any(window => Id(window) == "DocView.MainWindow"));
            var main = Windows().Single(window => Id(window) == "DocView.MainWindow");
            if (main.GetType().FullName != "DocView.Presentation.Wpf.MainWindow" || Hash(main.GetType().Assembly.Location) != manifest.ExpectedWpfSha256 ||
                main.GetType().Assembly.GetCustomAttributes<AssemblyMetadataAttribute>().Single(value => value.Key == "DocViewTiffBackend").Value != "Native")
                throw new InvalidDataException("Exact normal Native Main assembly required.");
            Record("savepart-waiting-root-editor-page2-rotate90");
            await Wait(() => FindEditor(main) is { } candidate && IsDirtySelectedSecond(candidate));
            editor = FindEditor(main)!;
            revision = Convert.ToInt64(Get(Graph(), "Revision"));
            selectedPage = PageId(Pages()[1]);
            graphPin = GraphFingerprint();
            RequireSourceGraph();
            await CheckStandAsync("before-first", 0, 0, sourceReplaced: false);
            Record("savepart-original-editor-pinned", EditorFacts());

            await Wait(() => Windows().Any(window => Id(window) == "Save.Part.Window"));
            var chooser = Windows().Single(window => Id(window) == "Save.Part.Window");
            RequireSourceGraph();
            var chooserModel = chooser.DataContext ?? throw new InvalidDataException("Actual page chooser model unavailable.");
            Record("savepart-root-page-chooser-observed", new { SourceRevision = Get(chooserModel, "SourceRevision"),
                SelectedPages = Items(Get(chooserModel, "SelectedPages")).Select(value => value.ToString()).ToArray(),
                CanAccept = Get(chooserModel, "CanAccept"), Editor = EditorFacts() });
            await Wait(() => !chooser.IsVisible);
            var chosen = Get(chooser, "Selection");
            if (chosen is null) { Record("savepart-root-chooser-cancel-observed", EditorFacts()); return; }
            if (!Bool(chosen, "RetainPageRemainder") || !Items(Get(chosen, "EditingPages")).Select(value => (Guid)value).SequenceEqual(new[] { selectedPage }))
                throw new InvalidDataException("Root page chooser did not accept exactly the pinned second page with remainder.");
            await Wait(() => Windows().Any(window => Id(window) is "Save.Native.Archive.Window" or "Save.New.Window"));
            var archive = Windows().SingleOrDefault(window => Id(window) == "Save.Native.Archive.Window");
            if (archive is not null)
            {
                await Wait(() => !archive.IsVisible);
                if (Get(archive, "Selected") is null) { Record("savepart-root-archive-cancel-observed", EditorFacts()); return; }
            }
            await Wait(() => Windows().Any(window => Id(window) == "Save.New.Window"));
            var form = Windows().Single(window => Id(window) == "Save.New.Window");
            if (form.Owner != main || form.GetType().FullName != "DocView.Presentation.Wpf.DocumentSaveWindow")
                throw new InvalidDataException("SavePart must reach the actual Main-owned first NewDocument form.");
            var model = form.GetType().GetField("model", Instance)!.GetValue(form)!;
            var captured = model.GetType().GetField("editingSource", Instance)?.GetValue(model)
                ?? throw new InvalidDataException("Actual SavePart archive-editor capture missing.");
            RequireCapturedSource(captured);
            await Wait(() => form.IsEnabled && Bool(model, "DefaultsLoaded") && TypeId(model) == 2 && Persons(model).Order().SequenceEqual(new[] { 1, 2 }) && !Bool(model, "IsBusy"));
            RequireSourceGraph(); await CheckStandAsync("before-requisites", 0, 0, false);
            if (Bool(model, "RequisitesAccepted") || !Bool(Get(model, "TypeOptions")!, "HasCustomName"))
                throw new InvalidDataException("Root must accept actual first requisites; custom-name capability required.");
            Find<CheckBox>(form, "Save.New.CustomName").IsChecked = true;
            Find<TextBox>(form, "Save.New.Name").Text = manifest.CaseName;
            Find<CheckBox>(form, "Save.New.NoNumber").IsChecked = true;
            Find<DatePicker>(form, "Save.New.Date").SelectedDate = manifest.DocumentDate.ToDateTime(TimeOnly.MinValue);
            Record("savepart-first-requisites-ready-for-root-accept", new { SourceDocument, SourceImage, DraftId = draft, SourceRevision = revision,
                SelectedPage = 2, SelectedPageId = selectedPage, RetainPageRemainder = true, manifest.CaseName, manifest.DocumentDate });
            await Wait(() => Bool(model, "RequisitesAccepted") || !form.IsVisible);
            if (!form.IsVisible) { Record("savepart-root-first-form-cancel-observed", EditorFacts()); return; }
            RequireSourceGraph(); RequireCapturedSource(captured); await CheckStandAsync("before-first-save", 0, 0, false);
            Find<TextBox>(form, "Save.New.Description").Text = manifest.CaseName;
            Find<RadioButton>(form, "Save.New.Tiff").IsChecked = true;
            Find<CheckBox>(form, "Save.New.Work").IsChecked = true;
            foreach (string suffix in new[] { "Open", "Message", "Template", "Navigate" }) Find<CheckBox>(form, "Save.New." + suffix).IsChecked = false;
            await Task.Delay(100, lifetime.Token);
            RequireSourceGraph(); RequireCapturedSource(captured);
            var values = Get(Get(model, "Input")!, "Values")!;
            var postSave = Get(model, "PostSave") ?? throw new InvalidDataException("First follow-up choices unavailable.");
            var choices = Get(postSave, "Choices")!;
            if (Get(values, "Name")?.ToString() != manifest.CaseName || Get(values, "Description")?.ToString() != manifest.CaseName ||
                Get(values, "Date") is not DateOnly date || date != manifest.DocumentDate || !string.IsNullOrEmpty(Get(values, "Number")?.ToString()) ||
                TypeId(model) != 2 || !Persons(model).Order().SequenceEqual(new[] { 1, 2 }) || Get(model, "Format")?.ToString() != "Tiff" ||
                !Bool(choices, "AddToWork") || Bool(choices, "OpenSaved") || Bool(choices, "SendMessage") || Bool(postSave, "OpenInNewWindow") ||
                Bool(postSave, "RememberTemplate") || Bool(postSave, "CreateElectronicForm") || Bool(postSave, "CreateSlaveElectronicForm"))
                throw new InvalidDataException("Exact first NewDocument requisites/follow-ups were not retained.");
            Record("savepart-first-ready-for-root-final-save", new { SourceDocument, SourceImage, DraftId = draft, SourceRevision = revision, Editor = EditorFacts() });
            await Wait(() => Get(model, "Result") is not null || !form.IsVisible);
            var first = Get(model, "Result");
            if (first is null) { Record("savepart-root-first-cancel-no-result", EditorFacts()); return; }
            Record("savepart-first-result-observed", ResultFacts(first));
            if (!Bool(first, "IsComplete") || Get(first, "Backend")?.ToString() != "NativeArchive") return;
            var firstIds = Get(first, "Identities") ?? throw new InvalidDataException("First actual identities unavailable.");
            int firstDocument = Convert.ToInt32(Get(firstIds, "DocumentId")), firstImage = Convert.ToInt32(Get(firstIds, "ImageId"));
            Guid firstOperation = (Guid)Get(first, "OperationId")!;
            if (firstDocument <= 0 || firstDocument == SourceDocument || firstImage <= 0 || firstImage == SourceImage || firstOperation == Guid.Empty)
                throw new InvalidDataException("First result must be a distinct actual new document/image.");
            RequireSourceGraph(); await CheckStandAsync("after-first", firstDocument, firstImage, false);
            string firstCanonical = Canonical(firstImage);
            string firstSha = Hash(firstCanonical);
            Record("savepart-first-completed-live-owner-retained", new { FirstOperationId = firstOperation, FirstDocumentId = firstDocument,
                FirstImageId = firstImage, FirstCanonicalSha256 = firstSha, Editor = EditorFacts(), RootMustCloseCompletedFirstForm = true });
            await Wait(() => Windows().Any(window => Id(window) == "Save.Remainder.Window"));
            var remainderWindow = Windows().Single(window => Id(window) == "Save.Remainder.Window");
            var remainder = remainderWindow.DataContext ?? throw new InvalidDataException("Actual remainder decision model missing.");
            await Wait(() => Get(remainder, "Remainder") is not null || !remainderWindow.IsVisible);
            if (!remainderWindow.IsVisible) { Record("savepart-root-remainder-closed-before-ready", EditorFacts()); return; }
            var retained = Get(remainder, "Remainder")!;
            var retainedSource = Get(retained, "Source")!;
            if ((Guid)Get(remainder, "FirstOperationId")! != firstOperation || (Guid)Get(retainedSource, "DraftId")! != draft ||
                Convert.ToInt64(Get(retainedSource, "GraphRevision")) != revision || Convert.ToInt32(Get(Get(retained, "Artifact")!, "Pages")) != 2)
                throw new InvalidDataException("Remainder must retain the actual first operation and same live owner capture.");
            RequireSourceGraph();
            Record("savepart-remainder-ready-for-root-decision", new { FirstOperationId = firstOperation, FirstDocumentId = firstDocument,
                FirstImageId = firstImage, DraftId = draft, SourceRevision = revision, Choice = Get(remainder, "Choice")?.ToString(),
                CanSave = Get(remainder, "CanSave"), RemainingPages = 2, Editor = EditorFacts() });
            Window? confirmation = null;
            bool observedConfirmation = false;
            while (Get(remainder, "SecondResult") is null && remainderWindow.IsVisible && !Bool(remainder, "Resolved"))
            {
                var current = Windows().SingleOrDefault(window => Id(window) == "Save.Remainder.Confirmation.Window");
                if (current is not null && !ReferenceEquals(current, confirmation))
                {
                    confirmation = current; observedConfirmation = true;
                    Record("savepart-second-confirmation-awaits-root", new { FirstOperationId = firstOperation, Choice = Get(remainder, "Choice")?.ToString(), Editor = EditorFacts() });
                }
                if (confirmation is not null && !confirmation.IsVisible)
                {
                    Record("savepart-root-second-confirmation-observed", new { Accepted = Get(confirmation, "Accepted"), FirstOperationId = firstOperation });
                    confirmation = null;
                }
                await Task.Delay(50, lifetime.Token);
            }
            var second = Get(remainder, "SecondResult");
            if (second is null)
            {
                RequireSourceGraph();
                Record("savepart-root-remainder-no-second-result", new { FirstOperationId = firstOperation, FirstResultRetained = Hash(firstCanonical) == firstSha,
                    Choice = Get(remainder, "Choice")?.ToString(), Resolved = Get(remainder, "Resolved"), Editor = EditorFacts() });
                return;
            }
            Record("savepart-second-result-observed", new { FirstOperationId = firstOperation, SecondResult = ResultFacts(second),
                RootConfirmationObserved = observedConfirmation, Editor = EditorFacts() });
            if (!Bool(second, "IsComplete") || Get(second, "Backend")?.ToString() != "NativeArchive") return;
            var secondIds = Get(second, "Identities")!;
            if (!observedConfirmation || (Guid)Get(second, "OperationId")! == firstOperation ||
                Convert.ToInt32(Get(secondIds, "DocumentId")) != SourceDocument || Convert.ToInt32(Get(secondIds, "ImageId")) != SourceImage)
                throw new InvalidDataException("Second native receipt must be the separately root-confirmed original-image replacement.");
            await Wait(() => Get(Get(editor!, "State")!, "Availability")?.ToString() == "Conflict" && Bool(remainder, "Resolved"));
            RequireSourceGraph(allowReplaced: true);
            await CheckStandAsync("after-second", firstDocument, firstImage, true);
            if (Hash(firstCanonical) != firstSha) throw new InvalidDataException("First completed result changed after second save.");
            Record("savepart-both-completed-live-dirty-owner-sticky-conflict", new { FirstOperationId = firstOperation, FirstDocumentId = firstDocument,
                FirstImageId = firstImage, FirstCanonicalSha256 = firstSha, SecondOperationId = Get(second, "OperationId"), SourceDocument, SourceImage,
                SourceCanonicalBefore = SourceSha, SourceCanonicalAfter = Hash(SourceCanonical), FirstResultRetained = true,
                WholeDraftCheckpointed = false, RootConfirmationObserved = true, Editor = EditorFacts(),
                RootMustCloseRemainderAndExplicitlyResolveOwnDirtyDraft = true });
        }
    }

    private void RequireCapturedSource(object captured)
    {
        var source = Get(captured, "Source")!;
        var baseline = Get(source, "Baseline")!;
        var image = Get(baseline, "Image")!;
        var selection = Get(captured, "Selection")!;
        var selected = Items(Get(selection, "EditingPages")).Select(value => (Guid)value).ToArray();
        var actualDraft = (Guid)Get(source, "DraftId")!;
        if (actualDraft == Guid.Empty || draft != Guid.Empty && draft != actualDraft || Convert.ToInt64(Get(source, "GraphRevision")) != revision ||
            Convert.ToInt32(Get(image, "DocumentId")) != SourceDocument || Convert.ToInt32(Get(image, "ImageId")) != SourceImage ||
            Convert.ToInt32(Get(Get(baseline, "Properties")!, "ActorId")) != 4 || Get(selection, "Format")?.ToString() != "Tiff" ||
            !Bool(selection, "RetainPageRemainder") || Get(selection, "Fragment") is not null || !selected.SequenceEqual(new[] { selectedPage }))
            throw new InvalidDataException("SavePart must retain actual page2+90 same-revision archive capture and remainder choice.");
        draft = actualDraft;
    }

    private void RequireSourceGraph(bool allowReplaced = false)
    {
        if (editor is null || Bool(editor, "IsClosed") || !IsSourceKey(editor) || !Bool(editor, "IsDirty") ||
            Convert.ToInt64(Get(Graph(), "Revision")) != revision || GraphFingerprint() != graphPin || !NoAnnotationEdits(Graph()) || Hash(manifest.InputPath) != SourceSha ||
            (!allowReplaced && Hash(SourceCanonical) != SourceSha)) throw new InvalidDataException("Original live dirty editor graph/source identity changed.");
    }
    private bool IsDirtySelectedSecond(object candidate)
    {
        if (!IsSourceKey(candidate) || Bool(candidate, "IsClosed") || !Bool(candidate, "IsDirty")) return false;
        var graph = Get(Get(candidate, "State")!, "Graph")!;
        var pages = Items(Get(graph, "Pages"));
        return pages.Length == 3 && pages.All(page => Bool(page, "IsIncluded")) && Get(graph, "Format")?.ToString() == "Tiff" &&
            pages.Select(page => Get(page, "ArtifactId")).Distinct().Count() == 1 && NoAnnotationEdits(graph) &&
            pages.Select((page, index) => Convert.ToInt32(Get(page, "SourcePageIndex")) == index &&
                !Bool(Get(page, "Transform")!, "FlipX") && !Bool(Get(page, "Transform")!, "FlipY") &&
                Equals(Get(page, "Crop"), Get(Get(page, "Geometry")!, "Bounds")) &&
                Get(page, "Color")?.ToString() == "Preserve" && Get(page, "AnnotationOutput")?.ToString() == "Keep" &&
                Get(page, "StampOutput")?.ToString() == "Burn").All(value => value) &&
            Convert.ToInt64(Get(graph, "Revision")) > 0 && pages.Select((page, index) => Convert.ToInt32(Get(Get(page, "Transform")!, "QuarterTurns")) == (index == 1 ? 1 : 0)).All(value => value) &&
            Get(Get(candidate, "ActivePage")!, "Id") is Guid active && active == PageId(pages[1]) &&
            Items(Get(candidate, "SelectedPages")).Select(value => (Guid)value).SequenceEqual(new[] { active });
    }
    private static bool NoAnnotationEdits(object graph)
    {
        var annotations = Get(graph, "Annotations");
        if (annotations is null) return true;
        return Items(Get(annotations, "Values")).All(page => !Bool(page, "IsModified") &&
            Items(Get(page, "Marks")).All(mark => Get(mark, "SourceOrdinal") is not null));
    }
    private static bool IsSourceKey(object candidate)
    {
        var key = Get(candidate, "ArchiveKey"); var image = key is null ? null : Get(key, "Image");
        return image is not null && Convert.ToInt32(Get(image, "DocumentId")) == SourceDocument && Convert.ToInt32(Get(image, "ImageId")) == SourceImage &&
            Get(image, "Format")?.ToString() == "TIF" && Convert.ToInt32(Get(image, "Pages")) == 3 && Convert.ToInt64(Get(image, "Bytes")) == 174466;
    }
    private object Graph() => Get(Get(editor!, "State")!, "Graph")!;
    private object[] Pages() => Items(Get(Graph(), "Pages"));
    private string GraphFingerprint() => JsonSerializer.Serialize(new { Revision = Get(Graph(), "Revision"), Format = Get(Graph(), "Format")?.ToString(),
        CanUndo = Get(Graph(), "CanUndo"), CanRedo = Get(Graph(), "CanRedo"),
        Pages = Pages().Select(page => new { Id = Get(page, "Id"), ArtifactId = Get(page, "ArtifactId"), SourcePageIndex = Get(page, "SourcePageIndex"),
            IsIncluded = Get(page, "IsIncluded"), Transform = Get(page, "Transform"), Crop = Get(page, "Crop"), Color = Get(page, "Color")?.ToString(),
            AnnotationOutput = Get(page, "AnnotationOutput")?.ToString(), StampOutput = Get(page, "StampOutput")?.ToString() }).ToArray() }, HookManifest.Json);
    private object EditorFacts() => new { SourceDocument, SourceImage, DraftId = draft, Revision = editor is null ? null : Get(Graph(), "Revision"),
        Dirty = editor is not null && Bool(editor, "IsDirty"), IsClosed = editor is not null && Bool(editor, "IsClosed"),
        Availability = editor is null ? null : Get(Get(editor, "State")!, "Availability")?.ToString(), CanEdit = editor is not null && Bool(editor, "CanEdit"),
        PageIds = editor is null ? [] : Pages().Select(PageId).ToArray(), PageCount = editor is null ? 0 : Pages().Length,
        CanUndo = editor is not null && Bool(Graph(), "CanUndo"), CanRedo = editor is not null && Bool(Graph(), "CanRedo"),
        WholeGraphMatchesPinned = editor is not null && GraphFingerprint() == graphPin };
    private static object ResultFacts(object result) => new { OperationId = Get(result, "OperationId"), Outcome = Get(result, "Outcome")?.ToString(),
        Phase = Get(result, "Phase")?.ToString(), Backend = Get(result, "Backend")?.ToString(), Identities = Get(result, "Identities"),
        Required = Get(result, "Required")?.ToString(), Completed = Get(result, "Completed")?.ToString(), IsComplete = Get(result, "IsComplete") };
    private static object? FindEditor(Window main) => Visuals(main).OfType<FrameworkElement>().Where(value => value.IsVisible &&
        value.GetType().FullName == "DocView.Presentation.Wpf.DocumentEditorSurface").Select(value => value.DataContext).SingleOrDefault(value => value is not null && IsSourceKey(value));
    private static Guid PageId(object page) => (Guid)Get(page, "Id")!;
    private static object[] Items(object? value) => value is IEnumerable list ? list.Cast<object>().ToArray() : [];
    private static object? Get(object? value, string property) => value?.GetType().GetProperty(property, Instance)?.GetValue(value);
    private static bool Bool(object value, string property) => Get(value, property) is true;
    private static int TypeId(object model) => Convert.ToInt32(Get(Get(Get(model, "Input")!, "Values")!, "TypeId"));
    private static int[] Persons(object model) => Items(Get(Get(model, "Input")!, "EditablePersonIds")).Select(Convert.ToInt32).ToArray();
    private static string Canonical(int image) => Path.Combine(@"C:\docView_migration\TestArchive\v1", (image / 10000).ToString("D4"), image.ToString("D8") + ".tif");
    private static string Hash(string path) { using var file = File.OpenRead(path); return Convert.ToHexString(SHA256.HashData(file)); }
    private static string Id(DependencyObject value) => AutomationProperties.GetAutomationId(value);
    private static IEnumerable<Window> Windows() => Application.Current.Windows.Cast<Window>();
    private static bool HasSaveEntryWindow() => Windows().Any(window => Id(window) is "Save.Native.Archive.Window" or "Save.New.Window");
    private static T Find<T>(DependencyObject root, string id) where T : DependencyObject => Visuals(root).OfType<T>().Single(value => Id(value) == id);
    private static IEnumerable<DependencyObject> Visuals(DependencyObject root) { yield return root; for (int index = 0; index < VisualTreeHelper.GetChildrenCount(root); index++) foreach (var value in Visuals(VisualTreeHelper.GetChild(root, index))) yield return value; }
    private async Task Wait(Func<bool> condition) { while (!condition()) { lifetime.Token.ThrowIfCancellationRequested(); await Task.Delay(50, lifetime.Token); } }

    private async Task CheckStandAsync(string phase, int firstDocument, int firstImage, bool sourceReplaced)
    {
        bool afterFirst = firstDocument > 0;
        var database = LegacyDatabaseConnections.Resolve()[LegacyDatabaseRole.Documents].CreateExecutor(
            NullLogger<SqlDatabaseExecutor>.Instance, readOnlyMetadataProbe: true);
        string raw = (string)typeof(SqlDatabaseExecutor).GetField("connectionString", Instance)!.GetValue(database)!;
        var configuration = new SqlConnectionStringBuilder(raw);
        if (!configuration.DataSource.Equals("localhost", StringComparison.OrdinalIgnoreCase) || configuration.InitialCatalog != "Документы" || !configuration.IntegratedSecurity)
            throw new InvalidDataException("Dedicated localhost integrated Documents readonly connection required.");
        var rows = await database.QueryAsync<SavePartGuardRow>("Validation.NormalMainHook.SavePartReadonlyGuard", """
            SELECT CONVERT(nvarchar(128),@@SERVERNAME) ServerName,DB_NAME() DatabaseName,
              CONVERT(nvarchar(128),SERVERPROPERTY('Edition')) Edition,CONVERT(int,SERVERPROPERTY('EngineEdition')) EngineEdition,
              (SELECT COUNT(*) FROM Инвентаризация.dbo.Сотрудники WHERE SID=SUSER_SID()) ActorCount,
              (SELECT MIN(КодСотрудника) FROM Инвентаризация.dbo.Сотрудники WHERE SID=SUSER_SID()) ActorId,
              (SELECT MIN(ФИО) FROM Инвентаризация.dbo.Сотрудники WHERE SID=SUSER_SID()) ActorLabel,
              (SELECT MIN(CONVERT(nvarchar(512),Примечания)) FROM Инвентаризация.dbo.Сотрудники WHERE SID=SUSER_SID()) ActorMarker,
              (SELECT COUNT(*) FROM Документы) DocumentCount,
              (SELECT COUNT(*) FROM Документы WHERE CONVERT(nvarchar(4000),Описание) LIKE N'DOCVIEW-TEST-v1%' OR НазваниеДокумента LIKE N'DOCVIEW-TEST-v1%') MarkedDocumentCount,
              (SELECT COUNT(*) FROM Документы WHERE CONVERT(nvarchar(500),Описание)=@Marker) MarkerCount,
              (SELECT COUNT(*) FROM dbo.ИзображенияДокументов) ImageCount,
              (SELECT COUNT(*) FROM dbo.vwИзображенияДокументов) VisibleImageCount,
              (SELECT Сервер FROM АрхивыИзображений WHERE КодАрхиваИзображений=1) ArchiveServer,
              (SELECT ЛокальныйПуть FROM АрхивыИзображений WHERE КодАрхиваИзображений=1) ArchiveLocalRoot,
              (SELECT СетевойПуть FROM АрхивыИзображений WHERE КодАрхиваИзображений=1) ArchiveNetworkRoot,
              (SELECT СетевойПутьScan FROM АрхивыИзображений WHERE КодАрхиваИзображений=1) ScannerRoot,
              (SELECT КодИзображенияДокументаОсновного FROM Документы WHERE КодДокумента=@SourceDocument) SourceMain,
              (SELECT COUNT(*) FROM dbo.ИзображенияДокументов WHERE КодДокумента=@SourceDocument) SourceImageCount,
              (SELECT COUNT(*) FROM Документы WHERE КодДокумента=@SourceDocument AND КодТипаДокумента=2 AND НазваниеДокумента=@SourceMarker AND CONVERT(nvarchar(500),Описание)=@SourceMarker) SourceDocumentCount,
              (SELECT RTRIM(ТипИзображения) FROM dbo.ИзображенияДокументов WHERE КодДокумента=@SourceDocument AND КодИзображенияДокумента=@SourceImage) SourceFormat,
              (SELECT Страниц FROM dbo.ИзображенияДокументов WHERE КодДокумента=@SourceDocument AND КодИзображенияДокумента=@SourceImage) SourcePages,
              (SELECT CONVERT(bigint,Размер) FROM dbo.ИзображенияДокументов WHERE КодДокумента=@SourceDocument AND КодИзображенияДокумента=@SourceImage) SourceBytes,
              (SELECT COUNT(*) FROM dbo.АрхивыИзображений_ИзображенияДокументов WHERE КодИзображенияДокумента=@SourceImage AND КодАрхиваИзображений=1) SourceArchiveMember,
              (SELECT COUNT(*) FROM Документы WHERE КодДокумента=@FirstDocument AND КодТипаДокумента=2 AND НазваниеДокумента=@Marker AND CONVERT(nvarchar(500),Описание)=@Marker AND КодИзображенияДокументаОсновного=@FirstImage) FirstDocumentCount,
              (SELECT COUNT(*) FROM dbo.ИзображенияДокументов WHERE КодДокумента=@FirstDocument) FirstImageCount,
              (SELECT RTRIM(ТипИзображения) FROM dbo.ИзображенияДокументов WHERE КодДокумента=@FirstDocument AND КодИзображенияДокумента=@FirstImage AND Сохранил=4) FirstFormat,
              (SELECT Страниц FROM dbo.ИзображенияДокументов WHERE КодДокумента=@FirstDocument AND КодИзображенияДокумента=@FirstImage) FirstPages,
              (SELECT CONVERT(bigint,Размер) FROM dbo.ИзображенияДокументов WHERE КодДокумента=@FirstDocument AND КодИзображенияДокумента=@FirstImage) FirstBytes,
              (SELECT COUNT(*) FROM dbo.АрхивыИзображений_ИзображенияДокументов WHERE КодИзображенияДокумента=@FirstImage AND КодАрхиваИзображений=1) FirstArchiveMember;
            """, new { SourceDocument, SourceImage, FirstDocument = firstDocument, FirstImage = firstImage, Marker = manifest.CaseName,
                SourceMarker = "DOCVIEW-TEST-v1-C65-SCANNER-a451f74b90b34470a25e734dcadae609" }, lifetime.Token);
        var row = rows.Single();
        var failed = new List<string>();
        void Require(bool condition, string field) { if (!condition) failed.Add(field); }
        Require(row.ServerName == "OTR-AGENT-W-DEV" && row.DatabaseName == "Документы" && row.Edition == "Developer Edition (64-bit)" && row.EngineEdition == 3, "ExactStand");
        Require(row.ActorCount == 1 && row.ActorId == 4 && row.ActorLabel == "Тестов А." && row.ActorMarker == "DOCVIEW-TEST-v1", "ExactMarkedActor");
        Require(row.DocumentCount == manifest.ExpectedDocumentCount + (afterFirst ? 1 : 0) && row.MarkedDocumentCount == row.DocumentCount, "ExactAllMarkedDocumentCount");
        Require(row.ImageCount == manifest.ExpectedImageCount + (afterFirst ? 1 : 0) && row.VisibleImageCount == manifest.ExpectedVisibleImageCount + (afterFirst ? 1 : 0), "ExactBaseAndVisibleImageCounts");
        Require(row.MarkerCount == (afterFirst ? 1 : 0), "ExactOwnCaseMarkerCount");
        Require(row.ArchiveServer == "OTR-AGENT-W-DEV" && row.ArchiveLocalRoot == @"C:\docView_migration\TestArchive\v1" && row.ArchiveNetworkRoot == row.ArchiveLocalRoot && row.ScannerRoot == @"C:\docView_migration\TestScan", "ExactArchiveScannerRoots");
        Require(row.SourceDocumentCount == 1 && row.SourceMain == SourceImage && row.SourceImageCount == 1 && row.SourceArchiveMember == 1 && row.SourceFormat == "TIF" && row.SourcePages == (sourceReplaced ? 2 : 3), "ExactSourceDocumentImageMainMembershipAndPages");
        Require(File.Exists(SourceCanonical) && new FileInfo(SourceCanonical).Length == row.SourceBytes && (sourceReplaced ? Hash(SourceCanonical) != SourceSha : row.SourceBytes == 174466 && Hash(SourceCanonical) == SourceSha), "SourcePhysicalBeforeOrAfter");
        if (afterFirst)
            Require(row.FirstDocumentCount == 1 && row.FirstImageCount == 1 && row.FirstArchiveMember == 1 && row.FirstFormat == "TIF" && row.FirstPages == 1 &&
                row.FirstBytes > 0 && File.Exists(Canonical(firstImage)) && new FileInfo(Canonical(firstImage)).Length == row.FirstBytes, "ExactFirstActualIdentitiesAndOnePageNativeMembership");
        File.WriteAllText(Path.Combine(manifest.ReceiptDirectory, $"savepart-readonly-guard-{++guardObservations:D3}.json"), JsonSerializer.Serialize(new
        {
            Phase = phase, Passed = failed.Count == 0, FailedFields = failed, SqlWrites = false,
            Expected = new { BaseDocumentCount = manifest.ExpectedDocumentCount, BaseImageCount = manifest.ExpectedImageCount,
                BaseVisibleImageCount = manifest.ExpectedVisibleImageCount, AfterFirst = afterFirst, SourceDocument, SourceImage, FirstDocument = firstDocument, FirstImage = firstImage, SourceReplaced = sourceReplaced },
            Observed = new { row.DocumentCount, row.MarkedDocumentCount, row.ImageCount, row.VisibleImageCount, row.MarkerCount,
                row.SourcePages, row.SourceBytes, row.FirstPages, row.FirstBytes }
        }, HookManifest.Json));
        if (failed.Count != 0) throw new InvalidDataException("Readonly SavePart phase guard failed; no QA save/retry is permitted.");
    }
    private sealed class SavePartGuardRow
    {
        public string ServerName { get; set; } = ""; public string DatabaseName { get; set; } = "";
        public string Edition { get; set; } = ""; public int EngineEdition { get; set; }
        public int ActorCount { get; set; } public int ActorId { get; set; } public string ActorLabel { get; set; } = ""; public string ActorMarker { get; set; } = "";
        public int DocumentCount { get; set; } public int MarkedDocumentCount { get; set; } public int MarkerCount { get; set; }
        public int ImageCount { get; set; } public int VisibleImageCount { get; set; }
        public string ArchiveServer { get; set; } = ""; public string ArchiveLocalRoot { get; set; } = "";
        public string ArchiveNetworkRoot { get; set; } = ""; public string ScannerRoot { get; set; } = "";
        public int? SourceMain { get; set; } public int SourceImageCount { get; set; } public int SourceDocumentCount { get; set; }
        public string? SourceFormat { get; set; } public int? SourcePages { get; set; } public long? SourceBytes { get; set; } public int SourceArchiveMember { get; set; }
        public int FirstDocumentCount { get; set; } public int FirstImageCount { get; set; } public string? FirstFormat { get; set; }
        public int? FirstPages { get; set; } public long? FirstBytes { get; set; } public int FirstArchiveMember { get; set; }
    }
}
