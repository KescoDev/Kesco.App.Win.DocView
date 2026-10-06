namespace DocView.Tests.DocumentOutput;

/// <summary>Isolates process-wide allocation/working-set measurements from allocations by unrelated test collections.</summary>
/// <remarks>The unfiltered suite still executes every case. Only overlap is prohibited so memory bounds measure
/// the actual streaming scenario; production deadlines, file sizes and assertions remain unchanged.</remarks>
[CollectionDefinition("Performance measurements", DisableParallelization = true)]
public sealed class OutputPerformanceCollection;
