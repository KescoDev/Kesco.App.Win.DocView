using System.Collections.Immutable;
using System.Globalization;
using System.Text.RegularExpressions;

namespace DocView.Domain;

/// <summary>Прежняя ориентация печати изображения, определяемая изолированным системным адаптером.</summary>
public enum PrintOrientation
{
    /// <summary>Выбрать ориентацию по геометрии страницы и принтера.</summary>
    Auto,
    /// <summary>Книжная ориентация.</summary>
    Portrait,
    /// <summary>Альбомная ориентация.</summary>
    Landscape
}
/// <summary>Явное намерение физического размера; Fit и Original не подменяют друг друга скрыто.</summary>
public enum PrintScale
{
    /// <summary>Вписать страницу в область принтера.</summary>
    Fit,
    /// <summary>Сохранить исходный физический размер страницы.</summary>
    Original
}
/// <summary>Зафиксированные поля в миллиметрах, отдельные от фактических непечатаемых полей драйвера.</summary>
public sealed record PrintMargins(double Left, double Top, double Right, double Bottom)
{
    /// <summary>Отклоняет неконечный, отрицательный и чрезмерный ввод до взаимодействия с драйвером.</summary>
    public bool IsValid() => new[] { Left, Top, Right, Bottom }.All(x => double.IsFinite(x) && x is >= 0 and <= 1000);
}
/// <summary>Точный одобренный идентификатор электронного шаблона, а не произвольный веб-адрес и контракт отрисовки.</summary>
public sealed record PrintFormSelection(int FormId, string Language, string Version);

/// <summary>Неизменная отправка печати: зафиксированные страницы, обрезка и аннотации с копиями, компоновкой, фильтром групп и формой.</summary>
public sealed record PrintRequest(Guid IntentId, int ActorId, string Printer, short Copies,
    PrintOrientation Orientation, PrintScale Scale, PrintMargins Margins, bool ShowAnnotations,
    ImmutableArray<string> AnnotationGroups, OutputSelection Selection, PrintFormSelection? Form = null)
{
    /// <summary>Проверяет явные правила только печати; проверка вывода Domain отдельно проверяет идентификаторы источника и страниц.</summary>
    public bool IsValid() => IntentId != Guid.Empty && ActorId > 0 && Printer is { Length: > 0 and <= 512 } &&
        !string.IsNullOrWhiteSpace(Printer) && Copies is > 0 and <= 999 && Enum.IsDefined(Orientation) && Enum.IsDefined(Scale) &&
        Margins is not null && Margins.IsValid() && !AnnotationGroups.IsDefault && AnnotationGroups.Length <= 64 &&
        AnnotationGroups.All(x => x is { Length: > 0 and <= 256 }) && AnnotationGroups.Distinct(StringComparer.Ordinal).Count() == AnnotationGroups.Length &&
        Selection is not null && Selection.Transport == OutputTransport.Print &&
        (Form is null || Form.FormId > 0 && Form.Language is { Length: > 0 and <= 16 } && Form.Version is { Length: > 0 and <= 128 });
    /// <summary>Не допускает имена принтера и источника и причину в случайную диагностику.</summary>
    public override string ToString() => nameof(PrintRequest);
}

/// <summary>Исходная идентичность имени TIFF UDC; первое число — идентификатор документа, несмотря на прежнее имя группы.</summary>
public sealed record UdcFileIdentity(int DocumentId, int TypeId)
{
    private static readonly Regex Pattern = new(@"^#(?<doc>\d+)(\(\d+\))?(#(?<type>\d+))?(\(\d+\))?\.tif$",
        RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(50));
    /// <summary>Разбирает только имя файла. Пути, неверное расширение и переполнение идентификаторов отклоняются без обращения к файлам.</summary>
    public static UdcFileIdentity? Parse(string name)
    {
        if (name is null || name.Length > 256 || name.Contains('/') || name.Contains('\\')) return null;
        var match = Pattern.Match(name);
        if (!match.Success || !int.TryParse(match.Groups["doc"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out int doc) || doc <= 0)
            return null;
        var value = match.Groups["type"].Value;
        if (value.Length > 0 && (!int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var type) || type <= 0)) return null;
        return new(doc, value.Length == 0 ? 0 : int.Parse(value, CultureInfo.InvariantCulture));
    }
}
