using System.Buffers.Binary;
using System.Diagnostics;
using System.Text.Json;
using DocView.Imaging;
using DocView.Imaging.Contracts;
using DocView.Imaging.Rasterization;

namespace DocView.Imaging.Worker;

/// <summary>Однократная последовательная композиция штампов; закрыто владеет базовым кадром и ограниченными буферами текущего и следующего слоя.</summary>
/// <remarks>Input can be supplied lazily while drawing. EOF is mandatory before any success reply; malformed or
/// incomplete input discards the private partial frame. Parent owns job/deadline/kill; no file/SQL/UI access.</remarks>
internal static class StampCompositionHost
{
    /// <summary>Владеет закрытыми потоками и буферами до подтверждённого завершения либо ответа с постоянным содержимым ошибки.</summary>
    internal static int Run()
    {
        using var input = Console.OpenStandardInput(); using var output = Console.OpenStandardOutput();
        Console.SetError(TextWriter.Null);
        try
        {
            var request = Read<StampCompositionRequest>(input); StampCompositionProtocol.Validate(request);
            byte[] pixels = new byte[checked(request.Width * request.Height * 4)]; input.ReadExactly(pixels);
            var frame = new PageFrame(request.PageCount, request.Width, request.Height, pixels, 0);
            var watch = Stopwatch.StartNew();
            new SkiaStampRasterizer().Draw(frame, request.PageToFrame, Layers(input, request), CancellationToken.None);
            if (input.ReadByte() != -1) throw new InvalidDataException("Trailing stamp composition input.");
            Write(output, new(StampCompositionProtocol.Version, frame.Width, frame.Height, frame.PageCount,
                frame.Pixels.Length, watch.ElapsedMilliseconds));
            output.Write(frame.Pixels); output.Flush(); return 0;
        }
        catch (Exception error)
        {
            string code = error is UnsupportedDocumentFeaturesException or NotSupportedException ? "UnsupportedContent" : "DecodeFailed";
            try { Write(output, new(StampCompositionProtocol.Version, 0, 0, 0, 0, 0, code)); output.Flush(); } catch { }
            return 4;
        }
    }

    /// <summary>Последовательная выдача декодера: исходные буферы не накапливаются с числом слоёв страницы.</summary>
    private static IEnumerable<StampRasterLayer> Layers(Stream input, StampCompositionRequest request)
    {
        long total = 0; var png = new SkiaPngRasterDecoder();
        for (int index = 0; index < request.LayerCount; index++)
        {
            var header = Read<StampCompositionLayerHeader>(input); StampCompositionProtocol.Validate(header);
            total += header.EncodedBytes;
            if (total > StampCompositionProtocol.MaximumEncodedBytes) throw new NotSupportedException("Stamp input budget exceeded.");
            byte[] encoded = new byte[header.EncodedBytes]; input.ReadExactly(encoded);
            var bitmap = StampBitmapDecoder.Decode(encoded, header.InternalMark, CancellationToken.None, png);
            yield return new(bitmap.Image, StampGeometry.BitmapToPage(request.Page, bitmap, header.Placement));
        }
    }

    private static T Read<T>(Stream input)
    {
        Span<byte> prefix = stackalloc byte[4]; input.ReadExactly(prefix);
        int length = BinaryPrimitives.ReadInt32LittleEndian(prefix);
        if (length is < 1 or > StampCompositionProtocol.MaximumHeaderBytes) throw new InvalidDataException("Invalid stamp header length.");
        byte[] json = new byte[length]; input.ReadExactly(json);
        return JsonSerializer.Deserialize<T>(json) ?? throw new InvalidDataException("Missing stamp header.");
    }
    private static void Write(Stream output, StampCompositionReply reply)
    {
        byte[] json = JsonSerializer.SerializeToUtf8Bytes(reply);
        if (json.Length > StampCompositionProtocol.MaximumHeaderBytes) throw new InvalidDataException("Invalid stamp reply length.");
        Span<byte> prefix = stackalloc byte[4]; BinaryPrimitives.WriteInt32LittleEndian(prefix, json.Length);
        output.Write(prefix); output.Write(json);
    }
}
