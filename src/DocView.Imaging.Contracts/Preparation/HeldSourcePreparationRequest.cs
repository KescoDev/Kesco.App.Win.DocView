namespace DocView.Imaging.Contracts;

/// <summary>Private worker request carrying a handle duplicated into that worker, never a source pathname.</summary>
/// <remarks>The parent retains its original read hold; the worker owns and closes only the duplicate.
/// Handle numbers are process-local capabilities and must never be logged or accepted from UI input.</remarks>
public sealed record HeldSourcePreparationRequest(long SourceHandle, string PreparedPath, string Format, long Bytes, bool AsynchronousSource = false, int Version = 1)
{
    /// <summary>Checks bounded IPC shape before touching the supplied worker-local handle or private output.</summary>
    public void Validate()
    {
        if (Version != 1 || SourceHandle <= 0 || string.IsNullOrWhiteSpace(PreparedPath) || PreparedPath.Length > 2000 ||
            !Path.IsPathFullyQualified(PreparedPath) || !NativeSourceFormat.IsSupported(Format) ||
            Bytes is <= 0 or > SourcePreparationProtocol.MaximumSourceBytes)
            throw new ArgumentException("Invalid held-source preparation request.");
    }
    /// <summary>Suppresses capability/path disclosure through incidental diagnostics.</summary>
    public override string ToString() => nameof(HeldSourcePreparationRequest);
}
