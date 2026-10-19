namespace DocView.Imaging.Contracts;

/// <summary>Независимые сведения повторного открытия PDF/TIFF средствами формата; закрытый хеш подтверждает целостность, а не разрешение сохранённого документа.</summary>
public sealed record StoredDocumentInspection(string Format, int Pages, long Bytes, string Sha256)
{
    /// <summary>Исключает закрытый хеш файла из случайного диагностического форматирования.</summary>
    public override string ToString() => nameof(StoredDocumentInspection);
}
