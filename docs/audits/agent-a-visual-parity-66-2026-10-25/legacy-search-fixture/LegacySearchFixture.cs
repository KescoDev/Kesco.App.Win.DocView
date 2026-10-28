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

// Diagnostic binary-reference fixture. Never invokes Program.Main or search/save actions.
internal static class LegacySearchFixture
{
    private static string evidence;
    private static int failing;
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
        try { Record("FAILED " + error.GetType().FullName + " HResult=" + error.HResult + "\n" + error.StackTrace); }
        finally { Environment.Exit(78); }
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
        AppDomain.CurrentDomain.FirstChanceException += delegate(object sender, FirstChanceExceptionEventArgs e) { Fail(e.Exception); };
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
        var app = Assembly.LoadFrom(binary);
        var type = app.GetType("Kesco.App.Win.DocView.Forms.XmlSearchForm", true);
        string state = Environment.GetEnvironmentVariable("DOCVIEW_QA_SEARCH_STATE") ?? "Empty";
        string xml;
        switch (state)
        {
            case "Empty": xml = null; break;
            case "Filled": xml = "<Options title=\"A66 — заполненный поиск\"><Option name=\"КодДокумента\" value=\"666001\"/></Options>"; break;
            case "LongTitle": xml = "<Options title=\"A66 — длинное название запроса для проверки доступности полного заголовка при обычном, минимальном и широком размере окна поиска документа\"><Option name=\"КодДокумента\" value=\"666001\"/></Options>"; break;
            default: throw new ArgumentException("Search fixture state must be Empty, Filled or LongTitle.");
        }
        var features = type.BaseType.GetNestedType("EnabledFeatures", BindingFlags.Public);
        if (features == null) throw new MissingMemberException("Actual SearchOptionsDialog.EnabledFeatures missing");
        Record("AuthoredState=" + state + "; ctor=" + (xml == null ? "XmlSearchForm()" : "XmlSearchForm(string,EnabledFeatures.All)")
            + "; normalSearchFeatureProfile=true; authoredXml=" + (xml ?? "<Options/>"));
        using (var form = (Form)(xml == null ? Activator.CreateInstance(type) : Activator.CreateInstance(type, new object[] { xml, Enum.Parse(features, "All") })))
        using (var deadline = new System.Windows.Forms.Timer())
        {
            Metrics(form, "CtorComplete");
            form.HandleCreated += delegate { Metrics(form, "HandleCreated"); };
            // Registered after the real constructor's Load handlers, without replacing/reordering them.
            form.Load += delegate { Metrics(form, "AfterOriginalLoadHandlers"); };
            form.Shown += delegate {
                Metrics(form, "Shown");
                Record("REAL_CTOR_AND_LOAD_COMPLETED; client=" + form.ClientSize + "; font=" + form.Font + "; autoScale=" + form.AutoScaleMode + "; actualWindowDpi=" + GetDpiForWindow(form.Handle));
                Dump(form, "root");
            };
            form.FormClosing += delegate { if (form.DialogResult == DialogResult.OK) Fail(new InvalidOperationException("Action-result close forbidden")); };
            deadline.Interval = 60000;
            deadline.Tick += delegate { deadline.Stop(); Record("OwnedDeadlineClose; noActionInvokedByFixture=true"); form.DialogResult = DialogResult.Cancel; form.Close(); };
            deadline.Start();
            Application.Run(form);
            Record("FORM_CLOSED; diagnosticCollectionOnly=true; noSearchSaveInvokedByFixture=true");
        }
        // Keep both the process-local override and its owned handle through CLR shutdown.
        // Late finalizers cannot regain the original profile; the OS releases both at exit.
        Record("RegistryMappingRetainedUntilProcessExit=true; ownedHandleRetained=true; retainedPrivateSubtree=true");
        return 0;
    }

    private static void Metrics(Form form, string phase)
    {
        // Observation only: never create a handle, change a property or invoke layout/scaling.
        // CurrentAutoScaleDimensions may populate the framework's own metric cache after DPI awareness.
#pragma warning disable 618
        Record("LAYOUT_METRICS phase=" + phase + "; autoScaleLegacy=" + form.AutoScale
            + "; autoScaleBase=" + form.AutoScaleBaseSize + "; autoScaleMode=" + form.AutoScaleMode
            + "; autoScaleDimensions=" + form.AutoScaleDimensions + "; currentAutoScaleDimensions=" + form.CurrentAutoScaleDimensions
            + "; client=" + form.ClientSize + "; size=" + form.Size + "; font=" + form.Font
            + "; fontPoints=" + form.Font.SizeInPoints + "; fontHeight=" + form.Font.Height
            + "; isHandleCreated=" + form.IsHandleCreated
            + "; windowDpi=" + (form.IsHandleCreated ? GetDpiForWindow(form.Handle).ToString() : "NOT_CREATED"));
#pragma warning restore 618
        foreach (string name in new[] { "clearButtonPanel", "searchCheckBoxesPanel", "searchButtonsPanel", "bSearch", "bCancel", "bSaveAs", "cbInFound", "cbToFound", "lv", "tab" })
            foreach (Control control in form.Controls.Find(name, true))
                Record("LAYOUT_CONTROL phase=" + phase + "; name=" + name + "; bounds=" + control.Bounds
                    + "; client=" + control.ClientSize + "; font=" + control.Font);
    }

    private static void Dump(Control control, string parent)
    {
        string id = parent + "/" + control.Name;
        Record("CONTROL " + id + "; bounds=" + control.Bounds + "; font=" + control.Font
            + "; dock=" + control.Dock + "; anchor=" + control.Anchor + "; tab=" + control.TabIndex
            + "; padding=" + control.Padding + "; margin=" + control.Margin + "; text=" + control.Text.Replace("\r", " ").Replace("\n", " "));
        var list = control as ListView;
        if (list != null)
        {
            if (list.Items.Count > 100) throw new InvalidDataException("Search list exceeds diagnostic item budget");
            foreach (ListViewItem item in list.Items)
                Record("LIST_ITEM " + id + "; index=" + item.Index + "; checked=" + item.Checked + "; selected=" + item.Selected
                    + "; bounds=" + item.Bounds + "; text=" + item.Text);
        }
        foreach (Control child in control.Controls) Dump(child, id);
    }
}
