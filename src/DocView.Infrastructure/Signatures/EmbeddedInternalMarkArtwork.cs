using DocView.Application;
using DocView.Imaging.Contracts;

namespace DocView.Infrastructure;

/// <summary>Обычный встроенный в сборку битмап ДСП с исходными оформлением и плотностью без прежнего ResX и кода ресурсов GDI.</summary>
/// <remarks>Used only when composing the internal-use DB signature kind. Owns/disposes each assembly stream;
/// transfers bounded immutable encoded bytes to Application. No cache/native decode/UI/DB access or content logs.
/// The worker applies the verified white color key. Provenance and exact hash accompany the asset in its README.</remarks>
public sealed class EmbeddedInternalMarkArtwork : IInternalMarkArtwork
{
    /// <inheritdoc/>
    public async Task<ReadOnlyMemory<byte>> ReadAsync(CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        await using var stream = typeof(EmbeddedInternalMarkArtwork).Assembly.GetManifestResourceStream("DocView.InternalMark.bmp")
            ?? throw new InvalidDataException("Internal mark artwork is unavailable.");
        if (stream.Length is < 1 or > StampBitmapProtocol.MaximumEncodedBytes)
            throw new InvalidDataException("Internal mark artwork exceeds its input limit.");
        byte[] bytes = new byte[checked((int)stream.Length)];
        await stream.ReadExactlyAsync(bytes, token).ConfigureAwait(false); token.ThrowIfCancellationRequested();
        return bytes;
    }
}
