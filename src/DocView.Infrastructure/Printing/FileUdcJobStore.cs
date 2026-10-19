using System.Security.Cryptography;
using System.Text.Json;
using DocView.Application;
using DocView.Domain;

namespace DocView.Infrastructure;

/// <summary>Исходная цель UDC и фактическое подтверждение задания при обратных вызовах и перезапуске; не байты артефакта и полномочия SQL.</summary>
public sealed record UdcJobCapture(UdcPrintCapture Target, int ActorId, string Printer, string Fingerprint,
    bool DispatchStarted = false, int? JobId = null, bool ReturnStarted = false)
{
    /// <summary>Фактическое наблюдаемое задание, доступное только после устойчивой связи отправки и квитанции.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public UdcPendingJob Pending => JobId is { } job && DispatchStarted ? Target.ObserveJob(ActorId, Printer, job) :
        throw new DocumentSaveOperationException(DocumentSaveIssue.ReconciliationRequired);
    /// <inheritdoc />
    public override string ToString() => nameof(UdcJobCapture);
}

/// <summary>Ограниченный журнал DPAPI текущего пользователя для исходной реальной отправки UDC и необратимых барьеров Return.</summary>
/// <remarks>Per-intent exclusive filesystem handles prevent duplicate transitions, not other agents' admission.
/// Atomic replacement follows durable flush. Existing captures are never evicted to permit replay. Private local
/// filesystem tasks are observed to kernel completion. Composition supplies a pre-created local directory.</remarks>
public sealed class FileUdcJobStore
{
    private readonly string root;
    private static readonly JsonSerializerOptions Json = new()
    {
        MaxDepth = 12,
        AllowDuplicateProperties = false,
        RespectRequiredConstructorParameters = true,
        UnmappedMemberHandling = System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow
    };

    /// <summary>Использует существующий закрытый каталог без UNC и перенаправленных предков.</summary>
    public FileUdcJobStore(string directory)
    {
        if (!Path.IsPathFullyQualified(directory)) throw new ArgumentException("Private UDC directory required.");
        root = Path.GetFullPath(directory);
        if (root.StartsWith(@"\\", StringComparison.Ordinal) || !Directory.Exists(root)) throw new ArgumentException("Private UDC directory required.");
        CheckRoot();
    }

    /// <summary>Сохраняет точные фактически отправляемые данные до обращения к драйверу; повторный идентификатор отклоняется.</summary>
    public Task<UdcJobCapture> PrepareAsync(PrintRequest request, UdcPrintCapture target, CancellationToken token) => RunAsync(() =>
    {
        if (!request.IsValid() || !target.Matches(request)) throw new DeliveryRefusalException(DeliveryIssue.Invalid);
        var capture = new UdcJobCapture(target, request.ActorId, request.Printer,
            Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(request))));
        using var exclusive = Lock(target.IntentId);
        if (Read(target.IntentId) is not null) throw new DeliveryRefusalException(DeliveryIssue.Unconfirmed);
        if (Directory.EnumerateFiles(root, "*.udc").Take(4097).Count() >= 4096) throw new DeliveryRefusalException(DeliveryIssue.Capacity);
        Write(capture, false); return capture;
    }, token);

    /// <summary>Односторонний барьер отправки; ошибка запрещает вход в принтер.</summary>
    public Task MarkDispatchedAsync(UdcJobCapture expected, CancellationToken token) => RunAsync(() =>
    {
        using var exclusive = Lock(expected.Target.IntentId);
        if (Read(expected.Target.IntentId) != expected || expected.DispatchStarted) throw new DeliveryRefusalException(DeliveryIssue.Unconfirmed);
        Write(expected with { DispatchStarted = true }, true); return true;
    }, token);

    /// <summary>Сохраняет только реальное наблюдаемое задание; другое задание не заменяет удерживаемую квитанцию.</summary>
    public Task ObserveJobAsync(Guid intent, int actor, int job, CancellationToken token) => RunAsync(() =>
    {
        using var exclusive = Lock(intent); var entry = Read(intent);
        if (job <= 0 || entry is null || entry.ActorId != actor || !entry.DispatchStarted || entry.JobId is { } original && original != job)
            throw new DeliveryRefusalException(DeliveryIssue.Unconfirmed);
        if (entry.JobId is null) Write(entry with { JobId = job }, true); return true;
    }, token);

    /// <summary>Поиск точного намерения только чтением; одни метаданные не разрешают Return.</summary>
    public Task<UdcJobCapture?> ReadAsync(Guid intent, CancellationToken token) => RunAsync(() =>
    { using var exclusive = Lock(intent); return Read(intent); }, token);

    /// <summary>Владеет точным намерением до завершения задачи обратного вызова, сохранения и восстановления и всех её удержаний.</summary>
    public Task<UdcReturnLease> AcquireReturnAsync(Guid intent, int actor, CancellationToken token) => RunAsync(() =>
    {
        var exclusive = Lock(intent);
        try
        {
            var entry = Read(intent);
            if (entry is null || entry.ActorId != actor || !entry.DispatchStarted || entry.JobId is null)
                throw new DocumentSaveOperationException(DocumentSaveIssue.InvalidReceipt);
            return new UdcReturnLease(this, entry, exclusive);
        }
        catch { exclusive.Dispose(); throw; }
    }, token);

    private static Task<T> RunAsync<T>(Func<T> work, CancellationToken token) => Task.Run(() =>
    { token.ThrowIfCancellationRequested(); return work(); }, token);
    private FileStream Lock(Guid intent)
    {
        CheckRoot(); string path = PathFor(intent, ".lock"); CheckFile(path);
        return new(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
    }
    private string PathFor(Guid intent, string extension) => intent != Guid.Empty ? Path.Combine(root, intent.ToString("N") + extension) :
        throw new DocumentSaveOperationException(DocumentSaveIssue.InvalidReceipt);
    private UdcJobCapture? Read(Guid intent)
    {
        string path = PathFor(intent, ".udc"); CheckFile(path); if (!File.Exists(path)) return null;
        using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (file.Length is <= 0 or > 20 * 1024) throw new InvalidDataException("UDC metadata unavailable.");
        byte[] cipher = new byte[(int)file.Length], plain = [];
        try
        {
            file.ReadExactly(cipher); plain = ProtectedAcquisitionCapture.Transform(cipher, false);
            if (plain.Length > 16 * 1024) throw new InvalidDataException("UDC metadata unavailable.");
            var entry = JsonSerializer.Deserialize<UdcJobCapture>(plain, Json) ?? throw new InvalidDataException("UDC metadata unavailable.");
            Validate(entry); if (entry.Target.IntentId != intent) throw new InvalidDataException("UDC metadata unavailable."); return entry;
        }
        finally { CryptographicOperations.ZeroMemory(cipher); CryptographicOperations.ZeroMemory(plain); }
    }
    private void Write(UdcJobCapture entry, bool replace)
    {
        Validate(entry); CheckRoot(); string destination = PathFor(entry.Target.IntentId, ".udc"); CheckFile(destination);
        byte[] plain = JsonSerializer.SerializeToUtf8Bytes(entry, Json), cipher = [];
        string temporary = Path.Combine(root, Guid.NewGuid().ToString("N") + ".pending");
        try
        {
            if (plain.Length > 16 * 1024) throw new DeliveryRefusalException(DeliveryIssue.Capacity);
            cipher = ProtectedAcquisitionCapture.Transform(plain, true);
            using (var file = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            { file.Write(cipher); file.Flush(true); }
            File.Move(temporary, destination, replace);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(plain); CryptographicOperations.ZeroMemory(cipher);
            if (File.Exists(temporary)) File.Delete(temporary);
        }
    }
    private static void Validate(UdcJobCapture entry)
    {
        if (entry.Target is not { } target || target.IntentId == Guid.Empty || target.DocumentId <= 0 || target.ImageId < 0 || target.PrintedFormId < 0 ||
            target.ImageId == 0 && (target.PrintedFormId <= 0 || target.FormRenditionRegistration is null || target.FormRenditionRegistration == Guid.Empty) ||
            target.ImageId > 0 && target.FormRenditionRegistration is not null ||
            target.CapturedUtc.Kind != DateTimeKind.Utc || !Path.IsPathFullyQualified(target.CallbackExecutable) || target.CallbackExecutable.StartsWith(@"\\", StringComparison.Ordinal) ||
            entry.ActorId <= 0 || entry.Printer is not { Length: > 0 and <= 512 } || string.IsNullOrWhiteSpace(entry.Printer) ||
            entry.Fingerprint is not { Length: 64 } || !entry.Fingerprint.All(Uri.IsHexDigit) || entry.JobId is <= 0 ||
            entry.JobId is not null && !entry.DispatchStarted || entry.ReturnStarted && entry.JobId is null)
            throw new InvalidDataException("UDC metadata unavailable.");
    }
    private void CheckRoot()
    {
        for (DirectoryInfo? directory = new(root); directory is not null; directory = directory.Parent)
            if ((directory.Attributes & FileAttributes.ReparsePoint) != 0) throw new IOException("UDC metadata directory unavailable.");
    }
    private static void CheckFile(string path)
    { if (File.Exists(path) && (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0) throw new IOException("UDC metadata file unavailable."); }

    /// <summary>Владелец обратного вызова отдельного намерения; освобождение снимает только блокировку, сохраняя исходные данные и TIFF.</summary>
    public sealed class UdcReturnLease : IAsyncDisposable
    {
        private readonly FileUdcJobStore owner;
        private readonly FileStream exclusive;
        private bool released;
        /// <summary>Точные защищённые данные; ранее начатый Return разрешает только восстановление сохранения.</summary>
        public UdcJobCapture Capture { get; private set; }
        internal UdcReturnLease(FileUdcJobStore owner, UdcJobCapture capture, FileStream exclusive)
        { this.owner = owner; Capture = capture; this.exclusive = exclusive; }
        /// <summary>Сохраняет необратимый допуск Return непосредственно перед исходной отправкой координатору сохранения.</summary>
        public Task MarkReturnStartedAsync(CancellationToken token) => RunAsync(() =>
        {
            ObjectDisposedException.ThrowIf(released, this);
            if (Capture.ReturnStarted) throw new DocumentSaveOperationException(DocumentSaveIssue.Conflict);
            var next = Capture with { ReturnStarted = true }; owner.Write(next, true); Capture = next; return true;
        }, token);
        /// <inheritdoc />
        public async ValueTask DisposeAsync() { if (released) return; await exclusive.DisposeAsync().ConfigureAwait(false); released = true; }
    }
}
