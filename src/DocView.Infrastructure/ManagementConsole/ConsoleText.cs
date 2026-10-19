using System.Globalization;
using System.Text;

namespace DocView.Infrastructure;

/// <summary>Обратимое представление терминала без скрытия содержимого и секретов.</summary>
public static class ConsoleText
{
    /// <summary>Экранирует управляющие и форматирующие символы и обратную косую черту; ввод терминала не выполняется как ANSI.</summary>
    public static string Escape(string text)
    {
        var result = new StringBuilder();
        foreach (char value in text)
            if (value == '\\') result.Append("\\\\");
            else if (char.IsControl(value) || char.GetUnicodeCategory(value) == UnicodeCategory.Format)
                result.Append("\\u").Append(((int)value).ToString("X4", CultureInfo.InvariantCulture));
            else result.Append(value);
        return result.ToString();
    }
}
