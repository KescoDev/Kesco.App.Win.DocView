using System.ComponentModel;
using System.Diagnostics;
using System.IO.MemoryMappedFiles;
using System.Buffers.Binary;
using System.Runtime.InteropServices;
using System.Text.Json;
using DocView.Application;
using DocView.Imaging.Contracts;
using Microsoft.Win32.SafeHandles;

namespace DocView.Infrastructure;

/// <summary>Validated application-wide admission limits for compressed source bytes, independent of pixel caches.</summary>
public sealed record SourceSnapshotOptions(long TotalBytes = 512L * 1024 * 1024, long MaximumFileBytes = 256L * 1024 * 1024)
{
    /// <summary>Reads explicit MiB overrides; invalid configuration is refused instead of disabling admission limits.</summary>
    public static SourceSnapshotOptions FromEnvironment()
    {
        static long Read(string name, long fallback)
        {
            string? value = Environment.GetEnvironmentVariable(name);
            if (string.IsNullOrWhiteSpace(value)) return fallback;
            if (!long.TryParse(value, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out long mib) || mib is < 1 or > 8192)
                throw new ArgumentException($"Invalid source snapshot memory setting: {name}.");
            return mib * 1024 * 1024;
        }
        var options = new SourceSnapshotOptions(Read("DOCVIEW_SOURCE_SNAPSHOT_TOTAL_MIB", 512L * 1024 * 1024),
            Read("DOCVIEW_SOURCE_SNAPSHOT_FILE_MIB", 256L * 1024 * 1024));
        options.Validate(); return options;
    }
    public void Validate()
    {
        if (TotalBytes is < 1 or > 8L * 1024 * 1024 * 1024 || MaximumFileBytes < 1 || MaximumFileBytes > TotalBytes ||
            MaximumFileBytes > int.MaxValue) throw new ArgumentOutOfRangeException(nameof(TotalBytes));
    }
}

/// <summary>Reserves source memory before allocation, including concurrent admissions and retiring generations.</summary>
public sealed class SourceSnapshotBudget
{
    internal static SourceSnapshotBudget Shared { get; } = new(SourceSnapshotOptions.FromEnvironment());
    private readonly object sync = new();
    public SourceSnapshotOptions Options { get; }
    private long bytes, peak;
    private long opens, readBytes, admitted;
    private readonly System.Collections.Concurrent.ConcurrentDictionary<int, byte> readers = new();
    /// <summary>Owned admission hosts for bounded diagnostic memory sampling; no source identifiers are exposed.</summary>
    public IReadOnlyList<int> ActiveReaderProcessIds => readers.Keys.ToArray();
    internal void ReaderStarted(int pid) => readers[pid] = 0;
    internal void ReaderExited(int pid) => readers.TryRemove(pid, out _);
    public long SourceOpenCount => Interlocked.Read(ref opens);
    public long SourceReadBytes => Interlocked.Read(ref readBytes);
    public long AdmittedSnapshots => Interlocked.Read(ref admitted);
    internal void Opened() => Interlocked.Increment(ref opens);
    internal void Read(long count) => Interlocked.Add(ref readBytes, count);
    internal void Admitted() => Interlocked.Increment(ref admitted);
    public long ReservedBytes { get { lock (sync) return bytes; } }
    public long PeakBytes { get { lock (sync) return peak; } }
    public SourceSnapshotBudget(SourceSnapshotOptions options) { options.Validate(); Options = options; }
    internal IDisposable Reserve(long length)
    {
        lock (sync)
        {
            if (length <= 0) throw new InvalidDataException("Empty source file.");
            if (length > Options.MaximumFileBytes || length > Options.TotalBytes - bytes)
                throw new PreviewException($"Недостаточно памяти для исходника: {length:N0} байт; предел файла {Options.MaximumFileBytes:N0}, свободно {Options.TotalBytes - bytes:N0}. Закройте другие изображения или измените настройку памяти исходников.");
            bytes += length; peak = Math.Max(peak, bytes);
            return new Reservation(this, length);
        }
    }
    private sealed class Reservation(SourceSnapshotBudget owner, long bytes) : IDisposable
    {
        private int released;
        public void Dispose() { if (Interlocked.Exchange(ref released, 1) == 0) lock (owner.sync) owner.bytes -= bytes; }
    }
}

/// <summary>Owns one fully admitted immutable compressed source and its application-wide memory reservation.</summary>
internal sealed class SourceSnapshot : IDisposable
{
    private static readonly SemaphoreSlim admissions = new(2, 2);
    private sealed class AdmissionSlot : IDisposable
    { private int released; public void Dispose() { if (Interlocked.Exchange(ref released, 1) == 0) admissions.Release(); } }
    private readonly object sync = new();
    private readonly MemoryMappedFile memory;
    private readonly IDisposable reservation;
    private int references = 1;
    private bool retired;
    internal Guid Generation { get; }
    internal string Path { get; }
    internal PageFileStamp Stamp { get; }
    internal long Bytes => Stamp.Bytes;
    private SourceSnapshot(Guid generation, string path, PageFileStamp stamp, MemoryMappedFile memory, IDisposable reservation)
    { Generation = generation; Path = path; Stamp = stamp; this.memory = memory; this.reservation = reservation; }

    /// <summary>Keeps the source reservation alive until the worker has released its request-local view.</summary>
    internal IDisposable Borrow(CancellationToken token = default)
    {
        lock (sync) { token.ThrowIfCancellationRequested(); ObjectDisposedException.ThrowIf(retired, this); references++; return new Lease(this); }
    }
    internal SourceSnapshotReference DuplicateInto(Process worker)
        => DuplicateInto(worker, 4);
    private SourceSnapshotReference DuplicateInto(Process worker, uint access)
    {
        if (!DuplicateHandle(GetCurrentProcess(), memory.SafeMemoryMappedFileHandle, worker.SafeHandle,
            out IntPtr handle, access, false, 0)) throw new Win32Exception(Marshal.GetLastWin32Error());
        return new(Generation, handle.ToInt64(), Bytes, Stamp);
    }
    /// <summary>Isolates even archive handle opening in a killable host; parent owns only the admitted anonymous section.</summary>
    internal static async Task<SourceSnapshot> LoadFromWorkerAsync(Guid generation, string[] paths, SourceSnapshotBudget budget,
        string executable, CancellationToken token, long? expectedBytes = null, TimeSpan? admissionTimeout = null)
    {
        token.ThrowIfCancellationRequested();
        using var deadline = new CancellationTokenSource(admissionTimeout ?? TimeSpan.FromSeconds(60));
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(token, deadline.Token);
        try { await admissions.WaitAsync(linked.Token).ConfigureAwait(false); }
        catch (OperationCanceledException) when (!token.IsCancellationRequested)
        { throw new PreviewException("Очередь загрузки исходников занята. Закройте другое изображение и обновите документ."); }
        var slot = new AdmissionSlot();
        var start = new ProcessStartInfo(executable) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardOutput = true };
        start.ArgumentList.Add("--source-snapshot-v1-stdio");
        Process process;
        try { process = Process.Start(start) ?? throw new IOException("Source admission host did not start."); }
        catch { slot.Dispose(); throw; }
        budget.ReaderStarted(process.Id);
        DecoderJob? job = null; SourceSnapshot? snapshot = null; bool published = false;
        try
        {
            job = new(process);
            var input = process.StandardInput.BaseStream; var output = process.StandardOutput.BaseStream;
            string format = NativeSourceFormat.FromPath(paths[0]) ?? throw new InvalidDataException();
            await WriteAsync(input, new SourceSnapshotLoadRequest(paths, format), linked.Token).ConfigureAwait(false);
            var ready = await ReadAsync<SourceSnapshotLoadReply>(output, linked.Token).ConfigureAwait(false);
            if (ready.Error is not null) throw AdmissionFailure(ready.Error);
            if (ready.CopyIndex < 0 || ready.CopyIndex >= paths.Length || ready.Stamp is not { IsValid: true } stamp || ready.ReadBytes != 0)
                throw new InvalidDataException("Invalid source admission response.");
            budget.Opened();
            if (expectedBytes is > 0 && stamp.Bytes != expectedBytes)
                throw new PreviewException("Размер архивной копии не соответствует выбранной версии изображения. Дождитесь репликации и явно обновите документ.");
            var reservation = budget.Reserve(stamp.Bytes);
            MemoryMappedFile memory;
            try { memory = MemoryMappedFile.CreateNew(null, stamp.Bytes, MemoryMappedFileAccess.ReadWrite); }
            catch { reservation.Dispose(); throw; }
            snapshot = new(generation, paths[ready.CopyIndex], stamp, memory, reservation);
            await WriteAsync(input, snapshot.DuplicateInto(process, 2), linked.Token).ConfigureAwait(false);
            var complete = await ReadAsync<SourceSnapshotLoadReply>(output, linked.Token).ConfigureAwait(false);
            if (complete.ReadBytes < 0 || complete.ReadBytes > stamp.Bytes) throw new InvalidDataException("Invalid source byte counter.");
            budget.Read(complete.ReadBytes);
            if (complete.Error is not null) throw AdmissionFailure(complete.Error);
            if (complete.CopyIndex != ready.CopyIndex || complete.Stamp != stamp || complete.ReadBytes != stamp.Bytes)
                throw new InvalidDataException("Source admission was incomplete.");
            await process.WaitForExitAsync(linked.Token).ConfigureAwait(false);
            if (process.ExitCode != 0) throw new IOException("Source admission host failed.");
            token.ThrowIfCancellationRequested(); budget.Admitted(); published = true; return snapshot;
        }
        catch (OperationCanceledException) when (!token.IsCancellationRequested && deadline.IsCancellationRequested)
        { throw new PreviewException("Загрузка исходного файла превысила 60 секунд. Проверьте доступ к архиву и явно обновите документ."); }
        finally
        {
            // Kill-on-close also covers a host blocked inside CreateFile/SMB before its first reply.
            bool killOnClose = job is not null;
            job?.Dispose();
            bool confirmed = false;
            try
            {
                if (!killOnClose && !process.HasExited)
                    try { process.Kill(entireProcessTree: true); }
                    catch (Exception error) when (error is InvalidOperationException or Win32Exception && process.HasExited) { }
                await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(5)).ConfigureAwait(false);
                confirmed = true;
            }
            finally
            {
                if (confirmed) { budget.ReaderExited(process.Id); if (!published) snapshot?.Dispose(); process.Dispose(); slot.Dispose(); }
                else Quarantine(process, snapshot, budget, slot);
            }
        }
    }
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<Guid, ReaderQuarantine> quarantined = new();
    internal static int QuarantinedReaders => quarantined.Count;
    private static void Quarantine(Process process, SourceSnapshot? snapshot, SourceSnapshotBudget budget, AdmissionSlot slot)
    {
        var key = Guid.NewGuid(); var owner = new ReaderQuarantine(process, snapshot, budget, slot);
        quarantined[key] = owner; owner.Completion = ObserveAsync(key, owner);
    }
    private static async Task ObserveAsync(Guid key, ReaderQuarantine owner)
    {
        try
        {
            await owner.Process.WaitForExitAsync().ConfigureAwait(false);
            owner.Snapshot?.Dispose(); owner.Budget.ReaderExited(owner.Process.Id); owner.Process.Dispose(); owner.Slot.Dispose(); quarantined.TryRemove(key, out _);
        }
        catch { /* Fail closed: retain process ownership and reservation until an exit can be confirmed. */ }
    }
    private sealed class ReaderQuarantine(Process process, SourceSnapshot? snapshot, SourceSnapshotBudget budget, AdmissionSlot slot)
    {
        internal Process Process { get; } = process;
        internal SourceSnapshot? Snapshot { get; } = snapshot;
        internal SourceSnapshotBudget Budget { get; } = budget;
        internal AdmissionSlot Slot { get; } = slot;
        internal Task? Completion { get; set; }
    }
    private static PreviewException AdmissionFailure(string code) => new(code switch
    {
        "MissingFile" => "Файл изображения отсутствует в доступных копиях архива.",
        "AccessDenied" => "Нет доступа к исходному файлу изображения. Обновите документ после восстановления доступа.",
        "InvalidSource" => "Исходный файл не соответствует формату изображения. Проверьте архивную копию и обновите документ.",
        _ => "Не удалось полностью прочитать исходный файл изображения. Проверьте архив и явно обновите документ."
    });
    private static async Task WriteAsync<T>(Stream output, T value, CancellationToken token)
    {
        byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(value); byte[] prefix = new byte[4];
        if (bytes.Length > PageProtocol.MaxHeaderBytes) throw new InvalidDataException();
        BinaryPrimitives.WriteInt32LittleEndian(prefix, bytes.Length);
        await output.WriteAsync(prefix, token).ConfigureAwait(false); await output.WriteAsync(bytes, token).ConfigureAwait(false);
        await output.FlushAsync(token).ConfigureAwait(false);
    }
    private static async Task<T> ReadAsync<T>(Stream input, CancellationToken token)
    {
        byte[] prefix = new byte[4]; await input.ReadExactlyAsync(prefix, token).ConfigureAwait(false);
        int length = BinaryPrimitives.ReadInt32LittleEndian(prefix);
        if (length is < 1 or > PageProtocol.MaxHeaderBytes) throw new InvalidDataException();
        byte[] bytes = new byte[length]; await input.ReadExactlyAsync(bytes, token).ConfigureAwait(false);
        return JsonSerializer.Deserialize<T>(bytes) ?? throw new InvalidDataException();
    }
    public void Dispose()
    { lock (sync) { if (retired) return; retired = true; Release(); } }
    private void Release()
    {
        lock (sync) if (--references == 0) { try { memory.Dispose(); } finally { reservation.Dispose(); } }
    }
    private sealed class Lease(SourceSnapshot owner) : IDisposable
    { private int released; public void Dispose() { if (Interlocked.Exchange(ref released, 1) == 0) owner.Release(); } }
    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DuplicateHandle(IntPtr source, SafeMemoryMappedFileHandle handle, SafeProcessHandle target,
        out IntPtr duplicate, uint access, [MarshalAs(UnmanagedType.Bool)] bool inherit, uint options);
    [DllImport("kernel32.dll")]
    private static extern IntPtr GetCurrentProcess();
}
