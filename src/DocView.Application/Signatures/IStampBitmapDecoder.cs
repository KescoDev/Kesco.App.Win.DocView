using DocView.Imaging.Contracts;

namespace DocView.Application;

/// <summary>Isolated technical decode for one authorized selected stamp or trusted fixed DSP artwork.</summary>
/// <remarks>Application owns authority and placement; this port grants neither. Caller borrows immutable
/// encoded bytes through task completion and then owns the returned immutable BGRA reference. Implementations
/// bound admission, pixels, worker lifetime and memory, cancel/drain on shutdown, and sanitize failures.
/// No WPF/SQL/file path/native handle enters the contract; rendering never confirms a signature write.</remarks>
public interface IStampBitmapDecoder
{
    /// <summary>Decodes off the presentation thread, preserving physical density and the explicit legacy transparency policy.</summary>
    Task<StampBitmap> DecodeStampAsync(ReadOnlyMemory<byte> encoded, bool internalMark, CancellationToken token);
}
