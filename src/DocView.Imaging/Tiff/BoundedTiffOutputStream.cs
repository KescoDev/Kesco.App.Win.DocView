namespace DocView.Imaging;

/// <summary>Заимствует исключительный необработанный вывод TIFF для временных кодеков Deflate, соблюдая предел байтов и отмену без владения файлом.</summary>
/// <remarks>Both physical TIFF and inserted BMP page encoders create this adapter under the writer's private
/// target/job lifetime. Disposing it never closes the caller's stream; the writer owns final flush/reopen/cleanup.</remarks>
internal sealed class BoundedTiffOutputStream(Stream output, long maximum, CancellationToken token) : Stream
{
    public override bool CanRead => false;
    public override bool CanSeek => false;
    public override bool CanWrite => true;
    public override long Length => output.Length;
    public override long Position { get => output.Position; set => throw new NotSupportedException(); }
    public override void Write(byte[] buffer, int offset, int count) => Write(buffer.AsSpan(offset, count));
    public override void Write(ReadOnlySpan<byte> buffer)
    { token.ThrowIfCancellationRequested(); if (output.Position > maximum - buffer.Length) throw new UnsupportedDocumentFeaturesException(); output.Write(buffer); }
    public override void WriteByte(byte value) { Span<byte> one = stackalloc byte[1]; one[0] = value; Write(one); }
    public override void Flush() { token.ThrowIfCancellationRequested(); output.Flush(); }
    public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
    public override void SetLength(long value) => throw new NotSupportedException();
}
