using System.Globalization;
using DocView.Application;

namespace DocView.Presentation.Core;

/// <summary>Одна исходная подпись флажка и битовое значение без зависимости от элементов интерфейса или поставщика.</summary>
public sealed record SearchBitChoice(int Bit, string Caption);

/// <summary>Отдельный выбор TIFF/PDF или способов рассылки для исходных вертикальных диалогов флажков.</summary>
/// <remarks>Retains the original value on a no-op, including malformed imported values for later explicit review.
/// A format edit chooses a valid nonempty TIF/PDF set. Transport edits change only the selected known bit,
/// preserving unknown imported bits instead of silently repairing them. Cancel discards this state.</remarks>
public sealed class SearchChoiceDraft
{
    private readonly string original;
    private int value;
    private bool changed;
    /// <summary>Формат изображения требует хотя бы одного выбора; способы рассылки допускают пустой выбор.</summary>
    public bool IsFormat { get; }
    /// <summary>Исходные порядок и подписи, однократно материализованные для небольшого диалога с владельцем.</summary>
    public IReadOnlyList<SearchBitChoice> Choices { get; }
    /// <summary>Фиксирует исходные битовые признаки без изменения XML и выполнения поиска.</summary>
    public SearchChoiceDraft(SearchEditorOption option)
    {
        string? editor = SearchSourceCatalog.Find(option.Name)?.LegacyEditor;
        if (editor is not ("ТипФайлаИзображенияSearchForm" or "SpreadOutHowSearchForm")) throw new ArgumentException("Unknown source checkbox editor.");
        IsFormat = editor == "ТипФайлаИзображенияSearchForm"; original = option.Attributes.GetValueOrDefault("value") ?? "";
        int.TryParse(original, NumberStyles.Integer, CultureInfo.InvariantCulture, out value);
        Choices = Array.AsReadOnly(IsFormat ? new SearchBitChoice[] { new(1, "TIFF"), new(2, "PDF") } :
            [new(1, "отправлено по электронной почте"), new(2, "сохранено на диск"), new(4, "распечатано на принтере"), new(8, "отправлено по факсу")]);
    }
    /// <summary>Текущее видимое состояние флажка; отображение не отмечает черновик изменённым.</summary>
    public bool Selected(int bit) => (value & bit) == bit;
    /// <summary>Применяет явное известное изменение флажка; снятие последнего формата включает другой, как в исходной системе.</summary>
    public void Set(int bit, bool selected)
    {
        if (Choices.All(x => x.Bit != bit)) throw new ArgumentOutOfRangeException(nameof(bit));
        int next = selected ? value | bit : value & ~bit;
        if (IsFormat) { next &= 3; if (next == 0) next = bit == 1 ? 2 : 1; }
        if (next == value) return;
        value = next; changed = true;
    }
    /// <summary>Сериализует только явное изменение; неподдерживаемый исходный текст остаётся видимым анализатору поиска.</summary>
    public string Value => changed ? value.ToString(CultureInfo.InvariantCulture) : original;
}
