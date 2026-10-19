using DocView.Imaging.TiffCodec;

namespace DocView.Imaging;

/// <summary>Небольшие фактические сведения исходных отсчётов, перепроверяемые после закрытия результата отдельно от геометрии страницы.</summary>
/// <remarks>Used only by the isolated TIFF writer/decoder. It describes representation, not decoded-pixel
/// fidelity or permission. No source names, buffers or native handles escape the owning preparation.</remarks>
internal sealed record TiffSampleLayout(int Bits, int Channels, int Photometric, int SampleFormat, int Planes)
{
    internal static TiffSampleLayout Read(Tiff file) => new(
        file.GetFieldDefaulted(TiffTag.BITSPERSAMPLE)[0].ToInt(), file.GetFieldDefaulted(TiffTag.SAMPLESPERPIXEL)[0].ToInt(),
        file.GetField(TiffTag.PHOTOMETRIC)?[0].ToInt() ?? throw new UnsupportedDocumentFeaturesException(),
        file.GetFieldDefaulted(TiffTag.SAMPLEFORMAT)[0].ToInt(), file.GetFieldDefaulted(TiffTag.PLANARCONFIG)[0].ToInt());

    /// <summary>Владеет временным читателем директории; защищённый источник вызывающей стороны остаётся открытым при выборе и возврате.</summary>
    internal static TiffSampleLayout ReadSource(ClassicTiffOutputSource source, int page)
    {
        using var file = Tiff.Open(source.Guard.Name, "r") ?? throw new FileMetadataMismatchException();
        if (!file.SetSubDirectory(source.DirectoryOffset(page))) throw new FileMetadataMismatchException();
        return Read(file);
    }
}
