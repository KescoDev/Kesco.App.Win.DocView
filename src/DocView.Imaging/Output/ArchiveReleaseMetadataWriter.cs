using System.Security.Cryptography;
using DocView.Imaging.TiffCodec;
using DocView.Imaging.Contracts;

namespace DocView.Imaging;

/// <summary>Исходная архивная отметка метаданных только рабочего процесса в уже подготовленном закрытом TIFF/PDF вызывающей стороны.</summary>
/// <remarks>Never called on an original/archive source. The provider owns the target and any failed partial file,
/// job/deadline and cleanup. No SQL or rights are inferred from positive metadata IDs. Reopens before receipt;
/// bounded metadata processing never creates another file/store or materializes document rasters.</remarks>
public static partial class ArchiveReleaseMetadataWriter
{
    /// <summary>Записывает и читает обратно отметку, заново вычисляет окончательную квитанцию байтов; исходные описания источников неизменны.</summary>
    public static PreparedNativeOutput Write(NativeOutputPlan plan, PreparedNativeOutput prepared, CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(plan); ArgumentNullException.ThrowIfNull(prepared);
        var mark = plan.ReleaseMark ?? throw new ArgumentException("Archive mark required."); mark.Validate();
        if (prepared.PageCount != plan.Pages.Length || prepared.Pages.Length != prepared.PageCount ||
            prepared.Bytes is <= 0 || prepared.Bytes > plan.MaximumBytes) throw new FileMetadataMismatchException();
        using (var input = File.Open(plan.OutputPath, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            token.ThrowIfCancellationRequested();
            if (input.Length != prepared.Bytes || Convert.ToHexString(SHA256.HashData(input)) != prepared.Sha256)
                throw new FileMetadataMismatchException();
        }
        if (plan.Format == "TIF") WriteTiff(plan, prepared, mark.Value, token);
        else if (plan.Format == "PDF") WritePdf(plan, prepared, mark.Value, token);
        else throw new UnsupportedDocumentFeaturesException();
        using var guard = File.Open(plan.OutputPath, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (guard.Length is <= 0 || guard.Length > plan.MaximumBytes) throw new FileMetadataMismatchException();
        token.ThrowIfCancellationRequested(); string hash = Convert.ToHexString(SHA256.HashData(guard));
        using var inspector = new SourcePreparationDecoder();
        _ = inspector.InspectStored(plan.OutputPath, guard.Length, plan.Format, prepared.PageCount, hash);
        return prepared with { Bytes = guard.Length, Sha256 = hash, OriginalPassthrough = false };
    }

    /// <summary>После замены директорий проверяет фактические метаданные первой и всех страниц TIFF, а не DTO вызывающей стороны.</summary>
    private static void VerifyTiff(NativeOutputPlan plan, PreparedNativeOutput prepared, string mark, CancellationToken token)
    {
        using var input = Tiff.Open(plan.OutputPath, "r") ?? throw new FileMetadataMismatchException();
        for (int index = 0; index < prepared.PageCount; index++)
        {
            token.ThrowIfCancellationRequested();
            if (!input.SetDirectory(checked((short)index)) || input.GetField(TiffTag.IMAGEDESCRIPTION)?[0].ToString() != mark)
                throw new FileMetadataMismatchException();
            var facts = prepared.Pages[index].Tiff ?? throw new FileMetadataMismatchException();
            if (input.GetField(TiffTag.IMAGEWIDTH)?[0].ToInt() != facts.RawWidth ||
                input.GetField(TiffTag.IMAGELENGTH)?[0].ToInt() != facts.RawHeight) throw new FileMetadataMismatchException();
        }
    }
}
