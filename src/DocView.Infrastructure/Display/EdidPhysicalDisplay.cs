using System.Buffers.Binary;
using DocView.Application;

namespace DocView.Infrastructure;

/// <summary>Строгий допуск базового блока EDID для физических размеров редактора; неподдерживаемые метаданные остаются неизвестными.</summary>
/// <remarks>Used only by the Windows reader after binding the current GDI monitor to its exact PnP instance.
/// Borrows the bytes; reads no serial/name/extension content and owns no native resources.</remarks>
internal static class EdidPhysicalDisplay
{
    /// <summary>Требует согласованную предпочтительную цифровую развёртку текущего собственного режима до определения независимой плотности осей.</summary>
    internal static PhysicalDisplayDensity? Read(ReadOnlySpan<byte> data, string hardwareId, int width, int height, uint rotation)
    {
        if (data.Length < 128 || data.Length > 32768 || data.Length % 128 != 0 ||
            !data[..8].SequenceEqual(new byte[] { 0, 255, 255, 255, 255, 255, 255, 0 }) ||
            data[18] != 1 || data[19] is not (3 or 4) || (data[20] & 128) == 0 || (data[24] & 2) == 0 || rotation > 3)
            return null;
        int checksum = 0; foreach (byte value in data[..128]) checksum += value;
        if ((checksum & 255) != 0 || data.Length != (data[126] + 1) * 128) return null;
        int manufacturer = BinaryPrimitives.ReadUInt16BigEndian(data.Slice(8, 2));
        int a = (manufacturer >> 10) & 31, b = (manufacturer >> 5) & 31, c = manufacturer & 31;
        if ((manufacturer & 32768) != 0 || a is < 1 or > 26 || b is < 1 or > 26 || c is < 1 or > 26) return null;
        string id = $"{(char)('A' + a - 1)}{(char)('A' + b - 1)}{(char)('A' + c - 1)}{BinaryPrimitives.ReadUInt16LittleEndian(data.Slice(10, 2)):X4}";
        if (!string.Equals(id, hardwareId, StringComparison.OrdinalIgnoreCase)) return null;
        var timing = data.Slice(54, 18);
        if (BinaryPrimitives.ReadUInt16LittleEndian(timing[..2]) == 0 || (timing[17] & 128) != 0 || timing[15] != 0 || timing[16] != 0) return null;
        int nativeWidth = timing[2] | ((timing[4] & 240) << 4), nativeHeight = timing[5] | ((timing[7] & 240) << 4);
        int millimetersX = timing[12] | ((timing[14] & 240) << 4), millimetersY = timing[13] | ((timing[14] & 15) << 8);
        if (nativeWidth is < 128 or > 16384 || nativeHeight is < 128 or > 16384 ||
            millimetersX is < 30 or > 3000 || millimetersY is < 30 or > 3000 || data[21] == 0 || data[22] == 0 ||
            Math.Abs(data[21] * 10 - millimetersX) > 10 || Math.Abs(data[22] * 10 - millimetersY) > 10) return null;
        if ((rotation & 1) != 0) { (nativeWidth, nativeHeight) = (nativeHeight, nativeWidth); (millimetersX, millimetersY) = (millimetersY, millimetersX); }
        if (width != nativeWidth || height != nativeHeight) return null;
        double x = width * 25.4 / millimetersX, y = height * 25.4 / millimetersY;
        return x is >= 20 and <= 1000 && y is >= 20 and <= 1000 ? new PhysicalDisplayDensity(x, y) : null;
    }
}
