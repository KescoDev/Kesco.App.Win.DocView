using System.Buffers.Binary;
using System.Diagnostics;
using System.Text.Json;
using DocView.Imaging;
using DocView.Imaging.Contracts;
using DocView.Imaging.Rasterization;

namespace DocView.Imaging.Worker;

/// <summary>Однократный декодер штампа с точным пакетным вводом, концом потока и ограниченным выводом с непреумноженной прозрачностью; без БД и файловой системы.</summary>
internal static class StampBitmapHost
{
    /// <summary>Владеет stdin, stdout и закрытыми массивами закодированных данных и пикселей до завершения; родитель владеет сроком и отменой задания.</summary>
    internal static int Run()
    {
        using var input = Console.OpenStandardInput(); using var output = Console.OpenStandardOutput();
        Console.SetError(TextWriter.Null); byte[] prefix = new byte[4];
        try
        {
            input.ReadExactly(prefix); int length = BinaryPrimitives.ReadInt32LittleEndian(prefix);
            if (length is < 1 or > StampBitmapProtocol.MaximumHeaderBytes) return 3;
            byte[] json = new byte[length]; input.ReadExactly(json);
            var request = JsonSerializer.Deserialize<StampBitmapRequest>(json) ?? throw new InvalidDataException();
            StampBitmapProtocol.Validate(request);
            byte[] encoded = new byte[request.EncodedBytes]; input.ReadExactly(encoded);
            if (input.ReadByte() != -1) throw new InvalidDataException("Trailing stamp input.");
            var watch = Stopwatch.StartNew(); var decoded = StampBitmapDecoder.Decode(encoded, request.InternalMark,
                CancellationToken.None, new SkiaPngRasterDecoder());
            var image = decoded.Image;
            Write(output, prefix, new(StampBitmapProtocol.Version, image.Width, image.Height, decoded.DpiX, decoded.DpiY,
                image.Pixels.Length, watch.ElapsedMilliseconds));
            output.Write(image.Pixels); output.Flush(); return 0;
        }
        catch (Exception error)
        {
            string code = error is UnsupportedDocumentFeaturesException or NotSupportedException ? "UnsupportedContent" : "DecodeFailed";
            try { Write(output, prefix, new(StampBitmapProtocol.Version, 0, 0, 0, 0, 0, 0, code)); output.Flush(); } catch { }
            return 4;
        }
    }
    /// <summary>Записывает только метаданные; закрытые байты битмапа — отдельные двоичные данные точной длины.</summary>
    private static void Write(Stream output, byte[] prefix, StampBitmapReply reply)
    {
        byte[] json = JsonSerializer.SerializeToUtf8Bytes(reply);
        if (json.Length > StampBitmapProtocol.MaximumHeaderBytes) throw new InvalidDataException("Oversized stamp reply.");
        BinaryPrimitives.WriteInt32LittleEndian(prefix, json.Length); output.Write(prefix); output.Write(json);
    }
}
