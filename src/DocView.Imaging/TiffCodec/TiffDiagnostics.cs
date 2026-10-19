using System.Diagnostics;
using DocView.Imaging.Contracts;

namespace DocView.Imaging;

/// <summary>Монотонные измерения внутри рабочего процесса, одинаково используемые двумя адаптерами выбранных кодеков.</summary>
public sealed class TiffDiagnostics : IDisposable
{
    [ThreadStatic] private static TiffDiagnostics? current;
    private readonly TiffDiagnostics? previous;
    private readonly Dictionary<string, (long First, long Ticks, int Calls, bool Inclusive)> stages = [];
    private readonly string operationId = Guid.NewGuid().ToString("N");
    private readonly long start = Stopwatch.GetTimestamp();
    private readonly List<TiffLibraryInterval>? libraryCalls;
    private int directCalls, droppedCalls;
    private int libraryDepth;
    private TiffStructureDiagnostic? structure;
    internal static void CaptureStructure(Stream source, int pageIndex, long? directory = null)
    { if (current is { } owner) owner.structure = TiffStructureReader.Read(source, pageIndex, directory); }
    private long libraryFirstStart, libraryRootStart, libraryUnionTicks;
    private TiffDiagnostics(bool captureLibraryCalls)
    { previous = current; current = this; libraryCalls = captureLibraryCalls ? [] : null; }
    /// <summary>Начинает один синхронный запрос рабочего процесса; области восстанавливают предыдущий контекст потока.</summary>
    public static TiffDiagnostics BeginRequest(bool? captureLibraryCalls = null) =>
        new(captureLibraryCalls ?? Environment.GetEnvironmentVariable("DOCVIEW_CODEC_INTERVALS") == "1");
    /// <summary>Возвращает идентификатор реализации, скомпилированной в этот рабочий процесс.</summary>
    public static TiffBackendIdentity Identity() => TiffCodec.Tiff.Identity();
    internal static IDisposable Measure(string stage, bool inclusive = false) => new Timing(current, stage, inclusive);
    internal static LibraryTiming? MeasureLibrary(string library) => current?.libraryCalls is not null ? new(current, library) : null;
    /// <summary>Фиксирует ограниченные суммы стадий. Вложенные включительные интервалы нельзя складывать.</summary>
    public TiffRequestDiagnostics Snapshot()
    {
        var identity = Identity();
        var measured = stages.Select(pair => new TiffStageMeasurement(pair.Key, pair.Value.First, pair.Value.Ticks,
            pair.Value.Calls, pair.Value.Inclusive ? "InclusiveIntervals" : "SumNonoverlappingCalls")).ToList();
        if (directCalls > 0 && libraryDepth == 0)
            measured.Add(new("SelectedLibraryApiUnion", libraryFirstStart, libraryUnionTicks, directCalls,
                "UnionSelectedApiIncludingIoCallbacksUntilSnapshot"));
        measured.Add(new("WorkerTotal", start, Stopwatch.GetTimestamp() - start, 1, "InclusiveIntervals"));
        string[] required = ["MetadataDirectory", "ReadDecodeCombined", "TransformResampleWithDecode", "AnnotationComposition", "Encode"];
        var missing = required.Where(name => !stages.ContainsKey(name)).ToList();
        if (libraryDepth != 0) missing.Add("SelectedLibraryApiUnionActiveCall");
        var result = new TiffRequestDiagnostics(1, operationId, Stopwatch.Frequency, identity, measured.ToArray(), missing.ToArray())
        {
            Structure = structure,
            LibraryCalls = libraryCalls is null ? null : new("Stopwatch", libraryCalls.ToArray(), directCalls, droppedCalls,
                droppedCalls == 0, "SelectedTiffApiUntilSnapshotIncludingIoCallbacks.NotWholeAction")
        };
        // Делим существующий ответ 8 КиБ с полями ошибки и геометрии; необязательный захват не должен нарушать IPC.
        while (System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(result).Length > 4096)
        {
            if (result.LibraryCalls is { Intervals.Length: > 0 } calls)
                result = result with { LibraryCalls = calls with { Intervals = calls.Intervals[..^1], DroppedEvents = calls.DroppedEvents + 1, Complete = false } };
            else if (result.Structure is { Tags.Length: > 0 } passport)
                result = result with { Structure = passport with { Tags = passport.Tags[..^1], CapturedEntries = passport.CapturedEntries - 1,
                    OmittedEntries = passport.OmittedEntries + 1, Truncated = true } };
            else throw new InvalidDataException("TIFF identity/stage diagnostics exceed bounded protocol budget.");
        }
        return result;
    }
    /// <summary>Восстанавливает предыдущий контекст измерения.</summary>
    public void Dispose() => current = previous;
    internal sealed class LibraryTiming(TiffDiagnostics owner, string library) : IDisposable
    {
        private readonly long start = owner.EnterLibrary();
        private bool failed;
        internal void Failed() => failed = true;
        public void Dispose()
        {
            long end = Stopwatch.GetTimestamp();
            long duration = end - start;
            owner.ExitLibrary(end);
            owner.directCalls++;
            if (owner.libraryCalls!.Count < 32) owner.libraryCalls.Add(new(library, start, duration, failed ? "Threw" : "Returned"));
            else owner.droppedCalls++;
        }
    }
    private long EnterLibrary()
    {
        long tick = Stopwatch.GetTimestamp();
        if (libraryDepth++ == 0)
        {
            libraryRootStart = tick;
            if (directCalls == 0) libraryFirstStart = tick;
        }
        return tick;
    }
    private void ExitLibrary(long tick)
    {
        if (--libraryDepth == 0) libraryUnionTicks = checked(libraryUnionTicks + tick - libraryRootStart);
    }
    private sealed class Timing(TiffDiagnostics? owner, string stage, bool inclusive) : IDisposable
    {
        private readonly long start = Stopwatch.GetTimestamp();
        public void Dispose()
        {
            if (owner is null) return;
            long duration = Stopwatch.GetTimestamp() - start;
            var old = owner.stages.GetValueOrDefault(stage);
            owner.stages[stage] = (old.Calls == 0 ? start : old.First, checked(old.Ticks + duration), old.Calls + 1, inclusive || old.Inclusive);
        }
    }
}
