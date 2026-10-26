using System;
using System.Diagnostics;
using System.Data;
using System.Data.SqlClient;
using System.Threading.Tasks;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Runtime.InteropServices;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Threading;
using System.Windows.Forms;

// Diagnostic binary-reference fixture. Never invokes Program.Main, Accept/Save, mail or archive output.
internal static class LegacyArchiveFixture
{
    private static string evidence;
    private static int failing;
    private static string phase = "HostPreflight";
    private static int uiThread, accessibilityObservations, observing;
    private static Form ownedForm;
    private static bool preCloseGuardsPassed;
    private static readonly object evidenceLock = new object();
    private static readonly HashSet<string> observedProbeKeys = new HashSet<string>();
    [ThreadStatic] private static bool initialOwnModel;
    private static volatile bool ownPresaveWindow;
    private static Assembly ownModelAssembly, ownDocumentAssembly;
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
    { lock(evidenceLock) File.AppendAllText(evidence, DateTime.UtcNow.ToString("O") + " " + line + Environment.NewLine); }

    private static void Fail(Exception error)
    {
        if (Interlocked.Exchange(ref failing, 1) != 0) Environment.Exit(79);
        try { Record("FAILED " + error.GetType().FullName + " HResult=" + error.HResult + "\n" + error.StackTrace + "\nCURRENT_MANAGED_STACK\n" + Environment.StackTrace); }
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
        // Harness files/profile writes use new QA locations; the real constructor also has
        // reviewed own-teststand settings/activity SQL effects and session-local temp-table work.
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
        AppDomain.CurrentDomain.FirstChanceException += delegate(object sender, FirstChanceExceptionEventArgs e) {
            if (!ObserveExpectedWrongFormatProbe(e.Exception)) ObserveFirstChance(e.Exception);
        };
        Application.ThreadException += delegate(object sender, ThreadExceptionEventArgs e) { Fail(e.Exception); };
        AppDomain.CurrentDomain.UnhandledException += delegate(object sender, UnhandledExceptionEventArgs e) {
            Fail(e.ExceptionObject as Exception ?? new InvalidOperationException("Non-exception unhandled failure"));
        };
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
        var before = ReadStand(); // SELECT only; validates SAME connection principal and actual archive row.
        const string input = @"C:\docView_migration\TestScan\DOCVIEW-TEST-v1-A65-342b26bacc114d878c5e041cab372449.tif";
        const string inputHash = "E179408078971D1F4FCDFE58821D3589DCB122CF97F892CB7216B63697E98AF8";
        if (new FileInfo(input).Length != 3796 || Hash(input) != inputHash)
            throw new InvalidDataException("Own immutable authored TIFF mismatch");
        var document = Assembly.LoadFrom(Path.Combine(folder, "Document.dll"));
        ownDocumentAssembly = document;
        var environment = document.GetType("Kesco.Lib.Win.Document.DocumentEnvironment", true);
        environment.GetMethod("Init").Invoke(null, null);
        environment.GetProperty("ConnectionStringUser").SetValue(null, UserConnection, null);
        environment.GetProperty("ConnectionStringDocument").SetValue(null, DocConnection, null);
        var employee = environment.GetProperty("CurEmp").GetValue(null, null);
        if (!(bool)environment.GetProperty("IsConnectedDocs").GetValue(null, null)
            || employee == null || (int)employee.GetType().GetProperty("ID").GetValue(employee, null) != 4)
            throw new InvalidOperationException("Actual legacy current employee mismatch");
        var template = document.GetType("Kesco.Lib.Win.Document.TemplateClass", true);
        if ((bool)template.GetMethod("Template").Invoke(null, null)) throw new InvalidOperationException("Fresh template must be disabled");
        var serverType = document.GetType("Kesco.Lib.Win.Document.ServerInfo", true);
        var server = Activator.CreateInstance(serverType, new object[] { 1, before.Server, before.Network, before.Scanner, before.Fax });
        var modelAssembly = Assembly.LoadFrom(Path.Combine(folder, "DocumentImageEditorControl.dll"));
        ownModelAssembly = modelAssembly;
        var modelType = modelAssembly.GetType("Kesco.Lib.Win.DocumentImageEditor.Models.ImageModel", true);
        object model = CreateOwnModel(modelType, File.ReadAllBytes(input));
        object preparedCopy = null;
        try
        {
            if ((bool)modelType.GetProperty("ImageFailed").GetValue(model, null)
                || (bool)modelType.GetProperty("HasBeenModified").GetValue(model, null)
                || modelType.GetProperty("ImageFileFormatOrigin").GetValue(model, null).ToString() != "Tiff"
                || (int)modelType.GetProperty("Count").GetValue(model, null) != 3)
                throw new InvalidDataException("Real clean three-page TIFF model required");
            var type = document.GetType("Kesco.Lib.Win.Document.Dialogs.AddDBDocDialog", true);
            var mode = type.GetNestedType("TypeSave");
            var fax = document.GetType("Kesco.Lib.Win.Document.Components.SaveFaxInfo", true).GetProperty("Empty").GetValue(null, null);
            ownPresaveWindow = true;
            using (var form = (Form)Activator.CreateInstance(type, new object[] {
                server, Enum.Parse(mode, "SaveAll"), new DateTime(2026,10,25,0,0,0,DateTimeKind.Utc), false, 0,
                false, null, model, false, false, fax, 3 }))
            using (var deadline = new System.Windows.Forms.Timer())
            {
                ownedForm = form;
                var presave = (Task<bool>)Field(form, "presaveTask");
                if (presave == null) throw new InvalidOperationException("Actual presave task missing");
                form.Shown += delegate {
                    phase = "FirstMessageLoopGuardAndDump";
                    RequireInitial(form, environment);
                    Record("REAL_CTOR_AND_LOAD_COMPLETED; client=" + form.ClientSize + "; font=" + form.Font + "; actualWindowDpi=" + GetDpiForWindow(form.Handle));
                    Dump(form, "root");
                    phase = "InitialMessageLoopAfterControlDump";
                };
                form.FormClosing += delegate {
                    if (form.DialogResult == DialogResult.OK) Fail(new InvalidOperationException("Accept/Save forbidden"));
                    RequireInitial(form, environment); preCloseGuardsPassed=true; phase="OwnedFormClosing";
                };
                deadline.Interval = 60000;
                deadline.Tick += delegate { deadline.Stop(); Record("OwnedDeadlineCancel; noSaveInvokedByFixture=true"); form.DialogResult=DialogResult.Cancel; form.Close(); };
                deadline.Start();
                phase = "EnteringInitialMessageLoop";
                Application.Run(form);
                phase = "AfterOwnedFormClosed";
                ownedForm = null;
                if (!preCloseGuardsPassed) throw new InvalidOperationException("Owned close guard missing");
                if (!presave.Wait(5000) || !presave.Result) throw new InvalidOperationException("Actual RAM presave incomplete/refused");
                ownPresaveWindow = false;
                preparedCopy = Field(form, "imageModelToSave");
                if (preparedCopy == null || Object.ReferenceEquals(preparedCopy, model)
                    || (int)modelType.GetProperty("Count").GetValue(preparedCopy,null) != 3
                    || (bool)modelType.GetProperty("ImageFailed").GetValue(preparedCopy,null)
                    || modelType.GetProperty("ImageFileFormatOrigin").GetValue(preparedCopy,null).ToString() != "Tiff")
                    throw new InvalidOperationException("Actual separate RAM prepared model missing");
                var originalBytes = (byte[])Field(model, "fileBytes");
                var copiedBytes = (byte[])Field(preparedCopy, "fileBytes");
                using (var sha = SHA256.Create())
                {
                    string originalHash = BitConverter.ToString(sha.ComputeHash(originalBytes)).Replace("-", "");
                    string copiedHash = BitConverter.ToString(sha.ComputeHash(copiedBytes)).Replace("-", "");
                    if (Object.ReferenceEquals(originalBytes,copiedBytes) || originalHash != inputHash || copiedHash != inputHash)
                        throw new InvalidOperationException("Actual RAM raw-copy bytes mismatch");
                }
                Record("ACTUAL_RAM_PRESAVE_COMPLETED; separateModelAndBytes=true; pages=3; compressedSha256="+inputHash+"; noOutputSaveInvoked=true");
                lock (evidenceLock) Record("EXPECTED_FORMAT_PROBE_OBSERVATIONS=" + observedProbeKeys.Count + "; actualInitialAndPresaveTiffFallbackRequired=true");
            }
            Record("OPTIONAL_ACCESSIBILITY_VALUE_OBSERVATIONS="+accessibilityObservations+"; max=16384; preCloseInitialGuardsPassed="+preCloseGuardsPassed);
            var after = ReadStand();
            if (before.DocumentCount != after.DocumentCount || before.ImageCount != after.ImageCount || Hash(input) != inputHash)
                throw new InvalidOperationException("Archive counts/source bytes changed");
            Record("FORM_CLOSED; noSaveInvokedByFixture=true; unchangedArchiveCountsAndSource=true; expectedProcedureEffect=actor4ActivityUpdate; containmentBasis=reviewedMetadata; noWholeDatabaseDiff=true");
        }
        finally
        {
            ownPresaveWindow = false;
            if (preparedCopy is IDisposable) ((IDisposable)preparedCopy).Dispose();
            if (model is IDisposable) ((IDisposable)model).Dispose();
        }
        // Keep both the process-local override and its owned handle through CLR shutdown.
        // Late finalizers cannot regain the original profile; the OS releases both at exit.
        Record("RegistryMappingRetainedUntilProcessExit=true; ownedHandleRetained=true; retainedPrivateSubtree=true");
        return 0;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static object CreateOwnModel(Type modelType, byte[] bytes)
    {
        initialOwnModel = true;
        try { return Activator.CreateInstance(modelType, new object[] { bytes, null, "DOCVIEW-TEST-v1-A66-ARCHIVE-INITIAL" }); }
        finally { initialOwnModel = false; }
    }

    private static bool ObserveExpectedWrongFormatProbe(Exception error)
    {
        if (error.GetType().FullName != "System.IO.FileFormatException" || error.HResult != -2146233033
            || (!initialOwnModel && !ownPresaveWindow) || ownModelAssembly == null) return false;
        bool helper=false, readModel=false, modelConstructor=false, bitmapConstructor=false;
        bool ownInitialCaller=false, rawCopy=false, actualPresaveCaller=false;
        string decoder=null;
        var trace = new StackTrace(false);
        var frames = trace.GetFrames();
        if (frames == null) return false;
        foreach (var frame in frames)
        {
            var method=frame.GetMethod();
            var type=method == null ? null : method.DeclaringType;
            if (type == null) continue;
            string name=type.FullName;
            if (name == "System.Windows.Media.Imaging.TiffBitmapDecoder") return false;
            if (method.Name == ".ctor" && name == "System.Windows.Media.Imaging.BitmapDecoder") bitmapConstructor=true;
            if (method.Name == ".ctor" && (name == "System.Windows.Media.Imaging.JpegBitmapDecoder"
                || name == "System.Windows.Media.Imaging.GifBitmapDecoder" || name == "System.Windows.Media.Imaging.PngBitmapDecoder"
                || name == "System.Windows.Media.Imaging.BmpBitmapDecoder"))
            { if (decoder != null && decoder != name) return false; decoder=name; }
            if (type.Assembly == ownModelAssembly)
            {
                if (name == "Kesco.Lib.Win.DocumentImageEditor.Tools.ReadWriteDrawExtensions"
                    && method.Name == "FindDecoderForTiffAndPlainImageAndSetFormat") helper=true;
                if (name == "Kesco.Lib.Win.DocumentImageEditor.Models.ImageModel")
                {
                    if (method.Name == "TryReadTiffJpgPngGifBmp") readModel=true;
                    if (method.Name == ".ctor") modelConstructor=true;
                    if (method.Name == "BuildUnsafeCopy") rawCopy=true;
                }
            }
            if (type == typeof(LegacyArchiveFixture) && method.Name == "CreateOwnModel") ownInitialCaller=true;
            if (type.Assembly == ownDocumentAssembly && name != null
                && (name == "Kesco.Lib.Win.Document.Dialogs.AddDBDocDialog"
                    || name.StartsWith("Kesco.Lib.Win.Document.Dialogs.AddDBDocDialog+", StringComparison.Ordinal))
                && method.Name.IndexOf("SetAndStartPresaveTask", StringComparison.Ordinal) >= 0) actualPresaveCaller=true;
        }
        bool initial=initialOwnModel && ownInitialCaller;
        bool presave=ownPresaveWindow && rawCopy && actualPresaveCaller;
        if (!helper || !readModel || !modelConstructor || !bitmapConstructor || decoder == null || (!initial && !presave)) return false;
        string key=(initial ? "OwnInitial" : "ActualPresaveRawCopy") + ":" + decoder;
        lock (evidenceLock)
        {
            if (observedProbeKeys.Count >= 8 || !observedProbeKeys.Add(key)) return false;
            Record("OBSERVED_EXPECTED_WRONG_FORMAT_PROBE; key="+key+"; type=System.IO.FileFormatException; HResult=-2146233033; legacyCatchRetained=true\n"+trace);
        }
        return true;
    }

    private const string DocConnection = "Data Source=localhost;Initial Catalog=Документы;Integrated Security=True;Connect Timeout=15;Application Name=DocView.A66.ArchiveFixture";
    private const string UserConnection = "Data Source=localhost;Initial Catalog=Инвентаризация;Integrated Security=True;Connect Timeout=15;Application Name=DocView.A66.ArchiveFixture";
    private sealed class Stand
    { internal string Server,Network,Scanner,Fax; internal long DocumentCount,ImageCount; }
    private static Stand ReadStand()
    {
        using(var connection=new SqlConnection(DocConnection))
        using(var command=connection.CreateCommand())
        {
            command.CommandTimeout=15;
            command.CommandText=@"SELECT CONVERT(nvarchar(128),@@SERVERNAME),DB_NAME(),CONVERT(nvarchar(128),SERVERPROPERTY('Edition')),
 CONVERT(varchar(64),HASHBYTES('SHA2_256',SUSER_SID()),2),
 (SELECT COUNT(*) FROM Инвентаризация.dbo.Сотрудники WHERE SID=SUSER_SID()),
 (SELECT MIN(КодСотрудника) FROM Инвентаризация.dbo.Сотрудники WHERE SID=SUSER_SID()),
 (SELECT MAX(КодСотрудника) FROM Инвентаризация.dbo.Сотрудники WHERE SID=SUSER_SID()),
 (SELECT MIN(CASE WHEN Примечания LIKE N'%DOCVIEW-TEST-v1%' THEN 1 ELSE 0 END) FROM Инвентаризация.dbo.Сотрудники WHERE SID=SUSER_SID()),
 (SELECT MIN(КодЛицаЗаказчика) FROM Инвентаризация.dbo.Сотрудники WHERE SID=SUSER_SID()),
 (SELECT MAX(КодЛицаЗаказчика) FROM Инвентаризация.dbo.Сотрудники WHERE SID=SUSER_SID()),
 (SELECT COUNT(*) FROM dbo.Настройки WHERE SID=SUSER_SID()),
 (SELECT MIN(КодЛица) FROM dbo.Настройки WHERE SID=SUSER_SID()),
 (SELECT MAX(КодЛица) FROM dbo.Настройки WHERE SID=SUSER_SID()),
 (SELECT COUNT(*) FROM dbo.ПоследняяАктивностьСотрудника WHERE КодСотрудника=4),
 CASE WHEN EXISTS(SELECT 1 FROM Справочники.dbo.vwЛицаХолдингаСотрудника WHERE КодЛица=1) THEN 1 ELSE 0 END,
 (SELECT COUNT(*) FROM dbo.АрхивыИзображений WHERE КодАрхиваИзображений=1),
 (SELECT Сервер FROM dbo.АрхивыИзображений WHERE КодАрхиваИзображений=1),
 (SELECT ЛокальныйПуть FROM dbo.АрхивыИзображений WHERE КодАрхиваИзображений=1),
 (SELECT СетевойПуть FROM dbo.АрхивыИзображений WHERE КодАрхиваИзображений=1),
 (SELECT СетевойПутьScan FROM dbo.АрхивыИзображений WHERE КодАрхиваИзображений=1),
 (SELECT СетевойПутьFax FROM dbo.АрхивыИзображений WHERE КодАрхиваИзображений=1),
 (SELECT COUNT_BIG(*) FROM dbo.Документы),(SELECT COUNT_BIG(*) FROM dbo.ИзображенияДокументов);";
            connection.Open();
            using(var row=command.ExecuteReader(CommandBehavior.SingleRow))
            {
                if(!row.Read()) throw new InvalidDataException("Stand guard row missing");
                int[] positions={4,5,6,7,8,9,10,11,12,13,14,15};
                int[] expected={1,4,4,1,1,1,1,1,1,1,1,1};
                if(row.GetString(0)!="OTR-AGENT-W-DEV" || row.GetString(1)!="Документы" || row.GetString(2)!="Developer Edition (64-bit)"
                    || row.GetString(3)!="315B3886AECD86C147F01DC71FCC29B8B4D85FCB62C0AA8F72B486189FBF3618")
                    throw new InvalidOperationException("Dedicated stand/principal mismatch");
                for(int k=0;k<positions.Length;k++) if(row.IsDBNull(positions[k]) || Convert.ToInt32(row.GetValue(positions[k]))!=expected[k])
                    throw new InvalidOperationException("Actor/settings/activity/holding/archive guard mismatch at"+positions[k]);
                const string root=@"C:\docView_migration\TestArchive\v1";
                if(row.GetString(16)!="OTR-AGENT-W-DEV" || row.GetString(17)!=root || row.GetString(18)!=root
                    || row.GetString(19)!=@"C:\docView_migration\TestScan" || row.GetString(20)!="")
                    throw new InvalidOperationException("Actual archive1 paths mismatch");
                var result=new Stand { Server=row.GetString(16),Network=row.GetString(18),Scanner=row.GetString(19),Fax=row.GetString(20),DocumentCount=row.GetInt64(21),ImageCount=row.GetInt64(22) };
                Record("SELECT_GUARDS; principalHash=315B...3618; actor=4; marker=true; ownSettingsPerson=1; activityRows=1; archive=1; documents="+result.DocumentCount+"; images="+result.ImageCount);
                return result;
            }
        }
    }
    private static object Field(object owner,string name)
    {
        for(Type t=owner.GetType();t!=null;t=t.BaseType)
        {var f=t.GetField(name,BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.DeclaredOnly);if(f!=null)return f.GetValue(owner);}
        throw new MissingFieldException(name);
    }
    private static void RequireInitial(Form form,Type environment)
    {
        if(!(bool)Field(form,"baseEdit") || (int)Field(form,"docID")!=0 || (int)Field(form,"imageID")!=0
            || (int)Field(form,"oldImageID")!=0 || (int)Field(form,"faxID")!=0 || (bool)Field(form,"faxMode") || (bool)Field(form,"scanMode"))
            throw new InvalidOperationException("Actual newdocument initial branch mismatch");
        var printers=environment.GetField("printers",BindingFlags.Static|BindingFlags.NonPublic).GetValue(null);
        if(printers==null || (bool)printers.GetType().GetProperty("LoadStarted").GetValue(printers,null)) throw new InvalidOperationException("Printer enumeration forbidden");
        Record("REAL_INITIAL_BRANCH; baseEdit=true; allDocImageFaxIDs=0; noPrinterEnumeration=true");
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
