using DocView.Domain;

namespace DocView.Application;

/// <summary>Контракт исходного URL печати HTML и явной ориентации. Auto требует исходной проверки ориентации в разрешённом средстве отрисовки.</summary>
public sealed record ElectronicFormHtmlPrintCommand(int DocumentId, int FormId, Uri BaseUrl, Uri FullUrl, PrintOrientation Orientation)
{
    /// <summary>URL могут содержать закрытые параметры запроса и не должны попадать в случайную диагностику.</summary>
    public override string ToString() => nameof(ElectronicFormHtmlPrintCommand);
}
