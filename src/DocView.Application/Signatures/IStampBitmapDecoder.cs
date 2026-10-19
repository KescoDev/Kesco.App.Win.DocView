using DocView.Imaging.Contracts;

namespace DocView.Application;

/// <summary>Изолированное техническое декодирование разрешённого выбранного штампа или доверенного постоянного оформления ДСП.</summary>
/// <remarks>Application owns authority and placement; this port grants neither. Caller borrows immutable
/// encoded bytes through task completion and then owns the returned immutable BGRA reference. Implementations
/// bound admission, pixels, worker lifetime and memory, cancel/drain on shutdown, and sanitize failures.
/// No WPF/SQL/file path/native handle enters the contract; rendering never confirms a signature write.</remarks>
public interface IStampBitmapDecoder
{
    /// <summary>Декодирует вне потока представления, сохраняя физическую плотность и явные прежние правила прозрачности.</summary>
    Task<StampBitmap> DecodeStampAsync(ReadOnlyMemory<byte> encoded, bool internalMark, CancellationToken token);
}
