namespace DocView.Imaging.Contracts;

/// <summary>One-shot archive source admission; paths are private transport facts, never diagnostic payload.</summary>
public sealed record SourceSnapshotLoadRequest(string[] Paths, string ExpectedFormat);
/// <summary>Ready/complete admission response; bytes are transferred through anonymous shared memory only.</summary>
public sealed record SourceSnapshotLoadReply(int CopyIndex, PageFileStamp? Stamp, string? Error, long ReadBytes = 0);
