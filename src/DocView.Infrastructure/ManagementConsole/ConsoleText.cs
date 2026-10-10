using System.Globalization;
using System.Text;

namespace DocView.Infrastructure;

/// <summary>Reversible terminal representation, without content/secret redaction.</summary>
public static class ConsoleText
{
    /// <summary>Escapes control/format characters and backslash; terminal input is never executed as ANSI.</summary>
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
