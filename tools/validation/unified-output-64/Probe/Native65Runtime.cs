using System.Collections.Immutable;
using System.IO;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Windows;
using DocView.Application;
using DocView.DataAccess;
using DocView.Domain;
using DocView.Infrastructure;
using DocView.Persistence.SqlServer;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

// Diagnostic-only composition. It does not replace any SQL/master/COM/driver implementation.
internal sealed record Native65Manifest
{
    public int SchemaVersion { get; init; }
    public bool NativeWritesApproved { get; init; }
    public string Action { get; init; } = "";
    public Guid OperationId { get; init; }
    public int DocumentId { get; init; }
    public int DocumentTypeId { get; init; }
    public int PrintedFormId { get; init; }
    public int ExpectedMainImageId { get; init; }
    public int ExpectedDocumentCount { get; init; }
    public string ExpectedDescription { get; init; } = "";
    public string ExpectedActorLabel { get; init; } = "";
    public int[] ExpectedPriorPrintedImageIds { get; init; } = [];
    public int CallbackPages { get; init; } = 3;
    public bool ApproveSinglePerson { get; init; }

    public static Native65Manifest Read(string path)
    {
        if (!Path.IsPathFullyQualified(path) || new FileInfo(path).Length is <= 0 or > 16384)
            throw new InvalidDataException("Explicit bounded absolute native fixture manifest required.");
        var value = JsonSerializer.Deserialize<Native65Manifest>(File.ReadAllText(path), new JsonSerializerOptions
        { UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow, AllowDuplicateProperties = false })
            ?? throw new InvalidDataException("Missing native fixture manifest.");
        value.Validate(); return value;
    }

    public void Validate(bool requireNativeWritesApproval = true)
    {
        bool printed = Action is "CreateFirstPrintedForm" or "ReplaceExistingPrintedForm";
        if (SchemaVersion != 1 || requireNativeWritesApproval && !NativeWritesApproved || OperationId == Guid.Empty || DocumentId <= 0 || DocumentTypeId <= 0 ||
            (printed ? PrintedFormId <= 0 : PrintedFormId != 0) || ExpectedMainImageId <= 0 || ExpectedDocumentCount <= 0 || CallbackPages is < 1 or > 8 ||
            ExpectedDescription.Length is < 24 or > 500 || !ExpectedDescription.StartsWith("DOCVIEW-TEST-v1:A65-", StringComparison.Ordinal) ||
            string.IsNullOrWhiteSpace(ExpectedActorLabel) || ExpectedActorLabel.Length > 256 || ExpectedPriorPrintedImageIds is null ||
            ExpectedPriorPrintedImageIds.Length > 1024 || ExpectedPriorPrintedImageIds.Any(id => id <= 0) ||
            ExpectedPriorPrintedImageIds.Distinct().Count() != ExpectedPriorPrintedImageIds.Length ||
            Action is not ("CreateFirstPrintedForm" or "ReplaceExistingPrintedForm" or "ReplaceOrdinaryEditorImage" or "ReplaceLiveOwnerRemainder" or "AddLocalEditorNewImage") ||
            (Action == "ReplaceExistingPrintedForm" ? ExpectedPriorPrintedImageIds.Length == 0 : ExpectedPriorPrintedImageIds.Length != 0))
            throw new InvalidDataException("Manifest must explicitly authorize one exact marked native fixture action.");
    }
}

internal sealed partial class Native65Runtime : IAsyncDisposable
{
    internal const string Server = "OTR-AGENT-W-DEV", Database = "Документы", ArchiveRoot = @"C:\docView_migration\TestArchive\v1";
    private static readonly BindingFlags Instance = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    private static readonly Assembly Wpf = typeof(DocView.Presentation.Wpf.MailComposeWindow).Assembly;
    private readonly SqlDiagnosticSession diagnostics;
    private readonly IAsyncDisposable editing;
    private readonly IAsyncDisposable desktopOwner;
    private readonly ProcessPageRenderer renderer;
    private readonly FilePageCountMismatchOutbox mismatchOutbox;
    private readonly Native65Manifest? targetManifest;
    internal Native65Manifest Manifest => targetManifest ?? throw new InvalidOperationException("Creation runtime has no existing document target.");
    internal readonly SqlDatabaseExecutor DatabasePort;
    internal readonly SqlDocumentContentReader ContentReader;
    internal readonly DocumentPropertyService Properties;
    internal readonly ProcessEditingArtifactProvider Artifacts;
    internal readonly DocumentSaveCoordinator Saves;
    internal readonly ProcessDocumentSaveJournal Journal;
    internal readonly DocumentContentCatalog Content;
    internal readonly object Desktop;
    internal readonly Native65Telemetry Telemetry;
    internal object EditingRuntimeObject => editing;
    internal DocumentEditingOwnerRegistry Owners => (DocumentEditingOwnerRegistry)editing.GetType().GetProperty("Owners", Instance)!.GetValue(editing)!;
    internal NativeDocumentSaveBoundary Boundary => (NativeDocumentSaveBoundary)Desktop.GetType().GetField("boundary", Instance)!.GetValue(Desktop)!;
    internal DocumentSaveRemainders Remainders => (DocumentSaveRemainders)Desktop.GetType().GetField("remainders", Instance)!.GetValue(Desktop)!;
    internal void ConfigureDesktop(Window owner)
    {
        owner.Dispatcher.VerifyAccess();
        // Same actual runtime attachment as MainWindow; this local fixture has no archive selection to observe.
        Func<SelectedImageFileObserver?> noSelectedArchiveFile = () => null;
        editing.GetType().GetMethod("ConfigureDesktop", Instance)!.Invoke(editing, [owner, noSelectedArchiveFile]);
    }

    private Native65Runtime(Native65Manifest? manifest, SqlDatabaseExecutor database, SqlDiagnosticSession diagnostics,
        object editing, object desktop, Native65Telemetry telemetry, string worker, string receipts)
    {
        targetManifest = manifest; DatabasePort = database; this.diagnostics = diagnostics; this.editing = (IAsyncDisposable)editing;
        Desktop = desktop; desktopOwner = (IAsyncDisposable)desktop; Telemetry = telemetry;
        ContentReader = new(database, Environment.MachineName);
        Properties = new(new SqlDocumentPropertyStore(database), NullLogger<DocumentPropertyService>.Instance);
        Artifacts = (ProcessEditingArtifactProvider)editing.GetType().GetProperty("Artifacts", Instance)!.GetValue(editing)!;
        Saves = (DocumentSaveCoordinator)desktop.GetType().GetField("saves", Instance)!.GetValue(desktop)!;
        Journal = (ProcessDocumentSaveJournal)desktop.GetType().GetField("journal", Instance)!.GetValue(desktop)!;
        // The real file outbox is isolated and deliberately has no SMTP delivery factory.
        mismatchOutbox = new(Path.Combine(receipts, "pending-metadata-notices"));
        renderer = new(worker, NullLogger<ProcessPageRenderer>.Instance, 1251, telemetry, mismatchOutbox);
        Content = new(ContentReader, ContentReader, renderer, NullLogger<DocumentContentCatalog>.Instance);
    }

    internal static async Task<Native65Runtime> OpenAsync(Native65Manifest manifest, string worker, string receipts, CancellationToken token)
    {
        manifest.Validate(); // No connection resolution, network, discovery or worker before local manifest validation.
        var backend = Wpf.GetCustomAttributes<AssemblyMetadataAttribute>().Single(value => value.Key == "DocViewTiffBackend").Value;
        if (backend != "Native") throw new InvalidDataException("Native fixture requires a Native build.");
        string boundWorker = Path.Combine(AppContext.BaseDirectory, "ImagingWorker", "DocView.Imaging.Worker.exe");
        RequireWorkerBinding(worker, boundWorker);
        var log = NullLoggerFactory.Instance;
        var telemetry = new Native65Telemetry();
        var connections = LegacyDatabaseConnections.Resolve();
        var guardPort = connections[LegacyDatabaseRole.Documents].CreateExecutor(NullLogger<SqlDatabaseExecutor>.Instance,
            readOnlyMetadataProbe: true, management: telemetry);
        RequireLocalConfiguredSource(guardPort);
        var before = await GuardAsync(guardPort, manifest, token);
        File.WriteAllText(Path.Combine(receipts, "native65-before-effects-guard.json"), JsonSerializer.Serialize(before, Json));
        var runtime = await ComposeAsync(manifest, (database, ct) => GuardAsync(database, manifest, ct), telemetry, boundWorker, receipts, token);
        try
        {
            if (await runtime.Journal.ReadAsync(manifest.OperationId, token) is not null)
                throw new InvalidDataException("A fresh explicit operation identity is required; use recovery for existing operations.");
            await runtime.RequireFreshTargetAsync(token);
            return runtime;
        }
        catch { await runtime.DisposeAsync(); throw; }
    }

    internal static async Task<Native65Runtime> OpenExistingRemainderReadOnlyAsync(Native65Manifest manifest, string worker, string receipts, CancellationToken token)
    {
        manifest.Validate(requireNativeWritesApproval: false);
        if (manifest.NativeWritesApproved || manifest.Action != "ReplaceLiveOwnerRemainder")
            throw new InvalidDataException("Existing-first review must have no native write approval.");
        var backend = Wpf.GetCustomAttributes<AssemblyMetadataAttribute>().Single(value => value.Key == "DocViewTiffBackend").Value;
        if (backend != "Native") throw new InvalidDataException("Native remainder review requires the exact Native build.");
        string boundWorker = Path.Combine(AppContext.BaseDirectory, "ImagingWorker", "DocView.Imaging.Worker.exe");
        RequireWorkerBinding(worker, boundWorker);
        var telemetry = new Native65Telemetry();
        await OpenReadOnlyPortAsync(manifest, telemetry, token); // All local/actor/marker/archive fences precede real composition.
        var runtime = await ComposeAsync(manifest, (database, ct) => GuardAsync(database, manifest, ct), telemetry, boundWorker, receipts, token);
        try { await runtime.RequireFreshTargetAsync(token); return runtime; }
        catch { await runtime.DisposeAsync(); throw; }
    }

    internal static async Task<Native65Runtime> OpenCreationAsync(Native65NewPdfManifest manifest, string worker, string receipts, CancellationToken token)
    {
        manifest.Validate();
        if (Wpf.GetCustomAttributes<AssemblyMetadataAttribute>().Single(value => value.Key == "DocViewTiffBackend").Value != "Native")
            throw new InvalidDataException("Native creation requires a Native build.");
        string boundWorker = Path.Combine(AppContext.BaseDirectory, "ImagingWorker", "DocView.Imaging.Worker.exe");
        RequireWorkerBinding(worker, boundWorker);
        var telemetry = new Native65Telemetry();
        var guard = LegacyDatabaseConnections.Resolve()[LegacyDatabaseRole.Documents].CreateExecutor(NullLogger<SqlDatabaseExecutor>.Instance,
            readOnlyMetadataProbe: true, management: telemetry);
        RequireLocalConfiguredSource(guard);
        var before = await Native65NewPdfGuard.ReadAsync(guard, manifest, requireMarkerAbsent: true, token);
        File.WriteAllText(Path.Combine(receipts, "native65-creation-before-effects-guard.json"), JsonSerializer.Serialize(before, Json));
        return await ComposeAsync(null, async (database, ct) => { await Native65NewPdfGuard.ReadAsync(database, manifest, true, ct); },
            telemetry, boundWorker, receipts, token);
    }

    private static async Task<Native65Runtime> ComposeAsync(Native65Manifest? manifest,
        Func<SqlDatabaseExecutor, CancellationToken, Task> verify, Native65Telemetry telemetry,
        string boundWorker, string receipts, CancellationToken token)
    {
        var log = NullLoggerFactory.Instance;
        // Normal role composition follows only after the SELECT-only target/marker fence succeeds.
        var diagnostics = new SqlDiagnosticSession(_ => { }, _ => "Suppressed diagnostic reason", showNotifications: false);
        object? editing = null, desktop = null;
        try
        {
            var roles = RuntimeDatabaseRoles.Create(NullLogger<SqlDatabaseExecutor>.Instance, diagnostics, management: telemetry);
            RequireLocalConfiguredSource(roles.Documents);
            await verify(roles.Documents, token);
            var catalog = new SqlCatalogStore(roles.Documents, roles.Accounting, roles.Users);
            var browser = new CatalogBrowser(catalog, catalog, catalog, catalog, NullLogger<CatalogBrowser>.Instance);
            var content = new SqlDocumentContentReader(roles.Documents, Environment.MachineName);
            var properties = new DocumentPropertyService(new SqlDocumentPropertyStore(roles.Documents), NullLogger<DocumentPropertyService>.Instance);
            var signatures = new DocumentSignatureService(new SqlDocumentSignatureStore(roles.Documents), NullLogger<DocumentSignatureService>.Instance);
            var editingType = Wpf.GetType("DocView.Presentation.Wpf.DocumentEditingRuntime", true)!;
            editing = Activator.CreateInstance(editingType, Instance, null,
                [roles.Documents, properties, signatures, content, content, catalog, log, new DocumentFullPageCacheOptions(Enabled: false), (int?)1251], null)!;
            var work = new DocumentWorkService(new SqlDocumentWorkStore(roles.Documents), NullLogger<DocumentWorkService>.Instance);
            Native65Runtime? runtime = null;
            Func<int, IDocumentSavePostSaveActions> actions = actor => new DocumentSaveNativeActions(actor, work, properties,
                new ForbiddenDesktopActions(() => runtime?.Content));
            var desktopType = Wpf.GetType("DocView.Presentation.Wpf.NativeDocumentSaveDesktop", true)!;
            var constructor = desktopType.GetConstructors(Instance).OrderByDescending(value => value.GetParameters().Length).First();
            var arguments = constructor.GetParameters().Select(parameter => parameter.Name switch
            {
                "database" => (object)roles.Documents, "authors" => catalog, "catalog" => browser, "editing" => editing,
                "logging" => log, "actions" => actions, _ when parameter.HasDefaultValue => parameter.DefaultValue,
                _ => throw new InvalidOperationException("Unrecognized required native desktop composition parameter.")
            }).ToArray();
            desktop = constructor.Invoke(arguments);
            int actor = await (Task<int>)desktopType.GetMethod("ReadActorAsync", Instance)!.Invoke(desktop, [token])!;
            if (actor != 4) throw new InvalidDataException("Authenticated native actor changed.");
            runtime = new Native65Runtime(manifest, roles.Documents, diagnostics, editing, desktop, telemetry, boundWorker, receipts);
            return runtime;
        }
        catch
        {
            if (desktop is IAsyncDisposable native) await native.DisposeAsync();
            if (editing is IAsyncDisposable owned) await owned.DisposeAsync();
            diagnostics.Dispose(); throw;
        }
    }

    internal Task<DocumentSaveRequest?> ReviewAsync(Window owner, UdcReturnRequest callback, LocalDocumentSaveSource source, CancellationToken token) =>
        (Task<DocumentSaveRequest?>)Desktop.GetType().GetMethod("ReviewUdcAsync", Instance)!.Invoke(Desktop, [owner, callback, source, token])!;

    internal Task VerifyEnvironmentAsync(CancellationToken token) => GuardAsync(DatabasePort, Manifest, token);

    internal async Task<DocumentMergeFacts> RequireFreshTargetAsync(CancellationToken token)
    {
        await GuardAsync(DatabasePort, Manifest, token);
        var context = new DocumentNodeContext(Manifest.DocumentId);
        var before = await Properties.ReadAsync(context, Manifest.DocumentId, token);
        var images = await ContentReader.ReadAsync(context, Manifest.DocumentId, token);
        var after = await Properties.ReadAsync(context, Manifest.DocumentId, token);
        if (before is null || after is null || images is null || !before.HasSameRevision(after) || after.ActorId != 4 ||
            after.AllowedFields != DocumentPropertyFields.All || !after.Signatures.IsEmpty || after.Values.TypeId != Manifest.DocumentTypeId ||
            after.Values.Description != Manifest.ExpectedDescription || images.MainImageId != Manifest.ExpectedMainImageId ||
            Manifest.Action is "CreateFirstPrintedForm" or "ReplaceExistingPrintedForm" &&
                !images.Images.Where(image => image.PrintedFormId == Manifest.PrintedFormId).Select(image => image.ImageId).Order()
                    .SequenceEqual(Manifest.ExpectedPriorPrintedImageIds.Order())) throw new InvalidDataException("Native fixture baseline changed.");
        return new(context, after, [.. images.Images], images.MainImageId);
    }

    internal static readonly JsonSerializerOptions Json = new() { WriteIndented = true };
    internal static string Hash(string path) { using var file = File.OpenRead(path); return Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(file)); }
    internal static void RequireWorkerBinding(string sourceExecutable, string boundExecutable)
    {
        if (!Path.IsPathFullyQualified(sourceExecutable) || !File.Exists(sourceExecutable) || !File.Exists(boundExecutable))
            throw new InvalidDataException("Stage the exact supplied Native worker and all dependencies in Probe/ImagingWorker before execution.");
        string sourceRoot = Path.GetDirectoryName(Path.GetFullPath(sourceExecutable))!;
        string boundRoot = Path.GetDirectoryName(Path.GetFullPath(boundExecutable))!;
        static Dictionary<string, string> Inventory(string directory)
        {
            var paths = Directory.EnumerateFiles(directory, "*", SearchOption.AllDirectories).Take(513).ToArray();
            if (paths.Length is < 1 or > 512) throw new InvalidDataException("Unbounded worker binding inventory.");
            foreach (string path in paths)
                for (FileSystemInfo? item = new FileInfo(path); item is not null; item = item is FileInfo file ? file.Directory : ((DirectoryInfo)item).Parent)
                {
                    if ((item.Attributes & FileAttributes.ReparsePoint) != 0) throw new InvalidDataException("Worker binding cannot contain reparse points.");
                    if (item.FullName.Equals(Path.GetFullPath(directory), StringComparison.OrdinalIgnoreCase)) break;
                }
            return paths.ToDictionary(path => Path.GetRelativePath(directory, path), Hash, StringComparer.OrdinalIgnoreCase);
        }
        var source = Inventory(sourceRoot); var bound = Inventory(boundRoot);
        if (!Path.GetFileName(sourceExecutable).Equals(Path.GetFileName(boundExecutable), StringComparison.OrdinalIgnoreCase) ||
            source.Count != bound.Count || source.Any(pair => !bound.TryGetValue(pair.Key, out string? hash) || hash != pair.Value))
            throw new InvalidDataException("Bound Native worker/dependency inventory differs from the supplied build.");
    }
    private static void RequireLocalConfiguredSource(SqlDatabaseExecutor executor)
    {
        // Inspect only DataSource/catalog; never export the connection value or credentials.
        string value = (string)typeof(SqlDatabaseExecutor).GetField("connectionString", Instance)!.GetValue(executor)!;
        var parsed = new SqlConnectionStringBuilder(value);
        if (!parsed.DataSource.Equals("localhost", StringComparison.OrdinalIgnoreCase) || parsed.InitialCatalog != Database || !parsed.IntegratedSecurity)
            throw new InvalidDataException("Native fixture requires the exact localhost integrated Documents configuration.");
    }

    internal static async Task<SqlDatabaseExecutor> OpenReadOnlyPortAsync(Native65Manifest manifest, Native65Telemetry telemetry, CancellationToken token)
    {
        manifest.Validate(requireNativeWritesApproval: false);
        var database = LegacyDatabaseConnections.Resolve()[LegacyDatabaseRole.Documents].CreateExecutor(
            NullLogger<SqlDatabaseExecutor>.Instance, readOnlyMetadataProbe: true, management: telemetry);
        RequireLocalConfiguredSource(database);
        await GuardAsync(database, manifest, token);
        return database;
    }

    internal static async Task<SqlDatabaseExecutor> OpenCreationReadOnlyPortAsync(Native65NewPdfManifest manifest, Native65Telemetry telemetry, CancellationToken token)
    {
        manifest.Validate();
        var database = LegacyDatabaseConnections.Resolve()[LegacyDatabaseRole.Documents].CreateExecutor(
            NullLogger<SqlDatabaseExecutor>.Instance, readOnlyMetadataProbe: true, management: telemetry);
        RequireLocalConfiguredSource(database);
        await Native65NewPdfGuard.ReadAsync(database, manifest, false, token);
        return database;
    }

    private static async Task<GuardRow> GuardAsync(SqlDatabaseExecutor database, Native65Manifest manifest, CancellationToken token)
    {
        var rows = await database.QueryAsync<GuardRow>("Validation.Native65.TargetGuard", """
            SELECT CONVERT(nvarchar(128), @@SERVERNAME) ServerName, DB_NAME() DatabaseName,
                CONVERT(nvarchar(128), SERVERPROPERTY('Edition')) Edition,
                CONVERT(int, SERVERPROPERTY('EngineEdition')) EngineEdition,
                (SELECT COUNT(*) FROM Инвентаризация.dbo.Сотрудники WHERE SID = SUSER_SID()) ActorCount,
                (SELECT MIN(КодСотрудника) FROM Инвентаризация.dbo.Сотрудники WHERE SID = SUSER_SID()) ActorId,
                (SELECT MIN(ФИО) FROM Инвентаризация.dbo.Сотрудники WHERE SID = SUSER_SID()) ActorLabel,
                (SELECT MIN(CONVERT(nvarchar(512), Примечания)) FROM Инвентаризация.dbo.Сотрудники WHERE SID = SUSER_SID()) ActorMarker,
                (SELECT COUNT(*) FROM Документы) DocumentCount,
                (SELECT COUNT(*) FROM Документы WHERE CONVERT(nvarchar(4000), Описание) LIKE N'DOCVIEW-TEST-v1%'
                    OR НазваниеДокумента LIKE N'DOCVIEW-TEST-v1%') MarkedDocumentCount,
                (SELECT CONVERT(nvarchar(500), Описание) FROM Документы WHERE КодДокумента = @DocumentId) Description,
                (SELECT КодТипаДокумента FROM Документы WHERE КодДокумента = @DocumentId) DocumentTypeId,
                (SELECT КодТипаДокумента FROM ПечатныеФормы WHERE КодПечатнойФормы = @PrintedFormId) FormTypeId,
                (SELECT Сервер FROM АрхивыИзображений WHERE КодАрхиваИзображений = 1) ArchiveServer,
                (SELECT ЛокальныйПуть FROM АрхивыИзображений WHERE КодАрхиваИзображений = 1) LocalRoot,
                (SELECT СетевойПуть FROM АрхивыИзображений WHERE КодАрхиваИзображений = 1) NetworkRoot;
            """, new { manifest.DocumentId, manifest.PrintedFormId }, token);
        var row = rows.Single();
        if (row.ServerName != Server || row.DatabaseName != Database || row.Edition != "Developer Edition (64-bit)" || row.EngineEdition != 3 ||
            row.ActorCount != 1 || row.ActorId != 4 || row.ActorLabel != manifest.ExpectedActorLabel || row.ActorMarker != "DOCVIEW-TEST-v1" ||
            row.DocumentCount != manifest.ExpectedDocumentCount || row.MarkedDocumentCount != row.DocumentCount ||
            row.Description != manifest.ExpectedDescription || row.DocumentTypeId != manifest.DocumentTypeId ||
            manifest.Action is "CreateFirstPrintedForm" or "ReplaceExistingPrintedForm" && row.FormTypeId != manifest.DocumentTypeId ||
            row.ArchiveServer != Server || !SameRoot(row.LocalRoot) || !SameRoot(row.NetworkRoot))
            throw new InvalidDataException("Native target/actor/archive/all-document markers differ from the approved manifest.");
        Program.RecordNative65TargetVerified();
        return row;
    }

    private static bool SameRoot(string? value) => value is not null && Path.IsPathFullyQualified(value) &&
        Path.TrimEndingDirectorySeparator(Path.GetFullPath(value)).Equals(ArchiveRoot, StringComparison.OrdinalIgnoreCase);

    private sealed class GuardRow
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
        public string? Description { get; set; }
        public int? DocumentTypeId { get; set; }
        public int? FormTypeId { get; set; }
        public string? ArchiveServer { get; set; }
        public string? LocalRoot { get; set; }
        public string? NetworkRoot { get; set; }
    }

    public async ValueTask DisposeAsync()
    {
        await desktopOwner.DisposeAsync(); await editing.DisposeAsync(); await renderer.DisposeAsync(); await mismatchOutbox.DisposeAsync(); diagnostics.Dispose();
    }

    private sealed class ForbiddenDesktopActions(Func<DocumentContentCatalog?> content) : IDocumentSaveDesktopActions
    {
        private static Exception Refused() => new InvalidOperationException("Native fixture forbids optional mail/print/form/navigation actions.");
        public Task<DocumentSaveIssue> OpenWindowAsync(DocumentSaveIdentities ids, CancellationToken token) => throw Refused();
        public Task<DocumentSaveMessageResult> ComposeMessageAsync(int actor, DocumentSaveIdentities ids, bool forced, CancellationToken token) => throw Refused();
        public Task<DocumentSaveIssue> RefreshAndNavigateAsync(DocumentSaveIdentities ids, bool navigate, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            if (navigate) throw Refused();
            content()?.InvalidateDisplay(new DocumentNodeContext(ids.DocumentId), ids.DocumentId, "Confirmed native fixture save", ids.ImageId);
            return Task.FromResult(DocumentSaveIssue.None);
        }
        public Task<DocumentSaveIssue> OpenFormAsync(DocumentSaveIdentities ids, bool slave, CancellationToken token) => throw Refused();
    }
}

internal sealed class Native65Telemetry : IManagementDiagnostics
{
    private readonly object sync = new();
    private readonly Dictionary<Guid, object> commands = [];
    private readonly HashSet<Guid> imageDispatches = [];
    internal int ImageDispatches { get { lock (sync) return imageDispatches.Count; } }
    internal int CommandCount { get { lock (sync) return commands.Count; } }
    internal object[] Snapshot() { lock (sync) return commands.Values.ToArray(); }
    public void PublishSql(SqlCommandObservation command)
    {
        Program.RecordNative65Sql(command);
        lock (sync)
        {
            if (commands.Count >= 4096 && !commands.ContainsKey(command.CommandId)) throw new InvalidDataException("Unbounded diagnostic fixture.");
            commands[command.CommandId] = new { command.CommandId, command.OperationId, command.DatabaseKey, command.Operation,
                command.CommandType, command.Outcome, command.ClientDuration, command.AffectedRows, command.SafeError };
            if (command.Operation == "Save.Native.Image") imageDispatches.Add(command.CommandId);
        }
    }
    public void PublishOperation(OperationObservation operation) { }
    public void UiHeartbeat() { }
    public void SetWorkload(int workers, int queuedWork) { }
}
