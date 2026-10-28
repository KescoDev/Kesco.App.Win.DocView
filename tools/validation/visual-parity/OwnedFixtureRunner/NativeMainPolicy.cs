using System.Diagnostics;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

// Independent developer guard. Root attestations are not SQL/rights proof. No product dependencies/IPC activation.
internal static class NativeMainPolicy
{
    private static readonly JsonSerializerOptions Json = new() { PropertyNameCaseInsensitive = true };
    internal static readonly string[] ProfileFiles = ["display-profiles.json", "ExternalDisplay/external-columns-1.json", "ExternalDisplay/external-columns-2.json", "ExternalDisplay/external-columns-4.json", "ExternalDisplay/external-columns-5.json"];
    internal sealed record Pin(string Path, string Sha256);
    internal sealed record Bundle(int SchemaVersion, string Purpose, string BundleRoot, string Backend, Pin[] Files);
    internal sealed record ProfileFile(string RelativePath, bool Exists, string? Sha256, string? BackupFile, long Length, long LastWriteUtcTicks);
    internal sealed record Backup(int SchemaVersion, string Purpose, string UserSid, int SessionId, string ProfileRoot, DateTime ObservedUtc, bool CaptureComplete, ProfileFile[] Files);
    internal sealed record Preflight(int SchemaVersion, string Purpose, DateTime ObservedUtc, string UserSid, int SessionId, string MachineName,
        bool LocalDeveloperConfirmed, int ActorId, bool UniqueActorConfirmed, string ActorMarker, int ArchiveId, string ArchiveName,
        bool PathsRootOwnedConfirmed, bool FaxPausedConfirmed, bool ExclusiveSessionConfirmed, bool EwsConfigured,
        string ProfileBackupFile, string ProfileBackupSha256, string SettingsSha256, string? SourceFixtureFile, string? SourceFixtureSha256);
    internal sealed record Validation(string PreflightFile, string PreflightSha256, string BundleManifestFile, string BundleManifestSha256,
        string BundleRoot, string ProfileBackupFile, string ProfileBackupSha256, string UserSid, int SessionId, bool EwsConfigured,
        string IpcRoute, string ProofKind = "Root attestation plus local file/process/pipe checks; not independent SQL/rights proof",
        string ElectionRace = "Pre-create and pre-resume absence checks cannot reserve the product route; require an exclusive quiet session and actual own-PID Main UI binding. Never follow another owner.");
    internal sealed record BindingStatus(bool Valid, string Issue);
    internal static BindingStatus CheckBinding(string path, int pid, DateTime start, Validation validation)
    {
        path = QaPath(path);
        if (!File.Exists(path)) return new(false, "PrimaryOwnPidMainUiBindingMissing");
        var document = Read<JsonElement>(path);
        bool valid = document.GetProperty("Purpose").GetString() == "A66_NATIVE_MAIN_PRIMARY_UI" && document.GetProperty("Pid").GetInt32() == pid
            && document.GetProperty("ProcessStartedUtc").GetDateTime().ToUniversalTime() == start.ToUniversalTime()
            && document.GetProperty("MainWindowHandle").GetInt64() != 0 && document.GetProperty("MainAutomationId").GetString() == "DocView.MainWindow"
            && document.GetProperty("BundleManifestSha256").GetString() == validation.BundleManifestSha256;
        return new(valid, valid ? "ToolObservedOwnPidMainRequiresReview" : "PrimaryOwnPidMainUiBindingMismatch");
    }
    internal static void Recheck(Validation validation, int? excludeExactNewPid = null)
    {
        RequireHash(validation.PreflightFile, validation.PreflightSha256);
        DateTime observed = Read<Preflight>(validation.PreflightFile).ObservedUtc;
        if (observed > DateTime.UtcNow.AddSeconds(5) || DateTime.UtcNow - observed > TimeSpan.FromMinutes(2)) throw new InvalidOperationException("Native root preflight expired before creation/resume.");
        RequireNoNativeOwner(excludeExactNewPid);
    }

    internal static string Hash(string file)
    {
        using var input = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read);
        return Convert.ToHexString(SHA256.HashData(input));
    }
    internal static string QaPath(string path)
    {
        if (!Path.IsPathFullyQualified(path)) throw new ArgumentException("Absolute root-owned QA path required.");
        string full = Path.GetFullPath(path);
        if (!Regex.IsMatch(full, @"^C:\\Dev\\StandRecovery-[^\\]+\\", RegexOptions.IgnoreCase)) throw new ArgumentException("Only StandRecovery QA paths accepted.");
        NoReparse(full); return full;
    }
    internal static void NoReparse(string path)
    {
        for (string? p = path; !string.IsNullOrEmpty(p); p = Path.GetDirectoryName(p))
            if ((File.Exists(p) || Directory.Exists(p)) && (File.GetAttributes(p) & FileAttributes.ReparsePoint) != 0) throw new ArgumentException("Reparse path rejected.");
    }
    internal static T Read<T>(string file) => JsonSerializer.Deserialize<T>(File.ReadAllText(file), Json) ?? throw new InvalidDataException(file);
    internal static string ValidateExecutable(string value)
    {
        if (!Path.IsPathFullyQualified(value)) throw new ArgumentException("Absolute DocView.exe required.");
        string path = Path.GetFullPath(value); NoReparse(path);
        if (Path.GetFileName(path) != "DocView.exe") throw new ArgumentException("NativeMain accepts only exact DocView.exe.");
        if (Regex.IsMatch(path, @"^C:\\Dev\\StandRecovery-[^\\]+\\", RegexOptions.IgnoreCase))
        {
            if (new DirectoryInfo(Path.GetDirectoryName(path)!).Name != "native-main-bundle") throw new ArgumentException("Frozen QA bundle directory must be named native-main-bundle.");
            return QaPath(path);
        }
        for (var d = new DirectoryInfo(AppContext.BaseDirectory); d is not null; d = d.Parent)
            if (d.Name is "OwnedFixtureRunner" or "NativeEntryDriver")
            {
                string repo = d.Parent!.Parent!.Parent!.Parent!.FullName;
                string output = Path.Combine(repo, "src", "DocView.Presentation.Wpf", "bin", "tiff", "Native", "Release", "net10.0-windows");
                if (path.Equals(Path.Combine(output, "DocView.exe"), StringComparison.OrdinalIgnoreCase) || path.Equals(Path.Combine(output, "win-x64", "DocView.exe"), StringComparison.OrdinalIgnoreCase)) return path;
                break;
            }
        throw new ArgumentException("NativeMain requires the exact repository Native Release output or a frozen root-owned native-main-bundle.");
    }
    internal static Bundle ValidateBundle(string executable, string? manifestFile, string? manifestSha)
    {
        string file = QaPath(manifestFile ?? ""); RequireHash(file, manifestSha);
        var bundle = Read<Bundle>(file);
        string root = Path.GetDirectoryName(ValidateExecutable(executable))!;
        if (bundle.SchemaVersion != 1 || bundle.Purpose != "A66_NATIVE_MAIN_BUNDLE" || bundle.Backend != "Native" || !Path.GetFullPath(bundle.BundleRoot).Equals(root, StringComparison.OrdinalIgnoreCase)
            || bundle.Files is null || bundle.Files.Length is < 5 or > 10000) throw new InvalidDataException("Pinned complete Native bundle required.");
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var pin in bundle.Files)
        {
            if (Path.IsPathFullyQualified(pin.Path) || pin.Path.Split('/', '\\').Any(part => part is ".." or "." or "")) throw new InvalidDataException("Relative contained bundle pin required.");
            string name = pin.Path.Replace('\\', '/'); if (!names.Add(name)) throw new InvalidDataException("Duplicate bundle pin.");
            string target = Path.GetFullPath(Path.Combine(root, pin.Path));
            if (!target.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("Bundle pin escape.");
            NoReparse(target); RequireHash(target, pin.Sha256);
        }
        foreach (string required in new[] { "DocView.exe", "DocView.Presentation.Wpf.dll", "appsettings.json", "ImagingWorker/DocView.Imaging.Worker.exe" })
            if (!names.Contains(required)) throw new InvalidDataException("Required native component pin absent: " + required);
        var actual = EnumerateContainedFiles(root).Select(path => Path.GetRelativePath(root, path).Replace('\\', '/')).ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (!actual.SetEquals(names)) throw new InvalidDataException("Bundle inventory differs from complete root manifest.");
        return bundle;
    }
    private static IEnumerable<string> EnumerateContainedFiles(string root)
    {
        var pending = new Stack<string>(); pending.Push(root);
        while (pending.TryPop(out string? folder))
        {
            NoReparse(folder);
            foreach (string file in Directory.EnumerateFiles(folder)) { NoReparse(file); yield return file; }
            foreach (string child in Directory.EnumerateDirectories(folder)) { NoReparse(child); pending.Push(child); }
        }
    }
    internal static Validation Validate(string executable, string[] arguments, string? preflightFile, string? preflightSha, string? manifestFile, string? manifestSha)
    {
        string file = QaPath(preflightFile ?? ""); RequireHash(file, preflightSha);
        var p = Read<Preflight>(file);
        using var identity = WindowsIdentity.GetCurrent(); using var self = Process.GetCurrentProcess();
        string sid = identity.User?.Value ?? throw new InvalidOperationException("Current SID unavailable.");
        if (p.SchemaVersion != 1 || p.Purpose != "A66_NATIVE_MAIN_PREFLIGHT" || p.ObservedUtc > DateTime.UtcNow.AddSeconds(5) || DateTime.UtcNow - p.ObservedUtc > TimeSpan.FromMinutes(2)
            || p.UserSid != sid || p.SessionId != self.SessionId || p.MachineName != Environment.MachineName || p.MachineName != "OTR-AGENT-W-DEV"
            || !p.LocalDeveloperConfirmed || p.ActorId != 4 || !p.UniqueActorConfirmed || p.ActorMarker != "DOCVIEW-TEST-v1" || p.ArchiveId != 1 || p.ArchiveName != "DOCVIEW-TEST-v1"
            || !p.PathsRootOwnedConfirmed || !p.FaxPausedConfirmed || !p.ExclusiveSessionConfirmed) throw new InvalidOperationException("Fresh exact root native stand attestation required; it is not independent SQL proof.");
        ValidateBundle(executable, manifestFile, manifestSha);
        RequireHash(Path.Combine(Path.GetDirectoryName(executable)!, "appsettings.json"), p.SettingsSha256);
        string backupFile = QaPath(p.ProfileBackupFile); RequireHash(backupFile, p.ProfileBackupSha256);
        var backup = Read<Backup>(backupFile);
        string profile = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DocView");
        if (backup.SchemaVersion != 1 || backup.Purpose != "A66_NATIVE_PROFILE_BACKUP" || !backup.CaptureComplete || backup.UserSid != sid || backup.SessionId != self.SessionId
            || !Path.GetFullPath(backup.ProfileRoot).Equals(profile, StringComparison.OrdinalIgnoreCase) || backup.Files.Length != ProfileFiles.Length) throw new InvalidDataException("Exact current-user known-profile backup required.");
        foreach (string name in ProfileFiles)
        {
            var row = backup.Files.Single(x => x.RelativePath == name);
            string target = Path.Combine(profile, name); NoReparse(target);
            if (File.Exists(target) != row.Exists) throw new InvalidOperationException("Profile changed since backup.");
            if (row.Exists) { RequireHash(target, row.Sha256); RequireHash(QaPath(row.BackupFile!), row.Sha256); }
        }
        // Known CLI only: no native worker, demo, console, notification, /exit or generic launch command.
        if (arguments.Length is not (6 or 7) || arguments[0] != "--full-page-cache" || arguments[1] != "false" || arguments[2] != "--log-directory"
            || arguments[4] != "--log-level" || arguments[5] != "Information") throw new ArgumentException("Only explicit cacheOFF, QA log directory, Information and optional pinned own TIFF launch are allowed.");
        QaPath(arguments[3]);
        if (arguments.Length == 7)
        {
            string source = QaPath(arguments[6]);
            if (!source.Equals(QaPath(p.SourceFixtureFile ?? ""), StringComparison.OrdinalIgnoreCase) || Path.GetFileName(source) != "a66-native-source.tif") throw new ArgumentException("Only root-pinned a66-native-source.tif is permitted; never a durable UDC callback name.");
            RequireHash(source, p.SourceFixtureSha256);
        }
        if (p.EwsConfigured && (Environment.GetEnvironmentVariable("DOCVIEW_EWS_ENABLED") != "1" || new[] { "DOCVIEW_EWS_ENDPOINT", "DOCVIEW_EWS_MAILBOX", "DOCVIEW_EWS_SENT_FOLDER_ID", "DOCVIEW_EWS_FOLDER_IDS", "DOCVIEW_EWS_SENDERS" }.Any(key => string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(key)))))
            throw new InvalidOperationException("Root cannot attest EWS configured when required inherited settings are absent; no configuration invented.");
        RequireNoNativeOwner();
        return new(file, preflightSha!, QaPath(manifestFile!), manifestSha!, Path.GetDirectoryName(executable)!, backupFile, p.ProfileBackupSha256, sid, self.SessionId, p.EwsConfigured, Route(sid, self.SessionId));
    }
    internal static string Route(string sid, int session) => "DocView.Launch.v2." + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"Kesco.DocView|{sid}|{session.ToString(System.Globalization.CultureInfo.InvariantCulture)}|production")));
    internal static void RequireNoNativeOwner(int? excludeExactNewPid = null)
    {
        foreach (var p in Process.GetProcesses())
        {
            using (p)
            {
                string name;
                try { name = p.ProcessName; } catch (InvalidOperationException) when (p.HasExited) { continue; }
                if (p.Id != excludeExactNewPid && name.StartsWith("DocView", StringComparison.OrdinalIgnoreCase)) throw new InvalidOperationException("Existing DocView process/profile owner present; no launch, connect, activation or cleanup: PID " + p.Id);
            }
        }
        using var identity = WindowsIdentity.GetCurrent(); using var self = Process.GetCurrentProcess();
        string route = Route(identity.User!.Value, self.SessionId);
        // Read-only named-pipe directory enumeration. Never connect/send to discover an owner.
        if (Directory.EnumerateFiles(@"\\.\pipe\").Any(path => Path.GetFileName(path).Equals(route, StringComparison.OrdinalIgnoreCase)))
            throw new InvalidOperationException("Exact native SingleInstance route already present; no connection or forwarding attempted.");
    }
    internal static void RequireHash(string file, string? expected)
    {
        if (!Regex.IsMatch(expected ?? "", "^[A-Fa-f0-9]{64}$") || !Hash(file).Equals(expected, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("Exact required file SHA256 mismatch: " + Path.GetFileName(file));
    }
}
