namespace DocView.Presentation.Core;

/// <summary>Нормализованная позиция прокрутки изображения в окне, независимая от единиц WPF, пикселей декодера и других окон.</summary>
/// <remarks>Fractions preserve the visible location across a restored image/zoom. Zero means the top/left edge.
/// Values must be finite and within zero..one; they never become file/database state.</remarks>
public sealed record ViewportScrollPosition(double Horizontal,double Vertical)
{
    /// <summary>Начальная позиция страницы.</summary>
    public static ViewportScrollPosition Start {get;}=new(0,0);
    /// <summary>Отклоняет неверное визуальное состояние до помещения в ограниченный словарь вариантов.</summary>
    public void Validate()
    {if(!double.IsFinite(Horizontal)||!double.IsFinite(Vertical)||Horizontal is <0 or >1||Vertical is <0 or >1)
        throw new ArgumentOutOfRangeException(nameof(Horizontal));}
}
