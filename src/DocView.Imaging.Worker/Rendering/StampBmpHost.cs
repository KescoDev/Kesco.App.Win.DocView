using System.Buffers.Binary;
using System.Text.Json;
using DocView.Imaging.Contracts;

namespace DocView.Imaging.Worker;

internal static class StampBmpHost
{
    internal static int Run()
    {
        using var input = Console.OpenStandardInput(); using var output = Console.OpenStandardOutput();
        Console.SetError(TextWriter.Null);
        try
        {
            byte[] prefix = new byte[4]; input.ReadExactly(prefix);
            int length = BinaryPrimitives.ReadInt32LittleEndian(prefix);
            if (length is < 1 or > 1024) return 3;
            byte[] json = new byte[length]; input.ReadExactly(json);
            var request = JsonSerializer.Deserialize<StampBmpRequest>(json) ?? throw new InvalidDataException();
            StampBmpProtocol.Validate(request);
            int row = checked(request.Width * 4); byte[] pixels = new byte[checked(row * request.Height)]; input.ReadExactly(pixels);
            if (input.ReadByte() != -1) return 3;
            byte[] bmp = new byte[checked(pixels.Length + 54)]; bmp[0] = (byte)'B'; bmp[1] = (byte)'M';
            void Int(int offset, int value) => BinaryPrimitives.WriteInt32LittleEndian(bmp.AsSpan(offset), value);
            Int(2, bmp.Length); Int(10, 54); Int(14, 40); Int(18, request.Width); Int(22, request.Height);
            BinaryPrimitives.WriteInt16LittleEndian(bmp.AsSpan(26), 1); BinaryPrimitives.WriteInt16LittleEndian(bmp.AsSpan(28), 32);
            Int(34, pixels.Length);
            Int(38, checked((int)Math.Round((float)request.DpiX / .0254))); Int(42, checked((int)Math.Round((float)request.DpiY / .0254)));
            for (int y = 0; y < request.Height; y++) pixels.AsSpan(y * row, row).CopyTo(bmp.AsSpan(54 + (request.Height - y - 1) * row));
            json = JsonSerializer.SerializeToUtf8Bytes(new StampBmpReply(bmp.Length));
            BinaryPrimitives.WriteInt32LittleEndian(prefix, json.Length); output.Write(prefix); output.Write(json); output.Write(bmp); output.Flush(); return 0;
        }
        catch { return 4; }
    }
}
