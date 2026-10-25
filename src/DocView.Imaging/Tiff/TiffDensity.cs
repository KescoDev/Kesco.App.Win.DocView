using DocView.Imaging.TiffCodec;

namespace DocView.Imaging;

/// <summary>Reads TIFF density consistently: absent or zero is unknown, while negative and nonfinite values are invalid.</summary>
internal static class TiffDensity
{
    internal static double? Read(Tiff file, TiffTag tag)
    {
        var field = file.GetField(tag);
        if (field is null) return null;
        double value = field[0].ToDouble();
        if (value == 0) return null;
        if (!double.IsFinite(value) || value < 0) throw new InvalidDataException("Invalid TIFF resolution.");
        return value;
    }
}
