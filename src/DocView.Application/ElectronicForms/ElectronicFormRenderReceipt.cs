using System.Collections.Immutable;

namespace DocView.Application;

/// <summary>Наблюдаемые исходные настройки страницы отчёта; без бумаги и полей по умолчанию и выдуманного идентификатора изображения.</summary>
public sealed record ElectronicFormRenderedPage(int Width, int Height, double WidthMm, double HeightMm,
    double? MarginLeftMm, double? MarginTopMm, double? MarginRightMm, double? MarginBottomMm,
    double? PaperWidthMm = null, double? PaperHeightMm = null);

/// <summary>Небольшая закрытая квитанция рабочего процесса по фактическим байтам TIFF и исходным идентификаторам отчёта.</summary>
public sealed record ElectronicFormRenderReceipt(Guid ScopeId, int DocumentId, int FormId, int ActorId,
    string VersionFingerprint, long Bytes, string Sha256, ImmutableArray<ElectronicFormRenderedPage> Pages)
{
    /// <summary>Отклоняет несовпадающие, пустые и чрезмерные ответы до импорта и любого доступа к принтеру.</summary>
    public void Validate(ElectronicFormReportCommand command, int actor)
    {
        if (ScopeId != command.ScopeId || DocumentId != command.DocumentId || FormId != command.FormId || ActorId != actor ||
            VersionFingerprint != command.VersionFingerprint || Bytes is <= 0 or > 268435456 || Sha256 is not { Length: 64 } ||
            !Sha256.All(char.IsAsciiHexDigit) || Pages.IsDefaultOrEmpty || Pages.Length > 64 || Pages.Any(p => p is null ||
                p.Width is < 1 or > 16384 || p.Height is < 1 or > 16384 || (long)p.Width * p.Height > 16777216 ||
                !double.IsFinite(p.WidthMm) || !double.IsFinite(p.HeightMm) || p.WidthMm <= 0 || p.HeightMm <= 0 ||
                new[] { p.MarginLeftMm, p.MarginTopMm, p.MarginRightMm, p.MarginBottomMm }.Any(m => m is { } value && (!double.IsFinite(value) || value < 0)) ||
                new[] { p.PaperWidthMm, p.PaperHeightMm }.Any(m => m is { } value && (!double.IsFinite(value) || value <= 0))))
            throw new InvalidDataException("Invalid electronic-form renderer receipt.");
    }
    /// <inheritdoc />
    public override string ToString() => nameof(ElectronicFormRenderReceipt);
}
