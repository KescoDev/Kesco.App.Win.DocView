using System.Buffers.Binary;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Windows;
using System.Windows.Controls;
using BitMiracle.LibTiff.Classic;
using DocView.Application;
using DocView.DataAccess;
using DocView.Domain;
using DocView.Imaging.Contracts;
using DocView.Infrastructure;
using DocView.Persistence.SqlServer;
using DocView.Presentation.Core;
using Microsoft.Extensions.Logging.Abstractions;
using Orientation = BitMiracle.LibTiff.Classic.Orientation;

internal sealed record Native65CapabilityManifest
{
    internal const string QaRoot = @"C:\Dev\StandRecovery-2026-10-25\c65-capabilities-07b4cb3e7ec84ce590dcb6d63212109f";
    public int SchemaVersion { get; init; }
    public string Mode { get; init; } = "";
    public string Capability { get; init; } = "";
    public bool NativeWritesApproved { get; init; }
    public bool FaxesPausedAcknowledged { get; init; }
    public string CaseId { get; init; } = "";
    public string NativePinPath { get; init; } = "";
    public string NativePinSha256 { get; init; } = "";
    public string InputPath { get; init; } = "";
    public string InputSha256 { get; init; } = "";
    public int ExpectedDocumentCount { get; init; }
    public int ExpectedImageCount { get; init; }
    public int ExpectedVisibleImageCount { get; init; }
    public string ExpectedActorLabel { get; init; } = "";
    public DateOnly DocumentDate { get; init; }
    public Guid OperationId { get; init; }
    public int DocumentId { get; init; }
    public int ImageId { get; init; }
    public int WriterProcessId { get; init; }
    public string WriterReceiptPath { get; init; } = "";
    public string WriterReceiptSha256 { get; init; } = "";
    [JsonIgnore] public bool Zero => Capability == "ZeroDpiRgbRotate90";
    [JsonIgnore] public string Marker => "DOCVIEW-TEST-v1:C65-CAP-" + CaseId;
    [JsonIgnore] public string Name => "DOCVIEW-TEST-v1-C65-CAP-" + CaseId;
    internal static Native65CapabilityManifest Read(string path, string mode, string suppliedWorker)
    {
        if (!Path.IsPathFullyQualified(path) || new FileInfo(path).Length is <= 0 or > 16384) throw new InvalidDataException("Bounded absolute capability manifest required.");
        var m = JsonSerializer.Deserialize<Native65CapabilityManifest>(File.ReadAllText(path), new JsonSerializerOptions
        { UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow, AllowDuplicateProperties = false }) ?? throw new InvalidDataException("Missing capability manifest.");
        string input = Path.Combine(QaRoot, "inputs", m.Zero ? "DOCVIEW-TEST-v1-C65-CAP-ZERODPI-RGB.tif" : "DOCVIEW-TEST-v1-C65-CAP-YCBCR-11555.tif");
        if (m.SchemaVersion != 1 || m.Mode != mode || mode is not ("Author" or "Save" or "Verify") || m.Capability is not ("YcbcrQ0Subset" or "ZeroDpiRgbRotate90") ||
            !Guid.TryParseExact(m.CaseId, "N", out _) || m.NativeWritesApproved != (mode == "Save") || !m.FaxesPausedAcknowledged || !Inside(path, QaRoot) ||
            !Same(m.InputPath, input) || !Same(m.NativePinPath, Path.Combine(QaRoot, "current-native-pin-v2.json")) ||
            m.NativePinSha256 != "EBD4021C72F6046A49297143900455363A120D2634588774C527AD4FA45EBCAF" || Hash(m.NativePinPath) != m.NativePinSha256 ||
            m.ExpectedDocumentCount < 163 || m.ExpectedImageCount < 174 || m.ExpectedVisibleImageCount < 172 || m.ExpectedActorLabel != "Тестов А." ||
            m.DocumentDate.Year < 2026 || m.DocumentDate > DateOnly.FromDateTime(DateTime.Today))
            throw new InvalidDataException("Exact dedicated capability case, pin, count, actor and explicit mode required.");
        if (mode == "Author")
        { if (!m.Zero || File.Exists(input) || m.InputSha256.Length != 0) throw new InvalidDataException("Author creates only an unused exact zero-DPI fixture."); }
        else if (!File.Exists(input) || new FileInfo(input).Length is <= 0 or > 64L * 1024 * 1024 || !Digest(m.InputSha256) || Hash(input) != m.InputSha256 ||
            !m.Zero && m.InputSha256 != "6240849D56ECF666C0F9B661037944E89FC7B5B8F8FDB0659D1FE617D4CACFBA")
            throw new InvalidDataException("Exact bounded, hash-pinned input required.");
        if (mode == "Verify" && (m.OperationId == Guid.Empty || m.DocumentId <= 0 || m.ImageId <= 0 || m.WriterProcessId <= 0 || m.WriterProcessId == Environment.ProcessId ||
            !Inside(m.WriterReceiptPath, QaRoot) || !Digest(m.WriterReceiptSha256) || new FileInfo(m.WriterReceiptPath).Length is <= 0 or > 32768 || Hash(m.WriterReceiptPath) != m.WriterReceiptSha256))
            throw new InvalidDataException("Fresh verification requires exact original writer receipt/operation/identities; never replay.");
        foreach (string p in new[] { path, m.NativePinPath, m.InputPath }) NoReparse(p);
        if (mode == "Verify") NoReparse(m.WriterReceiptPath);
        using var pin = JsonDocument.Parse(File.ReadAllText(m.NativePinPath));
        var data = pin.RootElement; string app = data.GetProperty("ApplicationDirectory").GetString()!;
        if (data.GetProperty("ProductCommit").GetString() != "66dc23e1836f3d99f3de0002a18715bfb0d49f9d" || !Same(app, Path.Combine(QaRoot, "current-native-app")) ||
            !Same(suppliedWorker, Path.Combine(app, "ImagingWorker", "DocView.Imaging.Worker.exe"))) throw new InvalidDataException("Private reviewed build66 and exact private worker required.");
        foreach (var item in data.GetProperty("Pins").EnumerateArray())
        { string p = Path.GetFullPath(Path.Combine(app, item.GetProperty("Path").GetString()!)); if (!Inside(p, app) || Hash(p) != item.GetProperty("Sha256").GetString()) throw new InvalidDataException("Private build pin changed."); NoReparse(p); }
        string wpf = typeof(DocView.Presentation.Wpf.MailComposeWindow).Assembly.Location;
        if (Hash(wpf) != "DE76A3311AB8CA291847EB176578F46A620EBA5B670561DE9D57BDB2BCD84DE7" ||
            typeof(DocView.Presentation.Wpf.MailComposeWindow).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>().Single(x => x.Key == "DocViewTiffBackend").Value != "Native")
            throw new InvalidDataException("Probe must load the exact pinned Native WPF build66, not rebuilt project references.");
        Native65Runtime.RequireWorkerBinding(suppliedWorker, Path.Combine(AppContext.BaseDirectory, "ImagingWorker", "DocView.Imaging.Worker.exe"));
        return m;
    }
    internal static bool Same(string a, string b) => Path.IsPathFullyQualified(a) && Path.GetFullPath(a).Equals(Path.GetFullPath(b), StringComparison.OrdinalIgnoreCase);
    internal static bool Inside(string path, string parent) => Path.IsPathFullyQualified(path) && Path.GetFullPath(path).StartsWith(Path.TrimEndingDirectorySeparator(Path.GetFullPath(parent)) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
    internal static bool Digest(string value) => value.Length == 64 && value.All(char.IsAsciiHexDigit);
    internal static string Hash(string path) => Native65Runtime.Hash(path);
    internal static void NoReparse(string path)
    { for (FileSystemInfo? i = new FileInfo(path); i is not null; i = i is FileInfo f ? f.Directory : ((DirectoryInfo)i).Parent) if (i.Exists && (i.Attributes & FileAttributes.ReparsePoint) != 0) throw new InvalidDataException("No reparse capability paths."); }
}

internal sealed partial class Native65Runtime
{
    internal static async Task<SqlDatabaseExecutor> CapabilityPortAsync(Native65CapabilityManifest m, Native65Telemetry telemetry, bool after, CancellationToken token)
    {
        var database = LegacyDatabaseConnections.Resolve()[LegacyDatabaseRole.Documents].CreateExecutor(NullLogger<SqlDatabaseExecutor>.Instance, readOnlyMetadataProbe: true, management: telemetry);
        RequireLocalConfiguredSource(database); await CapabilityGuardAsync(database, m, after, token); return database;
    }
    internal static async Task<Native65Runtime> OpenCapabilityAsync(Native65CapabilityManifest m, string worker, string receipts, CancellationToken token)
    {
        var telemetry = new Native65Telemetry(); await CapabilityPortAsync(m, telemetry, false, token);
        return await ComposeAsync(null, (db, ct) => CapabilityGuardAsync(db, m, false, ct), telemetry,
            Path.Combine(AppContext.BaseDirectory, "ImagingWorker", "DocView.Imaging.Worker.exe"), receipts, token);
    }
    internal static async Task CapabilityGuardAsync(SqlDatabaseExecutor database, Native65CapabilityManifest m, bool after, CancellationToken token)
    {
        var dto = new Native65NewPdfManifest { ExpectedDocumentCount = m.ExpectedDocumentCount, ExpectedActorLabel = m.ExpectedActorLabel, Marker = m.Marker };
        var row = await Native65NewPdfGuard.ReadAsync(database, dto, !after, token); // Reuse environment query only; older fixture validation is unchanged.
        if (after && m.DocumentId > 0 && row.DocumentId != m.DocumentId) throw new InvalidDataException("Exact result document differs from original marker receipt.");
        var counts = (await database.QueryAsync<CapabilityEnvironment>("Validation.C65.CapabilityEnvironment", """
            SELECT (SELECT COUNT(*) FROM dbo.ИзображенияДокументов) ImageCount,
                (SELECT COUNT(*) FROM dbo.vwИзображенияДокументов) VisibleImageCount,
                (SELECT CONVERT(int,value_in_use) FROM sys.configurations WHERE name='max server memory (MB)') MaximumMemory,
                (SELECT CONVERT(int,value_in_use) FROM sys.configurations WHERE name='Ole Automation Procedures') OleEnabled,
                (SELECT CONVERT(int,value_in_use) FROM sys.configurations WHERE name='xp_cmdshell') XpEnabled,
                (SELECT СетевойПутьScan FROM АрхивыИзображений WHERE КодАрхиваИзображений=1) ScanRoot;
            """, null, token)).Single();
        if (counts.ImageCount != m.ExpectedImageCount + (after ? 1 : 0) || counts.VisibleImageCount != m.ExpectedVisibleImageCount + (after ? 1 : 0) ||
            counts.MaximumMemory != 4096 || counts.OleEnabled != 1 || counts.XpEnabled != 0 || !Native65CapabilityManifest.Same(counts.ScanRoot, @"C:\docView_migration\TestScan"))
            throw new InvalidDataException("Exact stand image-count/configuration fence failed.");
    }
    private sealed class CapabilityEnvironment
    { public int ImageCount { get; set; } public int VisibleImageCount { get; set; } public int MaximumMemory { get; set; } public int OleEnabled { get; set; } public int XpEnabled { get; set; } public string ScanRoot { get; set; } = ""; }
}

internal static partial class Program
{
    private static async Task RunSave65NativeCapabilityAsync(string manifestPath, string mode)
    {
        var m = Native65CapabilityManifest.Read(manifestPath, mode, worker);
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(3));
        await using var monitor = new C65CapabilityProcesses(deadline);
        try
        {
            if (mode == "Author") { C65CapabilityAuthor(m); return; }
            C65CapabilityValidateSource(m);
            if (mode == "Verify")
            {
                using var writer = JsonDocument.Parse(File.ReadAllText(m.WriterReceiptPath)); var r = writer.RootElement;
                Check(r.GetProperty("OperationId").GetGuid() == m.OperationId && r.GetProperty("DocumentId").GetInt32() == m.DocumentId && r.GetProperty("ImageId").GetInt32() == m.ImageId &&
                    r.GetProperty("WriterProcessId").GetInt32() == m.WriterProcessId && r.GetProperty("InputSha256").GetString() == m.InputSha256 &&
                    r.GetProperty("CaseId").GetString() == m.CaseId && r.GetProperty("Capability").GetString() == m.Capability, "C65Capability:ExactOriginalWriterReceiptFreshProcess");
                var telemetry = new Native65Telemetry(); var database = await Native65Runtime.CapabilityPortAsync(m, telemetry, true, deadline.Token);
                await C65CapabilityVerifyAsync(m, database, telemetry, m.OperationId, m.DocumentId, m.ImageId, deadline.Token);
                Check(telemetry.ImageDispatches == 0, "C65Capability:FreshVerificationNoImageRpc");
            }
            else await C65CapabilitySaveAsync(m, deadline.Token);
        }
        catch (Exception error)
        { File.WriteAllText(Path.Combine(root, "capability-original-failure.json"), JsonSerializer.Serialize(new { Type = error.GetType().Name, error.Message, NoRetry = true }, Native65Runtime.Json)); throw; }
        finally
        {
            await monitor.FinishAsync();
            File.WriteAllText(Path.Combine(root, "capability-lifetime.json"), JsonSerializer.Serialize(monitor.Snapshot(), Native65Runtime.Json));
            Check(monitor.WithinBudget && (mode == "Author" || monitor.ObservedWorkerCount > 0) && C65CapabilityProcesses.ChildIds().Length == 0, "C65Capability:OwnedWorkersObservedExitedAndSampledMemoryBelow2GiB");
        }
    }
    private static void C65CapabilityAuthor(Native65CapabilityManifest m)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(m.InputPath)!);
        using (var reserved = new FileStream(m.InputPath, FileMode.CreateNew, FileAccess.Write)) { }
        using (var image = Tiff.Open(m.InputPath, "w") ?? throw new InvalidDataException("Cannot author fixture."))
        for (int page = 0; page < 2; page++)
        {
            image.SetField(TiffTag.IMAGEWIDTH, 96); image.SetField(TiffTag.IMAGELENGTH, 64); image.SetField(TiffTag.BITSPERSAMPLE, 8);
            image.SetField(TiffTag.SAMPLESPERPIXEL, 3); image.SetField(TiffTag.PHOTOMETRIC, Photometric.RGB); image.SetField(TiffTag.PLANARCONFIG, PlanarConfig.CONTIG);
            image.SetField(TiffTag.COMPRESSION, Compression.NONE); image.SetField(TiffTag.ORIENTATION, Orientation.TOPLEFT); image.SetField(TiffTag.ROWSPERSTRIP, 64);
            image.SetField(TiffTag.XRESOLUTION, 0d); image.SetField(TiffTag.YRESOLUTION, 0d); image.SetField(TiffTag.RESOLUTIONUNIT, ResUnit.INCH);
            image.SetField(TiffTag.IMAGEDESCRIPTION, "DOCVIEW-TEST-v1:C65-CAP valid zero-DPI RGB asymmetric gradient page " + (page + 1));
            for (int y = 0; y < 64; y++) { byte[] row = new byte[96 * 3]; for (int x = 0; x < 96; x++) { row[x * 3] = (byte)((x * 3 + y + page * 29) % 256); row[x * 3 + 1] = (byte)((x + y * 5 + page * 47) % 256); row[x * 3 + 2] = (byte)((x * 7 + y * 3 + page * 71) % 256); } if (!image.WriteScanline(row, y)) throw new InvalidDataException("Authored scanline failed."); }
            if (!image.WriteDirectory()) throw new InvalidDataException("Authored directory failed.");
        }
        C65CapabilityValidateSource(m with { InputSha256 = Hash(m.InputPath) });
        var expected = C65CapabilityPixels(m.InputPath, 1, true);
        File.WriteAllText(Path.Combine(root, "capability-authored-fixture.json"), JsonSerializer.Serialize(new { m.InputPath, InputSha256 = Hash(m.InputPath), Pages = 2, SourceWidth = 96, SourceHeight = 64,
            ExpectedWidth = expected.Width, ExpectedHeight = expected.Height, ExpectedRgba8Sha256 = expected.Sha, DpiX = 0, DpiY = 0, DescriptionMarker = "DOCVIEW-TEST-v1:C65-CAP", Sql = false }, Native65Runtime.Json));
        Check(true, "C65Capability:AuthoredValidTwoPageRgbZeroDpiIndependentGradientAndNativePixels");
    }
    private static void C65CapabilityValidateSource(Native65CapabilityManifest m)
    {
        using var t = Tiff.Open(m.InputPath, "r") ?? throw new InvalidDataException("Missing TIFF.");
        if (t.NumberOfDirectories() != 2) throw new InvalidDataException("Exactly two source pages required.");
        for (short p = 0; p < 2; p++)
        {
            if (!t.SetDirectory(p) || t.GetFieldDefaulted(TiffTag.ORIENTATION)[0].ToInt() != 1) throw new InvalidDataException("Two top-left pages required.");
            if (!m.Zero) continue;
            if (t.GetField(TiffTag.IMAGEWIDTH)[0].ToInt() != 96 || t.GetField(TiffTag.IMAGELENGTH)[0].ToInt() != 64 ||
                t.GetField(TiffTag.BITSPERSAMPLE)[0].ToInt() != 8 || t.GetField(TiffTag.SAMPLESPERPIXEL)[0].ToInt() != 3 || t.GetField(TiffTag.PHOTOMETRIC)[0].ToInt() != 2 ||
                t.GetField(TiffTag.XRESOLUTION)[0].ToDouble() != 0 || t.GetField(TiffTag.YRESOLUTION)[0].ToDouble() != 0 ||
                !t.GetField(TiffTag.IMAGEDESCRIPTION)[0].ToString().StartsWith("DOCVIEW-TEST-v1:C65-CAP", StringComparison.Ordinal)) throw new InvalidDataException("Exact authored valid zero-DPI RGB required.");
            var pixels = new int[96 * 64]; if (!t.ReadRGBAImageOriented(96, 64, pixels, Orientation.TOPLEFT)) throw new InvalidDataException("Independent authored decode failed.");
            for (int y = 0; y < 64; y++) for (int x = 0; x < 96; x++)
            { int sample = pixels[y * 96 + x]; if ((sample & 255) != (x * 3 + y + p * 29) % 256 || ((sample >> 8) & 255) != (x + y * 5 + p * 47) % 256 || ((sample >> 16) & 255) != (x * 7 + y * 3 + p * 71) % 256) throw new InvalidDataException("Authored source gradient differs."); }
        }
    }
    private static async Task C65CapabilitySaveAsync(Native65CapabilityManifest m, CancellationToken token)
    {
        var runtime = await Native65Runtime.OpenCapabilityAsync(m, worker, root, token);
        var owner = new Window { Title = "C65 native capability QA actor", Width = 500, Height = 200, Content = new TextBlock { Text = "QA actor invokes actual public local editor and native save controls." } };
        owner.Show(); Interlocked.Exchange(ref native65UiShown, 1); runtime.ConfigureDesktop(owner);
        DocumentEditorViewModel? editor = null; Task? pending = null; Exception? original = null;
        try
        {
            editor = await (Task<DocumentEditorViewModel>)runtime.EditingRuntimeObject.GetType().GetMethod("OpenLocalFileAsync", Instance)!.Invoke(runtime.EditingRuntimeObject, [m.InputPath, owner, token])!;
            await Wait(() => editor.CanEdit && editor.Pages.Count == 2);
            var first = editor.Pages[0].Id; var last = editor.Pages[1].Id;
            editor.SetSelection([first]); await editor.DeleteCommand.ExecuteAsync();
            await Wait(() => editor.CanEdit && !editor.Pages.Single(p => p.Id == first).IsIncluded);
            editor.SetSelection([last]); if (m.Zero) await editor.RotateClockwiseCommand.ExecuteAsync();
            await Wait(() => editor.CanEdit && editor.Pages.Single(p => p.Id == last).Transform.QuarterTurns == (m.Zero ? 1 : 0));
            var graph = editor.State!.Graph;
            Check(graph.Pages.Length == 2 && graph.Pages.Count(p => p.IsIncluded) == 1 && graph.Pages.Single(p => p.IsIncluded).Id == last && graph.IsDirty && graph.CanUndo,
                "C65Capability:ActualPublicDeleteAndOptionalRotateRetainOriginalTwoPageDirtyUndoGraph");
            pending = (Task)runtime.Desktop.GetType().GetMethod("ShowNewAsync", Instance)!.Invoke(runtime.Desktop, [owner, null, token, null, editor, false])!;
            var chooser = await WaitNative65WindowAsync("Save.Native.Archive.Window", pending, token);
            var archives = Find<ComboBox>(chooser, "Save.Native.Archive.Selection");
            archives.SelectedItem = archives.Items.Cast<object>().Single(item => item.GetType().GetProperty("Archive", Instance)!.GetValue(item) is NativeDocumentSaveArchive { ArchiveId: 1 });
            await Click(chooser, "Save.Native.Archive.Accept");
            var window = await WaitNative65WindowAsync("Save.New.Window", pending, token);
            var model = (DocumentSaveViewModel)window.GetType().GetField("model", Instance)!.GetValue(window)!;
            await Wait(() => model.DefaultsLoaded && model.CanEditRequisites && model.HasSource);
            var directories = (PagedSaveDirectoryViewModel)runtime.Desktop.GetType().GetField("directories", Instance)!.GetValue(runtime.Desktop)!;
            var rows = await directories.ResolveSelectedAsync(2, [1, 2], token);
            var type = Find<ComboBox>(window, "Save.New.Type"); type.ItemsSource = rows.Types; type.SelectedValue = 2;
            await Wait(() => model.Input.Values.TypeId == 2 && model.TypeOptions is not null && !model.IsBusy);
            if (!model.TypeOptions!.HasCustomName) throw new InvalidDataException("Exact native type2 custom-name capability changed.");
            var persons = Find<ListBox>(window, "Save.New.Persons"); persons.ItemsSource = rows.Persons; persons.SelectAll();
            Find<CheckBox>(window, "Save.New.CustomName").IsChecked = true; Find<TextBox>(window, "Save.New.Name").Text = m.Name;
            Find<CheckBox>(window, "Save.New.NoNumber").IsChecked = true; Find<DatePicker>(window, "Save.New.Date").SelectedDate = m.DocumentDate.ToDateTime(TimeOnly.MinValue);
            await Click(window, "Save.New.Accept"); await Wait(() => model.RequisitesAccepted && !model.IsBusy);
            Find<TextBox>(window, "Save.New.Description").Text = m.Marker; Find<RadioButton>(window, "Save.New.Tiff").IsChecked = true;
            Find<CheckBox>(window, "Save.New.Work").IsChecked = true;
            foreach (string id in new[] { "Open", "Message", "Template", "Navigate" }) Find<CheckBox>(window, "Save.New." + id).IsChecked = false;
            Check(model.Input.EditablePersonIds.Order().SequenceEqual([1, 2]) && model.Input.Values.Name == m.Name && model.Input.Values.Description == m.Marker && model.Format == EditingOutputFormat.Tiff &&
                model.PostSave is { Choices.AddToWork: true, Choices.SendMessage: false, Choices.OpenSaved: false, OpenInNewWindow: false, RememberTemplate: false, CreateElectronicForm: false, CreateSlaveElectronicForm: false },
                "C65Capability:RealControlsExactRequisitesAndWorkOnlyBeforeOneFinalSubmit");
            await Native65Runtime.CapabilityGuardAsync(runtime.DatabasePort, m, false, token);
            Check(Hash(m.InputPath) == m.InputSha256 && editor.State.Graph == graph, "C65Capability:ExactSourceAndReviewedGraphImmediatelyBeforeSingleDispatch");
            using (var stream = new FileStream(Path.Combine(root, "capability-before-dispatch.json"), FileMode.CreateNew, FileAccess.Write)) JsonSerializer.Serialize(stream, new { m.CaseId, m.Capability, m.Marker, m.InputSha256, graph.Revision, SelectedSourcePage = 2, QuarterTurns = m.Zero ? 1 : 0, SingleFinalAccept = true }, Native65Runtime.Json);
            Capture(window, "capability-before-single-final-submit");
            await Click(window, "Save.New.Accept"); await Wait(() => model.Result is not null && !model.IsBusy, 125000);
            var result = model.Result!;
            File.WriteAllText(Path.Combine(root, "capability-native-result.json"), JsonSerializer.Serialize(result, Native65Runtime.Json));
            Check(result.IsComplete && result.Backend == DocumentSaveBackend.NativeArchive && result.Identities is not null && runtime.Telemetry.ImageDispatches == 1,
                "C65Capability:ExactlyOneActualNativeImageRpcAndRequiredCompletedResult");
            await CloseSave65WindowAsync(window); await pending;
            await Native65Runtime.CapabilityGuardAsync(runtime.DatabasePort, m with { DocumentId = result.Identities!.DocumentId }, true, token);
            await C65CapabilityVerifyAsync(m, runtime.DatabasePort, runtime.Telemetry, result.OperationId, result.Identities.DocumentId, result.Identities.ImageId, token);
            Check(editor.State.Graph == graph && graph.IsDirty && editor.CanEdit && Hash(m.InputPath) == m.InputSha256,
                "C65Capability:CreationCopyDoesNotCheckpointOrCloseOriginalDirtyOwner");
            var receipt = new { m.CaseId, m.Capability, m.InputPath, m.InputSha256, WriterProcessId = Environment.ProcessId, result.OperationId, result.Identities.DocumentId, result.Identities.ImageId,
                ActualPublicLocalEditor = true, ActualWpfControls = true, RootCuaCommands = false, QaActorCommands = true, NativeImageRpcCount = runtime.Telemetry.ImageDispatches,
                SourceGraphRetained = true, OriginalSourcePages = 2, SelectedSourcePage = 2, OutputPages = 1, QuarterTurns = m.Zero ? 1 : 0, WorkRoot = true };
            File.WriteAllText(Path.Combine(root, "capability-writer-receipt.json"), JsonSerializer.Serialize(receipt, Native65Runtime.Json)); outputs.Add(receipt);
        }
        catch (Exception error) { original = error; File.WriteAllText(Path.Combine(root, "capability-save-original-failure.json"), JsonSerializer.Serialize(new { Type = error.GetType().Name, error.Message, NoRetry = true }, Native65Runtime.Json)); throw; }
        finally
        {
            Exception? cleanupFailure = null;
            try
            {
                if (pending is { IsCompleted: false }) throw new InvalidOperationException("Pending native result remains unconfirmed; do not auto-discard owner or replay.");
                if (editor is not null)
                {
                    using var cleanup = new CancellationTokenSource(TimeSpan.FromSeconds(20)); var leaving = editor.PrepareLeaveAsync(EditingLeaveReason.WindowClose, cleanup.Token);
                    if (editor.State?.Graph.IsDirty == true) { var prompt = await WaitNative65WindowAsync("Editor.Draft.Window", leaving, cleanup.Token); if (prompt.Owner != owner) throw new InvalidDataException("Only own local draft may be explicitly discarded."); await Click(prompt, "Editor.Draft.Discard"); }
                    if (!await leaving) throw new InvalidOperationException("Own local draft cleanup refused."); await editor.DisposeAsync();
                }
                owner.Close();
            }
            catch (Exception cleanup) { cleanupFailure = cleanup; File.WriteAllText(Path.Combine(root, "capability-cleanup-diagnostic.json"), JsonSerializer.Serialize(new { Type = cleanup.GetType().Name, cleanup.Message, OriginalPreserved = original is not null }, Native65Runtime.Json)); }
            try { await runtime.DisposeAsync(); }
            catch (Exception cleanup) { cleanupFailure ??= cleanup; File.WriteAllText(Path.Combine(root, "capability-runtime-dispose-diagnostic.json"), JsonSerializer.Serialize(new { Type = cleanup.GetType().Name, cleanup.Message, OriginalPreserved = original is not null }, Native65Runtime.Json)); }
            File.WriteAllText(Path.Combine(root, "capability-sql.json"), JsonSerializer.Serialize(runtime.Telemetry.Snapshot(), Native65Runtime.Json));
            if (original is null && cleanupFailure is not null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(cleanupFailure).Throw();
        }
    }
    private static async Task C65CapabilityVerifyAsync(Native65CapabilityManifest m, SqlDatabaseExecutor database, Native65Telemetry telemetry, Guid operation, int document, int imageId, CancellationToken token)
    {
        string bound = Path.Combine(AppContext.BaseDirectory, "ImagingWorker", "DocView.Imaging.Worker.exe");
        var context = new DocumentNodeContext(document); var properties = new SqlDocumentPropertyStore(database);
        var before = await properties.ReadAsync(context, document, token);
        var reader = new SqlDocumentContentReader(database, Environment.MachineName);
        var content = await reader.ReadAsync(context, document, token) ?? throw new InvalidDataException("No actual saved content.");
        var after = await properties.ReadAsync(context, document, token);
        Check(before is not null && after is not null && before.HasSameRevision(after) && after.ActorId == 4 && after.AllowedFields == DocumentPropertyFields.All && after.Signatures.IsEmpty &&
            after.Values.TypeId == 2 && after.Values.Name == m.Name && after.Values.Description == m.Marker && after.Values.Date == m.DocumentDate && string.IsNullOrEmpty(after.Values.Number) && !after.Values.Protected &&
            after.Persons.Length == 2 && after.Persons.All(p => p.Position == 0 && !p.SignatureProtected) && after.Persons.Select(p => p.PersonId).Order().SequenceEqual([1, 2]),
            "C65Capability:FreshRequiredPropertiesPersonsRightsAndConsistentRevision");
        var image = content.Images.Single();
        Check(image.ImageId == imageId && image.DocumentId == document && content.MainImageId == imageId && image.Pages == 1 && image.Format == "TIF" && image.PrintedFormId is null,
            "C65Capability:OneOrdinaryMainImageAndSingleSelectedPage");
        await Native65RequireOwnedLocationsAsync(reader, context, [image], token);
        string canonical = Native65OwnedCanonicalPath(image);
        var journal = new ProcessDocumentSaveJournal(bound, NullLogger<ProcessDocumentSaveJournal>.Instance);
        var entry = await journal.ReadAsync(operation, token) ?? throw new InvalidDataException("Exact operation journal unavailable; never resubmit.");
        DocumentSaveJournalRules.Validate(entry);
        Check(entry.Backend == DocumentSaveBackend.NativeArchive && entry.Mode == DocumentSaveMode.NewDocument && entry.Phase == DocumentSavePhase.Completed && !entry.CleanupPending &&
            entry.Required == entry.Completed && entry.ActorId == 4 && entry.ArchiveId == 1 && entry.Identities == new DocumentSaveIdentities(document, imageId) &&
            entry.Artifact is { Pages: 1, Format: EditingOutputFormat.Tiff } && entry.Artifact.Bytes == image.Bytes && new FileInfo(canonical).Length == image.Bytes && entry.Artifact.Sha256 == Hash(canonical),
            "C65Capability:TrustedDurableNativeCompletedAllRequiredAndExactCanonicalReceipt");
        var expected = C65CapabilityPixels(m.InputPath, 1, m.Zero); var actual = C65CapabilityPixels(canonical, 0, false);
        Check(expected == actual && C65GuiPartTiffMetadata(m.InputPath, 1, 2, m.Zero) == C65GuiPartTiffMetadata(canonical, 0, 1, false),
            "C65Capability:IndependentFullRgba8PixelsAndStoredGeometryDensitySamplesExact");
        if (!m.Zero)
        {
            var sourceTags = C65CapabilityDirectory(m.InputPath, 1); var savedTags = C65CapabilityDirectory(canonical, 0);
            foreach (ushort tag in new ushort[] { 258, 259, 262, 274, 277, 278, 282, 283, 284, 296, 347, 529, 530, 531, 532 })
            { Check(sourceTags.ContainsKey(tag) == savedTags.ContainsKey(tag) && (!sourceTags.ContainsKey(tag) || sourceTags[tag].SequenceEqual(savedTags[tag])), "C65Capability:ExactTypedJpegColorMetadata:" + tag); }
            var sourceChunks = C65CapabilityChunks(m.InputPath, 1); var savedChunks = C65CapabilityChunks(canonical, 0);
            Check(sourceChunks.Length == savedChunks.Length && sourceChunks.Zip(savedChunks).All(pair => pair.First.SequenceEqual(pair.Second)), "C65Capability:SelectedJpegCompressedStripPayloadExactNoReencode");
        }
        else
        {
            using var t = Tiff.Open(canonical, "r")!;
            Check(t.NumberOfDirectories() == 1 && t.GetField(TiffTag.XRESOLUTION)[0].ToDouble() == 0 && t.GetField(TiffTag.YRESOLUTION)[0].ToDouble() == 0 && actual is { Width: 64, Height: 96 },
                "C65Capability:PhysicalQuarterTurnAndUnknownZeroDpiPreservedWithoutInventedDensity");
        }
        var work = await new DocumentWorkService(new SqlDocumentWorkStore(database), NullLogger<DocumentWorkService>.Instance).ReadAsync(document, 4, token);
        Check(work?.Placements.Any(p => p.Folder.EmployeeId == 4 && p.Folder.FolderId is null) == true, "C65Capability:RequiredActor4WorkRoot");
        await using var notices = new FilePageCountMismatchOutbox(Path.Combine(root, "capability-notices"));
        await using var renderer = new ProcessPageRenderer(bound, NullLogger<ProcessPageRenderer>.Instance, 1251, telemetry, notices);
        var catalog = new DocumentContentCatalog(reader, reader, renderer, NullLogger<DocumentContentCatalog>.Instance);
        using var display = catalog.RetainDisplayImage(context, image); await catalog.PrepareThumbnailsAsync(context, image, token);
        int admitted = telemetry.CommandCount; int boundPixels = Math.Max(actual.Width, actual.Height);
        var expectedFrame = await Native65CorpusDirectAsync(m.InputPath, 1, 2, boundPixels, m.Zero ? 1 : 0, token);
        var actualFrame = await catalog.RenderAsync(context, image, 0, boundPixels, boundPixels, 0, token);
        Check(expectedFrame.Width == actualFrame.Width && expectedFrame.Height == actualFrame.Height && !expectedFrame.HasMissingRasterBlocks && !actualFrame.HasMissingRasterBlocks && expectedFrame.Pixels.SequenceEqual(actualFrame.Pixels),
            "C65Capability:OrdinaryCurrentNativeReopenExactPixelsGeometryNoMissingRasterBlocks");
        Check(telemetry.CommandCount == admitted && DatabaseActivity.ActiveCount == 0, "C65Capability:PageSql0AfterAdmissionAndActive0");
        Check(Hash(m.InputPath) == m.InputSha256 && Hash(canonical) == entry.Artifact!.Sha256, "C65Capability:SourceImmutableAndCanonicalRetainedAfterRendering");
        var proof = new { m.CaseId, m.Capability, m.Mode, ProcessId = Environment.ProcessId, m.WriterProcessId, OperationId = operation, DocumentId = document, ImageId = imageId,
            OutputPages = 1, image.Bytes, CanonicalSha256 = entry.Artifact!.Sha256, actual.Width, actual.Height, FullRgba8Sha256 = actual.Sha,
            OrdinaryFrameSha256 = Convert.ToHexString(SHA256.HashData(actualFrame.Pixels)), HasMissingRasterBlocks = actualFrame.HasMissingRasterBlocks, PageSql = 0,
            NativeRpcCount = telemetry.ImageDispatches, OriginalSourcePages = 2, SelectedSourcePage = 2, QuarterTurns = m.Zero ? 1 : 0,
            ActualPublicWpfCommands = m.Mode == "Save", RootCuaCommands = false, FreshProcess = m.Mode == "Verify", NoRecovery = true, NoSourceRepair = true };
        outputs.Add(proof); File.WriteAllText(Path.Combine(root, "capability-physical-proof.json"), JsonSerializer.Serialize(proof, Native65Runtime.Json));
        File.WriteAllText(Path.Combine(root, "capability-verification-sql.json"), JsonSerializer.Serialize(telemetry.Snapshot(), Native65Runtime.Json));
    }
    private static (int Width, int Height, string Sha) C65CapabilityPixels(string path, int page, bool rotate)
    {
        using var t = Tiff.Open(path, "r") ?? throw new InvalidDataException("Independent TIFF decode failed.");
        if (!t.SetDirectory((short)page) || t.GetFieldDefaulted(TiffTag.ORIENTATION)[0].ToInt() != 1) throw new InvalidDataException("Only reviewed top-left native TIFF oracle.");
        int width = t.GetField(TiffTag.IMAGEWIDTH)[0].ToInt(), height = t.GetField(TiffTag.IMAGELENGTH)[0].ToInt();
        if ((long)width * height is <= 0 or > 4_000_000) throw new InvalidDataException("Capability full native pixel budget exceeded.");
        int[] samples = new int[width * height]; if (!t.ReadRGBAImageOriented(width, height, samples, Orientation.TOPLEFT)) throw new InvalidDataException("Independent full source decode refused.");
        if (!rotate) return (width, height, Convert.ToHexString(SHA256.HashData(MemoryMarshal.AsBytes(samples.AsSpan()))));
        int[] output = new int[samples.Length]; for (int y = 0; y < height; y++) for (int x = 0; x < width; x++) output[x * height + height - 1 - y] = samples[y * width + x];
        return (height, width, Convert.ToHexString(SHA256.HashData(MemoryMarshal.AsBytes(output.AsSpan()))));
    }
    private static Dictionary<ushort, byte[]> C65CapabilityDirectory(string path, int page)
    {
        byte[] bytes = File.ReadAllBytes(path); if (bytes.Length < 8 || bytes[0] != 73 || bytes[1] != 73 || BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(2)) != 42) throw new InvalidDataException("Reviewed little-endian classic TIFF oracle only.");
        uint U32(int p) => BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(p)); ushort U16(int p) => BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(p));
        int offset = checked((int)U32(4)); for (int p = 0; p < page; p++) offset = checked((int)U32(offset + 2 + 12 * U16(offset)));
        int count = U16(offset); if (count > 256) throw new InvalidDataException("Bounded TIFF directory required.");
        var tags = new Dictionary<ushort, byte[]>();
        for (int i = 0; i < count; i++)
        {
            int e = offset + 2 + 12 * i; ushort type = U16(e + 2); uint n = U32(e + 4);
            int size = type switch { 1 or 2 or 6 or 7 => 1, 3 or 8 => 2, 4 or 9 or 11 => 4, 5 or 10 or 12 => 8, _ => throw new InvalidDataException("Unknown TIFF oracle type.") };
            int length = checked((int)n * size), location = length <= 4 ? e + 8 : checked((int)U32(e + 8));
            var value = new byte[checked(6 + length)]; BinaryPrimitives.WriteUInt16LittleEndian(value, type); BinaryPrimitives.WriteUInt32LittleEndian(value.AsSpan(2), n); bytes.AsSpan(location, length).CopyTo(value.AsSpan(6)); tags.Add(U16(e), value);
        }
        return tags;
    }
    private static byte[][] C65CapabilityChunks(string path, int page)
    {
        byte[] bytes = File.ReadAllBytes(path); var tags = C65CapabilityDirectory(path, page);
        uint[] Values(ushort tag)
        {
            byte[] v = tags[tag]; int type = BinaryPrimitives.ReadUInt16LittleEndian(v); int n = checked((int)BinaryPrimitives.ReadUInt32LittleEndian(v.AsSpan(2)));
            if (type is not (3 or 4) || n is <= 0 or > 65536) throw new InvalidDataException("Bounded strip table required.");
            return Enumerable.Range(0, n).Select(i => type == 3 ? (uint)BinaryPrimitives.ReadUInt16LittleEndian(v.AsSpan(6 + i * 2)) : BinaryPrimitives.ReadUInt32LittleEndian(v.AsSpan(6 + i * 4))).ToArray();
        }
        var offsets = Values(273); var counts = Values(279); if (offsets.Length != counts.Length) throw new InvalidDataException("Strip count mismatch.");
        return offsets.Select((offset, i) => counts[i] > 0 && (long)offset + counts[i] <= bytes.Length ? bytes.AsSpan(checked((int)offset), checked((int)counts[i])).ToArray() : throw new InvalidDataException("Invalid strip range.")).ToArray();
    }
}

internal sealed class C65CapabilityProcesses : IAsyncDisposable
{
    private readonly CancellationTokenSource stop = new(); private readonly CancellationTokenSource deadline;
    private readonly Dictionary<int, Process> seen = []; private readonly Task sampling;
    private long peakWorking, peakPrivate; private bool exceeded;
    internal bool WithinBudget => !exceeded;
    internal int ObservedWorkerCount => seen.Count;
    internal C65CapabilityProcesses(CancellationTokenSource deadline) { this.deadline = deadline; Sample(); sampling = RunAsync(); }
    private async Task RunAsync() { try { while (true) { await Task.Delay(100, stop.Token); Sample(); } } catch (OperationCanceledException) when (stop.IsCancellationRequested) { } }
    private void Sample()
    {
        using var own = Process.GetCurrentProcess(); long working = own.WorkingSet64, committed = own.PrivateMemorySize64;
        foreach (var p in Children())
        { try { if (!seen.TryAdd(p.Id, p)) p.Dispose(); else _ = p.Handle; } catch { p.Dispose(); } }
        foreach (var p in seen.Values) try { if (!p.HasExited) { p.Refresh(); working += p.WorkingSet64; committed += p.PrivateMemorySize64; } } catch (InvalidOperationException) { }
        peakWorking = Math.Max(peakWorking, working); peakPrivate = Math.Max(peakPrivate, committed);
        if (working > 2L * 1024 * 1024 * 1024 || committed > 2L * 1024 * 1024 * 1024) { exceeded = true; deadline.Cancel(); }
    }
    internal async Task FinishAsync() { await stop.CancelAsync(); await sampling; Sample(); }
    internal object Snapshot() => new { PeakOwnedWorkingSetBytes = peakWorking, PeakOwnedPrivateBytes = peakPrivate, MemoryBudgetBytes = 2L * 1024 * 1024 * 1024,
        SamplingMs = 100, MemoryBudgetExceeded = exceeded, Workers = seen.Values.Select(p => new { ProcessId = p.Id, ParentProcessId = Environment.ProcessId, Exited = p.HasExited, ExitCode = p.HasExited ? (int?)p.ExitCode : null }).ToArray(), ActiveOwnedWorkerIds = ChildIds() };
    public async ValueTask DisposeAsync() { await FinishAsync(); foreach (var p in seen.Values) p.Dispose(); stop.Dispose(); }
    internal static int[] ChildIds() { var children = Children(); try { return children.Select(p => p.Id).ToArray(); } finally { foreach (var p in children) p.Dispose(); } }
    private static List<Process> Children()
    {
        var result = new List<Process>(); foreach (var p in Process.GetProcessesByName("DocView.Imaging.Worker"))
        { try { if (NtQueryInformationProcess(p.Handle, 0, out var info, Marshal.SizeOf<Basic>(), out _) == 0 && info.Parent.ToInt64() == Environment.ProcessId) { result.Add(p); continue; } } catch { } p.Dispose(); }
        return result;
    }
    [StructLayout(LayoutKind.Sequential)] private struct Basic { public IntPtr Reserved, Peb, Reserved2, Reserved3, Pid, Parent; }
    [DllImport("ntdll.dll")] private static extern int NtQueryInformationProcess(IntPtr process, int information, out Basic result, int length, out int returned);
}
