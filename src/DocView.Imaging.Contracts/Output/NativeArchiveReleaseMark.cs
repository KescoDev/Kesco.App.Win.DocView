using System.Globalization;

namespace DocView.Imaging.Contracts;

/// <summary>Исходные метаданные архивной отметки аудита; положительные идентификаторы являются сведениями вызывающей стороны, а не полномочиями выдачи.</summary>
/// <remarks>Worker-private only. Employee is used in file metadata, never assigned to server-owned audit columns.
/// The enclosing producer must retain an actual audit receipt before preparing or publishing this mark.</remarks>
public sealed record NativeArchiveReleaseMark(int LogId, int ImageId, int EmployeeId, string Transport = "D")
{
    /// <summary>Точное исходное представление BuildMark; X4 задаёт минимальную ширину и не обрезает идентификаторы.</summary>
    public string Value
    {
        get { Validate(); return string.Create(CultureInfo.InvariantCulture, $"00714D50-{LogId:X4}#{Transport}-{ImageId:X4}-{EmployeeId:X4}"); }
    }

    /// <summary>Отклоняет выдуманные нулевые идентификаторы и неподдерживаемые коды передачи до изменения файла.</summary>
    public void Validate()
    {
        if (LogId <= 0 || ImageId <= 0 || EmployeeId <= 0 || Transport is not ("D" or "E"))
            throw new ArgumentException("Invalid archive mark metadata.");
    }

    /// <summary>Подавляет идентификаторы документа, аудита и сотрудника в случайной диагностике.</summary>
    public override string ToString() => nameof(NativeArchiveReleaseMark);
}
