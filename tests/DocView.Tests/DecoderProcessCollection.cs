namespace DocView.Tests;

/// <summary>Isolates real process-lifecycle tests from unrelated fixture load without relaxing startup/cancellation deadlines.</summary>
[CollectionDefinition("Decoder processes",DisableParallelization=true)]
public sealed class DecoderProcessCollection;
