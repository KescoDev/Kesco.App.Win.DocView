namespace DocView.Imaging.Contracts;

/// <summary>Только счётчики и время успешного запроса PDFium; доступ к источнику и транспортное время учитываются отдельно.</summary>
public sealed record PdfPageDiagnostics(int DocumentOpens, double DocumentOpenMilliseconds, double PageOpenMilliseconds, double RasterMilliseconds)
{
    /// <summary>Отклоняет чрезмерные и неконечные транспортные счётчики независимо от данных изображения.</summary>
    public void Validate()
    {
        if (DocumentOpens != 1 || new[] { DocumentOpenMilliseconds, PageOpenMilliseconds, RasterMilliseconds }
            .Any(value => !double.IsFinite(value) || value < 0 || value > 120000))
            throw new InvalidDataException("Invalid PDF page diagnostics.");
    }
}
