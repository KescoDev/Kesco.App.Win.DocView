using System.Globalization;

namespace DocView.Presentation.Core;

/// <summary>Ограниченный ввод положительных идентификаторов для черновиков общих папок и сериализованных результатов поиска, независимый от элементов управления.</summary>
public static class IdentityInput
{
    /// <summary>Сохраняет порядок первого появления, проверяет исходное число элементов до удаления повторов и не возвращает частичного выбора.</summary>
    public static bool TryParse(string? text, int maximum, out int[] identities, out string error)
    {
        if (maximum is < 1 or > 100) throw new ArgumentOutOfRangeException(nameof(maximum));
        identities = []; error = "";
        if (text is null || text.Length > 1100) { error = "Укажите положительные коды документов."; return false; }
        var pieces = text.Split([';', ',', ' ', '\r', '\n', '\t'], StringSplitOptions.RemoveEmptyEntries);
        if (pieces.Length is < 1 || pieces.Length > maximum) { error = $"Выберите от 1 до {maximum} значений."; return false; }
        var values = new List<int>(pieces.Length);
        foreach (var piece in pieces)
        { if (!int.TryParse(piece, NumberStyles.None, CultureInfo.InvariantCulture, out int id) || id <= 0) { error = "Укажите положительные коды."; return false; } values.Add(id); }
        identities = values.Distinct().ToArray(); return true;
    }
}
