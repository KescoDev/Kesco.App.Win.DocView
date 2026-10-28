using System;
using System.Diagnostics;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Threading;
using System.Windows.Forms;
using System.Linq;

// Diagnostic binary-reference fixture. Never invokes Program.Main, download, mail or catalog actions.
internal static class LegacyDiskFixture
{
    private static string evidence;
    private static int failing;
    private static volatile string phase = "HostPreflight";
    private static int uiThread, accessibilityObservations, observing;
    private static Form ownedForm;
    private static bool preCloseGuardsPassed;
    private static readonly object evidenceLock = new object();
    private static readonly object modelsLock = new object();
    private static readonly HashSet<string> finishedPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    private static readonly List<object> observedModels = new List<object>();
    private static string state;
    private static string[] ownCopies = new string[0];
    private static object actualEditor, actualSelector;
    private static bool populationStarted, populationReady, secondSelected;
    private static volatile bool ownedFormLive, baseProvenanceSealed, codecCensusSealed;
    private static TreeView ownedTree;
    private static int beforeSelectObservations, sealedBeforeSelectObservation;
    private static BaseInput[] baseInputs = new BaseInput[0];
    private static readonly object codecLock = new object();
    private static readonly int[] codecTotals = new int[4];
    private static CodecInput[] codecInputs = new CodecInput[0];
    private sealed class BaseInput
    {
        internal readonly object Document;
        internal readonly string Path, Caption, Source;
        internal BaseInput(object document, string path, string caption, string source)
        { Document = document; Path = path; Caption = caption; Source = source; }
    }
    private sealed class CodecInput
    {
        internal readonly object Document, Item;
        internal readonly string Path;
        internal int NextProbe, Worker;
        internal CodecInput(object document, object item, string path) { Document = document; Item = item; Path = path; }
    }
    private const string OwnInput = @"C:\docView_migration\TestScan\DOCVIEW-TEST-v1-A65-342b26bacc114d878c5e041cab372449.tif";
    private const string OwnInputHash = "E179408078971D1F4FCDFE58821D3589DCB122CF97F892CB7216B63697E98AF8";
    private static readonly IntPtr Hkcu = new IntPtr(unchecked((int)0x80000001));
    [DllImport("advapi32.dll", CharSet = CharSet.Unicode)]
    private static extern int RegCreateKeyEx(IntPtr key, string subkey, int reserved, string cls,
        int options, int access, IntPtr security, out IntPtr result, out int disposition);
    [DllImport("advapi32.dll")]
    private static extern int RegOverridePredefKey(IntPtr key, IntPtr replacement);
    [DllImport("advapi32.dll")]
    private static extern int RegCloseKey(IntPtr key);
    [DllImport("user32.dll")]
    private static extern bool SetProcessDPIAware();
    [DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(IntPtr window);

    private static void Record(string line)
    { lock (evidenceLock) File.AppendAllText(evidence, DateTime.UtcNow.ToString("O") + " " + line + Environment.NewLine); }

    private static void Fail(Exception error)
    {
        if (Interlocked.Exchange(ref failing, 1) != 0) Environment.Exit(79);
        try
        {
            string observed = Environment.StackTrace;
            bool truncated = observed.Length > 32768;
            if (truncated) observed = observed.Substring(0, 32768);
            Record("FAILED " + error.GetType().FullName + " HResult=" + error.HResult +
                "; phase=" + phase + "; managedThread=" + Thread.CurrentThread.ManagedThreadId +
                "; targetSite=" + (error.TargetSite == null ? "UNKNOWN_AT_FIRST_CHANCE" : error.TargetSite.ToString()) +
                "; observedStackTruncated=" + truncated + "\nExceptionStack:\n" + error.StackTrace +
                "\nObservedThrowStack:\n" + observed);
        }
        finally { Environment.Exit(78); }
    }

    private static void ObserveFirstChance(Exception error)
    {
        if (Interlocked.Exchange(ref observing, 1) != 0) { Fail(error); return; }
        try
        {
            string stack = Environment.StackTrace;
            int codec;
            if (error.GetType().FullName == "System.IO.FileFormatException" && error.HResult == -2146233033 &&
                MatchesOwnedCodecStack(stack, out codec))
            {
                if (!ObserveOwnedCodec(codec, stack)) Fail(error);
                return; // The original exception still reaches the original exact decoder-probe catch.
            }
            // The separate existing COM observation is UI-thread-only. No worker Control getter is read.
            if (error.GetType() != typeof(COMException) || error.HResult != unchecked((int)0x80020003) ||
                phase != "InitialMessageLoopAfterControlDump" || Thread.CurrentThread.ManagedThreadId != uiThread ||
                ownedForm == null || ownedForm.IsDisposed || !ownedForm.Visible || !ownedForm.IsHandleCreated ||
                !MatchesAccessibilityValueStack(stack)) { Fail(error); return; }
            int count = Interlocked.Increment(ref accessibilityObservations);
            if (count > 16384) { Fail(new InvalidOperationException("Accessibility observation budget exceeded")); return; }
            Record("OBSERVED_OPTIONAL_ACCESSIBILITY_VALUE; count=" + count + "; max=16384; hresult=" + error.HResult +
                "; phase=" + phase + "; managedThread=" + Thread.CurrentThread.ManagedThreadId +
                "; originalExceptionContinues=true; callbackOutcomeNotInferred=true" +
                (count == 1 ? "\nMatchedObservedThrowStack:\n" + stack : ""));
        }
        finally { Interlocked.Exchange(ref observing, 0); }
    }

    private static bool MatchesOwnedCodecStack(string stack, out int codec)
    {
        codec = -1;
        if (stack == null || stack.Length > 32768) return false;
        string[] names = { "Jpeg", "Gif", "Png", "Bmp" };
        for (int index = 0; index < names.Length; index++)
            if (stack.IndexOf("System.Windows.Media.Imaging." + names[index] + "BitmapDecoder..ctor(", StringComparison.Ordinal) >= 0)
            { if (codec >= 0) return false; codec = index; }
        if (codec < 0) return false;
        foreach (string forbidden in new[] { "TiffBitmapDecoder", "ImageFileFormat.Unknown", "LogModule", ".WriteToLog(", ".Log(",
            "DocumentImageEditorLogger", "ErrorShower", "BuildPureImageModelAsDBImage", "BuildDBDImageModel", ".Download(", ".Send(", ".PerformClick(" })
            if (stack.IndexOf(forbidden, StringComparison.Ordinal) >= 0) return false;
        string[] frames = {
            "System.Windows.Media.Imaging.BitmapDecoder..ctor(",
            "System.Windows.Media.Imaging." + names[codec] + "BitmapDecoder..ctor(",
            "Kesco.Lib.Win.DocumentImageEditor.Tools.ReadWriteDrawExtensions.FindDecoderForTiffAndPlainImageAndSetFormat(",
            "Kesco.Lib.Win.DocumentImageEditor.Models.ImageModel.TryReadTiffJpgPngGifBmp(",
            "Kesco.Lib.Win.DocumentImageEditor.Models.ImageModel.TryReadFile(",
            "Kesco.Lib.Win.DocumentImageEditor.Models.ImageModel..ctor(String fileName, ILogger logger, String documentNameOrigin)",
            "Kesco.Lib.Win.Document.Controls.DocViewImageEditor.BuildPureImageModelAsFile(",
            "Kesco.Lib.Win.Document.Controls.DocViewImageEditor.BuildPureImageModel(",
            "Kesco.Lib.Win.Document.Controls.DocViewImageEditor.BuildImageModelCompleteAndRegisterInCache(",
            "Kesco.Lib.Win.Document.Controls.DocViewImageEditor.<>c__DisplayClass45_1.<LoadImageModelUsingCacheAsync>b__0()",
            "System.Threading.Tasks.Task.InnerInvoke()", "System.Threading.Tasks.Task.Execute()",
            "System.Threading.Tasks.Task.ExecutionContextCallback(", "System.Threading.ExecutionContext.RunInternal(",
            "System.Threading.ExecutionContext.Run(", "System.Threading.Tasks.Task.ExecuteWithThreadLocal(",
            "System.Threading.Tasks.Task.ExecuteEntry(", "System.Threading.Tasks.Task.System.Threading.IThreadPoolWorkItem.ExecuteWorkItem()",
            "System.Threading.ThreadPoolWorkQueue.Dispatch()", "System.Threading._ThreadPoolWaitCallback.PerformWaitCallback()"
        };
        string[] lines = stack.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
        int first = Array.FindIndex(lines, line => line.IndexOf(frames[0], StringComparison.Ordinal) >= 0);
        if (first < 0 || lines.Length != first + frames.Length) return false;
        for (int index = 0; index < frames.Length; index++)
            if (lines[first + index].IndexOf(frames[index], StringComparison.Ordinal) < 0) return false;
        const string source = @"C:\Dev\StandRecovery-2026-10-25\legacy-reference\";
        string tools = source + @"Kesco.Lib.Win.DocumentImageEditor\Tools\ReadWriteDrawExtensions.cs";
        string model = source + @"Kesco.Lib.Win.DocumentImageEditor\Models\ImageModel.cs";
        string editor = source + @"Kesco.Lib.Win.Document\Controls\DocViewImageEditor.cs";
        string[] files = { tools, model, model, model, editor, editor, editor, editor };
        int[] numbers = { new[] { 164, 172, 180, 188 }[codec], 1682, 1581, 274, 411, 449, 174, 250 };
        for (int index = 0; index < files.Length; index++)
        {
            string line = lines[first + index + 2];
            if (line.IndexOf(files[index] + ":", StringComparison.OrdinalIgnoreCase) < 0 ||
                !line.TrimEnd().EndsWith(":строка " + numbers[index], StringComparison.Ordinal) &&
                !line.TrimEnd().EndsWith(":line " + numbers[index], StringComparison.Ordinal)) return false;
        }
        return true;
    }

    private static bool ObserveOwnedCodec(int codec, string stack)
    {
        int planned = state == "Single" ? 1 : state == "Multiple" ? 2 : 0;
        if (planned > 0 && populationStarted && !codecCensusSealed)
            Record("BLOCKED_CONVERTED_CENSUS_BEFORE_DECODER; baseProvenanceSealed=" + baseProvenanceSealed + "; completeBeforeSelectBinding=false; codecAllowance=false; noDelayOrRetry=true");
        if (planned == 0 || !baseProvenanceSealed || baseInputs.Length != planned || !codecCensusSealed || codecInputs.Length != planned || ownCopies.Length != planned ||
            phase != "OwnedLocalPopulationAsync" || !populationStarted || populationReady || !ownedFormLive ||
            actualEditor == null || !Thread.CurrentThread.IsThreadPoolThread || Thread.CurrentThread.ManagedThreadId == uiThread) return false;
        // Only raw private model-reference fields are read on this worker. No Control getter,
        // UI Invoke, document getter/collection enumeration or borrowed UI-thread phase is used.
        object document = Field(actualEditor, "documentModelCurrent"), item = Field(actualEditor, "documentModelItemCurrent");
        CodecInput input = codecInputs.SingleOrDefault(candidate => Object.ReferenceEquals(candidate.Document, document) && Object.ReferenceEquals(candidate.Item, item));
        if (input == null) return false;
        VerifyOwnFiles();
        if (!Object.ReferenceEquals(document, Field(actualEditor, "documentModelCurrent")) ||
            !Object.ReferenceEquals(item, Field(actualEditor, "documentModelItemCurrent")) ||
            !ownedFormLive || phase != "OwnedLocalPopulationAsync") return false;
        lock (codecLock)
        {
            if (input.NextProbe != codec || codecTotals[codec] >= planned ||
                input.Worker != 0 && input.Worker != Thread.CurrentThread.ManagedThreadId) return false;
            input.Worker = Thread.CurrentThread.ManagedThreadId; input.NextProbe++; codecTotals[codec]++;
            Record("OBSERVED_EXACT_OWNED_ASYNC_CODEC_PROBE; codec=" + new[] { "JPEG", "GIF", "PNG", "BMP" }[codec]
                + "; path=" + input.Path + "; pathProbe=" + input.NextProbe + "; codecCount=" + codecTotals[codec] + "; codecLimit=" + planned
                + "; maximumAllProbes=" + (planned * 4) + "; phase=" + phase + "; managedThread=" + input.Worker
                + "; sealedOwnedLocalCensus=true; beforeSelectObservation=" + sealedBeforeSelectObservation
                + "; publishedOwnedFormLive=true; documentID=0; itemID=0; bytes=3796; sha256=" + OwnInputHash
                + "; originalExceptionContinues=true; actualTiffCompletionStillRequired=true; constructorLocalInstrumentation=false; sourceBinaryEquivalence=UNKNOWN\nMatchedObservedThrowStack:\n" + stack);
        }
        return true;
    }

    private static bool MatchesAccessibilityValueStack(string stack)
    {
        if (stack.Length > 32768) return false;
        // Exact observed getter chain; unknown type/member/COM errors still fail immediately.
        string[] required = {
            "Accessibility.IAccessible.get_accValue(",
            "System.Windows.Forms.AccessibleObject.Accessibility.IAccessible.get_accValue(",
            "System.Windows.Forms.InternalAccessibleObject.System.Windows.Forms.UnsafeNativeMethods.IAccessibleInternal.get_accValue(",
            "System.Windows.Forms.UnsafeNativeMethods.PeekMessage(",
            "System.Windows.Forms.Application.Run(Form "
        };
        int position = 0;
        foreach (string frame in required)
        {
            int found = stack.IndexOf(frame, position, StringComparison.Ordinal);
            if (found < 0) return false;
            position = found + frame.Length;
        }
        foreach (string forbidden in new[] { "Kesco.", "LogModule", "SendMail", ".OnClick(", ".PerformClick(", ".Download(", ".Send(" })
            if (stack.IndexOf(forbidden, StringComparison.Ordinal) >= 0) return false;
        return true;
    }
    private static string Hash(string path)
    { using (var input = File.OpenRead(path)) using (var sha = SHA256.Create())
        return BitConverter.ToString(sha.ComputeHash(input)).Replace("-", ""); }

    [STAThread]
    private static int Main(string[] args)
    {
        // All runtime writes confined to a new evidence directory and new QA registry subtree.
        // No execution by build script: desktop coordination and review required before launch.
        if (args.Length != 2 || !Path.IsPathRooted(args[0]) || !Path.IsPathRooted(args[1])) return 2;
        string binary = Path.GetFullPath(args[0]);
        string output = Path.GetFullPath(args[1]);
        state = Environment.GetEnvironmentVariable("DOCVIEW_QA_DISK_STATE") ?? "Empty";
        if (state != "Empty" && state != "Single" && state != "Multiple") return 12;
        if (Directory.Exists(output)) return 3;
        if (Hash(binary) != "9F50671222BE5E041D0E6336084C477DC8893B9B6793F9ABFB4B86F17EFA9803") return 4;
        string inventory = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "legacy-dependencies.sha256");
        if (Hash(inventory) != "3BB4CB9AC2EDD9590339B27BFE8C1E15E5552808BC0801C15781CED1E565C770") return 8;
        string folder = Path.GetDirectoryName(binary);
        var approved = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (string row in File.ReadAllLines(inventory))
        {
            string[] fields = row.Split('|');
            if (fields.Length != 2 || Path.IsPathRooted(fields[0])) return 9;
            string path = Path.GetFullPath(Path.Combine(folder, fields[0]));
            if (!path.StartsWith(folder.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar,
                StringComparison.OrdinalIgnoreCase) || Hash(path) != fields[1]) return 10;
            approved.Add(path, fields[1]);
        }
        Directory.CreateDirectory(output);
        evidence = Path.Combine(output, "runtime.txt");
        if (state != "Empty") PrepareOwnCopies(output, state == "Multiple" ? 2 : 1);
        Record("DIAGNOSTIC_BINARY_FORM_FIXTURE; normalAppBaseline=false; sourceBinaryEquivalence=UNKNOWN");
        Record("PID=" + Process.GetCurrentProcess().Id + "; binary=" + binary + "; binarySha256=" + Hash(binary));
        Record("DependencyInventorySha256=" + Hash(inventory) + "; verifiedFiles=" + approved.Count);
        string qaKey = @"Software\DocView.QA\A66\" + Guid.NewGuid().ToString("N");
        IntPtr privateKey;
        int disposition;
        int status = RegCreateKeyEx(Hkcu, qaKey, 0, null, 0, 0x2001F, IntPtr.Zero, out privateKey, out disposition);
        if (status != 0 || disposition != 1) { Record("RegistryCreateFailed=" + status); return 5; }
        status = RegOverridePredefKey(Hkcu, privateKey);
        if (status != 0) { RegCloseKey(privateKey); Record("RegistryOverrideFailed=" + status); return 6; }
        Record("PrivateProfile=HKCU\\" + qaKey + "; processLocalHKCURedirection=true; retainedForAudit=true");
        uiThread = Thread.CurrentThread.ManagedThreadId;
        AppDomain.CurrentDomain.FirstChanceException += delegate(object sender, FirstChanceExceptionEventArgs e) { ObserveFirstChance(e.Exception); };
        AppDomain.CurrentDomain.UnhandledException += delegate(object sender, UnhandledExceptionEventArgs e) { Fail(e.ExceptionObject as Exception ?? new InvalidOperationException("Nonexception unhandled failure")); };
        Application.ThreadException += delegate(object sender, ThreadExceptionEventArgs e) { Fail(e.Exception); };
        AppDomain.CurrentDomain.AssemblyResolve += delegate(object sender, ResolveEventArgs e) {
            string path = Path.Combine(folder, new AssemblyName(e.Name).Name + ".dll");
            if (!File.Exists(path)) return null;
            string expected;
            if (!approved.TryGetValue(path, out expected) || Hash(path) != expected)
                throw new InvalidDataException("Dependency pin mismatch");
            Record("Dependency=" + Path.GetFileName(path) + "; sha256=" + Hash(path));
            return Assembly.LoadFrom(path);
        };
        Thread.CurrentThread.CurrentCulture = CultureInfo.GetCultureInfo("ru-RU");
        Thread.CurrentThread.CurrentUICulture = CultureInfo.GetCultureInfo("ru-RU");
        Directory.SetCurrentDirectory(folder);
        // Match inspected Program.LaunchApp129-134: explicit system-DPI awareness,
        // EnableVisualStyles commented out. No desktop scale/DPI setting changes.
        Record("SetProcessDPIAware=" + SetProcessDPIAware() + "; EnableVisualStyles=false; physicalScaleNotChanged=true");
        var document = Assembly.LoadFrom(Path.Combine(folder, "Document.dll"));
        var environment = document.GetType("Kesco.Lib.Win.Document.DocumentEnvironment", true);
        AssertDisconnected(environment);
        // Real public initialization: profile options, resources/PersonWord and an empty PrinterList.
        // Never call PrinterList.Load or connect any database/global data provider.
        phase = "EnvironmentInit";
        environment.GetMethod("Init", BindingFlags.Public | BindingFlags.Static).Invoke(null, null);
        AssertDisconnected(environment);
        var sourceType = document.GetType("Kesco.Lib.Win.Document.Components.DocumentSource", true);
        var collectionType = document.GetType("Kesco.Lib.Win.Document.Components.DocumentsCollection", true);
        var collection = Activator.CreateInstance(collectionType, new object[] { Enum.Parse(sourceType, "FreeFolder"), false });
        var sendType = document.GetType("Kesco.Lib.Win.Document.Dialogs.SendType", true);
        var type = document.GetType("Kesco.Lib.Win.Document.Dialogs.SendDocumentsFromArchiveDialog", true);
        // The real constructor itself calls Show(): actual InitializeComponent and Load execute here.
        phase = "RealConstructorAutoShowAndLoad";
        using (var form = (Form)Activator.CreateInstance(type,
            new object[] { Enum.Parse(sendType, "Disk"), collection, null }))
        using (var deadline = new System.Windows.Forms.Timer())
        using (var poll = new System.Windows.Forms.Timer())
        {
            ownedForm = form;
            AssertDiskInitial(form, environment, collection);
            // Published only on the UI thread. Worker policy never calls any Control getter.
            ownedFormLive = form.Visible && form.IsHandleCreated && !form.IsDisposed;
            form.VisibleChanged += delegate { ownedFormLive = form.Visible && form.IsHandleCreated && !form.IsDisposed; };
            form.FormClosed += delegate { ownedFormLive = false; };
            form.Disposed += delegate { ownedFormLive = false; };
            actualEditor = Field(form, "editor"); actualSelector = Field(form, "selectImagesControl");
            ownedTree = (TreeView)Field(actualSelector, "treeViewFiles");
            ownedTree.BeforeSelect += ObserveBeforeSelect; // Public observation only; original handlers/order/timer are unchanged.
            var finishedEvent = actualEditor.GetType().GetEvent("FileOperationFinished");
            var finishedHandler = Delegate.CreateDelegate(finishedEvent.EventHandlerType,
                typeof(LegacyDiskFixture).GetMethod("OnFileFinished", BindingFlags.NonPublic | BindingFlags.Static));
            finishedEvent.AddEventHandler(actualEditor, finishedHandler);
            var watch = Stopwatch.StartNew();
            var closeWait = new Stopwatch();
            bool closePending = false;
            poll.Interval = 50;
            poll.Tick += delegate {
                AssertNoActions(form, environment);
                if (closePending)
                {
                    if (closeWait.Elapsed > TimeSpan.FromSeconds(10)) Fail(new TimeoutException("Owned native close drain exceeded deadline"));
                    if (!NativeIdle()) return;
                    if (!populationReady) Fail(new InvalidOperationException("Closed before populated readiness; native queue drained but diagnostic incomplete"));
                    closePending = false; form.DialogResult = DialogResult.Cancel; form.Close(); return;
                }
                if (populationReady || state == "Empty") return;
                if (watch.Elapsed > TimeSpan.FromSeconds(30)) Fail(new TimeoutException("Actual local populated view did not stabilize"));
                if (!populationStarted)
                {
                    if (!NativeIdle()) return;
                    AssertDiskInitial(form, environment, collection);
                    populationStarted = true; phase = "OwnedLocalPopulationAsync";
                    var populated = Activator.CreateInstance(collectionType, new object[] { Enum.Parse(sourceType, "FreeFolder"), false });
                    var rightsType = document.GetType("Kesco.Lib.Win.Data.DALC.Documents.SendRight", false)
                        ?? Assembly.LoadFrom(Path.Combine(folder, "Data.dll")).GetType("Kesco.Lib.Win.Data.DALC.Documents.SendRight", true);
                    foreach (string copy in ownCopies)
                        collectionType.GetMethod("AddDocumentAsFile").Invoke(populated, new object[] { Path.GetFileName(copy), copy, Enum.Parse(rightsType, "CanDownload") });
                    SealBaseProvenance(populated); // Regular metadata only, before asynchronous conversion starts.
                    actualSelector.GetType().GetMethod("UpdateDocumentsWithDocumentsCollection").Invoke(actualSelector, new[] { populated });
                    Record("ACTUAL_PUBLIC_COLLECTION_UPDATE; state=" + state + "; localSendRight=CanDownload2; copies=" + ownCopies.Length + "; inputIDs=0; sourceUnchanged=true");
                    return;
                }
                if (!NativeIdle()) return;
                var sending = Values(Field(form, "documents"));
                var tree = (TreeView)Field(actualSelector, "treeViewFiles");
                if (sending.Count > ownCopies.Length || tree.Nodes.Count > ownCopies.Length)
                    Fail(new InvalidOperationException("Unexpected document identity count"));
                if (sending.Count != ownCopies.Length || tree.Nodes.Count != ownCopies.Length || !tree.Visible || tree.SelectedNode == null) return;
                if (Values(Field(actualSelector, "acceptedDocuments")).Count != 0 || Values(Field(actualSelector, "rejectedDocuments")).Count != 0) return;
                string currentPath = (string)Property(actualEditor, "FileNameCurrent");
                bool currentFinished; lock (modelsLock) currentFinished = currentPath != null && finishedPaths.Contains(currentPath);
                if (!currentFinished) return;
                AssertWorkingModel(currentPath);
                if (state == "Multiple" && !secondSelected)
                {
                    var next = sending.First(x => !String.Equals((string)Property(x, "FileName"), currentPath, StringComparison.OrdinalIgnoreCase));
                    secondSelected = true;
                    actualSelector.GetType().GetMethod("SetSelectedNodeOnProcessingDoc").Invoke(actualSelector, new[] { next });
                    return;
                }
                int completed; lock (modelsLock) completed = finishedPaths.Count;
                if (completed != ownCopies.Length) return;
                AssertPopulated(form, environment);
                populationReady = true;
                Record("POPULATED_READY; state=" + state + "; realDocuments=" + sending.Count + "; realTreeRoots=" + tree.Nodes.Count + "; completedOwnedPaths=" + completed + "; pages=3; noResampling=true; normalAppBaseline=false");
                Ready(form);
            };
            Record("REAL_CTOR_AND_LOAD_COMPLETED_BEFORE_MESSAGE_LOOP; actualConstructorAutoShow=true");
            form.BeginInvoke((Action)delegate {
                phase = "FirstMessageLoopGuardAndDump";
                AssertDiskInitial(form, environment, collection);
                if (state == "Empty") { populationReady = true; Ready(form); }
                else { Record("WAITING_REAL_POPULATED_STATE; state=" + state + "; codecPolicy=EXACT_OWNED_ASYNC_FOUR_PROBES; perCodecLimit=" + ownCopies.Length + "; allProbeLimit=" + (ownCopies.Length * 4)); poll.Start(); }
            });
            form.FormClosing += delegate(object sender, FormClosingEventArgs closeArgs) {
                if (form.DialogResult == DialogResult.OK) Fail(new InvalidOperationException("Action-result close forbidden"));
                AssertNoActions(form, environment);
                if (state != "Empty" && !NativeIdle())
                { closeArgs.Cancel = true; if (!closePending) { closePending = true; closeWait.Start(); Record("OWNED_CLOSE_DEFERRED_FOR_NATIVE_LOAD; boundedSeconds=10"); } poll.Start(); return; }
                if (state == "Empty") AssertDiskInitial(form, environment, collection);
                else { if (!populationReady) Fail(new InvalidOperationException("Populated view was never ready")); AssertPopulated(form, environment); }
                preCloseGuardsPassed = true; phase = "OwnedFormClosing";
            };
            deadline.Interval = 60000;
            deadline.Tick += delegate { deadline.Stop(); Record("OwnedDeadlineClose; noActionInvokedByFixture=true"); form.DialogResult = DialogResult.Cancel; form.Close(); };
            deadline.Start();
            phase = "EnteringInitialMessageLoop";
            Application.Run(form);
            phase = "AfterOwnedFormClosed";
            AssertDisconnected(environment);
            ownedTree.BeforeSelect -= ObserveBeforeSelect;
            finishedEvent.RemoveEventHandler(actualEditor, finishedHandler);
            if (!preCloseGuardsPassed) Fail(new InvalidOperationException("Owned close guard missing"));
            form.Dispose();
            lock (modelsLock) foreach (object model in observedModels)
                if (!(bool)Property(model, "IsDisposing")) throw new InvalidOperationException("Actual owned cached image model not disposed");
            if (state != "Empty") VerifyOwnFiles();
            Record("FORM_CLOSED; state=" + state + "; diagnosticCollectionOnly=true; noDownloadMailCatalogInvokedByFixture=true; matchedAccessibilityValueObservations=" + accessibilityObservations + "; observationLimit=16384; finalDisconnected=true; preCloseStateGuardsPassed=true; nativeTimersAndWatchersContainedUntilOwnedProcessExit=true; independentInAppLifetimeNotProven=true");
            ownedFormLive = false;
            ownedTree = null;
            ownedForm = null;
        }
        // Keep both the process-local override and its owned handle through CLR shutdown.
        // Late finalizers cannot regain the original profile; the OS releases both at exit.
        Record("RegistryMappingRetainedUntilProcessExit=true; ownedHandleRetained=true; retainedPrivateSubtree=true");
        return 0;
    }

    private static void AssertDisconnected(Type environment)
    {
        if ((bool)environment.GetProperty("IsConnectedDocs").GetValue(null, null))
            throw new InvalidOperationException("Connected document environment forbidden");
    }

    private static object Property(object owner, string name)
    {
        if (owner == null) return null;
        // The original controls hide some inherited properties with a different return type.
        // Resolve like a most-derived public member read; never pick an arbitrary overload.
        for (Type type = owner.GetType(); type != null; type = type.BaseType)
        {
            var candidates = type.GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
                .Where(property => property.Name == name && property.GetIndexParameters().Length == 0).ToArray();
            if (candidates.Length > 1) throw new AmbiguousMatchException(type.FullName + "." + name);
            if (candidates.Length == 1) return candidates[0].GetValue(owner, null);
        }
        Record("MISSING_PUBLIC_PROPERTY; ownerType=" + owner.GetType().FullName + "; requestedProperty=" + name + "; phase=" + phase);
        throw new MissingMemberException(owner.GetType().FullName, name);
    }

    private static List<object> Values(object value)
    {
        var result = new List<object>();
        foreach (object item in (System.Collections.IEnumerable)value) result.Add(item);
        return result;
    }

    private static void PrepareOwnCopies(string output, int count)
    {
        if (new FileInfo(OwnInput).Length != 3796 || Hash(OwnInput) != OwnInputHash)
            throw new InvalidDataException("Exact immutable own TIFF required");
        if ((File.GetAttributes(output) & FileAttributes.ReparsePoint) != 0)
            throw new InvalidDataException("Owned output must not be a reparse point");
        ownCopies = new string[count];
        string root = Path.GetFullPath(output).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        for (int i = 0; i < count; i++)
        {
            string folder = Path.GetFullPath(Path.Combine(output, i == 0 ? "input-a" : "input-b"));
            if (!folder.StartsWith(root, StringComparison.OrdinalIgnoreCase) || Directory.Exists(folder))
                throw new InvalidDataException("Fresh confined copy directory required");
            Directory.CreateDirectory(folder);
            string copy = Path.Combine(folder, "DOCVIEW-TEST-v1-A66-local.tif");
            File.Copy(OwnInput, copy, false);
            ownCopies[i] = copy;
        }
        VerifyOwnFiles();
        Record("OWNED_LOCAL_COPIES; count=" + count + "; sameBasename=true; separateAbsolutePaths=true; bytes=3796; sha256=" + OwnInputHash + "; originalNeverPassedToLegacy=true");
    }

    private static void VerifyOwnFiles()
    {
        foreach (string path in new[] { OwnInput }.Concat(ownCopies))
            if (new FileInfo(path).Length != 3796 || Hash(path) != OwnInputHash)
                throw new InvalidDataException("Immutable source/copy bytes changed");
    }

    private static void SealBaseProvenance(object collection)
    {
        if (Thread.CurrentThread.ManagedThreadId != uiThread || baseProvenanceSealed || codecCensusSealed || !ownedFormLive ||
            phase != "OwnedLocalPopulationAsync" || baseInputs.Length != 0) throw new InvalidOperationException("Base provenance ownership mismatch");
        VerifyOwnFiles();
        var documents = Values(Property(collection, "Documents"));
        if (documents.Count != ownCopies.Length || documents.Count != (state == "Single" ? 1 : state == "Multiple" ? 2 : 0))
            throw new InvalidOperationException("Exact regular source provenance required before conversion");
        var provenance = new List<BaseInput>();
        foreach (object document in documents)
        {
            string path = (string)Property(document, "FileName"), caption = (string)Property(document, "DocumentName");
            string source = Property(document, "DocumentSource").ToString();
            if (document.GetType().FullName != "Kesco.Lib.Win.Document.Components.DocumentModel" ||
                !(bool)Property(document, "IsFile") || (bool)Property(document, "IsDBDocument") ||
                (int)Property(document, "DocumentID") != 0 || Convert.ToInt32(Property(document, "SendRight")) != 2 ||
                source != "FreeFolder" || caption != "DOCVIEW-TEST-v1-A66-local.tif" || !ownCopies.Contains(path, StringComparer.OrdinalIgnoreCase) ||
                provenance.Any(previous => Object.ReferenceEquals(previous.Document, document) || String.Equals(previous.Path, path, StringComparison.OrdinalIgnoreCase)))
                throw new InvalidDataException("Unowned/duplicate regular source provenance");
            // Regular models have no ToSend.ValidImages contract and are tuned by the original selector.
            // Do not invent regular item.DocumentID or require converted item references here.
            provenance.Add(new BaseInput(document, path, caption, source));
        }
        baseInputs = provenance.ToArray(); baseProvenanceSealed = true;
        Record("BASE_INPUT_PROVENANCE_SEALED_BEFORE_PUBLIC_UPDATE; inputs=" + baseInputs.Length + "; regularDocumentIDs=0; CanDownload=2; immutablePaths=true; bytes=3796; sha256=" + OwnInputHash);
    }

    private static List<object> SnapshotConvertedDocuments()
    {
        object collection = Field(ownedForm, "documents");
        object syncRoot = Property(collection, "SyncRoot");
        if (syncRoot == null) throw new InvalidOperationException("Converted collection synchronization contract missing");
        lock (syncRoot) return Values(collection); // Readonly snapshot; never hold the lock through a getter/IO/UI invocation.
    }

    private static void ObserveBeforeSelect(object sender, TreeViewCancelEventArgs args)
    {
        if (!populationStarted || populationReady || state == "Empty" || args.Cancel || args.Node == null) return;
        if (Thread.CurrentThread.ManagedThreadId != uiThread || !Object.ReferenceEquals(sender, ownedTree) ||
            !ownedFormLive || !baseProvenanceSealed || phase != "OwnedLocalPopulationAsync")
            throw new InvalidOperationException("Converted census requires the actual owned UI BeforeSelect seam");
        int observation = ++beforeSelectObservations;
        var documents = SnapshotConvertedDocuments();
        int planned = baseInputs.Length;
        if (documents.Count != planned)
        {
            if (codecCensusSealed || documents.Count > planned) throw new InvalidOperationException("Converted census membership changed");
            Record("BEFORE_SELECT_CONVERTED_CENSUS_INCOMPLETE; observation=" + observation + "; actual=" + documents.Count + "; planned=" + planned
                + "; codecAllowance=false; originalSelectionAndTimerContinue=true; noPollingBinding=true");
            return; // No timer change, selection cancellation, delayed dispatch or later poll binding.
        }
        VerifyOwnFiles();
        var census = new List<CodecInput>();
        foreach (object document in documents)
        {
            string path = (string)Property(document, "FileName");
            var origin = baseInputs.SingleOrDefault(input => String.Equals(input.Path, path, StringComparison.OrdinalIgnoreCase));
            var items = Values(Property(document, "ValidImages"));
            if (document.GetType().FullName != "Kesco.Lib.Win.Document.Components.DocumentModelToSend" || origin == null ||
                !(bool)Property(document, "IsFile") || (bool)Property(document, "IsDBDocument") ||
                (int)Property(document, "DocumentID") != 0 || Convert.ToInt32(Property(document, "SendRight")) != 2 ||
                Property(document, "DocumentSource").ToString() != origin.Source || (string)Property(document, "DocumentName") != origin.Caption || items.Count != 1 ||
                census.Any(previous => Object.ReferenceEquals(previous.Document, document) || String.Equals(previous.Path, path, StringComparison.OrdinalIgnoreCase)))
                throw new InvalidDataException("Converted model does not match the complete approved source provenance");
            object item = items[0];
            if (item.GetType().FullName != "Kesco.Lib.Win.Document.Components.DocumentModelItemToSend" ||
                (int)Property(item, "ID") != 0 || (int)Property(item, "DocumentID") != 0 ||
                !Object.ReferenceEquals(Property(item, "ParentDocument"), document) ||
                !String.Equals((string)Property(item, "OriginFileName"), path, StringComparison.OrdinalIgnoreCase) || (bool)Property(item, "Error"))
                throw new InvalidDataException("Converted local item/parent/source identity mismatch");
            census.Add(new CodecInput(document, item, path));
        }
        var recheck = SnapshotConvertedDocuments();
        if (documents.Count != recheck.Count || documents.Where((document, index) => !Object.ReferenceEquals(document, recheck[index])).Any() ||
            !census.Any(input => Object.ReferenceEquals(args.Node.Tag, input.Document) || Object.ReferenceEquals(args.Node.Tag, input.Item)))
            throw new InvalidOperationException("Converted membership/selected node changed during BeforeSelect observation");
        lock (codecLock)
        {
            if (codecCensusSealed)
            {
                if (census.Any(input => !codecInputs.Any(previous => Object.ReferenceEquals(previous.Document, input.Document) && Object.ReferenceEquals(previous.Item, input.Item))))
                    throw new InvalidOperationException("Sealed converted references changed");
                return;
            }
            codecInputs = census.ToArray(); sealedBeforeSelectObservation = observation; codecCensusSealed = true;
        }
        Record("CONVERTED_CODEC_CENSUS_SEALED_IN_PUBLIC_BEFORE_SELECT; observation=" + observation + "; inputs=" + codecInputs.Length
            + "; beforeOriginalAfterSelectTimerDispatch=true; originalTimerAndHandlersUnchanged=true; documentIDs=0; itemIDs=0; CanDownload=2"
            + "; copiedPathAndMetadataProvenance=true; originalBaseReferenceBacklink=false; bytes=3796; sha256=" + OwnInputHash);
    }

    private static void AssertCodecCompletion(string path)
    {
        lock (codecLock)
        {
            var input = codecInputs.SingleOrDefault(candidate => String.Equals(candidate.Path, path, StringComparison.OrdinalIgnoreCase));
            if (!codecCensusSealed || input == null || input.NextProbe != 4 || input.Worker == 0)
                throw new InvalidOperationException("Actual TIFF completion requires the exact four original probe observations");
        }
    }

    private static bool NativeIdle()
    {
        return (bool)Field(actualEditor, "canExecute") && !(bool)Field(actualEditor, "isFreezing")
            && Convert.ToInt32(Property(Field(actualEditor, "taskQueue"), "Count")) == 0
            && !((System.Windows.Forms.Timer)Field(actualSelector, "selectTimer")).Enabled;
    }

    private static void OnFileFinished(object sender, object args)
    {
        if (!Object.ReferenceEquals(sender, actualEditor)) throw new InvalidOperationException("Unowned file completion sender");
        string path = (string)Property(args, "FileName");
        if (!(bool)Property(args, "Success")) throw new InvalidOperationException("Actual native file operation failed");
        if (String.IsNullOrEmpty(path)) return; // The original empty/reset notification is not populated success.
        if (!populationStarted || !ownCopies.Contains(path, StringComparer.OrdinalIgnoreCase))
            throw new InvalidOperationException("Unowned file completion path");
        AssertCodecCompletion(path);
        AssertWorkingModel(path);
        object model = Property(actualEditor, "ImageModelCurrent");
        lock (modelsLock)
        {
            finishedPaths.Add(path);
            if (!observedModels.Any(previous => Object.ReferenceEquals(previous, model))) observedModels.Add(model);
        }
        Record("ACTUAL_FILE_OPERATION_FINISHED; source=" + path + "; success=true; nativeTiffPages=3; sourceIndices=0,1,2; compressedRamSha256=" + OwnInputHash);
    }

    private static void AssertWorkingModel(string path)
    {
        if (String.IsNullOrEmpty(path) || !ownCopies.Contains(path, StringComparer.OrdinalIgnoreCase))
            throw new InvalidDataException("Working path outside owned copies");
        object document = Property(actualEditor, "DocumentModelCurrent"), item = Property(actualEditor, "DocumentModelItemCurrent");
        if (document == null || item == null || (bool)Property(document, "IsDBDocument") || !(bool)Property(document, "IsFile")
            || (int)Property(document, "DocumentID") != 0 || (int)Property(item, "ID") != 0
            || !String.Equals((string)Property(document, "FileName"), path, StringComparison.OrdinalIgnoreCase)
            || (string)Property(document, "DocumentName") != "DOCVIEW-TEST-v1-A66-local.tif")
            throw new InvalidDataException("Actual local document/item identity mismatch");
        object model = Property(actualEditor, "ImageModelCurrent");
        if (model == null || !(bool)Property(actualEditor, "ImageDisplayed") || (int)Property(actualEditor, "PageCount") != 3
            || (bool)Property(model, "ImageFailed") || (bool)Property(model, "HasBeenModified") || (bool)Property(model, "IsDisposing")
            || Property(model, "ImageFileFormatOrigin").ToString() != "Tiff" || (int)Property(model, "Count") != 3
            || !String.Equals((string)Property(model, "FileNameFull"), path, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Actual working TIFF model not ready");
        var bytes = (byte[])Field(model, "fileBytes");
        using (var sha = SHA256.Create())
            if (bytes.Length != 3796 || BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "") != OwnInputHash)
                throw new InvalidDataException("Actual compressed RAM source mismatch");
        for (int index = 0; index < 3; index++)
        {
            object page = model.GetType().GetMethod("GetPageModelByPageNumberInitial").Invoke(model, new object[] { index });
            if (page == null || (int)Property(page, "PageNumberInitial") != index)
                throw new InvalidDataException("Actual source page identity missing");
        }
        if (Property(actualEditor, "PageModelCurrent") == null)
            throw new InvalidDataException("Actual current page model missing");
    }

    private static void AssertNoActions(Form form, Type environment)
    {
        AssertDisconnected(environment);
        if (Field(form, "createEmailControl") != null || Field(form, "createDownloadControl") == null)
            throw new InvalidOperationException("Actual Disk mode mismatch");
        object download = Field(form, "createDownloadControl");
        if ((bool)Field(download, "downloadStarted") || (bool)Field(download, "choosePathStarted"))
            throw new InvalidOperationException("Download/path action forbidden");
        foreach (string name in new[] { "richTextBoxPath", "richTextBoxReason" })
        {
            var controls = ((Control)download).Controls.Find(name, true);
            if (controls.Length != 1 || controls[0].Text.Length != 0) throw new InvalidOperationException("Destination/reason must stay empty");
        }
        var printers = environment.GetField("printers", BindingFlags.Static | BindingFlags.NonPublic).GetValue(null);
        if (printers == null || (bool)Property(printers, "LoadStarted")) throw new InvalidOperationException("Printer enumeration forbidden");
        foreach (object document in Values(Field(form, "documents")))
        {
            if ((bool)Property(document, "IsDBDocument") || !(bool)Property(document, "IsFile")
                || (int)Property(document, "DocumentID") != 0 || Convert.ToInt32(Property(document, "SendRight")) != 2
                || !ownCopies.Contains((string)Property(document, "FileName"), StringComparer.OrdinalIgnoreCase))
                throw new InvalidDataException("Only owned local CanDownload2 documents are permitted");
            foreach (object item in Values(Property(document, "ValidImages")))
                if ((int)Property(item, "ID") != 0 || (int)Property(item, "DocumentID") != 0 || (bool)Property(item, "Error")
                    || Convert.ToInt32(Property(item, "SendType")) != 0 || (int)Property(item, "LogId") != 0
                    || (int)Property(item, "FaxID") != 0 || (bool)Property(item, "HasBeenPrinted"))
                    throw new InvalidDataException("Unexpected local item/output side effect");
        }
    }

    private static void AssertPopulated(Form form, Type environment)
    {
        AssertNoActions(form, environment); VerifyOwnFiles();
        lock (codecLock)
        {
            if (!codecCensusSealed || codecInputs.Length != ownCopies.Length || codecInputs.Any(input => input.NextProbe != 4) ||
                codecTotals.Any(total => total != ownCopies.Length)) throw new InvalidOperationException("Incomplete/excess owned codec probe census");
        }
        var documents = Values(Field(form, "documents"));
        var tree = (TreeView)Field(actualSelector, "treeViewFiles");
        if (!NativeIdle() || documents.Count != ownCopies.Length || tree.Nodes.Count != ownCopies.Length
            || documents.Select(document => (string)Property(document, "FileName")).Distinct(StringComparer.OrdinalIgnoreCase).Count() != ownCopies.Length)
            throw new InvalidOperationException("Actual native population/identity/queue guard failed");
        AssertWorkingModel((string)Property(actualEditor, "FileNameCurrent"));
        foreach (object document in documents)
        {
            if ((string)Property(document, "DocumentName") != "DOCVIEW-TEST-v1-A66-local.tif" || Values(Property(document, "ValidImages")).Count != 1)
                throw new InvalidDataException("Actual native document caption/item count mismatch");
            Record("ACTUAL_LOCAL_DOCUMENT; caption=" + Property(document, "DocumentName") + "; path=" + Property(document, "FileName") + "; documentID=0; itemID=0; CanDownload=2; noCaptionGroupingAssumed=true");
        }
    }

    private static void Ready(Form form)
    {
        Record("REAL_CTOR_AND_LOAD_COMPLETED; state=" + state + "; client=" + form.ClientSize + "; font=" + form.Font + "; autoScale=" + form.AutoScaleMode + "; actualWindowDpi=" + GetDpiForWindow(form.Handle));
        Dump(form, "root"); phase = "InitialMessageLoopAfterControlDump";
    }

    private static object Field(object owner, string name)
    {
        for (Type type = owner.GetType(); type != null; type = type.BaseType)
        {
            var field = type.GetField(name, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
            if (field != null) return field.GetValue(owner);
        }
        throw new MissingFieldException(name);
    }

    private static void AssertDiskInitial(Form form, Type environment, object collection)
    {
        AssertDisconnected(environment);
        if (!form.Visible || !form.IsHandleCreated || Field(form, "settings") == null
            || Field(form, "createEmailControl") != null || Field(form, "createDownloadControl") == null)
            throw new InvalidOperationException("Actual Disk constructor/Load/mode guard failed");
        var documents = (System.Collections.IEnumerable)collection.GetType().GetProperty("Documents").GetValue(collection, null);
        var enumerator = documents.GetEnumerator();
        try { if (enumerator.MoveNext()) throw new InvalidOperationException("Empty input collection required"); }
        finally { var disposable = enumerator as IDisposable; if (disposable != null) disposable.Dispose(); }
        var selected = ((System.Collections.IEnumerable)Field(form, "documents")).GetEnumerator();
        try { if (selected.MoveNext()) throw new InvalidOperationException("Actual form document collection must stay empty"); }
        finally { var disposable = selected as IDisposable; if (disposable != null) disposable.Dispose(); }
        var editor = Field(form, "editor");
        if ((int)editor.GetType().GetProperty("PageCount").GetValue(editor, null) != 0
            || (bool)editor.GetType().GetProperty("ImageDisplayed").GetValue(editor, null))
            throw new InvalidOperationException("Empty real editor required");
        var printers = environment.GetField("printers", BindingFlags.Static | BindingFlags.NonPublic).GetValue(null);
        if (printers == null || (bool)printers.GetType().GetProperty("LoadStarted").GetValue(printers, null))
            throw new InvalidOperationException("Printer enumeration forbidden");
        Record("DISK_INITIAL_GUARDS; disconnected=true; emptyCollection=true; emailControlAbsent=true; realEditorPages=0; printerLoadStarted=false; realLayoutLoaded=true");
    }
    private static void Dump(Control control, string parent)
    {
        string id = parent + "/" + control.Name;
        Record("CONTROL " + id + "; bounds=" + control.Bounds + "; font=" + control.Font
            + "; dock=" + control.Dock + "; anchor=" + control.Anchor + "; tab=" + control.TabIndex
            + "; padding=" + control.Padding + "; margin=" + control.Margin + "; text=" + control.Text.Replace("\r", " ").Replace("\n", " "));
        foreach (Control child in control.Controls) Dump(child, id);
    }
}
