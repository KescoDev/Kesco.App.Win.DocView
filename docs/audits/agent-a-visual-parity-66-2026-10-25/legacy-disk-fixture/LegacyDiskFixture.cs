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

// Diagnostic binary-reference fixture. Never invokes Program.Main, download, mail or catalog actions.
internal static class LegacyDiskFixture
{
    private static string evidence;
    private static int failing;
    private static string phase = "HostPreflight";
    private static int uiThread, accessibilityObservations, observing;
    private static Form ownedForm;
    private static bool preCloseGuardsPassed;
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
    { File.AppendAllText(evidence, DateTime.UtcNow.ToString("O") + " " + line + Environment.NewLine); }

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
        // Returning here only lets the original COM callback unwind normally. This does not
        // catch the exception, supply a Value, or bypass ThreadException/UnhandledException.
        string stack = Environment.StackTrace;
        if (error.GetType() != typeof(COMException) || error.HResult != unchecked((int)0x80020003) ||
            phase != "InitialMessageLoopAfterControlDump" || Thread.CurrentThread.ManagedThreadId != uiThread ||
            ownedForm == null || ownedForm.IsDisposed || !ownedForm.Visible || !ownedForm.IsHandleCreated ||
            !MatchesAccessibilityValueStack(stack)) { Fail(error); return; }
        if (Interlocked.Exchange(ref observing, 1) != 0) { Fail(error); return; }
        try
        {
            int count = Interlocked.Increment(ref accessibilityObservations);
            if (count > 16384) { Fail(new InvalidOperationException("Accessibility observation budget exceeded")); return; }
            Record("OBSERVED_OPTIONAL_ACCESSIBILITY_VALUE; count=" + count + "; max=16384; hresult=" + error.HResult +
                "; phase=" + phase + "; managedThread=" + Thread.CurrentThread.ManagedThreadId +
                "; originalExceptionContinues=true; callbackOutcomeNotInferred=true" +
                (count == 1 ? "\nMatchedObservedThrowStack:\n" + stack : ""));
        }
        finally { Interlocked.Exchange(ref observing, 0); }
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
        {
            ownedForm = form;
            AssertDiskInitial(form, environment, collection);
            Record("REAL_CTOR_AND_LOAD_COMPLETED_BEFORE_MESSAGE_LOOP; actualConstructorAutoShow=true");
            form.BeginInvoke((Action)delegate {
                phase = "FirstMessageLoopGuardAndDump";
                AssertDiskInitial(form, environment, collection);
                Record("REAL_CTOR_AND_LOAD_COMPLETED; client=" + form.ClientSize + "; font=" + form.Font + "; autoScale=" + form.AutoScaleMode + "; actualWindowDpi=" + GetDpiForWindow(form.Handle));
                Dump(form, "root");
                phase = "InitialMessageLoopAfterControlDump";
            });
            form.FormClosing += delegate {
                if (form.DialogResult == DialogResult.OK) Fail(new InvalidOperationException("Action-result close forbidden"));
                AssertDiskInitial(form, environment, collection); preCloseGuardsPassed = true; phase = "OwnedFormClosing";
            };
            deadline.Interval = 60000;
            deadline.Tick += delegate { deadline.Stop(); Record("OwnedDeadlineClose; noActionInvokedByFixture=true"); form.DialogResult = DialogResult.Cancel; form.Close(); };
            deadline.Start();
            phase = "EnteringInitialMessageLoop";
            Application.Run(form);
            phase = "AfterOwnedFormClosed";
            AssertDisconnected(environment);
            if (!preCloseGuardsPassed) Fail(new InvalidOperationException("Owned close guard missing"));
            Record("FORM_CLOSED; diagnosticCollectionOnly=true; noDownloadMailCatalogInvokedByFixture=true; matchedAccessibilityValueObservations=" + accessibilityObservations + "; observationLimit=16384; finalDisconnected=true; preCloseEmptyGuardsPassed=true");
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
