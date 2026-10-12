namespace DocView.Imaging.Contracts;

/// <summary>Bounded numeric structure, never document text, private tag bytes or pixel buffers.</summary>
public sealed record TiffStructureDiagnostic(long FileBytes, string ByteOrder, int Magic, bool BigTiff,
    long? FirstIfd, int PageIndex, long? SelectedIfd, long? EntryCount, TiffTagDiagnostic[] Tags,
    int CapturedEntries, long OmittedEntries, bool Truncated, string Status);
/// <summary>Only allowlisted technical numeric fields; offsets/counts do not reveal payloads.</summary>
public sealed record TiffTagDiagnostic(int Id, int Type, long Count, long ValueOrOffset, long[] Values);
/// <summary>Parser bounds at refusal, distinct from the envelope's version/header.</summary>
public sealed record WangBoundsDiagnostic(int Offset, int Remaining, int? Kind, int? DescriptorBytes,
    int? DataBytes, int ParsedRecords, string Rule);
