using System.Globalization;
using DocView.Domain;

namespace DocView.Presentation.Core;

/// <summary>Переносимый ограниченный текстовый ввод стиля, сохраняющий неверный локальный ввод без повреждения зафиксированной отметки.</summary>
public sealed partial class EditorAnnotationDialogViewModel
{
    private string? fontFamilyInput, fontSizeInput, primaryRgbInput, textRgbInput;
    private CultureInfo formattingCulture = CultureInfo.CurrentCulture;
    /// <summary>Фиксирует региональные правила чисел диалога до редактирования текста. Последующая смена языка не переосмысливает черновик.</summary>
    public void CaptureFormattingCulture(CultureInfo culture)
    {
        ArgumentNullException.ThrowIfNull(culture);
        if (fontSizeInput is not null) return;
        formattingCulture = CultureInfo.ReadOnly((CultureInfo)culture.Clone());
    }
    /// <summary>Редактируемое семейство шрифта; неверные локальные имена запрещают подтверждение, но не заменяют исходный шрифт.</summary>
    public string FontFamilyInput
    {
        get => Active && IsCurrent ? fontFamilyInput ?? style.Font?.Family ?? "" : "";
        set
        {
            if (!Active || !IsCurrent || !HasText) return;
            ArgumentNullException.ThrowIfNull(value); if (value.Length > 256) throw new ArgumentException("Font input exceeds bounds.");
            fontFamilyInput = value;
            if (value.Length > 0 && !value.Contains('\0') && style.Font is { } font) style = style with { Font = font with { Family = value } };
            Changed();
        }
    }
    /// <summary>Размер в пунктах по региональным правилам пользователя; в черновик попадают только конечные положительные значения до 4096.</summary>
    public string FontPointSizeInput
    {
        get => Active && IsCurrent ? fontSizeInput ?? style.Font?.PointSize.ToString(formattingCulture) ?? "" : "";
        set
        {
            if (!Active || !IsCurrent || !HasText) return;
            ArgumentNullException.ThrowIfNull(value); if (value.Length > 32) throw new ArgumentException("Font size input exceeds bounds.");
            fontSizeInput = value;
            if (PointSize(value, out var points) && style.Font is { } font) style = style with { Font = font with { PointSize = points } };
            Changed();
        }
    }
    /// <summary>Шесть шестнадцатеричных цифр RGB; явный ввод сохраняет отдельную основную непрозрачность.</summary>
    public string PrimaryRgbInput
    {
        get => Active && IsCurrent ? primaryRgbInput ?? (style.PrimaryColor & 0xFFFFFFu).ToString("X6", CultureInfo.InvariantCulture) : "";
        set
        {
            if (!Active || !IsCurrent || !HasPrimaryColor) return;
            ArgumentNullException.ThrowIfNull(value); if (value.Length > 6) throw new ArgumentException("Colour input exceeds bounds.");
            primaryRgbInput = value;
            if (Rgb(value, out uint rgb)) style = style with { PrimaryColor = (style.PrimaryColor & 0xFF000000u) | rgb };
            Changed();
        }
    }
    /// <summary>Шесть шестнадцатеричных цифр RGB текста; явные изменения используют контракт непрозрачного переднего плана прежней системы.</summary>
    public string TextRgbInput
    {
        get => Active && IsCurrent ? textRgbInput ?? (style.SecondaryColor & 0xFFFFFFu).ToString("X6", CultureInfo.InvariantCulture) : "";
        set
        {
            if (!Active || !IsCurrent || !HasText) return;
            ArgumentNullException.ThrowIfNull(value); if (value.Length > 6) throw new ArgumentException("Colour input exceeds bounds.");
            textRgbInput = value;
            if (Rgb(value, out uint rgb)) style = style with { SecondaryColor = 0xFF000000u | rgb };
            Changed();
        }
    }
    private bool HasInvalidStyleInput => HasText && (FontFamilyInput.Length == 0 || FontFamilyInput.Contains('\0') ||
        !PointSize(FontPointSizeInput, out _) || !Rgb(TextRgbInput, out _)) || HasPrimaryColor && !Rgb(PrimaryRgbInput, out _);
    private bool PointSize(string value, out double result) => double.TryParse(value, NumberStyles.Float, formattingCulture, out result) && double.IsFinite(result) && result is > 0 and <= 4096;
    private static bool Rgb(string value, out uint result)
    { result = 0; return value.Length == 6 && uint.TryParse(value, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out result); }
}
